using System.Collections.Generic;
using System.Linq;
using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline;

public static class TalentResolver
{
    public static IEnumerable<Talent> Flatten(PrimaryTalent primary)
    {
        yield return primary;
        foreach (var sub in primary.SubTalents)
            yield return sub;
    }

    public static IEnumerable<Talent> Flatten(IEnumerable<PrimaryTalent> primaries) =>
        primaries.SelectMany(Flatten);
}
