using System;

namespace SpellTalentSystem.Abilities;

/// <summary>
/// Read-only & reactive projection over the unified PlayerContext cache.
/// </summary>
public interface IPlayerContextView
{
    VitalsSnapshot Vitals { get; }
    double CurrentHealth => Vitals.CurrentHealth;
    double MaxHealth => Vitals.MaxHealth;
    double HealthPercent => Vitals.HealthPercent;
    IObservable<VitalsSnapshot> WatchVitals();

    EquippedWeapons Weapons { get; }
    IObservable<EquippedWeapons> WatchWeapons();

    double GetAttribute(AttributeKind kind);
    StatValue<double> GetAttributeBucket(AttributeKind kind);
    IObservable<double> WatchAttribute(AttributeKind kind);

    int GetStatusStacks(StatusClassification status);
    bool HasStatus(StatusClassification status) => GetStatusStacks(status) > 0;
    IObservable<int> WatchStatusStacks(StatusClassification status);

    bool HasFlag(PlayerFlag flag);
    IObservable<bool> WatchFlag(PlayerFlag flag);
}
