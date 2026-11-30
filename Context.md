# Project Context — Reactive RPG Spell, Talent & Attribute Engine (.NET 10 / C# 15)

## Core Architecture & Design Principles
- **Reactive Functional Core:** Powered by `System.Reactive` + `DynamicData` (`SourceCache`, `IObservableCache`, `.Or(...)`, `.Watch(...)`, `.DistinctUntilChanged()`).
- **C# 15 Closed Record Discriminated Unions:** Used across domain models (`CharacterAttribute`, `Ability`, `AbilityEffect`, `TalentInput`, `TalentOutput`, `ContributionSource`, `ContextEntry`).
- **Leaf Project Purity:** `SpellTalentSystem.Abilities` has **zero** internal or third-party reactive dependencies.
- **Composite Stat Math:** All attribute values remain in composite `StatValue<double>` (`Base`, `FlatModifier`, `IncreasedPercent`) through Stage 1 and Stage 2 combination, calling `.Resolve()` only when emitting final Stage-2 `ContextEntry.AttributeValue`.

## Solution Structure & Completed Milestones
1. **`SpellTalentSystem.Abilities` (Zero-Dependency Leaf)**
   - `StatValue<T>` (`StatValue.cs`), `CharacterAttribute` union (`CharacterAttribute.cs`), `Ability` & `AbilityEffect` unions.
   - `IPlayerContextView.cs`: Read-only synchronous view (`GetAttribute`, `GetVital`, `GetWeapon`, `GetEffectStacks`, `HealthPercent`) over derived context caches.
   - `TalentV2.cs` + `Talent.cs`: Signature-driven `TalentInput` (`Empty`, `ForPlayer`, `ForAbility`, `ForCombat`, `ForDefensive`), `TalentOutput` (`None`, `Grants`, `ModifiedAbility`, `MitigatedMessage`), and `TalentEffect` with `WatchKeys` scoping.
2. **`SpellTalentSystem.Attributes`**
   - `AttributeSheet` (Level 80 base stats, derived combat math).
3. **`SpellTalentSystem.Pipeline`**
   - `AbilityTalentPipeline`: Reactive ability bar enrichment.
   - `Context/ContextModels.cs`: `ContributionSource` and `ContextEntry` unions.
   - `Context/PlayerContextCacheExtensions.cs`: `.Get...()`, `.Watch...()`, and `.AsView()` over `IObservableCache<ContextEntry, string>`.
   - `Context/PlayerContextPipeline.cs`: Two-stage derived cache DAG (`BaseContext` -> `Context`).
4. **`SpellTalentSystem.Items`**
   - Equipment, weapons, runes, sigils, and `EquipmentAggregator`.
5. **`SpellTalentSystem.Tests`**
   - All unit tests passing (`Showcase` removed from solution).

## Upcoming Milestones (Next Cycles)
1. **StatusEffects Cache & `.Or(...)` Integration**
   - `StatusEffect` definition + `ActiveEffect` instance model (keeping all attribute-related values inside `StatusEffect`).
   - Intensity stacking vs. duration stacking with caps + Rx `.ExpireAfter(...)` auto-expiration.
   - `.Or(...)` merge into `PlayerContextPipeline` (feeding `ContextEntry.StatusEffectEntry` into `BaseContext`/`Context` and attribute grants into `ContributionSource`).
2. **Ability Bar <-> Stage-2 `Context` Wiring**
   - Connect `Stage-2 Context` (`ActiveTalentEffect`s with `TalentInputKind.ForAbility` + resolved attributes) to `AbilityTalentPipeline` so the ability bar continuously holds live semi-enriched abilities.
3. **Combat Resolution Engine & Defensive Message Channel**
   - Implement `CombatResolver` taking `(Caster Context, Target Context, SemiEnrichedAbility, Roll/Positional)` -> executes `ForCombat` talents -> emits `IncomingCombat` -> runs Defender `ForDefensive` talents -> applies damage & `StatusEffects`.
