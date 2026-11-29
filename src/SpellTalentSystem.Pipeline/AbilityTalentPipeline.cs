using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reactive.Linq;
using DynamicData;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline;

/// <summary>
/// Stateless, purely functional DynamicData pipeline extensions that combine
/// base <see cref="PrimaryAbility"/> change sets with <see cref="PrimaryTalent"/> change sets
/// and emit flattened <see cref="ResolvedAbilityNode"/> trees.
/// </summary>
public static class AbilityTalentPipeline
{
    public readonly record struct OrderedAbilityTransform(string TalentId, AbilityTransform Transform);

    /// <summary>
    /// Reactively enriches <paramref name="abilities"/> using the active <paramref name="talents"/> stream
    /// and emits an <see cref="IChangeSet{TObject, TKey}"/> of flattened <see cref="ResolvedAbilityNode"/> trees.
    /// Owns no caches and requires no disposal.
    /// </summary>
    public static IObservable<IChangeSet<ImmutableArray<ResolvedAbilityNode>, string>> ResolveWithTalents(
        this IObservable<IChangeSet<PrimaryAbility, string>> abilities,
        IObservable<IChangeSet<PrimaryTalent, string>> talents) =>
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
                        .Select(ability => ApplyPreOrderedTransformsAndExpand(ability, currentTransforms))
                        .ToList())
                .ToObservableChangeSet(tree => tree.ElementAt(0).Ability.Id);
        });

    public static ImmutableArray<OrderedAbilityTransform> OrderAbilityTransforms(IEnumerable<PrimaryTalent> talents) =>
        TalentResolver.Flatten(talents)
            .Select(t => t.Behavior is AbilityTransform transform
                ? new OrderedAbilityTransform?(new OrderedAbilityTransform(t.Id, transform))
                : null)
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .OrderBy(x => x.Transform.Priority)
            .ThenBy(x => x.TalentId, StringComparer.Ordinal)
            .ToImmutableArray();

    public static ImmutableArray<ResolvedAbilityNode> ApplyTalentsAndExpand(
        PrimaryAbility baseAbility, IEnumerable<PrimaryTalent> talents) =>
        ApplyPreOrderedTransformsAndExpand(baseAbility, OrderAbilityTransforms(talents));

    private static ImmutableArray<ResolvedAbilityNode> ApplyPreOrderedTransformsAndExpand(
        PrimaryAbility baseAbility, IEnumerable<OrderedAbilityTransform> orderedTransforms)
    {
        Ability current = baseAbility;
        var appliedIds = ImmutableArray.CreateBuilder<string>();

        foreach (var (talentId, transform) in orderedTransforms)
        {
            if (TalentResolver.Evaluate(transform, new AbilityContext(current)) is AbilityContribution(var next)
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
}
