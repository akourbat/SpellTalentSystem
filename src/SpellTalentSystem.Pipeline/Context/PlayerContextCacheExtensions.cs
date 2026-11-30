using System;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public static class PlayerContextCacheExtensions
{
    public static string AttributeKey(AttributeKind kind) => $"attr:{kind}";
    public static string VitalKey(string name) => $"vital:{name}";
    public static string WeaponKey(string slotName) => $"weapon:{slotName}";
    public static string EffectKey(string effectId) => $"effect:{effectId}";

    public static IPlayerContextView AsView(this IObservableCache<ContextEntry, string> cache) =>
        new CacheView(cache);

    public static double GetAttribute(this IObservableCache<ContextEntry, string> cache, AttributeKind kind)
    {
        var lookup = cache.Lookup(AttributeKey(kind));
        if (!lookup.HasValue) return 0.0;

        return lookup.Value switch
        {
            ContextEntry.AttributeValue av => av.Value,
            ContextEntry.AttributeStat ast => ast.ResolvedValue,
            _ => 0.0
        };
    }

    public static IObservable<double> WatchAttribute(this IObservableCache<ContextEntry, string> cache, AttributeKind kind) =>
    cache.Watch(AttributeKey(kind))
        .Select(change => change.Reason == ChangeReason.Remove
            ? 0.0
            : change.Current switch
            {
                ContextEntry.AttributeValue av => av.Value,
                ContextEntry.AttributeStat ast => ast.ResolvedValue,
                _ => 0.0
            })
        .StartWith(cache.GetAttribute(kind))
        .DistinctUntilChanged();


    public static double GetVital(this IObservableCache<ContextEntry, string> cache, string name) =>
        cache.Lookup(VitalKey(name)) is { HasValue: true, Value: ContextEntry.Vital v } ? v.Value : 0.0;

    public static IObservable<double> WatchVital(this IObservableCache<ContextEntry, string> cache, string name) =>
        cache.Watch(VitalKey(name))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.Vital v ? v.Value : 0.0)
            .StartWith(cache.GetVital(name))
            .DistinctUntilChanged();

    public static string? GetWeapon(this IObservableCache<ContextEntry, string> cache, string slotName) =>
        cache.Lookup(WeaponKey(slotName)) is { HasValue: true, Value: ContextEntry.EquippedWeapon w } ? w.WeaponType : null;

    public static IObservable<string?> WatchWeapon(this IObservableCache<ContextEntry, string> cache, string slotName) =>
        cache.Watch(WeaponKey(slotName))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.EquippedWeapon w ? w.WeaponType : null)
            .StartWith(cache.GetWeapon(slotName))
            .DistinctUntilChanged();

    public static int GetEffectStacks(this IObservableCache<ContextEntry, string> cache, string effectId) =>
        cache.Lookup(EffectKey(effectId)) is { HasValue: true, Value: ContextEntry.StatusEffectEntry e } ? e.Stacks : 0;

    public static IObservable<int> WatchEffectStacks(this IObservableCache<ContextEntry, string> cache, string effectId) =>
        cache.Watch(EffectKey(effectId))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.StatusEffectEntry e ? e.Stacks : 0)
            .StartWith(cache.GetEffectStacks(effectId))
            .DistinctUntilChanged();

    private sealed class CacheView(IObservableCache<ContextEntry, string> cache) : IPlayerContextView
    {
        public double CurrentHealth => cache.GetVital("CurrentHealth");
        public double MaxHealth => cache.GetAttribute(AttributeKind.Vitality) * 10.0 + 1000.0;
        public double HealthPercent => MaxHealth > 0 ? Math.Clamp(CurrentHealth / MaxHealth, 0.0, 1.0) : 0.0;

        public double GetAttribute(AttributeKind kind) => cache.GetAttribute(kind);
        public IObservable<double> WatchAttribute(AttributeKind kind) => cache.WatchAttribute(kind);

        public double GetVital(string name) => cache.GetVital(name);
        public IObservable<double> WatchVital(string name) => cache.WatchVital(name);

        public string? GetWeapon(string slotName) => cache.GetWeapon(slotName);
        public IObservable<string?> WatchWeapon(string slotName) => cache.WatchWeapon(slotName);

        public int GetEffectStacks(string effectId) => cache.GetEffectStacks(effectId);
        public IObservable<int> WatchEffectStacks(string effectId) => cache.WatchEffectStacks(effectId);
    }
}
