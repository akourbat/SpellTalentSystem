using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Pipeline;
using Xunit;

namespace SpellTalentSystem.Tests.Pipeline;

public sealed class TalentResolverTests
{
    private static PrimaryAbility CreateFrostbolt() => new(
        id: "frostbolt",
        name: "Frostbolt",
        nature: new ElementalNature(new Frost()),
        targeting: new SingleTarget(StatValue<double>.FromBase(1200.0), new Enemies()),
        delivery: new ProjectileDelivery(1600.0, Pierces: false, BounceCount: 0),
        effect: new DirectDamage(250.0, 0.85),
        castTimeSeconds: 1.0,
        cooldownSeconds: 6.0);

    [Fact]
    public void Flatten_ReturnsPrimaryTalentFollowedByDependentSubTalents()
    {
        var primary = new PrimaryTalent(
            "t-main", "Arcane Mastery",
            new PassiveEffect(() => new TalentOutcome(new AttributeContribution(new PrimaryAttribute(new Toughness(100))))),
            [
                new DependentTalent(
                    "t-sub", "Staff Mastery",
                    new SelfReactiveEffect(self => self.EquippedWeaponCategories.Contains("Staff")
                        ? new TalentOutcome(new AttributeContribution(new SecondaryAttribute(new Concentration(100))))
                        : (TalentOutcome?)null))
            ]);

        var flattened = TalentResolver.Flatten(primary).ToArray();

        Assert.Equal(2, flattened.Length);
        Assert.Equal("t-main", flattened[0].Id);
        Assert.Equal("t-sub", flattened[1].Id);
    }

    [Fact]
    public void Evaluate_PassiveEffect_ReturnsAttributeContribution()
    {
        var talent = new PrimaryTalent(
            "t-passive", "Iron Skin",
            new PassiveEffect(() => new TalentOutcome(new AttributeContribution(new PrimaryAttribute(new Toughness(150))))));

        var outcome = TalentResolver.Evaluate(talent.Behavior, new PassiveContext());

        var attr = Assert.IsType<AttributeContribution>(outcome!.Value.Value);
        Assert.Equal(AttributeKind.Toughness, attr.Attribute.Kind);
        Assert.Equal(150.0, attr.Attribute.Stat.Resolve());
    }

    [Fact]
    public void Evaluate_MismatchedBehaviorAndContext_ReturnsNull()
    {
        var passiveTalent = new PrimaryTalent(
            "t-passive", "Iron Skin",
            new PassiveEffect(() => new TalentOutcome(new AttributeContribution(new PrimaryAttribute(new Toughness(150))))));

        var outcome = TalentResolver.Evaluate(passiveTalent.Behavior, new AbilityContext(CreateFrostbolt()));

        Assert.Null(outcome);
    }

