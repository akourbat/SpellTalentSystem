using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Items;

/// <summary>
/// Wraps a <see cref="PrimaryTalent"/> granted while an item or set bonus is active.
/// </summary>
public sealed record GrantedTalent(PrimaryTalent Talent);

/// <summary>
/// Wraps an inline <see cref="TalentEffect"/> granted directly by an item (e.g., sigil/rune rule)
/// without requiring a full <see cref="PrimaryTalent"/> wrapper.
/// </summary>
public sealed record DirectTalentEffect(TalentEffect Effect);

/// <summary>
/// Wraps an <see cref="Ability"/> granted while an item or relic is equipped.
/// </summary>
public sealed record GrantedAbilityEffect(Ability Ability);

/// <summary>
/// Discriminated union of passive and active effects carried by items, upgrades, and set tiers.
/// </summary>
public union ItemEffect(
    CharacterAttribute,
    GrantedTalent,
    DirectTalentEffect,
    GrantedAbilityEffect)
{
    public static implicit operator ItemEffect(CharacterAttribute attribute) => new(attribute);
    public static implicit operator ItemEffect(GrantedTalent talent) => new(talent);
    public static implicit operator ItemEffect(PrimaryTalent talent) => new(new GrantedTalent(talent));
    public static implicit operator ItemEffect(DirectTalentEffect effect) => new(effect);
    public static implicit operator ItemEffect(TalentEffect effect) => new(new DirectTalentEffect(effect));
    public static implicit operator ItemEffect(GrantedAbilityEffect ability) => new(ability);
    public static implicit operator ItemEffect(Ability ability) => new(new GrantedAbilityEffect(ability));
}
