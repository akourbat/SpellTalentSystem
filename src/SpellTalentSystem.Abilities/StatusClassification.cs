using System;

namespace SpellTalentSystem.Abilities;

public sealed record UniqueStatus(string Id, string Name);

/// <summary>
/// Single unified classification for all buffs, debuffs, boons, conditions, and controls—
/// reusing the exact domain types from <see cref="AbilityNature"/> with zero duplication.
/// </summary>
public union StatusClassification(
    BoonType,
    ConditionType,
    HardControlType,
    SoftControlType,
    UniqueStatus)
{
    public string KeyId => Value switch
    {
        BoonType b => $"boon:{b.Value?.GetType().Name}",
        ConditionType c => $"cond:{c.Value?.GetType().Name}",
        HardControlType hc => $"cc:{hc.Value?.GetType().Name}",
        SoftControlType sc => $"sc:{sc.Value?.GetType().Name}",
        UniqueStatus u => $"unique:{u.Id}",
        _ => throw new InvalidOperationException($"Unsupported StatusClassification: {Value}")
    };

    public static implicit operator StatusClassification(BoonType boon) => new(boon);
    public static implicit operator StatusClassification(ConditionType condition) => new(condition);
    public static implicit operator StatusClassification(HardControlType hardControl) => new(hardControl);
    public static implicit operator StatusClassification(SoftControlType softControl) => new(softControl);
    public static implicit operator StatusClassification(UniqueStatus unique) => new(unique);
}

public enum StackingBehavior
{
    Intensity,
    Duration
}

/// <summary>
/// Template rules for a status effect (e.g., Might stacks intensity up to 25; Fury stacks duration).
/// Carries no attribute numbers—interpretation belongs to combat/stat resolution.
/// </summary>
public sealed record StatusDefinition(
    StatusClassification Classification,
    StackingBehavior Stacking = StackingBehavior.Intensity,
    int MaxStacks = 25,
    TimeSpan? MaxDuration = null);

/// <summary>
/// Authoritative runtime state of an active status effect on an entity.
/// </summary>
public sealed record ActiveStatus(
    StatusClassification Classification,
    int Stacks,
    TimeSpan? RemainingDuration = null,
    DateTimeOffset? ExpiresAt = null)
{
    public string Key => $"status:{Classification.KeyId}";
}

/// <summary>
/// Discrete boolean combat/lifecycle flags that live in PlayerContext without polluting AbilityNature.
/// </summary>
public enum PlayerFlag
{
    InCombat,
    Downed,
    Dead,
    Stealthed,
    Flanking
}
