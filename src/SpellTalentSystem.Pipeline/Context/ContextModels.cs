using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

/// <summary>
/// Unified discriminated union of all entries stored in the final <c>PlayerContext</c> derived cache.
/// Note: Granted abilities are routed separately into <c>AbilityPool</c> and never live here.
/// </summary>
public closed record ContextEntry(string Key)
{
    public sealed record Attribute(
        string Key,
        AttributeKind Kind,
        StatValue<double> Stat) : ContextEntry(Key)
    {
        public double ResolvedValue => Stat.Resolve();
    }

    public sealed record Vitals(
        string Key,
        VitalsSnapshot Snapshot) : ContextEntry(Key);

    public sealed record WeaponLoadout(
        string Key,
        EquippedWeapons Weapons) : ContextEntry(Key);

    public sealed record Status(
        string Key,
        ActiveStatus Value) : ContextEntry(Key);

    public sealed record Flag(
        string Key,
        PlayerFlag FlagType,
        bool IsActive) : ContextEntry(Key);

    public sealed record ActiveTalentEffect(
        string Key,
        TalentEffect Effect) : ContextEntry(Key);
}
