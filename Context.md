# SpellTalentSystem — Architecture & Session Checkpoint

## 1. Current State & Build Status
- **Build & Tests:** `Abilities`, `Attributes`, `Pipeline`, `Items`, and `Tests` compile with **0 errors** and **100% passing unit tests**.
- **Stack:** .NET / C# 15 (`union` types, `closed record` hierarchies), `System.Reactive`, `DynamicData`, `xUnit`, `Microsoft.Reactive.Testing`.
- **Showcase:** Excluded from the active solution while core models and pipelines are refined.

## 2. Completed in This Session
1. **Unified Leaf Models (`SpellTalentSystem.Abilities`):**
   - `StatusClassification.cs`: Unified `BoonType`, `ConditionType`, `HardControlType`, `SoftControlType` + `UniqueStatus`, `StatusDefinition`, `ActiveStatus`, `StackingBehavior`, and `PlayerFlag`.
   - `AbilityEffect.cs`: Merged `ApplyBoon` into `ApplyStatus(StatusClassification Status, StatValue<TimeSpan> Duration, StatValue<int> Stacks)`.
   - `Talent.cs`: Unified `PrimaryTalent` and `DependentTalent` around `ImmutableArray<TalentEffect> Effects` (`Empty`, `ForPlayer`, `ForAbility`, `ForCombat`, `ForDefensive`) with non-attribute `WatchKeys` validation (`attr:*` rejected).
   - `ContextContribution.cs`: Added unified union (`Attribute`, `Vitals`, `WeaponLoadout`, `Status`, `Flag`, `Talent`, `GrantedAbility`), `VitalsSnapshot`, and `EquippedWeapons`.
   - `CharacterAttribute.cs`: Replaced boxing `object LeafValue` with typed pattern matching.
2. **Aligned Items (`SpellTalentSystem.Items`):**
   - Standardized `Effects` across `Gear`, `GearUpgrade`, and `ConsumableItem`; added `.ToContributions()` projections.
3. **Single-Stage Pipeline & Status Effects (`SpellTalentSystem.Pipeline`):**
   - Replaced the two-tier context caches with a single `Context` cache (`IObservableCache<ContextEntry, string>`) plus a separate raw `AbilityPool` cache (`IObservableCache<Ability, string>`).
   - Moved ability hydration + talent application to on-demand (`AbilityTalentPipeline.HydrateAndApply` / `PlayerContextPipeline.ResolveAbility`).
   - Added `StatusEffectRegistry` with intensity/duration stacking, caps, and `IScheduler` expiration.
## 3. Current Model & Pipeline Diagrams

### Domain Model Relationships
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
    class Talent {
        <<closed record>>
        +string Id
        +string Name
        +ImmutableArray~TalentEffect~ Effects
    }
    class GameItem {
        <<closed record>>
        +string Id
        +string Name
        +ItemLifecycle Lifecycle
    }
    class Gear {
        +GearCategory Category
        +string? SetId
        +ImmutableArray~ItemEffect~ Effects
        +ImmutableArray~UpgradeSlot~ UpgradeSlots
    }
    class ActiveStatus {
        +StatusClassification Classification
        +int Stacks
        +TimeSpan? RemainingDuration
        +DateTimeOffset? ExpiresAt
    }
    class ContextContribution {
        <<closed record>>
        +string Key
    }

    GameItem <|-- Gear
    GameItem <|-- GearUpgrade
    GameItem <|-- ConsumableItem
    GameItem <|-- SimpleItem
    Gear ..> ContextContribution : ToContributions()
    Talent ..> ContextContribution : ExtractTalentContributions()
    ActiveStatus ..> ContextContribution : Status
    Ability ..> ContextContribution : GrantedAbility
```

### Reactive Data Flow (`PlayerContextPipeline`)
```mermaid
flowchart LR
    subgraph Sources
        BA[Base Attributes]
        EXT[Gear / Set Contributions]
        TAL[Equipped Talents]
        STS[StatusEffectRegistry]
        VIT[VitalsSnapshot]
        WPN[EquippedWeapons]
        FLG[PlayerFlags]
        COND[Conditional Grants]
    end

    BA & EXT & TAL & STS & VIT & WPN & FLG & COND --> UNI[Unified ContextContribution Stream]

    UNI -->|GrantedAbility| POOL[(AbilityPool Cache)]
    UNI -->|Attribute -> Group by Kind| ATTR[Attribute StatValue Sum]
    UNI -->|Vitals / Weapons / Status / Flag / TalentEffect| NONATTR[Non-Attribute Entries]

    ATTR & NONATTR --> CTX[(PlayerContext Cache)]

    CTX -.->|Watch non-attr keys\nDistinctUntilChanged| FORPLAYER[ForPlayer Conditional Talents]
    FORPLAYER -.-> COND

    POOL -->|On-Demand Cast / Hover| RESOLVE[AbilityTalentPipeline.HydrateAndApply]
    CTX -->|IPlayerContextView + ActiveTalentEffects| RESOLVE
```

## 4. Next Session Goals
1. **Model Ergonomics & Pipeline Simplification Review (Priority 1):**
   - Audit friction and boilerplate across `CharacterAttribute`, `ContextContribution` vs. `ContextEntry`, `TalentEffect`, and `EquipmentAggregator` vs. `PlayerContextPipeline` so the models fit together naturally with minimal projection/mapping glue.
2. **Status Effect Integration with DoTs & HoTs (Priority 2 — After Model Cleanup):**
   - Integrate `StatusEffect` / `ActiveStatus` with `DamageOverTime` and `HealOverTime` ticks and resolution-time boon/condition interpretation rules (e.g., Might/Fury formula overrides).
