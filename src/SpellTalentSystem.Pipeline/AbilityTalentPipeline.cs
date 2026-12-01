using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline;

/// <summary>
/// Stateless, purely functional ability hydration, talent-application, and tree-expansion helpers.
/// Used on demand at cast time or UI mouse-over (and by the Showcase).
/// </summary>
public static class AbilityTalentPipeline
{
    public readonly record struct OrderedAbilityTransform(string TalentId, TalentEffect Effect);

    public static IObservable<IChangeSet<ImmutableArray<ResolvedAbilityNode>, string>> ResolveWithTalents(
        this IObservable<IChangeSet<PrimaryAbility, string>> abilities,
        IObservable<IChangeSet<PrimaryTalent, string>> talents,
        IPlayerContextView? playerContext = null) =>
        Observable.Defer(() =>
        {
            var abilitiesStream = abilities
                .QueryWhenChanged(query => query.Items)
                .StartWith(Array.Empty<PrimaryAbility>());

            var orderedTransformsStream = talents
                .QueryWhenChanged(query => OrderAbilityTransforms(query.Items))
                .StartWith(ImmutableArray<OrderedAbilityTransform>.Empty);

            return abilitiesStream
                .CombineLatest(
                    orderedTransformsStream,
                    (currentAbilities, currentTransforms) => currentAbilities
                        .Select(ability => ApplyPreOrderedTransformsAndExpand(ability, currentTransforms, playerContext))
                        .ToList())
                .ToObservableChangeSet(tree => tree.ElementAt(0).Ability.Id);
        });

    public static ImmutableArray<OrderedAbilityTransform> OrderAbilityTransforms(IEnumerable<PrimaryTalent> talents) =>
        TalentResolver.Flatten(talents)
            .SelectMany(t => t.Effects
                .Where(e => e.ExpectedInput == TalentInputKind.ForAbility)
                .Select(e => new OrderedAbilityTransform(t.Id, e)))
            .OrderBy(x => x.Effect.Priority)
            .ThenBy(x => x.TalentId, StringComparer.Ordinal)
            .ToImmutableArray();

    public static ImmutableArray<ResolvedAbilityNode> ApplyTalentsAndExpand(
        PrimaryAbility baseAbility,
        IEnumerable<PrimaryTalent> talents,
        IPlayerContextView? playerContext = null) =>
        ApplyPreOrderedTransformsAndExpand(baseAbility, OrderAbilityTransforms(talents), playerContext);

    /// <summary>
    /// Hydrates <see cref="StatValue{T}"/> buckets from <paramref name="playerContext"/> on demand,
    /// then applies ordered <see cref="TalentInputKind.ForAbility"/> effects.
    /// </summary>
    public static Ability HydrateAndApply(
        Ability rawAbility,
        IPlayerContextView playerContext,
        IEnumerable<TalentEffect> activeEffects)
    {
        var current = HydrateFromContext(rawAbility, playerContext);
        foreach (var effect in activeEffects
            .Where(e => e.ExpectedInput == TalentInputKind.ForAbility)
            .OrderBy(e => e.Priority))
        {
            if (effect.Execute(new TalentInput.ForAbility(current, playerContext)) is TalentOutput.ModifiedAbility { Ability: var next })
                current = next;
        }
        return current;
    }

