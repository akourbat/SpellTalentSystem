using System;
using System.Collections.Immutable;
using DynamicData;
using Microsoft.Reactive.Testing;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Pipeline.Context;
using Xunit;

namespace SpellTalentSystem.Tests;

public class PlayerContextPipelineTests
{
    private static PrimaryAbility CreateSlashAbility(double baseDamage = 100.0) => new(
        id: "slash",
        name: "Slash",
        nature: new PhysicalNature(new Slashing()),
        targeting: new SingleTarget(new StatValue<double>(130.0), new Enemies()),
        delivery: new InstantDelivery(),
        effect: new DirectDamage(new StatValue<double>(baseDamage), new StatValue<double>(0.8)),
        castTimeSeconds: new StatValue<double>(0.5),
        cooldownSeconds: new StatValue<double>(0.0));

    private static PrimaryAbility CreateArcingSliceAbility() => new(
        id: "arcing-slice",
        name: "Arcing Slice",
        nature: new PhysicalNature(new Slashing()),
        targeting: new SingleTarget(new StatValue<double>(180.0), new Enemies()),
        delivery: new InstantDelivery(),
        effect: new DirectDamage(new StatValue<double>(250.0), new StatValue<double>(1.2)),
        castTimeSeconds: new StatValue<double>(0.75),
        cooldownSeconds: new StatValue<double>(8.0));


    [Fact]
    public void ConditionalTalent_ReactsTo_VitalsThreshold_And_RoutesGrantedAbility_To_AbilityPool()
    {
        using var pipeline = new PlayerContextPipeline();

        var lastStand = new PrimaryTalent(
            id: "last-stand",
            name: "Last Stand",
            effects:
            [
                TalentEffect.ConditionalGrants(
                    predicate: p => p.HealthPercent <= 0.5,
                    watchKeys: [PlayerContextCacheExtensions.VitalsKey],
                    attributes: [new PrimaryAttribute(new Toughness(new StatValue<double>(300.0)))],
                    grantedAbilities: [CreateArcingSliceAbility()])
            ]);

        pipeline.SetBaseAttribute(new PrimaryAttribute(new Toughness(new StatValue<double>(1000.0))));
        pipeline.EquipTalent(lastStand);

        // Above 50% HP: inactive
        pipeline.SetVitals(new VitalsSnapshot(CurrentHealth: 8000, MaxHealth: 10000));
        Assert.Equal(1000.0, pipeline.View.GetAttribute(AttributeKind.Toughness), precision: 3);
        Assert.False(pipeline.AbilityPool.Lookup("arcing-slice").HasValue);
        Assert.DoesNotContain(pipeline.Context.Items, e => e.Key.Contains("arcing-slice"));

        // Drop to 40% HP: Toughness increases and Arcing Slice routes to AbilityPool
        pipeline.SetVitals(new VitalsSnapshot(CurrentHealth: 4000, MaxHealth: 10000));
        Assert.Equal(1300.0, pipeline.View.GetAttribute(AttributeKind.Toughness), precision: 3);
        Assert.True(pipeline.AbilityPool.Lookup("arcing-slice").HasValue);

        // Heal back to 75% HP: withdrawn cleanly
        pipeline.SetVitals(new VitalsSnapshot(CurrentHealth: 7500, MaxHealth: 10000));
        Assert.Equal(1000.0, pipeline.View.GetAttribute(AttributeKind.Toughness), precision: 3);
        Assert.False(pipeline.AbilityPool.Lookup("arcing-slice").HasValue);
    }

    [Fact]
    public void ConditionalTalent_ReactsTo_WeaponLoadout_And_PlayerFlags()
    {
        using var pipeline = new PlayerContextPipeline();

        var greatswordMastery = new PrimaryTalent(
            id: "gs-mastery",
            name: "Greatsword Mastery",
            effects:
            [
                TalentEffect.ConditionalStats(
                    predicate: p => p.Weapons.IsWielding("Greatsword") && p.HasFlag(PlayerFlag.InCombat),
                    watchKeys: [PlayerContextCacheExtensions.WeaponsKey, PlayerContextCacheExtensions.FlagKey(PlayerFlag.InCombat)],
                    new PrimaryAttribute(new Power(new StatValue<double>(250.0))))
            ]);

        pipeline.SetBaseAttribute(new PrimaryAttribute(new Power(new StatValue<double>(1000.0))));
        pipeline.EquipTalent(greatswordMastery);

        // Equip Greatsword out of combat -> still 1000
        pipeline.SetWeapons(new EquippedWeapons.TwoHanded("Greatsword"));
        Assert.Equal(1000.0, pipeline.View.GetAttribute(AttributeKind.Power), precision: 3);

        // Enter combat -> 1250
        pipeline.SetFlag(PlayerFlag.InCombat, true);
        Assert.Equal(1250.0, pipeline.View.GetAttribute(AttributeKind.Power), precision: 3);

        // Swap to Dual-Wield Dagger/Pistol -> back to 1000
        pipeline.SetWeapons(new EquippedWeapons.DualWield("Dagger", "Pistol"));
        Assert.Equal(1000.0, pipeline.View.GetAttribute(AttributeKind.Power), precision: 3);
    }

