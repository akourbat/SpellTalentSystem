using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Items;

public sealed record AggregatedEquipment(
    ImmutableArray<CharacterAttribute> AggregatedAttributes,
    ImmutableArray<PrimaryTalent> GrantedTalents,
    ImmutableArray<TalentEffect> DirectTalentEffects,
    ImmutableArray<Ability> GrantedAbilities,
    ImmutableDictionary<string, int> ActiveSetPieceCounts)
{
    public StatValue<double> GetAttributeBucket(AttributeKind kind)
    {
        var match = AggregatedAttributes.FirstOrDefault(a => a.Value is not null && a.Kind == kind);
        return match.Value is null ? default : match.Stat;
    }
}

public static class EquipmentAggregator
{
    public static AggregatedEquipment Aggregate(
        IEnumerable<Gear> equippedGear,
        IEnumerable<ItemSetDefinition>? setDefinitions = null)
    {
        var rawAttributes = ImmutableArray.CreateBuilder<CharacterAttribute>();
        var talents = ImmutableArray.CreateBuilder<PrimaryTalent>();
        var directEffects = ImmutableArray.CreateBuilder<TalentEffect>();
        var abilities = ImmutableArray.CreateBuilder<Ability>();
        var setCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var gear in equippedGear)
            CollectFromGear(gear, rawAttributes, talents, directEffects, abilities, setCounts);

        if (setDefinitions is not null)
        {
            foreach (var set in setDefinitions)
            {
                if (!setCounts.TryGetValue(set.SetId, out var count) || count <= 0)
                    continue;

                foreach (var tier in set.Tiers.Where(t => count >= t.RequiredPieces).OrderBy(t => t.RequiredPieces))
                    ApplyEffects(tier.Effects, rawAttributes, talents, directEffects, abilities);
            }
        }

