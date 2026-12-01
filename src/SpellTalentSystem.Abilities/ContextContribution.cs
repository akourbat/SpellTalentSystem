using System;

namespace SpellTalentSystem.Abilities;

/// <summary>
/// Atomic health and resource vitals snapshot carrying Current and Max together
/// so threshold percentages are always consistent on a single cache key.
/// </summary>
public sealed record VitalsSnapshot(
    double CurrentHealth,
    double MaxHealth,
    double Barrier = 0.0,
    double Endurance = 100.0,
    double MaxEndurance = 100.0)
{
    public double HealthPercent => MaxHealth > 0.0 ? Math.Clamp(CurrentHealth / MaxHealth, 0.0, 1.0) : 0.0;
    public double EndurancePercent => MaxEndurance > 0.0 ? Math.Clamp(Endurance / MaxEndurance, 0.0, 1.0) : 0.0;
}

/// <summary>
/// Active weapon set classification: unarmed, a single two-handed weapon, or main-hand + optional off-hand.
/// </summary>
public closed record EquippedWeapons
{
    public sealed record Unarmed : EquippedWeapons { public static readonly Unarmed Instance = new(); }
    public sealed record TwoHanded(string WeaponType) : EquippedWeapons;
    public sealed record DualWield(string MainHandType, string? OffHandType = null) : EquippedWeapons;

    public bool IsWielding(string weaponType) => this switch
    {
        TwoHanded(var w) => string.Equals(w, weaponType, StringComparison.OrdinalIgnoreCase),
        DualWield(var main, var off) =>
            string.Equals(main, weaponType, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(off, weaponType, StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    public bool IsDualWielding => this is DualWield { MainHandType: not null, OffHandType: not null };
}

/// <summary>
/// Unified discriminated union of all atomic contributions that seed PlayerContext
/// or route granted abilities into the derived AbilityPool.
/// </summary>
public closed record ContextContribution(string Key)
{
    public sealed record Attribute(string Key, CharacterAttribute Value) : ContextContribution(Key);
    public sealed record Vitals(string Key, VitalsSnapshot Value) : ContextContribution(Key);
    public sealed record WeaponLoadout(string Key, EquippedWeapons Weapons) : ContextContribution(Key);
    public sealed record Status(string Key, ActiveStatus Value) : ContextContribution(Key);
    public sealed record Flag(string Key, PlayerFlag FlagType, bool IsActive) : ContextContribution(Key);
    public sealed record Talent(string Key, TalentEffect Effect) : ContextContribution(Key);
    public sealed record GrantedAbility(string Key, Ability Ability) : ContextContribution(Key);
}
