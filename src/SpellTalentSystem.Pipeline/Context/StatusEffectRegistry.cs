using System;
using System.Collections.Generic;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public sealed class StatusEffectRegistry : IDisposable
{
    private readonly SourceCache<ActiveStatus, string> _source = new(s => s.Key);
    private readonly Dictionary<string, StatusDefinition> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IDisposable> _timers = new(StringComparer.Ordinal);
    private readonly IScheduler _scheduler;

    public StatusEffectRegistry(IScheduler? scheduler = null)
    {
        _scheduler = scheduler ?? Scheduler.Default;
    }

    public IObservableCache<ActiveStatus, string> ActiveStatuses => _source;

    public void RegisterDefinition(StatusDefinition definition) =>
        _definitions[definition.Classification.KeyId] = definition;

    public void Apply(StatusClassification classification, TimeSpan? duration = null, int stacks = 1)
    {
        if (stacks <= 0)
            return;

        var keyId = classification.KeyId;
        var def = _definitions.TryGetValue(keyId, out var registered)
            ? registered
            : new StatusDefinition(classification, StackingBehavior.Intensity, MaxStacks: 25);

        var key = $"status:{keyId}";
        var now = _scheduler.Now;
        TimeSpan? scheduledDuration = null;

        _source.Edit(updater =>
        {
            var existing = updater.Lookup(key);
            if (!existing.HasValue)
            {
                var clampedStacks = Math.Min(stacks, def.MaxStacks);
                scheduledDuration = ClampDuration(duration, def.MaxDuration);
                updater.AddOrUpdate(new ActiveStatus(
                    classification,
                    clampedStacks,
                    scheduledDuration,
                    scheduledDuration.HasValue ? now + scheduledDuration.Value : null));
                return;
            }

            var current = existing.Value;
            var remaining = current.ExpiresAt.HasValue
                ? TimeSpan.FromTicks(Math.Max(0, (current.ExpiresAt.Value - now).Ticks))
                : current.RemainingDuration;

            var nextStacks = Math.Min(current.Stacks + stacks, def.MaxStacks);
            if (def.Stacking == StackingBehavior.Intensity)
            {
                var nextDuration = duration.HasValue && remaining.HasValue
                    ? TimeSpan.FromTicks(Math.Max(duration.Value.Ticks, remaining.Value.Ticks))
                    : (duration ?? remaining);
                scheduledDuration = ClampDuration(nextDuration, def.MaxDuration);
            }
            else
            {
                var summed = (remaining ?? TimeSpan.Zero) + (duration ?? TimeSpan.Zero);
                scheduledDuration = (remaining.HasValue || duration.HasValue)
                    ? ClampDuration(summed, def.MaxDuration)
                    : null;
            }

            updater.AddOrUpdate(new ActiveStatus(
                classification,
                nextStacks,
                scheduledDuration,
                scheduledDuration.HasValue ? now + scheduledDuration.Value : null));
        });

        ScheduleExpiration(key, scheduledDuration);
    }

    public void Remove(StatusClassification classification, int? stacksToRemove = null)
    {
        var key = $"status:{classification.KeyId}";
        bool removedAll = false;

        _source.Edit(updater =>
        {
            var existing = updater.Lookup(key);
            if (!existing.HasValue)
                return;

            if (!stacksToRemove.HasValue || existing.Value.Stacks <= stacksToRemove.Value)
            {
                updater.RemoveKey(key);
                removedAll = true;
            }
            else
            {
                updater.AddOrUpdate(existing.Value with { Stacks = existing.Value.Stacks - stacksToRemove.Value });
            }
        });

        if (removedAll)
            CancelTimer(key);
    }

    public void Clear()
    {
        foreach (var timer in _timers.Values)
            timer.Dispose();
        _timers.Clear();
        _source.Clear();
    }

    public void Dispose() => Clear();

    private void ScheduleExpiration(string key, TimeSpan? duration)
    {
        CancelTimer(key);
        if (!duration.HasValue)
            return;

        _timers[key] = _scheduler.Schedule(duration.Value, () =>
        {
            _timers.Remove(key);
            _source.RemoveKey(key);
        });
    }

    private void CancelTimer(string key)
    {
        if (_timers.Remove(key, out var timer))
            timer.Dispose();
    }

    private static TimeSpan? ClampDuration(TimeSpan? duration, TimeSpan? maxDuration)
    {
        if (!duration.HasValue)
            return null;
        if (maxDuration.HasValue && duration.Value > maxDuration.Value)
            return maxDuration.Value;
        return duration.Value;
    }
}
