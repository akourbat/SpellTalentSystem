using System;
using System.Collections.Generic;
using System.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Attributes;
using SpellTalentSystem.Pipeline.Context;
using Xunit;

namespace SpellTalentSystem.Tests.Pipeline;

public sealed class PlayerContextPipelineTests
{
    private static PrimaryTalent MakeTalentV2(string id, string name, params TalentEffect[] effects) =>
    new(id, name, new PassiveEffect(() => null))
    {
        Effects = [.. effects]
    };


    [Fact]
    public void Stage1_Stores_StatValue_And_Stage2_Resolves_Combined_StatValue()
    {
        using var pipeline = new PlayerContextPipeline(
            baseAttributes: AttributeSheet.CreateLevel80Base().Attributes
                .Select(kvp => CharacterAttribute.FromKind(kvp.Key, kvp.Value)),
            initialHealth: 11_000);

        // Unconditional +200 Flat Power
        pipeline.EquipTalent(MakeTalentV2("t_strength", "Peak Performance",
            TalentEffect.UnconditionalStats(new PrimaryAttribute(new Power(StatValue<double>.FromFlat(200))))));

        // Conditional +10% Power while wielding Greatsword (watches weapon:MainHand)
        pipeline.EquipTalent(MakeTalentV2("t_gs", "Forceful Greatsword",
            TalentEffect.ConditionalStats(
                ctx => ctx.GetWeapon("MainHand") == "Greatsword",
                ["weapon:MainHand"],
                new PrimaryAttribute(new Power(StatValue<double>.FromPercent(0.10))))));

        // Before Greatsword: Stage 1 has Base=1000, Flat=200; Stage 2 resolves to 1200
        var s1 = (ContextEntry.AttributeStat)pipeline.BaseContext.Lookup("attr:Power").Value;
        Assert.Equal(1000, s1.Stat.Base);
        Assert.Equal(200, s1.Stat.FlatModifier);
        Assert.Equal(1200, pipeline.Context.GetAttribute(AttributeKind.Power));

        // Equip Greatsword: (1000 + 200) * 1.10 = 1320
        pipeline.SetEquippedWeapon("MainHand", "Greatsword");
        Assert.Equal(1320, pipeline.Context.GetAttribute(AttributeKind.Power), precision: 6);

        // Unequip Greatsword: back to 1200
        pipeline.SetEquippedWeapon("MainHand", null);
        Assert.Equal(1200, pipeline.Context.GetAttribute(AttributeKind.Power), precision: 6);
    }

    [Fact]
    public void Conditional_Health_Threshold_Does_Not_ReEmit_Within_Threshold()
    {
        using var pipeline = new PlayerContextPipeline(
            baseAttributes:
            [
                new PrimaryAttribute(new Vitality(StatValue<double>.FromBase(900))), // MaxHealth = 900*10 + 1000 = 10,000
                new SecondaryAttribute(new Ferocity(StatValue<double>.FromBase(100)))
            ],
            initialHealth: 10_000);

        pipeline.EquipTalent(MakeTalentV2("t_scholar", "Scholar's Focus",
            TalentEffect.ConditionalStats(
                ctx => ctx.HealthPercent > 0.75,
                ["vital:CurrentHealth", "attr:Vitality"],
                new SecondaryAttribute(new Ferocity(StatValue<double>.FromFlat(200))))));

        var emissions = new List<double>();
        using var sub = pipeline.Context.WatchAttribute(AttributeKind.Ferocity).Subscribe(emissions.Add);

        Assert.Equal([300.0], emissions);

        pipeline.SetCurrentHealth(8_000); // Still 80% > 75% -> no Stage-2 Ferocity emission!
        Assert.Equal([300.0], emissions);

        pipeline.SetCurrentHealth(5_000); // Drops to 50% -> emits 100.0 once
        Assert.Equal([300.0, 100.0], emissions);
    }

    [Fact]
    public void Revenant_MultiEffect_Talent_Splits_Into_ForCombat_And_ForDefensive_Entries()
    {
        using var pipeline = new PlayerContextPipeline();

        pipeline.EquipTalent(MakeTalentV2("rev_corrupted_pact", "Corrupted Pact",
            TalentEffect.CombatAbility(100, (ability, _) => ability),
            TalentEffect.DefensiveMitigation(100, (msg, _) => msg with { RawDamage = msg.RawDamage * 1.20 })));

        var active = pipeline.Context.Items.OfType<ContextEntry.ActiveTalentEffect>().ToList();
        Assert.Equal(2, active.Count);
        Assert.Contains(active, e => e.Effect.ExpectedInput == TalentInputKind.ForCombat);
        Assert.Contains(active, e => e.Effect.ExpectedInput == TalentInputKind.ForDefensive);
    }
}
