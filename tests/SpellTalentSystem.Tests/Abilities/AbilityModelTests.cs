using System;
using System.Collections.Immutable;
using SpellTalentSystem.Abilities;
using Xunit;

namespace SpellTalentSystem.Tests.Abilities;

public class AbilityModelTests
{
    [Fact]
    public void PrimaryAbility_WithDependentSubAbilities_PreservesClosedHierarchyAndTypedEffects()
    {
        var chilledSubAbility = new DependentAbility(
            id: "frostbolt-chill",
            name: "Frostbolt Chill",
            nature: new ElementalNature(new Frost()),
            targeting: new SingleTarget(StatValue<double>.FromBase(900), new Enemies()),
            delivery: new InstantDelivery(),
            effect: new ApplyStatus(
                new SoftControlType(new Chilled()),
                StatValue<TimeSpan>.FromBase(TimeSpan.FromSeconds(3.0)),
                StatValue<int>.FromBase(1)));

        var frostbolt = new PrimaryAbility(
            id: "frostbolt",
            name: "Frostbolt",
            nature: new ElementalNature(new Frost()),
            targeting: new SingleTarget(StatValue<double>.FromBase(900), new Enemies()),
            delivery: new ProjectileDelivery(StatValue<double>.FromBase(1200), false, StatValue<int>.FromBase(0)),
            effect: new DirectDamage(StatValue<double>.FromBase(300), StatValue<double>.FromBase(1.1)),
            castTimeSeconds: StatValue<double>.FromBase(1.25),
            cooldownSeconds: StatValue<double>.FromBase(5),
            subAbilities: [chilledSubAbility]);

        Assert.Equal("frostbolt", frostbolt.Id);
        Assert.Equal(1.25, frostbolt.CastTimeSeconds.Resolve());
        Assert.Equal(5.0, frostbolt.CooldownSeconds.Resolve());
        Assert.Single(frostbolt.SubAbilities);

        var directDamage = Assert.IsType<DirectDamage>(frostbolt.Effect.Value);
        Assert.Equal(300.0, directDamage.BaseDamage.Resolve());
        Assert.Equal(1.1, directDamage.Coefficient.Resolve());

        var subEffect = Assert.IsType<ApplyStatus>(frostbolt.SubAbilities[0].Effect.Value);
        Assert.IsType<SoftControlType>(subEffect.Status.Value);
        Assert.Equal(TimeSpan.FromSeconds(3.0), subEffect.Duration.Resolve());
        Assert.Equal(1, subEffect.Stacks.Resolve());
    }

    [Fact]
    public void SelfBuffAbility_And_DamageOverTime_ResolveCompositeStatsAccurately()
    {
        var battleShout = new PrimaryAbility(
            id: "battle-shout",
            name: "Battle Shout",
            nature: new PhysicalNature(new Bludgeoning()),
            targeting: new SelfTarget(),
            delivery: new InstantDelivery(),
            effect: new ApplyStatus(
                new BoonType(new Might()),
                StatValue<TimeSpan>.FromBase(TimeSpan.FromSeconds(8.0)),
                StatValue<int>.FromBase(3)),
            castTimeSeconds: StatValue<double>.FromBase(0),
            cooldownSeconds: StatValue<double>.FromBase(20));

        var statusEffect = Assert.IsType<ApplyStatus>(battleShout.Effect.Value);
        var boonType = Assert.IsType<BoonType>(statusEffect.Status.Value);
        Assert.IsType<Might>(boonType.Value);
        Assert.Equal(TimeSpan.FromSeconds(8.0), statusEffect.Duration.Resolve());
        Assert.Equal(3, statusEffect.Stacks.Resolve());

        var bleed = new DamageOverTime(
            BaseDamagePerTick: new StatValue<double>(50, FlatModifier: 20, IncreasedPercent: 0.5),
            CoefficientPerTick: StatValue<double>.FromBase(0.25),
            DurationSeconds: StatValue<double>.FromBase(6),
            TickIntervalSeconds: StatValue<double>.FromBase(1));

        // (50 + 20) * (1 + 0.5) = 105
        Assert.Equal(105.0, bleed.BaseDamagePerTick.Resolve());
    }
}
