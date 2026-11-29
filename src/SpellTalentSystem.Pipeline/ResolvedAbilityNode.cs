using System.Collections.Immutable;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline;

public sealed record ResolvedAbilityNode(
    Ability Ability, int Depth, string? ParentAbilityId, ImmutableArray<string> AppliedTalentIds);
