using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace SpellTalentSystem.Items;

public sealed record ItemSetTier(
    int RequiredPieces,
    ImmutableArray<ItemEffect> Effects);

public sealed record ItemSetDefinition(
    string SetId,
    string Name,
    ImmutableArray<ItemSetTier> Tiers)
{
    public IEnumerable<ItemEffect> GetUnlockedEffects(int equippedPieceCount) =>
        Tiers
            .Where(t => equippedPieceCount >= t.RequiredPieces)
            .OrderBy(t => t.RequiredPieces)
            .SelectMany(t => t.Effects);
}
