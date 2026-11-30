using System;

namespace SpellTalentSystem.Abilities;

/// <summary>
/// Read-only & reactive projection over Stage-1 (BaseContext) or Stage-2 (Context) PlayerContext caches.
/// </summary>
public interface IPlayerContextView
{
    double CurrentHealth { get; }
    double MaxHealth { get; }
    double HealthPercent { get; }

    double GetAttribute(AttributeKind kind);
    IObservable<double> WatchAttribute(AttributeKind kind);

    double GetVital(string name);
    IObservable<double> WatchVital(string name);

    string? GetWeapon(string slotName);
    IObservable<string?> WatchWeapon(string slotName);

    int GetEffectStacks(string effectId);
    IObservable<int> WatchEffectStacks(string effectId);

    bool HasEffect(string effectId) => GetEffectStacks(effectId) > 0;
}