    [Fact]
    public void AbilityTalentPipeline_AppliesDependentAbilityTransformsInPriorityOrder()
    {
        var baseSpell = CreateFrostbolt();
        var compositeTalent = new PrimaryTalent(
            "t-pyro", "Pyromancer",
            new AbilityTransform(100, a => a is PrimaryAbility p
                ? new TalentOutcome(new AbilityContribution(p with { Name = $"{p.Name}!" }))
                : (TalentOutcome?)null),
            [
                new DependentTalent(
                    "t-convert", "Fire Conversion",
                    new AbilityTransform(0, a => a is PrimaryAbility p
                        ? new TalentOutcome(new AbilityContribution(p with { Name = "Fireball" }))
                        : (TalentOutcome?)null))
            ]);

        var resolved = AbilityTalentPipeline.ApplyTalentsAndExpand(baseSpell, [compositeTalent]);

        Assert.Single(resolved);
        Assert.Equal("Fireball!", resolved[0].Ability.Name);
        Assert.Equal<string>(["t-convert", "t-pyro"], resolved[0].AppliedTalentIds);
    }
    [Fact]
    public void SelfReactiveEffect_WithDistinctUntilChanged_FiresOnlyOnThresholdCrossing()
    {
        var regenAbility = new PrimaryAbility(
            id: "regen",
            name: "Regeneration",
            nature: new BoonNature(new Regeneration()),
            targeting: new SelfTarget(),
            delivery: new InstantDelivery(),
            effect: new ApplyBoon(new Regeneration(), TimeSpan.FromSeconds(5), 1),
            castTimeSeconds: 0.0,
            cooldownSeconds: 20.0);

        var emergencyRegen = new PrimaryTalent(
            "t-emergency", "Protective Instinct",
            new SelfReactiveEffect(self => self.HealthPercent < 0.50
                ? new TalentOutcome(new CommandContribution(new CastAbilityMessage(regenAbility, TargetSelf: true), TimeSpan.FromSeconds(30)))
                : (TalentOutcome?)null));

        var snapshots = new Subject<PlayerSnapshot>();
        var emittedCommands = new List<CommandContribution>();

        using var sub = snapshots
            .Select(s => TalentResolver.Evaluate(emergencyRegen.Behavior, new SelfContext(s)))
            .DistinctUntilChanged()
            .Select(o => o?.Value as CommandContribution)
            .Where(cmd => cmd is not null)
            .Subscribe(cmd => emittedCommands.Add(cmd!));

        snapshots.OnNext(new PlayerSnapshot(0.80, [], [])); // Above 50% -> null
        snapshots.OnNext(new PlayerSnapshot(0.60, [], [])); // Still above 50% -> suppressed
        snapshots.OnNext(new PlayerSnapshot(0.45, [], [])); // Crosses below 50% -> FIRES (#1)
        snapshots.OnNext(new PlayerSnapshot(0.30, [], [])); // Still below 50% -> suppressed
        snapshots.OnNext(new PlayerSnapshot(0.20, [], [])); // Still below 50% -> suppressed
        snapshots.OnNext(new PlayerSnapshot(0.55, [], [])); // Crosses back above 50% -> null (re-arms)
        snapshots.OnNext(new PlayerSnapshot(0.40, [], [])); // Crosses below 50% again -> FIRES (#2)

        Assert.Equal(2, emittedCommands.Count);
        Assert.Equal(TimeSpan.FromSeconds(30), emittedCommands[0].InternalCooldown);
        var msg = Assert.IsType<CastAbilityMessage>(emittedCommands[0].Message);
        Assert.Equal("regen", msg.Ability.Id);
    }

    [Fact]
    public void ResolutionEffect_EvaluatesOnCrit_AndReturnsCommandWithInternalCooldown()
    {
        var mightBoon = new ActiveBoon("boon-might", "Might", Stacks: 1, Duration: TimeSpan.FromSeconds(8));
        var onCritTalent = new PrimaryTalent(
            "t-crit-might", "Empowering Crits",
            new ResolutionEffect(ctx => ctx.IsCriticalHit
                ? new TalentOutcome(new CommandContribution(new ApplyBoonMessage(mightBoon), TimeSpan.FromSeconds(1)))
                : (TalentOutcome?)null));

        var self = new PlayerSnapshot(1.0, [], []);
        var nonCritCtx = new ResolutionContext(new AbilityResolutionContext(CreateFrostbolt(), IsCriticalHit: false, self));
        var critCtx = new ResolutionContext(new AbilityResolutionContext(CreateFrostbolt(), IsCriticalHit: true, self));

        Assert.Null(TalentResolver.Evaluate(onCritTalent.Behavior, nonCritCtx));

        var outcome = TalentResolver.Evaluate(onCritTalent.Behavior, critCtx);
        var cmd = Assert.IsType<CommandContribution>(outcome!.Value.Value);
        Assert.Equal(TimeSpan.FromSeconds(1), cmd.InternalCooldown);
        Assert.IsType<ApplyBoonMessage>(cmd.Message);
    }

    [Fact]
    public void TargetReactiveEffect_GrantsBonusCritChanceWhenTargetIsChilled()
    {
        var shatteringIce = new PrimaryTalent(
            "t-shatter", "Shattering Ice",
            new TargetReactiveEffect((_, target) => target.ActiveStatusIds.Contains("Chilled")
                ? new TalentOutcome(new AttributeContribution(new SpecialAttribute(new CriticalChance(1.0))))
                : (TalentOutcome?)null));

        var self = new PlayerSnapshot(1.0, ["Staff"], []);
        var normalTarget = new TargetSnapshot(1.0, [], []);
        var chilledTarget = new TargetSnapshot(1.0, ["Chilled"], []);

        Assert.Null(TalentResolver.Evaluate(shatteringIce.Behavior, new TargetContext(self, normalTarget)));

        var outcome = TalentResolver.Evaluate(shatteringIce.Behavior, new TargetContext(self, chilledTarget));
        var attr = Assert.IsType<AttributeContribution>(outcome!.Value.Value);
        Assert.Equal(AttributeKind.CriticalChance, attr.Attribute.Kind);
        Assert.Equal(1.0, attr.Attribute.Stat.Resolve());
    }
}
