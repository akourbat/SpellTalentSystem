# Talent System Architecture (`TalentContext` -> `TalentResolver` -> `TalentOutcome`)

```text
  ┌─────────────────────────────────────────────────────────────────────┐
  │                       PrimaryTalent (Id, Name)                      │
  │   ┌───────────────────────────┐   ┌─────────────────────────────┐   │
  │   │  Behavior: TalentBehavior │   │  SubTalents: Dependent[]    │   │
  │   └─────────────┬─────────────┘   └──────────────┬──────────────┘   │
  └─────────────────┼────────────────────────────────┼──────────────────┘
                    │                                │
                    └───────────────┬────────────────┘
                                    ▼
                 TalentResolver.Flatten(PrimaryTalent)
                                    │
                                    ▼
          TalentResolver.Evaluate(Behavior, TalentContext)
       ┌────────────────────────────┴────────────────────────────┐
       │  TalentContext (union of zero-alloc readonly structs)    │
       │  • PassiveContext()                                     │
       │  • AbilityContext(Ability)                              │
       │  • SelfContext(PlayerSnapshot)                          │
       │  • ResolutionContext(AbilityResolutionContext)          │
       │  • TargetContext(PlayerSnapshot, TargetSnapshot)        │
       └────────────────────────────┬────────────────────────────┘
                                    │
                                    ▼
                        TalentOutcome? (uniform union)
        ┌───────────────────┬───────┴───────────┬─────────────────────┐
        ▼                   ▼                   ▼                     ▼
AbilityContribution  AttributeContribution  BoonContribution  CommandContribution
   (Ability)          (CharacterAttribute)    (ActiveBoon)   (Message, InternalCooldown)
        │                   │                   │                     │
        ▼                   ▼                   ▼                     ▼
 AbilityTalent       AttributeSheet      ActiveEffects         ChannelWriter
   Pipeline         Reactive Stream      SourceCache          <PlayerMessage>
```

```mermaid
classDiagram
    direction TB

    class Talent {
        <<closed record>>
        +string Id
        +string Name
        +TalentBehavior Behavior
    }

    class PrimaryTalent {
        <<sealed record>>
        +ImmutableArray~DependentTalent~ SubTalents
    }

    class DependentTalent {
        <<sealed record>>
    }

    class TalentBehavior {
        <<union>>
        +AbilityTransform(Priority, Func~Ability, TalentOutcome?~)
        +PassiveEffect(Func~TalentOutcome?~)
        +SelfReactiveEffect(Func~PlayerSnapshot, TalentOutcome?~)
        +ResolutionEffect(Func~AbilityResolutionContext, TalentOutcome?~)
        +TargetReactiveEffect(Func~PlayerSnapshot, TargetSnapshot, TalentOutcome?~)
    }

    class TalentContext {
        <<union>>
        +PassiveContext()
        +AbilityContext(Ability)
        +SelfContext(PlayerSnapshot)
        +ResolutionContext(AbilityResolutionContext)
        +TargetContext(PlayerSnapshot, TargetSnapshot)
    }

    class TalentOutcome {
        <<union>>
        +AbilityContribution(Ability)
        +AttributeContribution(CharacterAttribute)
        +BoonContribution(ActiveBoon)
        +CommandContribution(PlayerMessage, TimeSpan InternalCooldown)
    }

    class TalentResolver {
        <<static class>>
        +Evaluate(TalentBehavior, TalentContext) TalentOutcome?
        +Flatten(PrimaryTalent) IEnumerable~Talent~
    }

    Talent <|-- PrimaryTalent
    Talent <|-- DependentTalent
    PrimaryTalent *-- "0..*" DependentTalent : SubTalents
    Talent *-- "1" TalentBehavior : Behavior
    TalentResolver ..> TalentBehavior : switches on
    TalentResolver ..> TalentContext : matches scope
    TalentResolver ..> TalentOutcome : returns
```
