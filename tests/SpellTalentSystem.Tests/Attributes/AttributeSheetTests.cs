using System;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Attributes;
using Xunit;

namespace SpellTalentSystem.Tests.Attributes;

public class AttributeSheetTests
{
    [Fact]
    public void PrimaryAndSecondaryAttributes_ComputeEffectiveStatsCorrectly()
    {
        var sheet = new AttributeSheet(
        [
            new PrimaryAttribute(new Power(StatValue<double>.FromBase(1000))),
            new PrimaryAttribute(new Precision(new StatValue<double>(800, FlatModifier: 200, IncreasedPercent: 0.0))),
            new SecondaryAttribute(new Ferocity(StatValue<double>.FromBase(450))),
            new SecondaryAttribute(new ConditionDamage(new StatValue<double>(500, FlatModifier: 100, IncreasedPercent: 0.25))),
            new SecondaryAttribute(new Concentration(StatValue<double>.FromBase(300))),
            new SecondaryAttribute(new Expertise(StatValue<double>.FromBase(450)))
        ]);

        Assert.Equal(1000.0, sheet.GetResolved(AttributeKind.Power));
        Assert.Equal(1000.0, sheet.GetResolved(AttributeKind.Precision));
        // (500 + 100) * 1.25 = 750
        Assert.Equal(750.0, sheet.GetResolved(AttributeKind.ConditionDamage));

        // Base 5% + (1000 / 2100) = 5% + 47.619047...%
        Assert.Equal(0.0, sheet.GetCriticalChance(), precision: 6);
        // Base 150% + (450 / 1500) = 130%
        Assert.Equal(0.30, sheet.GetCriticalDamageMultiplier(), precision: 6);
        // 300 / 1500 = +20% boon duration
        Assert.Equal(0.20, sheet.GetBoonDurationBonus(), precision: 6);
        // 450 / 1500 = +30% condition duration
        Assert.Equal(0.30, sheet.GetConditionDurationBonus(), precision: 6);
    }

    [Fact]
    public void ResolveStatusDuration_CombinesSkillBaseFlatPercentWithCharacterBoonDuration()
    {
        var sheet = new AttributeSheet(
        [
            new SecondaryAttribute(new Concentration(StatValue<double>.FromBase(750))) // +50% boon duration
        ]);

        var applyMight = new ApplyStatus(
            new BoonType(new Might()),
            new StatValue<TimeSpan>(
            Base: TimeSpan.FromSeconds(10),
            FlatModifier: TimeSpan.FromSeconds(2),
            IncreasedPercent: 0.25),
            StatValue<int>.FromBase(3));

        // 15s * (1 + 0.50 character boon duration) = 22.5s
        Assert.Equal(TimeSpan.FromSeconds(22.5), sheet.ResolveStatusDuration(applyMight));
    }
}