    [Fact]
    public void StatusEffects_Support_IntensityAndDurationStacking_Expiration_And_ConditionalTalents()
    {
        var scheduler = new TestScheduler();
        using var pipeline = new PlayerContextPipeline(scheduler: scheduler);

        StatusClassification might = new BoonType(new Might());
        StatusClassification fury = new BoonType(new Fury());

        pipeline.StatusEffects.RegisterDefinition(new StatusDefinition(might, StackingBehavior.Intensity, MaxStacks: 25));
        pipeline.StatusEffects.RegisterDefinition(new StatusDefinition(fury, StackingBehavior.Duration, MaxStacks: 1, MaxDuration: TimeSpan.FromSeconds(30)));

        var empoweredMight = new PrimaryTalent(
            id: "empowered-might",
            name: "Empowered Might",
            effects:
            [
                TalentEffect.ConditionalStats(
                    predicate: p => p.GetStatusStacks(might) >= 10,
                    watchKeys: [PlayerContextCacheExtensions.StatusKey(might)],
                    new SecondaryAttribute(new Ferocity(new StatValue<double>(150.0))))
            ]);

        pipeline.EquipTalent(empoweredMight);

        // Apply 6 stacks of Might for 10s -> below threshold
        pipeline.StatusEffects.Apply(might, TimeSpan.FromSeconds(10), stacks: 6);
        Assert.Equal(6, pipeline.View.GetStatusStacks(might));
        Assert.Equal(0.0, pipeline.View.GetAttribute(AttributeKind.Ferocity), precision: 3);

        // Apply 8 more stacks -> 14 stacks (intensity stacking) -> triggers +150 Ferocity!
        pipeline.StatusEffects.Apply(might, TimeSpan.FromSeconds(10), stacks: 8);
        Assert.Equal(14, pipeline.View.GetStatusStacks(might));
        Assert.Equal(150.0, pipeline.View.GetAttribute(AttributeKind.Ferocity), precision: 3);

        // Apply 20 more stacks -> capped at 25
        pipeline.StatusEffects.Apply(might, TimeSpan.FromSeconds(10), stacks: 20);
        Assert.Equal(25, pipeline.View.GetStatusStacks(might));

        // Duration stacking on Fury: 8s + 8s = 16s, stacks capped at 1
        pipeline.StatusEffects.Apply(fury, TimeSpan.FromSeconds(8), stacks: 1);
        pipeline.StatusEffects.Apply(fury, TimeSpan.FromSeconds(8), stacks: 1);
        Assert.Equal(1, pipeline.View.GetStatusStacks(fury));

        // Advance TestScheduler by 11s -> Might expires (10s), Fury still active (16s)!
        scheduler.AdvanceBy(TimeSpan.FromSeconds(11).Ticks);
        Assert.Equal(0, pipeline.View.GetStatusStacks(might));
        Assert.Equal(0.0, pipeline.View.GetAttribute(AttributeKind.Ferocity), precision: 3);
        Assert.Equal(1, pipeline.View.GetStatusStacks(fury));

        // Advance another 6s (total 17s) -> Fury expires too
        scheduler.AdvanceBy(TimeSpan.FromSeconds(6).Ticks);
        Assert.Equal(0, pipeline.View.GetStatusStacks(fury));
    }

    [Fact]
    public void OnDemandAbilityHydration_HydratesFromContext_And_AppliesModifiers()
    {
        using var pipeline = new PlayerContextPipeline();

        var bruteForce = new PrimaryTalent(
            id: "brute-force",
            name: "Brute Force",
            effects:
            [
                TalentEffect.ModifyAbility(priority: 10, (ability, _) =>
                {
                    if (ability.Effect.Value is not DirectDamage dd)
                        return null;
                    var boosted = dd with { BaseDamage = dd.BaseDamage with { FlatModifier = dd.BaseDamage.FlatModifier + 100.0 } };
                    return ability is PrimaryAbility p ? p with { Effect = boosted } : ability;
                })
            ]);

        pipeline.SetBaseAttribute(new PrimaryAttribute(new Power(new StatValue<double>(1000.0))));
        pipeline.EquipTalent(bruteForce);
        pipeline.EquipAbility(CreateSlashAbility(100.0));

        // Raw ability in AbilityPool is untouched (100.0)
        var raw = pipeline.AbilityPool.Lookup("slash").Value;
        Assert.Equal(100.0, ((DirectDamage)raw.Effect.Value!).BaseDamage.Resolve(), precision: 3);

        // On-demand resolution: 100 base + 1000 Power + 100 Brute Force = 1200.0
        var hydrated = pipeline.ResolveAbility("slash");
        Assert.Equal(1200.0, ((DirectDamage)hydrated.Effect.Value!).BaseDamage.Resolve(), precision: 3);
    }
}
