# System Architecture Overview

```mermaid
flowchart TB
    subgraph Domain["SpellTalentSystem.Abilities (Leaf Domain Models)"]
        STAT["StatValue&lt;T&gt;\n(Base + Flat) * (1 + Increased%)"]
        ATTR["CharacterAttribute & AttributeKind"]
        ABIL["Ability (PrimaryAbility / DependentAbility)\nNature · Targeting · Delivery · Effect"]
        STATCLS["StatusClassification & PlayerFlag\n(Boons · Conditions · CC · Unique · Flags)"]
        TAL["Talent (PrimaryTalent / DependentTalent)\nImmutableArray&lt;TalentEffect&gt;"]
        CONTRIB["ContextContribution (Unified DU)\nAttribute · Vitals · WeaponLoadout · Status · Flag · Talent · GrantedAbility"]
    end

    subgraph Math["SpellTalentSystem.Attributes"]
        SHEET["AttributeSheet\nCrit · Boon/Cond Duration · ResolveStatusDuration"]
    end

    subgraph Items["SpellTalentSystem.Items"]
        GEAR["GameItem (Gear · GearUpgrade · Consumable · Simple)\nUpgradeSlot · ItemSetDefinition"]
        AGG["EquipmentAggregator & ToContributions()"]
    end

    subgraph Reactive["SpellTalentSystem.Pipeline"]
        REG["StatusEffectRegistry\nIntensity & Duration Stacking · IScheduler Expiration"]
        PIPE["PlayerContextPipeline\nSingle-Stage Unified Stream"]
        POOL[("AbilityPool Cache\n(Raw, Unhydrated Abilities)")]
        CTX[("PlayerContext Cache\n(Attributes, Vitals, Weapons, Statuses, Flags, TalentEffects)")]
        RESOLVE["AbilityTalentPipeline\nOn-Demand HydrateAndApply"]
    end

    subgraph Tests["SpellTalentSystem.Tests"]
        XUNIT["xUnit + TestScheduler Verification"]
    end

    Domain --> Math
    Domain --> Items
    Domain --> Reactive
    Items --> Reactive
    PIPE --> POOL
    PIPE --> CTX
    POOL -->|Cast / UI Hover| RESOLVE
    CTX -->|IPlayerContextView + ActiveTalentEffects| RESOLVE
    Domain & Math & Items & Reactive --> Tests
```
