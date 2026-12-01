# Items, Upgrades, Sets & Equipment Projection

```mermaid
classDiagram
    class GameItem {
        <<closed record>>
        +string Id
        +string Name
        +string Description
        +ItemLifecycle Lifecycle
    }

    class Gear {
        +GearCategory Category
        +int RequiredLevel
        +string? SetId
        +ImmutableArray~ItemEffect~ Effects
        +ImmutableArray~UpgradeSlot~ UpgradeSlots
        +CollectAllEffects() IEnumerable~ItemEffect~
        +ToContributions() ImmutableArray~ContextContribution~
    }

    class GearUpgrade {
        +UpgradeCategory Category
        +int RequiredLevel
        +string? SetId
        +ImmutableArray~ItemEffect~ Effects
        +ImmutableArray~UpgradeSlot~ UpgradeSlots
        +CollectAllEffects() IEnumerable~ItemEffect~
    }

    class ConsumableItem {
        +ConsumableCategory Category
        +PrimaryAbility? Ability
        +ImmutableArray~ItemEffect~ Effects
        +TimeSpan? SpoilDuration
        +int Charges
    }

    class SimpleItem {
        +SimpleCategory Category
        +int MaxStackSize
    }

    class UpgradeSlot {
        +UpgradeKind AcceptedKind
        +GearUpgrade? Slotted
    }

    class ItemEffect {
        <<union>>
        CharacterAttribute
        GrantedTalent
        DirectTalentEffect
        GrantedAbilityEffect
    }

    class ItemSetDefinition {
        +string SetId
        +string Name
        +ImmutableArray~ItemSetTier~ Tiers
    }

    class ItemSetTier {
        +int RequiredPieces
        +ImmutableArray~ItemEffect~ Effects
    }

    class EquipmentAggregator {
        <<static>>
        +Aggregate(equippedGear, setDefinitions) AggregatedEquipment
        +ToContributions(Gear) ImmutableArray~ContextContribution~
        +ToContributions(Talent) ImmutableArray~ContextContribution~
    }

    GameItem <|-- Gear
    GameItem <|-- GearUpgrade
    GameItem <|-- ConsumableItem
    GameItem <|-- SimpleItem

    Gear *-- UpgradeSlot : UpgradeSlots
    GearUpgrade *-- UpgradeSlot : Nested StatAffix Slots
    UpgradeSlot o-- GearUpgrade : Slotted
    Gear *-- ItemEffect : Effects
    GearUpgrade *-- ItemEffect : Effects
    ItemSetDefinition *-- ItemSetTier : Tiers
    ItemSetTier *-- ItemEffect : Effects

    EquipmentAggregator ..> Gear : Traverses & Aggregates
    EquipmentAggregator ..> ItemSetDefinition : Counts Set Pieces
```