        return new AggregatedEquipment(
            AggregatedAttributes: CharacterAttribute.Aggregate(rawAttributes),
            GrantedTalents: talents.ToImmutable(),
            DirectTalentEffects: directEffects.ToImmutable(),
            GrantedAbilities: abilities.ToImmutable(),
            ActiveSetPieceCounts: setCounts.ToImmutableDictionary());
    }

    public static ImmutableArray<ContextContribution> ToContributions(this Gear gear)
    {
        var builder = ImmutableArray.CreateBuilder<ContextContribution>();
        int index = 0;

        foreach (var effect in gear.CollectAllEffects())
            AppendItemEffect(builder, $"gear:{gear.Id}:fx:{index++}", effect);

        return builder.ToImmutable();
    }

    public static ImmutableArray<ContextContribution> ToContributions(this Talent talent, string? keyPrefix = null)
    {
        var prefix = keyPrefix ?? $"talent:{talent.Id}";
        var builder = ImmutableArray.CreateBuilder<ContextContribution>();
        AppendTalentNode(builder, prefix, talent);
        return builder.ToImmutable();
    }

    public static void AppendItemEffect(
        ImmutableArray<ContextContribution>.Builder builder,
        string prefix,
        ItemEffect effect)
    {
        switch (effect.Value)
        {
            case CharacterAttribute attr:
                builder.Add(new ContextContribution.Attribute($"{prefix}:attr:{attr.Kind}", attr));
                break;

            case GrantedTalent gt:
                AppendTalentNode(builder, $"{prefix}:gt:{gt.Talent.Id}", gt.Talent);
                break;

            case DirectTalentEffect dte:
                AppendTalentEffect(builder, $"{prefix}:te", dte.Effect);
                break;

            case GrantedAbilityEffect gae:
                builder.Add(new ContextContribution.GrantedAbility($"{prefix}:ga:{gae.Ability.Id}", gae.Ability));
                break;
        }
    }

    private static void CollectFromGear(
        Gear gear,
        ImmutableArray<CharacterAttribute>.Builder rawAttributes,
        ImmutableArray<PrimaryTalent>.Builder talents,
        ImmutableArray<TalentEffect>.Builder directEffects,
        ImmutableArray<Ability>.Builder abilities,
        Dictionary<string, int> setCounts)
    {
        IncrementSetCount(gear.SetId, setCounts);
        ApplyEffects(gear.Effects, rawAttributes, talents, directEffects, abilities);

        foreach (var slot in gear.UpgradeSlots)
        {
            if (slot.Slotted is not null)
                CollectFromUpgrade(slot.Slotted, rawAttributes, talents, directEffects, abilities, setCounts);
        }
    }

    private static void CollectFromUpgrade(
        GearUpgrade upgrade,
        ImmutableArray<CharacterAttribute>.Builder rawAttributes,
        ImmutableArray<PrimaryTalent>.Builder talents,
        ImmutableArray<TalentEffect>.Builder directEffects,
        ImmutableArray<Ability>.Builder abilities,
        Dictionary<string, int> setCounts)
    {
        IncrementSetCount(upgrade.SetId, setCounts);
        ApplyEffects(upgrade.Effects, rawAttributes, talents, directEffects, abilities);

        foreach (var slot in upgrade.UpgradeSlots)
        {
            if (slot.Slotted is not null)
                CollectFromUpgrade(slot.Slotted, rawAttributes, talents, directEffects, abilities, setCounts);
        }
    }

    private static void IncrementSetCount(string? setId, Dictionary<string, int> setCounts)
    {
        if (!string.IsNullOrWhiteSpace(setId))
            setCounts[setId] = setCounts.GetValueOrDefault(setId) + 1;
    }

    private static void ApplyEffects(
        IEnumerable<ItemEffect> effects,
        ImmutableArray<CharacterAttribute>.Builder rawAttributes,
        ImmutableArray<PrimaryTalent>.Builder talents,
        ImmutableArray<TalentEffect>.Builder directEffects,
        ImmutableArray<Ability>.Builder abilities)
    {
        foreach (var effect in effects)
        {
            switch (effect.Value)
            {
                case CharacterAttribute attr:
                    rawAttributes.Add(attr);
                    break;
                case GrantedTalent granted:
                    talents.Add(granted.Talent);
                    break;
                case DirectTalentEffect dte:
                    directEffects.Add(dte.Effect);
                    break;
                case GrantedAbilityEffect gae:
                    abilities.Add(gae.Ability);
                    break;
            }
        }
    }

    private static void AppendTalentNode(
        ImmutableArray<ContextContribution>.Builder builder,
        string prefix,
        Talent talent)
    {
        for (int i = 0; i < talent.Effects.Length; i++)
            AppendTalentEffect(builder, $"{prefix}:e:{i}", talent.Effects[i]);

        if (talent is PrimaryTalent primary)
        {
            foreach (var sub in primary.SubTalents)
                AppendTalentNode(builder, $"{prefix}:sub:{sub.Id}", sub);
        }
    }

    private static void AppendTalentEffect(
        ImmutableArray<ContextContribution>.Builder builder,
        string key,
        TalentEffect effect)
    {
        if (effect.ExpectedInput == TalentInputKind.Empty)
        {
            if (effect.Execute(TalentInput.Empty.Instance) is TalentOutput.Grants grants)
            {
                if (!grants.Attributes.IsDefaultOrEmpty)
                {
                    for (int i = 0; i < grants.Attributes.Length; i++)
                    {
                        var attr = grants.Attributes[i];
                        builder.Add(new ContextContribution.Attribute($"{key}:attr:{i}:{attr.Kind}", attr));
                    }
                }

                if (!grants.GrantedAbilities.IsDefaultOrEmpty)
                {
                    foreach (var ability in grants.GrantedAbilities)
                        builder.Add(new ContextContribution.GrantedAbility($"{key}:ga:{ability.Id}", ability));
                }
            }
        }
        else
        {
            builder.Add(new ContextContribution.Talent(key, effect));
        }
    }
}
