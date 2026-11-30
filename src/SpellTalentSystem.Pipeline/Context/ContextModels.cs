using System;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public closed record ContributionSource(string Key)
{
    public sealed record UnconditionalAttribute(string Key, CharacterAttribute Value) : ContributionSource(Key);
    public sealed record ConditionalTalent(string Key, TalentEffect Effect) : ContributionSource(Key);
    public sealed record AbilityModifier(string Key, TalentEffect Effect) : ContributionSource(Key);
    public sealed record CombatTalent(string Key, TalentEffect Effect) : ContributionSource(Key);
}

public closed record ContextEntry(string Key)
{
    /// <summary>Stage-1 attribute entry retaining composite StatValue&lt;double&gt; + .Resolve().</summary>
    public sealed record AttributeStat(string Key, AttributeKind Kind, StatValue<double> Stat) : ContextEntry(Key)
    {
        public double ResolvedValue => Stat.Resolve();
    }

    /// <summary>Stage-2 final resolved effective attribute value.</summary>
    public sealed record AttributeValue(string Key, AttributeKind Kind, double Value) : ContextEntry(Key);

    public sealed record Vital(string Key, string Name, double Value) : ContextEntry(Key);
    public sealed record EquippedWeapon(string Key, string SlotName, string WeaponType) : ContextEntry(Key);
    public sealed record StatusEffectEntry(string Key, string EffectId, int Stacks, DateTimeOffset? ExpiresAt) : ContextEntry(Key);
    public sealed record GrantedAbility(string Key, Ability Ability) : ContextEntry(Key);
    public sealed record ActiveTalentEffect(string Key, TalentEffect Effect) : ContextEntry(Key);
}
