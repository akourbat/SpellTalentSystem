# Spell & Talent System — Architecture & Progress Context

## Coding Conventions & Style Preferences
- **Positional Syntax**: Prefer positional syntax for `record` definitions whenever possible.
- **Compact Formatting**: Prefer single-line (or two-line when many arguments exist) declarations for parameters/arguments and `enum` cases rather than placing each argument or enum case on a separate line.
- **Immutability & Discriminated Unions**: Use C# preview `union` types, `closed record` hierarchies, `readonly record struct`, and `ImmutableArray<T>`.

---

## Top-Level Architecture: `PlayerAggregate` (Functional-Reactive Engine)

`PlayerAggregate` models an RPG player entity capable of joining a future `GameSession` (out of scope for now). It crunches stat numbers, evaluates talents/boons/status effects, and resolves combat abilities without physics or rendering concerns.

### Ingress & Egress Boundaries
1. **Ingress (`ChannelWriter<PlayerMessage> Input`)**:
   - External callers post discrete `PlayerMessage` commands into a `System.Threading.Channels.Channel<PlayerMessage>`.
   - Inside `PlayerAggregate`, `Channel.Reader.ReadAllAsync()` is converted via `.ToObservable().Publish().RefCount()`.
   - Domain subsystems subscribe using `.OfType<TMessage>()` (inventory/equipment, talents, boons/statuses, ability casting, incoming damage, experience).
   - Only internal channel pipelines mutate internal `SourceCache` instances (single-writer guarantee, lock-free).
2. **Egress (Read-Only Reactive Output Cache / Snapshot)**:
   - Publicly exposes read-only reactive state of resolved player stats (`AttributeSheet`), active boons/status effects, current health/resources, and resolved ability trees so external callers and target-aware ability/talent resolvers can observe target state.

### Internal Reactive State Graph (`DynamicData`)
- **Core `SourceCache` Stores**:
  - `InventoryCache`: Tracks equipped gear (including active vs. swappable weapon sets) and bag/material inventory.
  - `EquippedTalentsCache`: Tracks equipped `PrimaryTalent` nodes.
  - `ActiveEffectsCache`: Tracks active `Boon`s and `StatusEffect`s (next milestone).
  - `EquippedAbilitiesCache`: Tracks active weapon abilities (`1–5`), swappable weapon set abilities, and utility abilities (`6–0`).
- **Stream Composition**:
  - Merging, joining, and grouping `IChangeSet` streams from these caches produces the derived `AttributeSheet` and `ResolvedAbilityNode` trees.
  - **Two-Stage Snapshot Evaluation (Cycle Prevention)**: Stage-1 snapshot combines base stats + equipment + unconditional talents + current HP/active effects; `SelfReactiveEffect` talents subscribe to Stage-1 with `.DistinctUntilChanged()` so effects activate/deactivate or emit commands **only on threshold crossings in either direction**.

---

## Domain Models & Projects

