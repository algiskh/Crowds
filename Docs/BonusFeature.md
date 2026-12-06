# Bonus Feature — Reference

Pickable player bonuses (speed up, shield, rage) built **on top of the existing modifier system**
(`Modifier.cs` / `ModifiersSystem.cs`). A bonus is just a configured `Modifier` granted to the
player on pickup, with a UI bar showing remaining time. This doc is the source of truth so the
code doesn't need re-exploring.

## Data flow

```
Bonus loot (map or mob drop, LootType.Bonus, loot.Id = BonusConfig.Id)
   │  player walks into it (CollisionSystem PlayerVsLoot)
   ▼
RequestApplyBonusComponent { ConfigId }
   │  BonusSystem
   ▼
look up BonusConfig → clone its Modifier → (refresh: drop existing bonus of same type)
   → add modifier to player ModifierOwnerComponent.Modifiers
   → spawn/reuse the follow-VFX (parented to the player) and store it on the record
   → register ActiveBonus { Type, Modifier, TotalDuration = Lifetime, Effect }
   ▼
each frame:  ModifiersSystem ticks Modifier.Lifetime down (and removes it at 0)
             BonusSystem reads Lifetime → PlayerStats bar fill = Lifetime/TotalDuration,
                                          UniText = ceil(seconds left); prunes at 0
                                          and returns the follow-VFX to the pool on expiry
```

The **effect** of each bonus is whatever its modifier already does in the common system:
- **Speed** → `SpeedModifier` (Value = speed multiplier). Already consumed by `MoveSystem` /
  `PlayerMovementSystem` via `GetModifier<SpeedModifier>()` — no extra wiring.
- **Shield** → `ShieldModifier` (Value = **incoming-damage multiplier**, e.g. `0.5` = 50% reduction).
  Consumed in `DamageSystem`: when the player takes damage, `damage *= GetModifier<ShieldModifier>()`
  (returns `1` when no shield → no reduction). Multiple shields combine multiplicatively.

## Stacking semantics

**Refresh, one bonus per `BonusType`.** Picking up a bonus while one of the same type is active
removes the old modifier + record and applies the new one (timer/value reset). Keeps the single
bar/timer unambiguous. The follow-VFX is **reused** across the refresh (the previous effect instance
is carried over onto the new record), so re-picking the same bonus never stacks a second effect.

## Per-bonus config — `BonusConfig` (SO)

`SO/BonusConfig.cs` — one asset per bonus. `SO/BonusConfigHolder.cs` maps id→config
(`GetConfig(id)`, `Default` = first entry). Referenced from `MainHolder.BonusConfigHolder`.

| Field | Meaning |
|-------|---------|
| `Preview` | loot icon (falls back to `SpriteHolder."Bonus"` if unset) |
| `Id` | matched against loot `Id` |
| `Type` | `BonusType` — which PlayerStats bar (`Speed`→speedbar, `Shield`→shieldbar) |
| `Modifier` | `[SerializeReference]` polymorphic modifier the bonus grants. Set its `Value` (speed mult / damage mult) and **`Lifetime` = duration in seconds** (drives bar fill + seconds text). `HasEffect`/`EffectId` optionally spawns a pickup VFX. |

Mirror the `GrenadeConfig` Odin layout; `Modifier` uses the same `[SerializeReference, OdinSerialize]`
pattern as `MobConfig.AttackModifiers`.

## Components (`ECS/Components.cs`, `#region Bonus`)

| Struct | Kind | Fields |
|--------|------|--------|
| `RequestApplyBonusComponent` | request | `string ConfigId` — emitted by `CollisionSystem` on pickup |
| `ActiveBonus` | plain struct | `BonusType Type; Modifier Modifier; float TotalDuration; SceneEffect Effect;` (`Effect` = the follow-VFX, owned by `BonusSystem`) |
| `ActiveBonusesComponent` | singleton | `List<ActiveBonus> Value;` — created in `EntryPoint` |

## System — `BonusSystem` (`ECS/BonusSystem.cs`)

Registered in `EntryPoint.RegisterSystems()` **right after `DamageSystem`** (so it consumes the
pickup request emitted by `CollisionSystem` the same frame, and reads `Lifetime` values already
ticked by `ModifiersSystem` earlier in the frame). Two passes per frame:
1. **Apply** every `RequestApplyBonusComponent`: refresh same-type, clone+add the modifier, register
   an `ActiveBonus`, and (if the modifier `HasEffect`) attach the follow-VFX — reusing the same-type
   bonus's existing effect on refresh, otherwise `SpawnFromPool` + parent it to the player.
