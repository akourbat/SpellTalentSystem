using SpellTalentSystem.Abilities;

namespace SpellTalentSystem.Pipeline;

public static class TalentResolver
{
    public static TalentOutcome? Evaluate(TalentBehavior behavior, TalentContext context) =>
        (behavior, context) switch
        {
            (AbilityTransform t, AbilityContext c) => t.Apply(c.Ability),
            (PassiveEffect p, PassiveContext) => p.Evaluate(),
            (SelfReactiveEffect s, SelfContext c) => s.Evaluate(c.Self),
            (ResolutionEffect r, ResolutionContext c) => r.Evaluate(c.Resolution),
            (TargetReactiveEffect tr, TargetContext c) => tr.Evaluate(c.Self, c.Target),
            _ => null
        };

    public static IEnumerable<Talent> Flatten(PrimaryTalent primary)
    {
        yield return primary;
        foreach (var sub in primary.SubTalents)
            yield return sub;
    }

    public static IEnumerable<Talent> Flatten(IEnumerable<PrimaryTalent> primaries) =>
        primaries.SelectMany(Flatten);
}
