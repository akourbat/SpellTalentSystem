using System;
using System.Collections.Immutable;
using System.Linq;

namespace SpellTalentSystem.Abilities;

public enum TalentInputKind
{
    Empty,
    ForPlayer,
    ForAbility,
    ForCombat,
    ForDefensive
}

/// <summary>Combat-time resolution context (Caster + Target + Hit/Crit/Positional).</summary>
public sealed record CombatResolutionContext(
    IPlayerContextView Caster,
    IPlayerContextView Target,
    bool IsHit,
    bool IsCrit,
    bool IsFlanking,
    double Distance);

/// <summary>Defensive mitigation message arriving on defender's channel.</summary>
public sealed record IncomingCombatMessage(
    string SourceId,
    double RawDamage,
    ImmutableArray<AbilityEffect> IncomingEffects);

/// <summary>Signature-driven C# 15 closed record union describing the exact input a TalentEffect accepts.</summary>
public closed record TalentInput
{
    public sealed record Empty : TalentInput { public static readonly Empty Instance = new(); }
    public sealed record ForPlayer(IPlayerContextView Player) : TalentInput;
    public sealed record ForAbility(Ability Ability, IPlayerContextView Player) : TalentInput;
    public sealed record ForCombat(Ability Ability, CombatResolutionContext Combat) : TalentInput;
    public sealed record ForDefensive(IncomingCombatMessage Message, IPlayerContextView Defender) : TalentInput;
}

/// <summary>Signature-driven C# 15 closed record union describing the output produced by a TalentEffect.</summary>
public closed record TalentOutput
{
    public sealed record None : TalentOutput { public static readonly None Instance = new(); }
    public sealed record Grants(
        ImmutableArray<CharacterAttribute> Attributes,
        ImmutableArray<Ability> GrantedAbilities = default) : TalentOutput;
    public sealed record ModifiedAbility(Ability Ability) : TalentOutput;
    public sealed record MitigatedMessage(IncomingCombatMessage Message) : TalentOutput;
}

/// <summary>
/// Atomic functional rule inside a Talent, tagged by <see cref="ExpectedInput"/>.
/// For <see cref="TalentInputKind.ForPlayer"/>, <see cref="WatchKeys"/> scopes reactive re-evaluation
/// strictly to non-attribute PlayerContext keys (<c>vital:*</c>, <c>weapon:*</c>, <c>status:*</c>, <c>flag:*</c>).
/// </summary>
public sealed record TalentEffect
{
    public TalentEffect(
        TalentInputKind expectedInput,
        int priority,
        Func<TalentInput, TalentOutput> execute,
        ImmutableArray<string> watchKeys = default)
    {
        var resolvedKeys = watchKeys.IsDefault ? ImmutableArray<string>.Empty : watchKeys;
        if (expectedInput == TalentInputKind.ForPlayer &&
            resolvedKeys.Any(k => k.StartsWith("attr:", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                "Conditional player talents (ForPlayer) cannot watch attribute keys ('attr:*') to prevent stat feedback loops.",
                nameof(watchKeys));
        }

        ExpectedInput = expectedInput;
        Priority = priority;
        Execute = execute;
        WatchKeys = resolvedKeys;
    }

    public TalentInputKind ExpectedInput { get; init; }
    public int Priority { get; init; }
    public Func<TalentInput, TalentOutput> Execute { get; init; }
    public ImmutableArray<string> WatchKeys { get; init; }

    public static TalentEffect UnconditionalStats(params CharacterAttribute[] attributes) =>
        new(TalentInputKind.Empty, 0, _ => new TalentOutput.Grants([.. attributes]));

    public static TalentEffect GrantAbilities(params Ability[] abilities) =>
        new(TalentInputKind.Empty, 0, _ => new TalentOutput.Grants(default, [.. abilities]));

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

    public static TalentEffect ConditionalGrants(
        Func<IPlayerContextView, bool> predicate,
        ImmutableArray<string> watchKeys,
        ImmutableArray<CharacterAttribute> attributes = default,
        ImmutableArray<Ability> grantedAbilities = default) =>
        new(
            TalentInputKind.ForPlayer,
            0,
            input => input is TalentInput.ForPlayer { Player: var p } && predicate(p)
                ? new TalentOutput.Grants(attributes, grantedAbilities)
                : TalentOutput.None.Instance,
            watchKeys);

    public static TalentEffect ModifyAbility(int priority, Func<Ability, IPlayerContextView, Ability?> transform) =>
        new(
            TalentInputKind.ForAbility,
            priority,
            input => input is TalentInput.ForAbility { Ability: var a, Player: var p } && transform(a, p) is { } next
                ? new TalentOutput.ModifiedAbility(next)
                : TalentOutput.None.Instance);

    public static TalentEffect CombatAbility(int priority, Func<Ability, CombatResolutionContext, Ability?> transform) =>
        new(
            TalentInputKind.ForCombat,
            priority,
            input => input is TalentInput.ForCombat { Ability: var a, Combat: var c } && transform(a, c) is { } next
                ? new TalentOutput.ModifiedAbility(next)
                : TalentOutput.None.Instance);

    public static TalentEffect DefensiveMitigation(int priority, Func<IncomingCombatMessage, IPlayerContextView, IncomingCombatMessage?> mitigate) =>
        new(
            TalentInputKind.ForDefensive,
            priority,
            input => input is TalentInput.ForDefensive { Message: var m, Defender: var d } && mitigate(m, d) is { } next
                ? new TalentOutput.MitigatedMessage(next)
                : TalentOutput.None.Instance);
}

/// <summary>
/// Closed talent hierarchy mirroring <see cref="Ability"/>: every node holds zero or more
/// atomic <see cref="TalentEffect"/> rules.
/// </summary>
public closed record Talent
{
    private protected Talent(
        string id,
        string name,
        ImmutableArray<TalentEffect> effects = default)
    {
        Id = id;
        Name = name;
        Effects = effects.IsDefault ? ImmutableArray<TalentEffect>.Empty : effects;
    }

    public string Id { get; init; }
    public string Name { get; init; }
    public ImmutableArray<TalentEffect> Effects { get; init; }
}

public sealed record PrimaryTalent : Talent
{
    public PrimaryTalent(
        string id,
        string name,
        ImmutableArray<TalentEffect> effects = default,
        ImmutableArray<DependentTalent> subTalents = default)
        : base(id, name, effects)
    {
        SubTalents = subTalents.IsDefault ? ImmutableArray<DependentTalent>.Empty : subTalents;
    }

    public ImmutableArray<DependentTalent> SubTalents { get; init; }
}

public sealed record DependentTalent : Talent
{
    public DependentTalent(
        string id,
        string name,
        ImmutableArray<TalentEffect> effects = default)
        : base(id, name, effects)
    { }
}
