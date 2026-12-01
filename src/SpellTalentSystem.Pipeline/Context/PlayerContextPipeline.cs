using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline.Context;

public sealed partial class PlayerContextPipeline : IDisposable
{
    private readonly SourceCache<CharacterAttribute, AttributeKind> _baseAttributes = new(a => a.Kind);
    private readonly SourceCache<ContextContribution, string> _externalContributions = new(c => c.Key);
    private readonly SourceCache<Talent, string> _talents = new(t => t.Id);
    private readonly SourceCache<Ability, string> _baseAbilities = new(a => a.Id);
    private readonly SourceCache<VitalsSnapshot, string> _vitals = new(_ => PlayerContextCacheExtensions.VitalsKey);
    private readonly SourceCache<EquippedWeapons, string> _weapons = new(_ => PlayerContextCacheExtensions.WeaponsKey);
    private readonly SourceCache<ContextContribution.Flag, string> _flags = new(f => f.Key);
    private readonly StatusEffectRegistry _statusRegistry;
    private readonly CompositeDisposable _disposables = new();

    public PlayerContextPipeline(
        IEnumerable<CharacterAttribute>? baseAttributes = null,
        VitalsSnapshot? initialVitals = null,
        IScheduler? scheduler = null)
    {
        _statusRegistry = new StatusEffectRegistry(scheduler);

        if (baseAttributes is not null)
            _baseAttributes.AddOrUpdate(baseAttributes);

        _vitals.AddOrUpdate(initialVitals ?? new VitalsSnapshot(10_000, 10_000));
        _weapons.AddOrUpdate(EquippedWeapons.Unarmed.Instance);

        var conditionalContributions = new SourceCache<ContextContribution, string>(c => c.Key);

        var unified = _baseAttributes.Connect()
            .Transform(a => (ContextContribution)new ContextContribution.Attribute($"base:attr:{a.Kind}", a))
            .ChangeKey(c => c.Key)
            .Or(_externalContributions.Connect())
            .Or(_talents.Connect().TransformMany<ContextContribution, string, Talent, string>(
                    t => ExtractTalentContributions(t),
                c => c.Key))
            .Or(_statusRegistry.ActiveStatuses.Connect().Transform(s => (ContextContribution)new ContextContribution.Status(s.Key, s)))
            .Or(_vitals.Connect().Transform(v => (ContextContribution)new ContextContribution.Vitals(PlayerContextCacheExtensions.VitalsKey, v)))
            .Or(_weapons.Connect().Transform(w => (ContextContribution)new ContextContribution.WeaponLoadout(PlayerContextCacheExtensions.WeaponsKey, w)))
            .Or(_flags.Connect().Transform(f => (ContextContribution)f))
            .Or(conditionalContributions.Connect())
            .Publish();

        AbilityPool = _baseAbilities.Connect()
            .Or(unified
                .Filter(c => c is ContextContribution.GrantedAbility)
                .Transform(c => ((ContextContribution.GrantedAbility)c).Ability)
                .ChangeKey(a => a.Id))
            .AsObservableCache();

        var aggregatedAttributes = FlattenObservables<ContextEntry, AttributeKind>(
        unified
            .Filter(c => c is ContextContribution.Attribute)
            .Transform(c => ((ContextContribution.Attribute)c).Value)
            .Group(a => a.Kind)
            .Transform(group => group.Cache.Connect()
                .ToCollection()
                .Select(items =>
                {
                    var sum = items.Aggregate(default(StatValue<double>), (acc, a) => acc + a.Stat);
                    return (ContextEntry)new ContextEntry.Attribute(
                        PlayerContextCacheExtensions.AttributeKey(group.Key),
                        group.Key,
                        sum);
                })))
    .ChangeKey(e => e.Key);



        var nonAttributeEntries = unified
            .Filter(c => c is not ContextContribution.Attribute and not ContextContribution.GrantedAbility)
            .Transform(MapNonAttributeEntry);

        Context = aggregatedAttributes
            .Or(nonAttributeEntries)
            .AsObservableCache();

        View = Context.AsView();

        var conditionalSub = WireConditionalTalents(unified, conditionalContributions);

        _disposables.Add(AbilityPool);
        _disposables.Add(Context);
        _disposables.Add(conditionalSub);
        _disposables.Add(unified.Connect());
        _disposables.Add(conditionalContributions);
        _disposables.Add(_statusRegistry);
        _disposables.Add(_baseAttributes);
        _disposables.Add(_externalContributions);
        _disposables.Add(_talents);
        _disposables.Add(_baseAbilities);
        _disposables.Add(_vitals);
        _disposables.Add(_weapons);
        _disposables.Add(_flags);
    }

    public IObservableCache<ContextEntry, string> Context { get; }
    public IObservableCache<Ability, string> AbilityPool { get; }
    public IPlayerContextView View { get; }
    public StatusEffectRegistry StatusEffects => _statusRegistry;

    public void Dispose() => _disposables.Dispose();
}