    public static Ability HydrateFromContext(Ability ability, IPlayerContextView player)
    {
        var powerBonus = player.GetAttribute(AttributeKind.Power);
        var healingBonus = player.GetAttribute(AttributeKind.HealingPower);
        var boonBonus = player.GetAttribute(AttributeKind.BoonDuration) + (player.GetAttribute(AttributeKind.Concentration) / 1500.0);
        var condBonus = player.GetAttribute(AttributeKind.ConditionDuration) + (player.GetAttribute(AttributeKind.Expertise) / 1500.0);

        return ability.TransformTree(node =>
        {
            var updatedEffect = node.Effect.Value switch
            {
                DirectDamage dd => (AbilityEffect)(dd with
                {
                    BaseDamage = dd.BaseDamage with { FlatModifier = dd.BaseDamage.FlatModifier + powerBonus }
                }),
                DamageOverTime dot => dot with
                {
                    DurationSeconds = dot.DurationSeconds with
                    {
                        IncreasedPercent = dot.DurationSeconds.IncreasedPercent + condBonus
                    }
                },
                DirectHeal dh => dh with
                {
                    BaseHeal = dh.BaseHeal with { FlatModifier = dh.BaseHeal.FlatModifier + healingBonus }
                },
                ApplyStatus app => app with
                {
                    Duration = app.Duration with
                    {
                        IncreasedPercent = app.Duration.IncreasedPercent + (app.Status.Value switch
                        {
                            BoonType => boonBonus,
                            ConditionType or SoftControlType => condBonus,
                            _ => 0.0
                        })
                    }
                },
                _ => node.Effect
            };

            return updatedEffect.Equals(node.Effect)
                ? node
                : node switch
                {
                    PrimaryAbility p => p with { Effect = updatedEffect },
                    DependentAbility d => d with { Effect = updatedEffect },
                    _ => node
                };
        });
    }

    private static ImmutableArray<ResolvedAbilityNode> ApplyPreOrderedTransformsAndExpand(
        PrimaryAbility baseAbility,
        IEnumerable<OrderedAbilityTransform> orderedTransforms,
        IPlayerContextView? playerContext)
    {
        var view = playerContext ?? EmptyPlayerContextView.Instance;
        Ability current = playerContext is not null ? HydrateFromContext(baseAbility, playerContext) : baseAbility;
        var appliedIds = ImmutableArray.CreateBuilder<string>();

        foreach (var (talentId, effect) in orderedTransforms)
        {
            if (effect.Execute(new TalentInput.ForAbility(current, view)) is TalentOutput.ModifiedAbility { Ability: var next }
                && !ReferenceEquals(current, next))
            {
                appliedIds.Add(talentId);
                current = next;
            }
        }

        var talentIds = appliedIds.ToImmutable();
        var nodes = ImmutableArray.CreateBuilder<ResolvedAbilityNode>();
        var ancestorPath = ImmutableList<string>.Empty;
        ExpandNode(current, depth: 0, parentId: null, talentIds, ancestorPath, nodes);
        return nodes.ToImmutable();
    }

    private static void ExpandNode(
        Ability node, int depth, string? parentId,
        ImmutableArray<string> appliedTalentIds,
        ImmutableList<string> ancestorPath,
        ImmutableArray<ResolvedAbilityNode>.Builder output)
    {
        if (ancestorPath.Contains(node.Id))
        {
            var cycleTrace = string.Join(" -> ", ancestorPath.Add(node.Id));
            throw new InvalidOperationException(
                $"Circular sub-ability reference detected while expanding '{ancestorPath.ElementAt(0)}': {cycleTrace}");
        }

        var currentPath = ancestorPath.Add(node.Id);
        output.Add(new ResolvedAbilityNode(node, depth, parentId, appliedTalentIds));

        foreach (var child in node.SubAbilities)
        {
            ExpandNode(child, depth + 1, node.Id, appliedTalentIds, currentPath, output);
        }
    }

    private sealed class EmptyPlayerContextView : IPlayerContextView
    {
        public static readonly EmptyPlayerContextView Instance = new();
        public VitalsSnapshot Vitals => new(10000, 10000);
        public IObservable<VitalsSnapshot> WatchVitals() => Observable.Return(Vitals);
        public EquippedWeapons Weapons => EquippedWeapons.Unarmed.Instance;
        public IObservable<EquippedWeapons> WatchWeapons() => Observable.Return(Weapons);
        public double GetAttribute(AttributeKind kind) => 0.0;
        public StatValue<double> GetAttributeBucket(AttributeKind kind) => default;
        public IObservable<double> WatchAttribute(AttributeKind kind) => Observable.Return(0.0);
        public int GetStatusStacks(StatusClassification status) => 0;
        public IObservable<int> WatchStatusStacks(StatusClassification status) => Observable.Return(0);
        public bool HasFlag(PlayerFlag flag) => false;
        public IObservable<bool> WatchFlag(PlayerFlag flag) => Observable.Return(false);
    }
}
