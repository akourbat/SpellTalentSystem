using System;
using System.Collections.Immutable;
using System.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Pipeline;
using Xunit;

namespace SpellTalentSystem.Tests.Pipeline;

public class AbilityTalentPipelineTests
{
    private static PrimaryAbility CreateFrostbolt()
    {
        var chill = new DependentAbility(
            id: "frostbolt-chill",
            name: "Frostbolt Chill",
            nature: new ElementalNature(new Frost()),
            targeting: new SingleTarget(StatValue<double>.FromBase(900), new Enemies()),
            delivery: new InstantDelivery(),
            effect: new ApplyStatus(
                new SoftControlType(new Chilled()),
                StatValue<TimeSpan>.FromBase(TimeSpan.FromSeconds(3.0)),
                StatValue<int>.FromBase(1)));

        return new PrimaryAbility(
            id: "frostbolt",
            name: "Frostbolt",
            nature: new ElementalNature(new Frost()),
            targeting: new SingleTarget(StatValue<double>.FromBase(900), new Enemies()),
            delivery: new ProjectileDelivery(StatValue<double>.FromBase(1200), false, StatValue<int>.FromBase(0)),
            effect: new DirectDamage(StatValue<double>.FromBase(300), StatValue<double>.FromBase(1.1)),
            castTimeSeconds: StatValue<double>.FromBase(1.25),
            cooldownSeconds: StatValue<double>.FromBase(5),
            subAbilities: [chill]);
    }

    private static PrimaryTalent MakeAbilityTalent(string id, string name, int priority, Func<Ability, Ability> apply) =>
        new(id, name, effects:
        [
            TalentEffect.ModifyAbility(priority, (root, _) =>
            {
                var next = apply(root);
                return ReferenceEquals(root, next) ? null : next;
            })
        ]);

    [Fact]
    public void ApplyTalentsAndExpand_AppliesInDeterministicPriorityOrder_And_FlattensTree()
    {
        var baseAbility = CreateFrostbolt();

        var flatDamageTalent = MakeAbilityTalent("t-flat", "Glacial Weight", priority: 10, root =>
            root.TransformTree(node => node.Effect.Value is DirectDamage dd
                ? node switch
                {
                    PrimaryAbility p => p with { Effect = dd with { BaseDamage = dd.BaseDamage + StatValue<double>.FromFlat(100) } },
                    DependentAbility d => d with { Effect = dd with { BaseDamage = dd.BaseDamage + StatValue<double>.FromFlat(100) } },
                    _ => node
                }
                : node));

        var percentDamageTalent = MakeAbilityTalent("t-pct", "Shattering Ice", priority: 20, root =>
            root.TransformTree(node => node.Effect.Value is DirectDamage dd
                ? node switch
                {
                    PrimaryAbility p => p with { Effect = dd with { BaseDamage = dd.BaseDamage + StatValue<double>.FromPercent(0.25) } },
                    DependentAbility d => d with { Effect = dd with { BaseDamage = dd.BaseDamage + StatValue<double>.FromPercent(0.25) } },
                    _ => node
                }
                : node));

        var nodes = AbilityTalentPipeline.ApplyTalentsAndExpand(baseAbility, [percentDamageTalent, flatDamageTalent]);

        Assert.Equal(2, nodes.Length);
        Assert.Equal("frostbolt", nodes.First().Ability.Id);
        Assert.Equal(0, nodes.First().Depth);
        Assert.Null(nodes.First().ParentAbilityId);

        // (300 + 100) * 1.25 = 500
        var resolvedDamage = Assert.IsType<DirectDamage>(nodes.First().Ability.Effect.Value);
        Assert.Equal(500.0, resolvedDamage.BaseDamage.Resolve(), precision: 3);

        Assert.Equal("frostbolt-chill", nodes.ElementAt(1).Ability.Id);
        Assert.Equal(1, nodes.ElementAt(1).Depth);
        Assert.Equal("frostbolt", nodes.ElementAt(1).ParentAbilityId);
    }

    [Fact]
    public void ReactivePipeline_EmitsUpdatedTree_WhenTalentIsEquippedOrUnequipped()
    {
        using var abilities = new SourceCache<PrimaryAbility, string>(a => a.Id);
        using var talents = new SourceCache<PrimaryTalent, string>(t => t.Id);

        abilities.AddOrUpdate(CreateFrostbolt());

        var deepFreeze = MakeAbilityTalent("t-freeze", "Deep Freeze", priority: 10, root =>
            root.TransformTree(node => node.Effect.Value is ApplyStatus st
                ? node switch
                {
                    PrimaryAbility p => p with { Effect = st with { Duration = st.Duration + StatValue<TimeSpan>.FromFlat(TimeSpan.FromSeconds(2)) } },
                    DependentAbility d => d with { Effect = st with { Duration = st.Duration + StatValue<TimeSpan>.FromFlat(TimeSpan.FromSeconds(2)) } },
                    _ => node
                }
                : node));

        using var resolvedCache = abilities.Connect()
            .ResolveWithTalents(talents.Connect())
            .AsObservableCache();

        // Initial: 3s chill
        var initialChill = Assert.IsType<ApplyStatus>(resolvedCache.Lookup("frostbolt").Value.ElementAt(1).Ability.Effect.Value);
        Assert.Equal(TimeSpan.FromSeconds(3), initialChill.Duration.Resolve());

        // Equip Deep Freeze -> 5s chill
        talents.AddOrUpdate(deepFreeze);
        var boostedChill = Assert.IsType<ApplyStatus>(resolvedCache.Lookup("frostbolt").Value.ElementAt(1).Ability.Effect.Value);
        Assert.Equal(TimeSpan.FromSeconds(5), boostedChill.Duration.Resolve());

        // Unequip Deep Freeze -> reverts to 3s chill
        talents.RemoveKey("t-freeze");
        var revertedChill = Assert.IsType<ApplyStatus>(resolvedCache.Lookup("frostbolt").Value.ElementAt(1).Ability.Effect.Value);
        Assert.Equal(TimeSpan.FromSeconds(3), revertedChill.Duration.Resolve());
    }
}
