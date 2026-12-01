using System.Collections.Immutable;
using SpellTalentSystem.Abilities;
using SpellTalentSystem.Items;
using System.Linq;
using Xunit;

namespace SpellTalentSystem.Tests.Items;

public class EquipmentAggregatorTests
{
    private static PrimaryTalent CreateDummyTalent(string id, string name) =>
        new(id, name);

    [Fact]
    public void Gear_WithUpgrades_And_NestedAffixes_AggregatesStatsAndGrantedTalents()
    {
        var minorPowerAffix = new GearUpgrade(
            id: "affix-power",
            name: "Mighty Infusion",
            category: new StatAffix(),
            effects: [new CharacterAttribute(new PrimaryAttribute(new Power(StatValue<double>.FromBase(50))))]);

        var runeOfStrength = new GearUpgrade(
            id: "rune-strength",
            name: "Superior Rune of Strength",
            category: new Rune(),
            setId: "set-strength",
            effects:
            [
                new CharacterAttribute(new PrimaryAttribute(new Power(StatValue<double>.FromBase(175)))),
                new GrantedTalent(CreateDummyTalent("talent-might-on-hit", "Might on Hit"))
            ],
            upgradeSlots: [new UpgradeSlot(UpgradeKind.StatAffix, minorPowerAffix)]);

        var helm = new Gear(
            id: "helm-berserker",
            name: "Berserker's Helm",
            category: new ArmorCategory(new HeavyArmor(), new Helm()),
            setId: "set-berserker",
            effects:
            [
                new CharacterAttribute(new PrimaryAttribute(new Power(StatValue<double>.FromBase(100)))),
                new CharacterAttribute(new SecondaryAttribute(new Ferocity(StatValue<double>.FromBase(45))))
            ],
            upgradeSlots: [new UpgradeSlot(UpgradeKind.Rune, runeOfStrength)]);

        var berserkerSet = new ItemSetDefinition(
            SetId: "set-berserker",
            Name: "Berserker's Regalia",
            Tiers:
            [
                new ItemSetTier(1, [new CharacterAttribute(new PrimaryAttribute(new Power(StatValue<double>.FromBase(25))))]),
                new ItemSetTier(2, [new CharacterAttribute(new SecondaryAttribute(new Ferocity(StatValue<double>.FromBase(100))))])
            ]);

        var result = EquipmentAggregator.Aggregate([helm], [berserkerSet]);

        // Power: 100 (helm) + 175 (rune) + 50 (nested affix) + 25 (1-piece set) = 350
        Assert.Equal(350.0, result.GetAttributeBucket(AttributeKind.Power).Resolve(), precision: 3);
        // Ferocity: 45 (helm only; 2-piece set not unlocked)
        Assert.Equal(45.0, result.GetAttributeBucket(AttributeKind.Ferocity).Resolve(), precision: 3);
        Assert.Single(result.GrantedTalents);
        Assert.Equal("talent-might-on-hit", result.GrantedTalents.First().Id);
    }

    [Fact]
    public void Gear_ToContributions_ProjectsAttributesAndGrantedTalents()
    {
        var chest = new Gear(
            id: "chest-knight",
            name: "Knight's Cuirass",
            category: new ArmorCategory(new HeavyArmor(), new Helm()),
            effects:
            [
                new CharacterAttribute(new PrimaryAttribute(new Toughness(StatValue<double>.FromBase(200)))),
                new GrantedTalent(CreateDummyTalent("talent-bulwark", "Bulwark"))
            ]);

        var contributions = chest.ToContributions();
        Assert.Single(contributions);
        Assert.IsType<ContextContribution.Attribute>(contributions.First());
    }
}