2. **Drive UI / prune**: for each `ActiveBonus`, `PlayerStats.SetBonus(type, Lifetime/TotalDuration,
   Lifetime)`; at `Lifetime <= 0` call `ClearBonus(type)`, `Pool()` the follow-VFX, and drop the record.

`Modifier.Lifetime` is the single source of truth — ticked/removed by `ModifiersSystem`, read here.

### Follow-VFX lifecycle

The bonus VFX is **owned directly by `BonusSystem`** (the `SpawnFromPool`/`Pool` pattern used by
`GrenadeLauncher`), not the deferred `RequestEffectComponent` + DamageType-linkage path — bonuses
carry `SpeedModifier`/`ShieldModifier` (no `DamageType`), so that linkage never matched them and the
effect used to leak (never pooled) and could stack on re-pickup. Now on pickup the effect is pulled
from the effect pool, **parented to the player** (so it follows for the whole duration), reused across
same-type refreshes (no doubling), and returned to the pool when the bonus expires. Author the VFX as
a **looping** particle so it lasts the bonus duration; its `FxWrapper.Duration` is irrelevant here.

## UI

> **Layout now:** the bonus bars are separate popups in a row right of the health strip (`HudBonusRow`, seconds caption shown), built by Neon UI ▸ 5. HUD Layout — see `Docs/MinimapFeature.md` (HUD column). The notes below describe the bar API, which is unchanged.

- `ValueBar` gained an **optional** `[SerializeField] UniText _valueText` and `SetText(string)`
  (`IValueBar`). Empty string hides it. Used to show seconds left; no-op when unassigned.
- `PlayerStats`:
  - `Awake` starts the speed/shield bars empty (`ApplyValue(0)` → hidden) instead of full.
  - `SetBonus(BonusType, float fraction, float secondsLeft)` — fill (0..1) + ceil-seconds text.
  - `ClearBonus(BonusType)` — empties/hides the bar.
  - (legacy `SetBonusValue(BonusType,float)` kept.)
  - Bars are normalized to max `1` = `fraction` of remaining duration.

## Integration touch-points (modified files)

- `LootType.cs` — added `Bonus`.
- `CollisionSystem.cs` — `case LootType.Bonus:` → emits `RequestApplyBonusComponent { ConfigId = loot.Id }`.
- `LootSystem.cs` — bonus loot icon uses `BonusConfig.Preview`, else `SpriteHolder."Bonus"`.
- `DamageSystem.cs` — player damage scaled by `GetModifier<ShieldModifier>()`.
- `SO/MainHolder.cs` — `BonusConfigHolder BonusConfigHolder` (Configs group).
- `EntryPoint.cs` — creates `ActiveBonusesComponent`; registers `BonusSystem` after `DamageSystem`.
- `PlayerStats.cs`, `UI/ValueBar.cs` — UI (above).

## Unity setup checklist (assets to author)

1. Create **`BonusConfig`** assets (right-click → Create → Scriptable Objects → BonusConfig):
   - **Speed**: `Type = Speed`, `Id` e.g. `"speedup"`, add a **`SpeedModifier`** in the `Modifier`
     field with `Value` e.g. `1.5`, `Lifetime` e.g. `8`.
   - **Shield**: `Type = Shield`, `Id` e.g. `"shield"`, add a **`ShieldModifier`** with `Value` e.g.
     `0.5` (= 50% damage reduction), `Lifetime` e.g. `6`.
   - (optional) set `Preview`; set `HasEffect` + `EffectId` for a pickup VFX.
2. Create a **`BonusConfigHolder`** asset, add the configs, assign it to `MainHolder.BonusConfigHolder`.
3. On the **`PlayerStats`** widget, assign `_speedbar` / `_shieldbar` (already present). To show
   seconds, assign each bar's new optional `_valueText` (a `UniText`, ideally a child of the bar so
   it hides with it).
4. Spawn bonus loot: add `PossibleLoot` entries with `LootType = Bonus` and `Id` = a `BonusConfig.Id`
   to a `MobConfig.PossibleLoots` (mob drop) and/or a scene `MapLoot.LootComponent` (placed on map).
