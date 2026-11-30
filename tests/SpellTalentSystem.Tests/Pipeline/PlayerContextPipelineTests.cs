using System;
using System.Collections.Generic;
using System.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Attributes;
using SpellTalentSystem.Pipeline;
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
    [Fact]
    public void EnrichedAbilities_Hydrates_From_Stage1_And_Ignores_Stage2_Transient_Changes()
    {
        using var pipeline = new PlayerContextPipeline(
            baseAttributes:
            [
                new PrimaryAttribute(new Power(StatValue<double>.FromBase(1000))),
                new PrimaryAttribute(new Vitality(StatValue<double>.FromBase(900))) // MaxHealth = 10,000
            ],
            initialHealth: 10_000);

        var slash = new PrimaryAbility(
            id: "slash",
            name: "Slash",
            nature: new PhysicalNature(new Slashing()),
            targeting: new SingleTarget(130.0, new Enemies()),
            delivery: new InstantDelivery(),
            effect: new DirectDamage(100.0, 1.0),
            castTimeSeconds: 0.5,
            cooldownSeconds: 4.0);

        var arcingSlice = new PrimaryAbility(
            id: "arcing-slice",
            name: "Arcing Slice",
            nature: new PhysicalNature(new Slashing()),
            targeting: new ConeTarget(180.0, 120.0, 5, new Enemies()),
            delivery: new InstantDelivery(),
            effect: new DirectDamage(250.0, 1.5),
            castTimeSeconds: 0.75,
            cooldownSeconds: 8.0);

        pipeline.EquipAbility(slash);

        // 1. ForAbility modifier scaling with Stage-1 Power (+10% of Stage-1 Power added as flat BaseDamage)
        pipeline.EquipTalent(MakeTalentV2("t_power_scale", "Brute Force",
            TalentEffect.ModifyAbility(100, (ability, stage1) => ability.MapEffect(
                a => a.Effect.Value is DirectDamage,
                eff => eff.Value is DirectDamage dmg
                    ? dmg with { BaseDamage = dmg.BaseDamage + StatValue<double>.FromFlat(stage1.GetAttribute(AttributeKind.Power) * 0.10) }
                    : eff))));

        // 2. Conditional talent granting Arcing Slice while wielding Greatsword (and NOT polluting Stage-2 Context!)
        pipeline.EquipTalent(new PrimaryTalent("t_gs_burst", "Greatsword Burst", new PassiveEffect(() => null))
        {
            Effects =
            [
                new TalentEffect(
                    TalentInputKind.ForPlayer,
                    0,
                    input => input is TalentInput.ForPlayer { Player: var p } && p.GetWeapon("MainHand") == "Greatsword"
                        ? new TalentOutput.Grants(default, [arcingSlice])
                        : TalentOutput.None.Instance,
                    ["weapon:MainHand"])
            ]
        });

        // 3. Stage-2 conditional Power boost while HP > 75% (must NOT trigger idle EnrichedAbilities recomputation!)
        pipeline.EquipTalent(MakeTalentV2("t_stage2_only", "Peak Power",
            TalentEffect.ConditionalStats(
                ctx => ctx.HealthPercent > 0.75,
                ["vital:CurrentHealth", "attr:Vitality"],
                new PrimaryAttribute(new Power(StatValue<double>.FromFlat(500))))));

        var enrichedEmissions = new List<Ability>();
        using var sub = pipeline.EnrichedAbilities.Watch("slash").Subscribe(c => enrichedEmissions.Add(c.Current));

        // Initial: Stage-1 Power = 1000 -> Slash BaseDamage = 100 + 100 = 200; Arcing Slice not granted yet
        Assert.Single(enrichedEmissions);
        var initialSlashDmg = Assert.IsType<DirectDamage>(pipeline.EnrichedAbilities.Lookup("slash").Value.Effect.Value);
        Assert.Equal(200.0, initialSlashDmg.BaseDamage.Resolve());
        Assert.False(pipeline.EnrichedAbilities.Lookup("arcing-slice").HasValue);

        // Drop HP to 50%: Stage-2 Power drops by 500, but EnrichedAbilities does NOT recompute!
        pipeline.SetCurrentHealth(5_000);
        Assert.Single(enrichedEmissions);

        // Equip Greatsword: Arcing Slice appears in EnrichedAbilities (and is also enriched by Brute Force -> 250 + 100 = 350!)
        pipeline.SetEquippedWeapon("MainHand", "Greatsword");
        Assert.True(pipeline.EnrichedAbilities.Lookup("arcing-slice").HasValue);
        var burstDmg = Assert.IsType<DirectDamage>(pipeline.EnrichedAbilities.Lookup("arcing-slice").Value.Effect.Value);
        Assert.Equal(350.0, burstDmg.BaseDamage.Resolve());

        // Stage-2 Context has zero ability entries
        Assert.DoesNotContain(pipeline.Context.Items, e => e.Key.StartsWith("granted:", StringComparison.Ordinal));
    }
}
