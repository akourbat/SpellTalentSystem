using System;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public static class PlayerContextCacheExtensions
{
    public const string VitalsKey = "vital:Health";
    public const string WeaponsKey = "weapon:Loadout";

    public static string AttributeKey(AttributeKind kind) => $"attr:{kind}";
    public static string StatusKey(StatusClassification status) => $"status:{status.KeyId}";
    public static string FlagKey(PlayerFlag flag) => $"flag:{flag}";

    public static IPlayerContextView AsView(this IObservableCache<ContextEntry, string> cache) =>
        new CacheView(cache);

    public static VitalsSnapshot GetVitals(this IObservableCache<ContextEntry, string> cache) =>
        cache.Lookup(VitalsKey) is { HasValue: true, Value: ContextEntry.Vitals v }
            ? v.Snapshot
            : new VitalsSnapshot(10000, 10000);

    public static IObservable<VitalsSnapshot> WatchVitals(this IObservableCache<ContextEntry, string> cache) =>
        cache.Watch(VitalsKey)
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.Vitals v
                ? v.Snapshot
                : new VitalsSnapshot(10000, 10000))
            .StartWith(cache.GetVitals())
            .DistinctUntilChanged();

    public static EquippedWeapons GetWeapons(this IObservableCache<ContextEntry, string> cache) =>
        cache.Lookup(WeaponsKey) is { HasValue: true, Value: ContextEntry.WeaponLoadout w }
            ? w.Weapons
            : EquippedWeapons.Unarmed.Instance;

    public static IObservable<EquippedWeapons> WatchWeapons(this IObservableCache<ContextEntry, string> cache) =>
        cache.Watch(WeaponsKey)
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.WeaponLoadout w
                ? w.Weapons
                : EquippedWeapons.Unarmed.Instance)
            .StartWith(cache.GetWeapons())
            .DistinctUntilChanged();

    public static double GetAttribute(this IObservableCache<ContextEntry, string> cache, AttributeKind kind) =>
        cache.Lookup(AttributeKey(kind)) is { HasValue: true, Value: ContextEntry.Attribute a }
            ? a.ResolvedValue
            : 0.0;

    public static StatValue<double> GetAttributeBucket(this IObservableCache<ContextEntry, string> cache, AttributeKind kind) =>
        cache.Lookup(AttributeKey(kind)) is { HasValue: true, Value: ContextEntry.Attribute a }
            ? a.Stat
            : default;

    public static IObservable<double> WatchAttribute(this IObservableCache<ContextEntry, string> cache, AttributeKind kind) =>
        cache.Watch(AttributeKey(kind))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.Attribute a ? a.ResolvedValue : 0.0)
            .StartWith(cache.GetAttribute(kind))
            .DistinctUntilChanged();

    public static int GetStatusStacks(this IObservableCache<ContextEntry, string> cache, StatusClassification status) =>
        cache.Lookup(StatusKey(status)) is { HasValue: true, Value: ContextEntry.Status s }
            ? s.Value.Stacks
            : 0;

    public static IObservable<int> WatchStatusStacks(this IObservableCache<ContextEntry, string> cache, StatusClassification status) =>
        cache.Watch(StatusKey(status))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.Status s ? s.Value.Stacks : 0)
            .StartWith(cache.GetStatusStacks(status))
            .DistinctUntilChanged();

    public static bool HasFlag(this IObservableCache<ContextEntry, string> cache, PlayerFlag flag) =>
        cache.Lookup(FlagKey(flag)) is { HasValue: true, Value: ContextEntry.Flag f } && f.IsActive;

    public static IObservable<bool> WatchFlag(this IObservableCache<ContextEntry, string> cache, PlayerFlag flag) =>
        cache.Watch(FlagKey(flag))
            .Select(c => c.Reason != ChangeReason.Remove && c.Current is ContextEntry.Flag f && f.IsActive)
            .StartWith(cache.HasFlag(flag))
            .DistinctUntilChanged();

    private sealed class CacheView(IObservableCache<ContextEntry, string> cache) : IPlayerContextView
    {
        public VitalsSnapshot Vitals => cache.GetVitals();
        public IObservable<VitalsSnapshot> WatchVitals() => cache.WatchVitals();

        public EquippedWeapons Weapons => cache.GetWeapons();
        public IObservable<EquippedWeapons> WatchWeapons() => cache.WatchWeapons();

        public double GetAttribute(AttributeKind kind) => cache.GetAttribute(kind);
        public StatValue<double> GetAttributeBucket(AttributeKind kind) => cache.GetAttributeBucket(kind);
        public IObservable<double> WatchAttribute(AttributeKind kind) => cache.WatchAttribute(kind);

        public int GetStatusStacks(StatusClassification status) => cache.GetStatusStacks(status);
        public IObservable<int> WatchStatusStacks(StatusClassification status) => cache.WatchStatusStacks(status);

        public bool HasFlag(PlayerFlag flag) => cache.HasFlag(flag);
        public IObservable<bool> WatchFlag(PlayerFlag flag) => cache.WatchFlag(flag);
    }
}
