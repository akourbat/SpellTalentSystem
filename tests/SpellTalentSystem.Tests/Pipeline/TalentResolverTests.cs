using System;
using System.Collections.Immutable;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Attributes;
using SpellTalentSystem.Pipeline;
using SpellTalentSystem.Pipeline.Context;
using Xunit;

namespace SpellTalentSystem.Tests.Pipeline;

public class TalentResolverTests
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
    public void UnifiedTalent_UnconditionalStats_And_AbilityModifier_WorkCleanly()
    {
        using var pipeline = new PlayerContextPipeline();

        var strengthTraining = new PrimaryTalent(
            id: "strength-training",
            name: "Strength Training",
            effects:
            [
                TalentEffect.UnconditionalStats(new PrimaryAttribute(new Power(new StatValue<double>(150.0))))
            ]);

        var heavyBlade = new PrimaryTalent(
            id: "heavy-blade",
            name: "Heavy Blade",
            effects:
            [
                TalentEffect.ModifyAbility(priority: 10, (ability, _) =>
                {
                    if (ability.Effect.Value is not DirectDamage dd)
                        return null;

                    var boosted = dd with { BaseDamage = dd.BaseDamage with { IncreasedPercent = dd.BaseDamage.IncreasedPercent + 0.20 } };
                    return ability is PrimaryAbility p ? p with { Effect = boosted } : ability;
                })
            ]);

        pipeline.EquipAbility(CreateSlashAbility(100.0));
        pipeline.EquipTalent(strengthTraining);
        pipeline.EquipTalent(heavyBlade);

        Assert.Equal(150.0, pipeline.View.GetAttribute(AttributeKind.Power), precision: 3);

        // Raw ability in AbilityPool stays unhydrated (base 100.0)
        var rawSlash = pipeline.AbilityPool.Lookup("slash").Value;
        Assert.Equal(100.0, ((DirectDamage)rawSlash.Effect.Value!).BaseDamage.Resolve(), precision: 3);

        // On-demand resolution hydrates Power (+150) and applies Heavy Blade (+20%): (100 + 150) * 1.2 = 300
        var resolvedSlash = pipeline.ResolveAbility("slash");
        Assert.Equal(300.0, ((DirectDamage)resolvedSlash.Effect.Value!).BaseDamage.Resolve(), precision: 3);
    }

    [Fact]
    public void ConditionalPlayerTalent_Rejects_AttributeWatchKey()
    {
        Assert.Throws<ArgumentException>(() =>
            TalentEffect.ConditionalStats(
                _ => true,
                watchKeys: ["attr:Power"],
                new PrimaryAttribute(new Power(new StatValue<double>(100.0)))));
    }

    [Fact]
    public void AttributeSheet_Resolves_StatusDuration_For_Boons_And_Conditions()
    {
        var sheet = new AttributeSheet(
            [new SecondaryAttribute(new Concentration(new StatValue<double>(750.0)))]); // +50% boon duration

        var applyMight = new ApplyStatus(
            new BoonType(new Might()),
            new StatValue<TimeSpan>(TimeSpan.FromSeconds(10)),
            new StatValue<int>(3));

        var resolvedDuration = sheet.ResolveStatusDuration(applyMight);
        Assert.Equal(TimeSpan.FromSeconds(15), resolvedDuration);
    }
}