5. (optional) add `SpriteHolder` sprite under id `"Bonus"` as icon fallback.
6. Verify in Play mode: bar fills on pickup and drains over the duration, seconds count down, speed
   actually changes / damage is reduced, and same-type re-pickup refreshes the timer.

## Per-level overrides (`LevelConfig._bonusOverrides`)

`BonusLevelOverride { BonusId, Preview, ExtraModifiers[] }`, looked up with `LevelConfig.GetBonusOverride(id)`:
- `Preview` replaces the loot icon on that level (`LootSystem`; the fallback order is override → `BonusConfig.Preview` → `SpriteHolder."Bonus"`).
- `ExtraModifiers` (`[SerializeReference]`) are cloned on pickup with `Lifetime` set to the bonus duration and `HasEffect` off, and are stored in `ActiveBonus.Extras`. `BonusSystem` removes them on a same-type refresh and on expiry.
- The ice arena uses it: `speedup` becomes skates (icon + `SkatesModifier`), see `Docs/HockeyLevelFeature.md`.
- Mob drops per level are still controlled by `_bannedMobBonusIds`. `speedup` is banned on campaign levels 1–2.

## Reuse / extension notes

- New bonus types: add a `BonusType`, a bar to `PlayerStats.GetBonusBar`, and (if it needs a runtime
  effect) consume its modifier where relevant.
- Bonuses are pure data: a `BonusConfig` is any `Modifier` + a `BonusType` for which bar to drive.
- No automated tests — verify feel in Play mode.

## Rage (melee strength) — `rage`

- `Assets/_Data/Bonuses/rage.asset`: `Type = Strength`, **`MeleeStrengthModifier`** (`Id = StrengthMeleeRage`,
  `Value = 4.5` = melee damage ×4.5 (25 → 112: one strike kills a Slow / SlowRotten, 100 HP), `AttackSpeed = 3` =
  windup and swing clip 3× faster, `RecoveryScale = 0.6` = the recovery shorter still, `Lifetime = 15` — same as the
  shield).
  No follow-VFX yet (`HasEffect = 0`).
- Attack speed: `PlayerSystem` divides `MeleeConfig.Cooldown` and `Delay` by `Utils.GetMeleeAttackSpeed()`, and
  multiplies the cooldown by `Utils.GetMeleeRecoveryScale()` (`MeleeStrengthModifier.RecoveryScale`):
  1.5 s → 0.3 s between strikes, 0.4 s → 0.13 s windup; the 0.87 s swing clip plays in 0.29 s, so it fits the gap; `PlayerAnimationSystem` → `PlayerAnimator.TriggerMelee(speed)` sets the
  `MeleeSpeed` float, the speed multiplier of the `Melee` state in `Player.controller` (default 1; also in
  `PlayerAnimatorControllerBuilder`).
- Consumer: `MeleeSpawnSystem` — strike damage (mobs and breakables) = `MeleeConfig.Damage *
  GetModifier<MeleeStrengthModifier>()` of `RequestMeleeComponent.SourceEntity` (1 without the bonus; mobs never have it).
- Bar: `RageBG` (+ `RageFill`) in `HealthPanel` of `SampleScene`, assigned to `PlayerStats._strengthbar`: icon-shaped
  fill like Speed/Shield, red-orange gradient, to the right of them. If `_strengthbar` is unassigned (other scenes),
  `Awake` clones the shield bar as a fallback (`ValueBar.SetGradient`).
- Icon: `Assets/Sprites/UI/Bonuses/rage.png` (white silhouette, tinted by the bar) — `BonusConfig.Preview` and the
  map-loot prefab `_Prefabs/MapLoot/Rage.prefab`.
- Drops: `Fatman` (3%, like its shield drop); stage loot of the 2nd breather on the ice arena.
- Strike VFX: the player's `melee1` effect is its own prefab `_Prefabs/Effects/PlayerMelee1.prefab` (SwordWaveBlue at
  0.7 scale, matching the −30% range/radius; `Melee1.prefab` stays full-size for `FatmanMelee`). Under Rage,
  `MeleeSpawnSystem` plays `MeleeConfig.RageEffectId` instead — `melee1_rage` = `PlayerMelee1Rage.prefab`
  (SwordWaveRed, same scale).
