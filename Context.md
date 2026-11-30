# Project Context — Reactive RPG Spell, Talent & Attribute Engine (.NET 10 / C# 15)

## Core Architecture & Design Principles
- **Reactive Functional Core:** Powered by `System.Reactive` + `DynamicData` (`SourceCache`, `IObservableCache`, `.Or(...)`, `.Watch(...)`, `.DistinctUntilChanged()`).
- **C# 15 Closed Record Discriminated Unions:** Used across domain models (`CharacterAttribute`, `Ability`, `AbilityEffect`, `TalentInput`, `TalentOutput`, `ContributionSource`, `ContextEntry`).
- **Leaf Project Purity:** `SpellTalentSystem.Abilities` has **zero** internal or third-party reactive dependencies.
- **Composite Stat Math:** All attribute values remain in composite `StatValue<double>` (`Base`, `FlatModifier`, `IncreasedPercent`) through Stage 1 and Stage 2 combination, calling `.Resolve()` only when emitting final Stage-2 `ContextEntry.AttributeValue`.
- **Two-Phase Ability Hydration:**
  1. **Bar / Idle Phase (`EnrichedAbilities`):** Hydrated strictly from **Stage-1 (`BaseContext`)** unconditional attributes/weapons + `ForAbility` modifiers so transient combat state (HP ticks, Might stacks, Stage-2 conditionals) never recomputes idle abilities.
  2. **Cast-Time Phase (`CombatResolver`):** Re-hydrates the single cast ability against **Stage-2 (`Context`)** effective attributes and executes `ForCombat` / `ForDefensive` talents on demand.

## Solution Structure & Completed Milestones
1. **`SpellTalentSystem.Abilities` (Zero-Dependency Leaf)**
   - `StatValue<T>` (`StatValue.cs`), `CharacterAttribute` union (`CharacterAttribute.cs`), `Ability` & `AbilityEffect` unions.
   - `IPlayerContextView.cs`: Read-only synchronous view (`GetAttribute`, `GetVital`, `GetWeapon`, `GetEffectStacks`, `HealthPercent`) over derived context caches.
   - `TalentV2.cs` + `Talent.cs`: Signature-driven `TalentInput` (`Empty`, `ForPlayer`, `ForAbility`, `ForCombat`, `ForDefensive`), `TalentOutput` (`None`, `Grants`, `ModifiedAbility`, `MitigatedMessage`), and `TalentEffect` with `WatchKeys` scoping.
2. **`SpellTalentSystem.Attributes`**
   - `AttributeSheet` (Level 80 base stats, derived combat math).
3. **`SpellTalentSystem.Pipeline`**
   - `AbilityTalentPipeline`: Reactive ability bar enrichment.
   - `Context/ContextModels.cs`: `ContributionSource` union (`UnconditionalAttribute`, `ConditionalTalent`, `AbilityModifier`, `CombatTalent`) and `ContextEntry` union (`AttributeStat`, `AttributeValue`, `Vital`, `EquippedWeapon`, `StatusEffectEntry`, `ActiveTalentEffect`).
   - `Context/PlayerContextCacheExtensions.cs`: `.Get...()`, `.Watch...()`, and `.AsView()` over `IObservableCache<ContextEntry, string>`.
   - `Context/PlayerContextPipeline.cs`: Two-stage derived cache DAG (`BaseContext` -> `Context`) plus dedicated Stage-1-hydrated `EnrichedAbilities` (`IObservableCache<Ability, string>`).
4. **`SpellTalentSystem.Items`**
   - Equipment, weapons, runes, sigils, and `EquipmentAggregator`.
5. **`SpellTalentSystem.Tests`**
   - All unit tests green (`Showcase` removed from solution).

## Architecture Diagram (Current State)
```
  [Base Attributes] ──┐
  [Gear Attributes] ──┼──> Unified Stream (.Or) ──> [Unconditional] ──> Group(AttributeKind) ──> StatValue<double>
  [Talents] ──────────┘         │                                                                       │
  [Weapons] ────────────────────┼───────────────────────────────────────────────────────────────────────┤
  [Vitals] ─────────────────────┼───────────────────────────────────────────────────────────────────────┤
  (Next: StatusEffects) ────────┘                                                                       ▼
                                                                                     ┌────────────────────────────────────┐
                                                                                     │  Stage 1: BaseContext (Derived)    │
                                                                                     │  IObservableCache<ContextEntry>    │
                                                                                     │  • AttributeStat (StatValue)       │
                                                                                     │  • Vital ("vital:CurrentHealth")   │
                                                                                     │  • EquippedWeapon ("weapon:...")   │
                                                                                     └───────────┬──────────────┬─────────┘
                                                                                                 │              │
                                              ┌──────────────────────────────────────────────────┘              │
                                              ▼                                                                 ▼
                 ┌─────────────────────────────────────────┐                      BaseContext.Watch(WatchKeys) + DistinctUntilChanged()
                 │  EnrichedAbilities (Derived Cache)      │                                                    │
                 │  IObservableCache<Ability, string>      │                                                    ▼
                 │  • Equipped .Or Talent-Granted          │                      ┌────────────────────────────────────┐
                 │  • ForAbility + Stage-1 BaseView        │                      │  Stage 2 Conditional Talents       │
                 │  • Zero recompute on Stage-2 churn      │                      │  (ForPlayer -> Grants / None)      │
                 └─────────────────────────────────────────┘                      └──────────────────┬─────────────────┘
                                                                                                     │
                                                                        (Stage-1 StatValue + Stage-2 Bonus StatValue).Resolve()
                                                                                                     │
                                                                                                     ▼
                                                                                  ┌────────────────────────────────────┐
                                                                                  │  Stage 2: Context (Derived)        │
                                                                                  │  IObservableCache<ContextEntry>    │
                                                                                  │  • AttributeValue (Final double)   │
                                                                                  │  • Vital / EquippedWeapon          │
                                                                                  │  • ActiveTalentEffect (Ability/    │
                                                                                  │    Combat / Defensive)             │
                                                                                  └────────────────────────────────────┘
```

## Upcoming Milestones (Next Cycles)
1. **StatusEffects Cache & `.Or(...)` Integration (Next Pass)**
   - `StatusEffect` definition + `ActiveEffect` instance model (keeping all attribute-related values inside `StatusEffect`).
   - Intensity stacking vs. duration stacking with caps + Rx `.ExpireAfter(...)` auto-expiration.
   - `.Or(...)` merge into `PlayerContextPipeline` (feeding `ContextEntry.StatusEffectEntry` into `BaseContext`/`Context` and attribute/talent grants into `ContributionSource`).
2. **Combat Resolution Engine & Defensive Message Channel**
   - Implement `CombatResolver` taking `(Caster Context, Target Context, SemiEnrichedAbility, Roll/Positional)`:
     - Re-hydrates the single cast ability's stat scaling from **Stage-2 Caster `Context`**.
     - Executes `ForCombat` talents (crit, flanking, target conditions).
     - Emits `IncomingCombat` message -> runs Defender `ForDefensive` talents -> applies damage, vitals changes, and `StatusEffects`.
   - Add `TriggeredAbility` (with ICD) / `PeriodicAbility` auto-cast outbox stream from Stage-2 conditional talents.
