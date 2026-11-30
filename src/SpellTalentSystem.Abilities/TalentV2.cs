using System;
using System.Collections.Immutable;

namespace SpellTalentSystem.Abilities;

public enum TalentInputKind
{
    Empty,
    ForPlayer,
    ForAbility,
    ForCombat,
    ForDefensive
}

/// <summary>Stub for next cycle: Combat-time resolution context (Caster + Target + Hit/Crit/Positional).</summary>
public sealed record CombatResolutionStub(
    IPlayerContextView Caster,
    IPlayerContextView Target,
    bool IsHit,
    bool IsCrit,
    bool IsFlanking,
    double Distance);

/// <summary>Stub for next cycle: Defensive mitigation message arriving on defender's channel.</summary>
public sealed record IncomingCombatStub(
    string SourceId,
    double RawDamage,
    ImmutableArray<AbilityEffect> IncomingEffects);

/// <summary>Signature-driven C# 15 closed record union describing the exact input a TalentEffect accepts.</summary>
public closed record TalentInput
{
    public sealed record Empty : TalentInput { public static readonly Empty Instance = new(); }
    public sealed record ForPlayer(IPlayerContextView Player) : TalentInput;
    public sealed record ForAbility(Ability Ability, IPlayerContextView Player) : TalentInput;
    public sealed record ForCombat(Ability Ability, CombatResolutionStub Combat) : TalentInput;
    public sealed record ForDefensive(IncomingCombatStub Message, IPlayerContextView Defender) : TalentInput;
}

/// <summary>Signature-driven C# 15 closed record union describing the output produced by a TalentEffect.</summary>
public closed record TalentOutput
{
    public sealed record None : TalentOutput { public static readonly None Instance = new(); }
    public sealed record Grants(
        ImmutableArray<CharacterAttribute> Attributes,
        ImmutableArray<Ability> GrantedAbilities = default) : TalentOutput;
    public sealed record ModifiedAbility(Ability Ability) : TalentOutput;
    public sealed record MitigatedMessage(IncomingCombatStub Message) : TalentOutput;
}

/// <summary>
/// Atomic functional rule inside a Talent, tagged by <see cref="ExpectedInput"/>.
/// For <see cref="TalentInputKind.ForPlayer"/>, <see cref="WatchKeys"/> scopes reactive re-evaluation
/// to only those Stage-1 cache keys (empty means watch any Stage-1 change).
/// </summary>
public sealed record TalentEffect(
    TalentInputKind ExpectedInput,
    int Priority,
    Func<TalentInput, TalentOutput> Execute,
    ImmutableArray<string> WatchKeys = default)
{
    public ImmutableArray<string> WatchKeys { get; init; } =
        WatchKeys.IsDefault ? ImmutableArray<string>.Empty : WatchKeys;

    public static TalentEffect UnconditionalStats(params CharacterAttribute[] attributes) =>
        new(TalentInputKind.Empty, 0, _ => new TalentOutput.Grants([.. attributes]));

    public static TalentEffect ConditionalStats(
        Func<IPlayerContextView, bool> predicate,
        ImmutableArray<string> watchKeys,
        params CharacterAttribute[] attributes) =>
        new(
            TalentInputKind.ForPlayer,
            0,
            input => input is TalentInput.ForPlayer { Player: var p } && predicate(p)
                ? new TalentOutput.Grants([.. attributes])
                : TalentOutput.None.Instance,
            watchKeys);

    public static TalentEffect ModifyAbility(int priority, Func<Ability, IPlayerContextView, Ability?> transform) =>
        new(
            TalentInputKind.ForAbility,
            priority,
            input => input is TalentInput.ForAbility { Ability: var a, Player: var p } && transform(a, p) is { } next
                ? new TalentOutput.ModifiedAbility(next)
                : TalentOutput.None.Instance);

    public static TalentEffect CombatAbility(int priority, Func<Ability, CombatResolutionStub, Ability?> transform) =>
        new(
            TalentInputKind.ForCombat,
            priority,
            input => input is TalentInput.ForCombat { Ability: var a, Combat: var c } && transform(a, c) is { } next
                ? new TalentOutput.ModifiedAbility(next)
                : TalentOutput.None.Instance);

    public static TalentEffect DefensiveMitigation(int priority, Func<IncomingCombatStub, IPlayerContextView, IncomingCombatStub?> mitigate) =>
        new(
            TalentInputKind.ForDefensive,
            priority,
            input => input is TalentInput.ForDefensive { Message: var m, Defender: var d } && mitigate(m, d) is { } next
                ? new TalentOutput.MitigatedMessage(next)
                : TalentOutput.None.Instance);
}
