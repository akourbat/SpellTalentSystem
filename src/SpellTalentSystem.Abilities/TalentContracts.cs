using System.Collections.Immutable;

namespace SpellTalentSystem.Abilities;

public sealed record ActiveBoon(string Id, string Name, int Stacks, TimeSpan Duration);

public abstract record PlayerMessage;
public sealed record CastAbilityMessage(PrimaryAbility Ability, bool TargetSelf = false) : PlayerMessage;
public sealed record ApplyBoonMessage(ActiveBoon Boon, bool TargetSelf = true) : PlayerMessage;

public sealed record PlayerSnapshot(
    double HealthPercent, ImmutableHashSet<string> EquippedWeaponCategories, ImmutableHashSet<string> ActiveBoonIds);

public sealed record TargetSnapshot(
    double HealthPercent, ImmutableHashSet<string> ActiveStatusIds, ImmutableHashSet<string> ActiveBoonIds);

public sealed record AbilityResolutionContext(
    Ability Ability, bool IsCriticalHit, PlayerSnapshot Caster, TargetSnapshot? Target = null);
