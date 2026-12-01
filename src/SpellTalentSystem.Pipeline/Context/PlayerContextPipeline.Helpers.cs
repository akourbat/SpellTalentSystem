using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public sealed partial class PlayerContextPipeline
{
    public void SetBaseAttribute(CharacterAttribute attribute) => _baseAttributes.AddOrUpdate(attribute);
    public void AddOrUpdateContributions(IEnumerable<ContextContribution> contributions) => _externalContributions.AddOrUpdate(contributions);

    public void RemoveContributionsByPrefix(string prefix)
    {
        var keys = _externalContributions.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        _externalContributions.RemoveKeys(keys);
    }

    public void EquipTalent(Talent talent) => _talents.AddOrUpdate(talent);
    public void UnequipTalent(string talentId) => _talents.RemoveKey(talentId);
    public void EquipAbility(Ability ability) => _baseAbilities.AddOrUpdate(ability);
    public void UnequipAbility(string abilityId) => _baseAbilities.RemoveKey(abilityId);
    public void SetVitals(VitalsSnapshot vitals) => _vitals.AddOrUpdate(vitals);
    public void SetWeapons(EquippedWeapons weapons) => _weapons.AddOrUpdate(weapons);

    public void SetFlag(PlayerFlag flag, bool isActive) =>
        _flags.AddOrUpdate(new ContextContribution.Flag(PlayerContextCacheExtensions.FlagKey(flag), flag, isActive));

    public Ability ResolveAbility(string abilityId)
    {
        var raw = AbilityPool.Lookup(abilityId);
        if (!raw.HasValue)
            throw new KeyNotFoundException($"Ability '{abilityId}' was not found in AbilityPool.");

        var effects = Context.Items.OfType<ContextEntry.ActiveTalentEffect>().Select(e => e.Effect);
        return AbilityTalentPipeline.HydrateAndApply(raw.Value, View, effects);
    }

    private IDisposable WireConditionalTalents(
        IObservable<IChangeSet<ContextContribution, string>> unified,
        SourceCache<ContextContribution, string> conditionalContributions) =>
        unified
            .Filter(c => c is ContextContribution.Talent { Effect.ExpectedInput: TalentInputKind.ForPlayer })
            .Transform(c => (ContextContribution.Talent)c)
            .SubscribeMany(ct =>
            {
                var streams = ct.Effect.WatchKeys.IsDefaultOrEmpty
                    ? [Observable.Return(0L)]
                    : ct.Effect.WatchKeys.Select(k => Context.Watch(k).Select(_ => 0L).StartWith(0L)).ToArray();

                return Observable.CombineLatest(streams)
                    .Select(_ => ct.Effect.Execute(new TalentInput.ForPlayer(View)))
                    .DistinctUntilChanged()
                    .Subscribe(
                        output => ApplyConditionalOutput(conditionalContributions, ct.Key, output),
                        onError: _ => { },
                        onCompleted: () => ApplyConditionalOutput(conditionalContributions, ct.Key, TalentOutput.None.Instance));
            })
            .Subscribe();

    private static ContextEntry MapNonAttributeEntry(ContextContribution c) => c switch
    {
        ContextContribution.Vitals v => new ContextEntry.Vitals(v.Key, v.Value),
        ContextContribution.WeaponLoadout w => new ContextEntry.WeaponLoadout(w.Key, w.Weapons),
        ContextContribution.Status s => new ContextEntry.Status(s.Key, s.Value),
        ContextContribution.Flag f => new ContextEntry.Flag(f.Key, f.FlagType, f.IsActive),
        ContextContribution.Talent t => new ContextEntry.ActiveTalentEffect(t.Key, t.Effect),
        _ => throw new InvalidOperationException($"Unexpected contribution: {c}")
    };

    public static IEnumerable<ContextContribution> ExtractTalentContributions(Talent talent)
    {
        foreach (var node in talent is PrimaryTalent p ? TalentResolver.Flatten(p) : [talent])
        {
            for (int i = 0; i < node.Effects.Length; i++)
            {
                var eff = node.Effects[i];
                var key = $"talent:{node.Id}:eff:{i}";
                if (eff.ExpectedInput == TalentInputKind.Empty)
                {
                    if (eff.Execute(TalentInput.Empty.Instance) is TalentOutput.Grants grants)
                    {
                        if (!grants.Attributes.IsDefaultOrEmpty)
                        {
                            for (int a = 0; a < grants.Attributes.Length; a++)
                                yield return new ContextContribution.Attribute($"{key}:attr:{a}", grants.Attributes[a]);
                        }
                        if (!grants.GrantedAbilities.IsDefaultOrEmpty)
                        {
                            foreach (var ab in grants.GrantedAbilities)
                                yield return new ContextContribution.GrantedAbility($"{key}:ga:{ab.Id}", ab);
                        }
                    }
                }
                else
                {
                    yield return new ContextContribution.Talent(key, eff);
                }
            }
        }
    }

    private static void ApplyConditionalOutput(
        SourceCache<ContextContribution, string> cache,
        string talentKey,
        TalentOutput output)
    {
        var prefix = $"cond:{talentKey}:";
        cache.Edit(updater =>
        {
            foreach (var k in updater.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                updater.RemoveKey(k);

            if (output is TalentOutput.Grants grants)
            {
                if (!grants.Attributes.IsDefaultOrEmpty)
                {
                    for (int i = 0; i < grants.Attributes.Length; i++)
                        updater.AddOrUpdate(new ContextContribution.Attribute($"{prefix}attr:{i}", grants.Attributes[i]));
                }
                if (!grants.GrantedAbilities.IsDefaultOrEmpty)
                {
                    foreach (var ab in grants.GrantedAbilities)
                        updater.AddOrUpdate(new ContextContribution.GrantedAbility($"{prefix}ga:{ab.Id}", ab));
                }
            }
        });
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
}
