using System.Collections.Immutable;

namespace SpellTalentSystem.Abilities;

// Uniform outcome union returned by all TalentBehavior cases
public sealed record AbilityContribution(Ability Ability);
public sealed record AttributeContribution(CharacterAttribute Attribute);
public sealed record BoonContribution(ActiveBoon Boon);
public sealed record CommandContribution(PlayerMessage Message, TimeSpan InternalCooldown = default);

public union TalentOutcome(AbilityContribution, AttributeContribution, BoonContribution, CommandContribution);

// Single-Func behavior union scoped by evaluation context
public sealed record AbilityTransform(int Priority, Func<Ability, TalentOutcome?> Apply);
public sealed record PassiveEffect(Func<TalentOutcome?> Evaluate);
public sealed record SelfReactiveEffect(Func<PlayerSnapshot, TalentOutcome?> Evaluate);
public sealed record ResolutionEffect(Func<AbilityResolutionContext, TalentOutcome?> Evaluate);
public sealed record TargetReactiveEffect(Func<PlayerSnapshot, TargetSnapshot, TalentOutcome?> Evaluate);

public union TalentBehavior(
    AbilityTransform, PassiveEffect, SelfReactiveEffect, ResolutionEffect, TargetReactiveEffect);

// Closed hierarchy mirroring PrimaryAbility / DependentAbility
public closed record Talent(
    string Id,
    string Name,
    TalentBehavior Behavior,
    ImmutableArray<TalentEffect> Effects = default)
{
    public ImmutableArray<TalentEffect> Effects { get; init; } =
        Effects.IsDefault ? ImmutableArray<TalentEffect>.Empty : Effects;
}


public sealed record PrimaryTalent(
    string Id, string Name, TalentBehavior Behavior, ImmutableArray<DependentTalent> SubTalents = default)
    : Talent(Id, Name, Behavior)
{
    public ImmutableArray<DependentTalent> SubTalents { get; init; } =
        SubTalents.IsDefault ? ImmutableArray<DependentTalent>.Empty : SubTalents;
}

public sealed record DependentTalent(string Id, string Name, TalentBehavior Behavior)
    : Talent(Id, Name, Behavior);