1. **`SpellTalentSystem.Abilities`**:
   - **`StatValue<T>` (`readonly record struct`)**: Composite `(Base, FlatModifier, IncreasedPercent)` for `double`, `int`, and `TimeSpan`. Implicit conversion `T -> StatValue<T>` lifts raw values into `Base`; `+` sums components independently; `.Resolve()` computes `(Base + FlatModifier) * (1.0 + IncreasedPercent)`.
   - **`Ability` (`closed record`)**: `PrimaryAbility` (with `CastTimeSeconds`, `CooldownSeconds`, `SubAbilities`) and `DependentAbility`.
   - **Ability Unions**: `AbilityNature`, `AbilityTargeting`, `AbilityDelivery`, `AbilityEffect`.
   - **`CharacterAttribute` (`union`)**: `PrimaryAttribute` (`Power`, `Precision`, `Toughness`, `Vitality`), `SecondaryAttribute` (`Ferocity`, `ConditionDamage`, `HealingPower`, `Expertise`, `Concentration`), `SpecialAttribute` (`CriticalChance`, `CriticalDamage`, `BoonDuration`, `ConditionDuration`, `Defense`, `WeaponStrength`).
   - **Unified `Talent` Model (`Talent.cs` & `TalentContext.cs`)**:
     - **`Talent` (`closed record`)**: `PrimaryTalent(Id, Name, Behavior, SubTalents)` and `DependentTalent(Id, Name, Behavior)`.
     - **`TalentOutcome` (`union`)**:
       - `AbilityContribution(Ability Ability)` — modified/generated ability in `AbilityTalentPipeline`.
       - `AttributeContribution(CharacterAttribute Attribute)` — continuous attribute contribution merged into `AttributeSheet`.
       - `BoonContribution(ActiveBoon Boon)` — continuous boon contribution merged into `ActiveEffectsCache`.
       - `CommandContribution(PlayerMessage Message, TimeSpan InternalCooldown = default)` — discrete command posted to `ChannelWriter<PlayerMessage>` on rising threshold edge.
     - **`TalentBehavior` (`union`, uniform `TalentOutcome?` return)**:
       - `AbilityTransform(int Priority, Func<Ability, TalentOutcome?> Apply)`
       - `PassiveEffect(Func<TalentOutcome?> Evaluate)`
       - `SelfReactiveEffect(Func<PlayerSnapshot, TalentOutcome?> Evaluate)`
       - `ResolutionEffect(Func<AbilityResolutionContext, TalentOutcome?> Evaluate)`
       - `TargetReactiveEffect(Func<PlayerSnapshot, TargetSnapshot, TalentOutcome?> Evaluate)`
     - **`TalentContext` (`union` of `readonly record struct`s)**: `PassiveContext`, `AbilityContext`, `SelfContext`, `ResolutionContext`, `TargetContext` (zero heap allocation wrapper).

2. **`SpellTalentSystem.Pipeline`**:
   - **`TalentResolver`**: Pure, exhaustive pattern-matching evaluator `Evaluate(TalentBehavior, TalentContext) -> TalentOutcome?` plus `Flatten(PrimaryTalent)` helper.
   - **`AbilityTalentPipeline` & `DynamicData` Extensions**: Extracts `AbilityTransform` behaviors from `PrimaryTalent` + `SubTalents`, applies them ordered by `Priority`, and flattens `Ability` trees into `ImmutableArray<ResolvedAbilityNode>` with ancestor-path cycle detection.

3. **`SpellTalentSystem.Attributes`**:
   - **`AttributeSheet`**: Aggregates `StatValue<double>` per `AttributeKind` and computes derived combat stats (`EffectivePower`, `EffectiveCritChance`, `EffectiveCritDamage`, `EffectiveBoonDuration`, `EffectiveConditionDuration`, `EffectiveArmor`, `EffectiveMaxHealth`).

4. **`SpellTalentSystem.Items`**:
   - **`GameItem` (`closed record`)**: `Gear`, `GearUpgrade`, `ConsumableItem` (with `PrimaryAbility? Ability`), `SimpleItem`, sharing `ItemLifecycle` (`Rarity`, `Binding`, `IsBound`, `VendorCopper`).
   - **`UpgradeSlot` & `ItemEffect` (`union`)**: `ItemEffect(CharacterAttribute, GrantedTalent)` (`PrimaryTalent`) and `EquipmentAggregator` recursively collecting stats, granted talents, and set bonuses.

---

## Roadmap & Next Steps
1. **Boon & Status Effect System**: Design and implement full `Boon` / `StatusEffect` models, stacking rules (intensity vs. duration), and reactive expiration/tick streams (fleshing out `ActiveBoon`).
2. **`PlayerAggregate` & `PlayerMessage` Channel Pipeline**: Implement `PlayerMessage` union, `ChannelWriter<PlayerMessage>` ingress, `SourceCache` graph, `.DistinctUntilChanged()` threshold evaluation for `SelfReactiveEffect`, and `CombatResolver` for `ResolutionEffect` / `TargetReactiveEffect`.
