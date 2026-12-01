# Single-Stage Reactive Pipeline & On-Demand Resolution

```mermaid
flowchart LR
    subgraph Sources["1. Source Caches"]
        BA["Base Attributes<br/>SourceCache&lt;CharacterAttribute, AttributeKind&gt;"]
        EXT["External Contributions<br/>(Gear · Upgrades · Set Tiers)"]
        TAL["Equipped Talents<br/>SourceCache&lt;Talent, string&gt;"]
        STS["StatusEffectRegistry<br/>Intensity/Duration Stacking + IScheduler"]
        VIT["VitalsSnapshot<br/>(CurrentHP · MaxHP · Barrier · Endurance)"]
        WPN["EquippedWeapons<br/>(Unarmed · TwoHanded · DualWield)"]
        FLG["PlayerFlags<br/>(InCombat · Downed · Dead · Stealthed · Flanking)"]
        COND["Conditional Grants<br/>SourceCache&lt;ContextContribution, string&gt;"]
    end

    BA & EXT & TAL & STS & VIT & WPN & FLG & COND --> UNI["2. Unified ContextContribution Stream<br/>(TransformMany + Or)"]

    UNI -->|"GrantedAbility<br/>(+ Base Abilities)"| POOL[("AbilityPool Cache<br/>IObservableCache&lt;Ability, string&gt;<br/>(Raw, Unhydrated)")]
    UNI -->|"Attribute → Group by Kind"| ATTR["StatValue&lt;double&gt; Sum<br/>ContextEntry.Attribute"]
    UNI -->|"Vitals · Weapons · Status · Flag · TalentEffect"| NONATTR["Non-Attribute Entries<br/>ContextEntry.*"]

    ATTR & NONATTR --> CTX[("3. Final PlayerContext Cache<br/>IObservableCache&lt;ContextEntry, string&gt;")]

    CTX -.->|"Watch non-attr keys<br/>+ DistinctUntilChanged()"| FORPLAYER["ForPlayer Conditional Talents"]
    FORPLAYER -.-> COND

    POOL -->|"4. On-Demand Cast / UI Hover"| RESOLVE["AbilityTalentPipeline<br/>HydrateFromContext + HydrateAndApply"]
    CTX -->|"IPlayerContextView + ActiveTalentEffects"| RESOLVE
```
