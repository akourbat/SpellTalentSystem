namespace SpellTalentSystem.Abilities;

// Zero-allocation value contexts passed into TalentResolver.Evaluate
public readonly record struct PassiveContext;
public readonly record struct AbilityContext(Ability Ability);
public readonly record struct SelfContext(PlayerSnapshot Self);
public readonly record struct ResolutionContext(AbilityResolutionContext Resolution);
public readonly record struct TargetContext(PlayerSnapshot Self, TargetSnapshot Target);

public union TalentContext(PassiveContext, AbilityContext, SelfContext, ResolutionContext, TargetContext);
