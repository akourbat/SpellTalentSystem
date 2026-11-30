using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public sealed class PlayerContextPipeline : IDisposable
{
    private readonly SourceCache<CharacterAttribute, string> _baseAttributes = new(_ => Guid.NewGuid().ToString("N"));
    private readonly SourceCache<(string Key, CharacterAttribute Attr), string> _equipmentAttributes = new(x => x.Key);
    private readonly SourceCache<ContextEntry.EquippedWeapon, string> _weapons = new(w => w.Key);
    private readonly SourceCache<PrimaryTalent, string> _talents = new(t => t.Id);
    private readonly SourceCache<Ability, string> _abilities = new(a => a.Id);
    private readonly SourceCache<ContextEntry.Vital, string> _vitals = new(v => v.Key);
    private readonly CompositeDisposable _disposables = new();

    public PlayerContextPipeline(
        IEnumerable<CharacterAttribute>? baseAttributes = null,
        double initialHealth = 11_000)
    {
        if (baseAttributes is not null)
            _baseAttributes.AddOrUpdate(baseAttributes);

        SetCurrentHealth(initialHealth);

        var baseContribs = _baseAttributes.Connect()
            .Transform((a, key) => (ContributionSource)new ContributionSource.UnconditionalAttribute($"base:{key}", a));

        var gearContribs = _equipmentAttributes.Connect()
            .Transform(x => (ContributionSource)new ContributionSource.UnconditionalAttribute($"gear:{x.Key}", x.Attr));

        var talentContribs = _talents.Connect()
            .TransformMany(ExtractTalentContributions, c => c.Key);

        var unified = baseContribs
            .Or(gearContribs)
            .Or(talentContribs)
            .Publish();

        // Stage 1: Group unconditional CharacterAttributes into composite StatValue<double> per AttributeKind
        var stage1Stats = FlattenObservables(
                unified
                    .Filter(c => c is ContributionSource.UnconditionalAttribute)
                    .Transform(c => ((ContributionSource.UnconditionalAttribute)c).Value)
                    .Group(a => a.Kind)
                    .Transform(group => group.Cache.Connect()
                        .ToCollection()
                        .Select(items =>
                        {
                            var sum = items.Aggregate(default(StatValue<double>), (acc, a) => acc + a.Stat);
                            return (ContextEntry)new ContextEntry.AttributeStat(
                                PlayerContextCacheExtensions.AttributeKey(group.Key),
                                group.Key,
                                sum);
                        })))
            .ChangeKey(e => e.Key);

        BaseContext = stage1Stats
            .Or(_weapons.Connect().Transform(w => (ContextEntry)w))
            .Or(_vitals.Connect().Transform(v => (ContextEntry)v))
            .AsObservableCache();

        BaseView = BaseContext.AsView();
        // Stage 2: Conditional talents watch Stage-1 BaseContext keys via .Watch(...) + .DistinctUntilChanged()
        var conditionalOutputs = unified
            .Filter(c => c is ContributionSource.ConditionalTalent)
            .Transform(c => (ContributionSource.ConditionalTalent)c)
            .Transform(ct => (ct.Key, Stream: EvaluateConditional(ct.Effect, BaseView)))
            .Publish();

        var latestConditionalOutputs = FlattenObservables(
            conditionalOutputs.Transform(item => item.Stream.Select(output => (item.Key, Output: output))));

        var conditionalAttrContribs = latestConditionalOutputs
            .TransformMany(
                item => item.Output is TalentOutput.Grants { Attributes: var attrs } && !attrs.IsDefaultOrEmpty
                    ? attrs.Select((attr, idx) => (Key: $"{item.Key}:attr:{idx}", Attr: attr))
                    : Enumerable.Empty<(string Key, CharacterAttribute Attr)>(),
                x => x.Key);

        var conditionalByKind = FlattenObservables(
                conditionalAttrContribs
                    .Transform(x => x.Attr)
                    .Group(a => a.Kind)
                    .Transform(group => group.Cache.Connect()
                        .ToCollection()
                        .Select(items => (
                            Kind: group.Key,
                            Bonus: items.Aggregate(default(StatValue<double>), (acc, a) => acc + a.Stat)))))
            .AsObservableCache();

        var stage1StatEntries = BaseContext.Connect()
            .Filter(e => e is ContextEntry.AttributeStat)
            .Transform(e => (ContextEntry.AttributeStat)e);

        var stage2MergedAttrs = FlattenObservables(
                stage1StatEntries.Transform(statEntry =>
                    conditionalByKind.Watch(statEntry.Kind)
                        .Select(c => c.Reason != ChangeReason.Remove ? c.Current.Bonus : default)
                        .StartWith(conditionalByKind.Lookup(statEntry.Kind) is { HasValue: true, Value: var v } ? v.Bonus : default)
                        .Select(bonus => (ContextEntry)new ContextEntry.AttributeValue(
                            PlayerContextCacheExtensions.AttributeKey(statEntry.Kind),
                            statEntry.Kind,
                            (statEntry.Stat + bonus).Resolve()))))
            .AsObservableCache();

        var stage2ConditionalOnlyAttrs = conditionalByKind.Connect()
            .Filter(x => !BaseContext.Lookup(PlayerContextCacheExtensions.AttributeKey(x.Kind)).HasValue)
            .Transform(x => (ContextEntry)new ContextEntry.AttributeValue(
                PlayerContextCacheExtensions.AttributeKey(x.Kind),
                x.Kind,
                x.Bonus.Resolve()))
            .ChangeKey(e => e.Key);

        var stage2AbilityMods = unified
            .Filter(c => c is ContributionSource.AbilityModifier)
            .Transform(c => (ContextEntry)new ContextEntry.ActiveTalentEffect(c.Key, ((ContributionSource.AbilityModifier)c).Effect));

        var stage2CombatTalents = unified
            .Filter(c => c is ContributionSource.CombatTalent)
            .Transform(c => (ContextEntry)new ContextEntry.ActiveTalentEffect(c.Key, ((ContributionSource.CombatTalent)c).Effect));

        Context = stage2MergedAttrs.Connect()
            .Or(stage2ConditionalOnlyAttrs)
            .Or(_weapons.Connect().Transform(w => (ContextEntry)w))
            .Or(_vitals.Connect().Transform(v => (ContextEntry)v))
            .Or(stage2AbilityMods)
            .Or(stage2CombatTalents)
            .AsObservableCache();

        View = Context.AsView();

        // Dedicated Stage-1-Hydrated EnrichedAbilities Cache
        var unconditionalGrantedAbilities = _talents.Connect()
            .TransformMany(ExtractUnconditionalGrantedAbilities, a => a.Id);

        var conditionalGrantedAbilities = latestConditionalOutputs
            .TransformMany(
                item => item.Output is TalentOutput.Grants { GrantedAbilities: var abs } && !abs.IsDefaultOrEmpty
                    ? abs.AsEnumerable()
                    : Enumerable.Empty<Ability>(),
                a => a.Id);

        var rawAbilityPool = _abilities.Connect()
            .Or(unconditionalGrantedAbilities)
            .Or(conditionalGrantedAbilities);

        var orderedAbilityModifiers = unified
            .Filter(c => c is ContributionSource.AbilityModifier)
            .Transform(c => (c.Key, Effect: ((ContributionSource.AbilityModifier)c).Effect))
            .ToCollection()
            .Select(list => list
                .OrderBy(x => x.Effect.Priority)
                .ThenBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Effect)
                .ToArray())
            .StartWith(Array.Empty<TalentEffect>())
            .Replay(1)
            .RefCount();


        var stage1HydrationTrigger = stage1Stats
            .Or(_weapons.Connect().Transform(w => (ContextEntry)w))
            .ToCollection()
            .Select(_ => Unit.Default)
            .StartWith(Unit.Default);

        EnrichedAbilities = FlattenObservables(
                rawAbilityPool.Transform(rawAbility =>
                    orderedAbilityModifiers
                        .CombineLatest(stage1HydrationTrigger, (mods, _) => EnrichAbilityWithStage1(rawAbility, mods, BaseView))
                        .DistinctUntilChanged()))
            .AsObservableCache();

        _disposables.Add(BaseContext);
        _disposables.Add(Context);
        _disposables.Add(EnrichedAbilities);
        _disposables.Add(stage2MergedAttrs);
        _disposables.Add(conditionalByKind);
        _disposables.Add(conditionalOutputs.Connect());
        _disposables.Add(unified.Connect());
        _disposables.Add(_baseAttributes);
        _disposables.Add(_equipmentAttributes);
        _disposables.Add(_weapons);
        _disposables.Add(_talents);
        _disposables.Add(_abilities);
        _disposables.Add(_vitals);
    }
    public IObservableCache<ContextEntry, string> BaseContext { get; }
    public IObservableCache<ContextEntry, string> Context { get; }
    public IObservableCache<Ability, string> EnrichedAbilities { get; }
    public IPlayerContextView BaseView { get; }
    public IPlayerContextView View { get; }

    public void EquipAbility(Ability ability) => _abilities.AddOrUpdate(ability);
    public void UnequipAbility(string abilityId) => _abilities.Remove(abilityId);

    public void SetEquipmentAttributes(string sourceKey, IEnumerable<CharacterAttribute> attributes)
    {
        var prefix = $"{sourceKey}:";
        var toRemove = _equipmentAttributes.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        _equipmentAttributes.Edit(updater =>
        {
            updater.RemoveKeys(toRemove);
            int idx = 0;
            foreach (var attr in attributes)
                updater.AddOrUpdate(($"{prefix}{idx++}", attr));
        });
    }

    public void SetEquippedWeapon(string slotName, string? weaponType)
    {
        var key = PlayerContextCacheExtensions.WeaponKey(slotName);
        if (weaponType is null) _weapons.Remove(key);
        else _weapons.AddOrUpdate(new ContextEntry.EquippedWeapon(key, slotName, weaponType));
    }

    public void EquipTalent(PrimaryTalent talent) => _talents.AddOrUpdate(talent);
    public void UnequipTalent(string talentId) => _talents.Remove(talentId);

    public void SetCurrentHealth(double health) =>
        _vitals.AddOrUpdate(new ContextEntry.Vital(PlayerContextCacheExtensions.VitalKey("CurrentHealth"), "CurrentHealth", health));

    private static Ability EnrichAbilityWithStage1(Ability ability, IReadOnlyList<TalentEffect> modifiers, IPlayerContextView stage1View)
    {
        var current = ability;
        for (int i = 0; i < modifiers.Count; i++)
        {
            if (modifiers[i].Execute(new TalentInput.ForAbility(current, stage1View)) is TalentOutput.ModifiedAbility { Ability: var next })
                current = next;
        }
        return current;
    }

    private IObservable<TalentOutput> EvaluateConditional(TalentEffect effect, IPlayerContextView baseView)
    {
        IObservable<Unit> trigger = effect.WatchKeys.IsEmpty
            ? BaseContext.Connect().Select(_ => Unit.Default)
            : Observable.Merge(effect.WatchKeys.Select(k => BaseContext.Watch(k).Select(_ => Unit.Default)));

        return trigger
            .StartWith(Unit.Default)
            .Select(_ => effect.Execute(new TalentInput.ForPlayer(baseView)))
            .DistinctUntilChanged();
    }

    private static IEnumerable<Ability> ExtractUnconditionalGrantedAbilities(PrimaryTalent talent)
    {
        foreach (var node in TalentResolver.Flatten(talent))
        {
            for (int i = 0; i < node.Effects.Length; i++)
            {
                var eff = node.Effects[i];
                if (eff.ExpectedInput == TalentInputKind.Empty &&
                    eff.Execute(TalentInput.Empty.Instance) is TalentOutput.Grants { GrantedAbilities: var abs } &&
                    !abs.IsDefaultOrEmpty)
                {
                    foreach (var a in abs)
                        yield return a;
                }
            }
        }
    }

    private static IEnumerable<ContributionSource> ExtractTalentContributions(PrimaryTalent talent)
    {
        foreach (var node in TalentResolver.Flatten(talent))
        {
            for (int i = 0; i < node.Effects.Length; i++)
            {
                var eff = node.Effects[i];
                var key = $"talent:{node.Id}:eff:{i}";
                switch (eff.ExpectedInput)
                {
                    case TalentInputKind.Empty:
                        if (eff.Execute(TalentInput.Empty.Instance) is TalentOutput.Grants grants && !grants.Attributes.IsDefaultOrEmpty)
                        {
                            for (int a = 0; a < grants.Attributes.Length; a++)
                                yield return new ContributionSource.UnconditionalAttribute($"{key}:attr:{a}", grants.Attributes[a]);
                        }
                        break;
                    case TalentInputKind.ForPlayer:
                        yield return new ContributionSource.ConditionalTalent(key, eff);
                        break;
                    case TalentInputKind.ForAbility:
                        yield return new ContributionSource.AbilityModifier(key, eff);
                        break;
                    case TalentInputKind.ForCombat:
                    case TalentInputKind.ForDefensive:
                        yield return new ContributionSource.CombatTalent(key, eff);
                        break;
                }
            }
        }
    }

    private static IObservable<IChangeSet<T, TKey>> FlattenObservables<T, TKey>(
        IObservable<IChangeSet<IObservable<T>, TKey>> source)
        where T : notnull
        where TKey : notnull
    {
        return Observable.Create<IChangeSet<T, TKey>>(observer =>
        {
            var resultCache = new SourceCache<T, TKey>(_ => default!);
            var innerSubs = new Dictionary<TKey, IDisposable>();

            var outerSub = source.Subscribe(changes =>
            {
                foreach (var change in changes)
                {
                    var key = change.Key;
                    if (change.Reason is ChangeReason.Add or ChangeReason.Update)
                    {
                        if (innerSubs.Remove(key, out var oldSub))
                            oldSub.Dispose();

                        innerSubs[key] = change.Current.Subscribe(val =>
                            resultCache.Edit(u => u.AddOrUpdate(val, key)));
                    }
                    else if (change.Reason == ChangeReason.Remove)
                    {
                        if (innerSubs.Remove(key, out var oldSub))
                            oldSub.Dispose();
                        resultCache.RemoveKey(key);
                    }
                }
            }, observer.OnError, observer.OnCompleted);

            var outSub = resultCache.Connect().Subscribe(observer);

            return Disposable.Create(() =>
            {
                outerSub.Dispose();
                outSub.Dispose();
                foreach (var sub in innerSubs.Values)
                    sub.Dispose();
                innerSubs.Clear();
                resultCache.Dispose();
            });
        });
    }

    public void Dispose() => _disposables.Dispose();
}
