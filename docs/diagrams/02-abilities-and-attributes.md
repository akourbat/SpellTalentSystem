# Abilities, Talents, Statuses & Attributes

```mermaid
classDiagram
    class Ability {
        <<closed record>>
        +string Id
        +string Name
        +AbilityNature Nature
        +AbilityTargeting Targeting
        +AbilityDelivery Delivery
        +AbilityEffect Effect
        +ImmutableArray~DependentAbility~ SubAbilities
    }

    class PrimaryAbility {
        +StatValue~double~ CastTimeSeconds
        +StatValue~double~ CooldownSeconds
    }

    class DependentAbility

    class ApplyStatus {
        +StatusClassification Status
        +StatValue~TimeSpan~ Duration
        +StatValue~int~ Stacks
    }

    class StatusClassification {
        <<union>>
        BoonType
        ConditionType
        HardControlType
        SoftControlType
        UniqueStatus
    }

    class ActiveStatus {
        +StatusClassification Classification
        +int Stacks
        +TimeSpan? RemainingDuration
        +DateTimeOffset? ExpiresAt
    }

    class Talent {
        <<closed record>>
        +string Id
        +string Name
        +ImmutableArray~TalentEffect~ Effects
    }

    class PrimaryTalent {
        +ImmutableArray~DependentTalent~ SubTalents
    }

    class DependentTalent

    class TalentEffect {
        +TalentInputKind ExpectedInput
        +int Priority
        +Func~TalentInput, TalentOutput~ Execute
        +ImmutableArray~string~ WatchKeys
    }

    class CharacterAttribute {
        <<union>>
        PrimaryAttribute
        SecondaryAttribute
        SpecialAttribute
        +AttributeKind Kind
        +StatValue~double~ Stat
    }

    Ability <|-- PrimaryAbility
    Ability <|-- DependentAbility
    PrimaryAbility *-- DependentAbility : SubAbilities
    Ability *-- ApplyStatus : Effect case
    ApplyStatus --> StatusClassification
    ActiveStatus --> StatusClassification

    Talent <|-- PrimaryTalent
    Talent <|-- DependentTalent
    PrimaryTalent *-- DependentTalent : SubTalents
    Talent *-- TalentEffect : Effects
```
