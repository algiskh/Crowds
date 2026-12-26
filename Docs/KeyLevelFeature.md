# Key Level ("Запертая дверь") and Mission Objects — Reference

This is the campaign level right after «Закусочная» (cutscene K2 plays before it): the sewage plant on the way to the trailer park. Layout after `Assets/REFs/Layouts/LEVEL_KEY.png`. It has three platforms linked by gates, wave fights, a key, and an exit. The level sits on a small reusable "mission" layer on top of difficulty stages: gates, keys, zones, stage loot and objective text. Other scripted levels can reuse the same layer.

## Building

Run **Tools ▸ Crowds ▸ Levels ▸ Build Key Level** (`Editor/Levels/KeyLevelBuilder.cs`). Re-running it rewrites everything in place and keeps the guids. Materials are created once.

| Output | Path |
|---|---|
| Level prefab | `_Prefabs/Levels/Level_02_Key.prefab` (+ floor mesh `_Prefabs/Levels/Meshes/Level_02_Key_Floor.asset`) |
| Level config | `_Data/Levels/Configs/Level_Key.asset` |
| Menu entry | `_Data/Levels/Definitions/Level_Key.asset`, placed by `CampaignSetup` in `CampaignLevelLibrary` |
| Props | `_Prefabs/Props/SewerHatch.prefab`, `KeyPickup.prefab`, `LevelGate.prefab`, `OilSlick.prefab` |
| Wall-hit effect | `_Prefabs/Effects/WallSpark.prefab`, registered in `Resources/FxHolder.asset` as `wall_spark` |
| Stage conditions | `_Data/SmartConditions/Mission/` (`MobsCleared`, `PlayerInZone_P2`, `PlayerInZone_Exit`, `GateOpened_G23`, `LowAmmoNoneAround`) |
| Materials | `_Materials/Level/` |

Hand edits to the level prefab are lost on re-run. To change the layout, edit the builder, or stop using it and edit the prefab by hand.

## Layout

Floor top is at y = -0.5. The whole floor is one `FloorSector` with `SectorMode.Sliding`. The floor renderer uses `renderingLayerMask = 5` (default + rendering layer 2). The Decal Projector prefab has `DecalLayerMask = 4`, so URP decals (blood, scorch) draw only on renderers that have bit 2 set. With the default mask of 1, the floor got no decals. Level_01 floors also use 5. Walls and props keep 1, so they get no decals.

| Area | Bounds (x, z) | Contents |
|---|---|---|
| P1 (east) | x 14…42, z −12…12 | Start point (38, 0), facing west. 5 open wall pipes, each with a spawn point in front: north wall at x = 26 and 36, south wall at x = 22 and 34, east wall at z = −7. The control room in the north-west corner (x 14…20.5, z 6…12). |
| P2 (west, long hall) | x −30…14, z −12…12 | All 6 sewer hatches, mirror-symmetric about x = −8 and z = 0: (−20, ±6.5), (−8, ±8), (4, ±6.5). 5 crates on the west side. The key at (−8, 2.5). |
| P3 (north of P2's west half) | x −30…−4, z 12…38 | 5 open wall pipes with spawn points: west and east walls at z = 20 and 31, north wall at x = −26. 3 oil slicks at (−24, 27), (−10, 23.5) and (−14, 32.5). |
| Exit corridor | x −20…−14, z 38…48 | Exit zone at (−17, 45) with a green floor marker. |

Gates:
- `gctl` is the control-room door at (17.4, 6): opens at level3, shuts once the player is in zone `p2`.
- `g12` sits in the P1/P2 wall at x = 14. It opens at level4 and **shuts behind the player** once they are in zone `p2` and at least 4 m from it.
- `g23` sits in the P2/P3 wall at (−17, 12) and needs the key. It shuts behind the player once they are in zone `p3`.
- `g3n` sits in the P3 north wall at (−17, 38).

Zones: `p1`, `p2`, `p3` (each platform, inset about 1 m from the walls) `exit` and `control` (the control room).

Walls are 2.2 m high and use the Default layer. They have no colliders: the navmesh bake cuts them out, and the player's `NavMeshAgent` keeps the player on the navmesh. Every wall and every gate door carries a `BulletBlocker`, so **bullets of both teams stop on walls and closed gates**. Each hit plays `wall_spark`: the Epic Toon FX `SparkExplosion`, scaled to 0.35. The ETFX systems use Hierarchy scaling, so size, speed and spread shrink together.

**Heating decor (P1 + P2).** The outer walls of P1 and P2 form one rectangle, and the heating runs inside it along three of them (none on the north wall: the service door and the key gate are there):
- Two lines: supply (rusty red, 1.55 m high) and return (steel, 1.1 m high).
- From the boiler over the entrance door (risers and a bridge), along the south wall through the P1/P2 wall, up the west wall and into it at z = 9; collars where they enter a wall.
- It is kept simple: plain runs and elbows, with no flanges, brackets or radiators.
- One valve on the supply line near the boiler.
- A boiler on the P1 east wall at (40.85, 5), with a flue. The pipes start in it.

The `Heating` root has a `NavMeshModifier` set to Ignore From Build. The boiler sits under `Props` with no modifier, so the bake cuts it out and agents walk around it. Pipes have no colliders and don't block bullets.

**Doors (`KeyLevelBuilder.Doors.cs`), scenery only.** Closed doors mark the way in (no sign; the P1 east wall at (42, 0); the heating pipes
bridge over it) and the way out (EXIT sign, the end of the exit corridor, (−17, 48)); signs `Assets/Textures/Door_Signs.png`, drawn by `ArtSource/make_sign_textures.py`. The
green service door of Main Street (`Town_Doors`) is in the north wall of P1 at x = 23, between the control room and the first open pipe: Jody's way to the exit.

**CCTV.** `CctvCamera.prefab` × 8, small, on wall brackets 1.85 m above the floor, only on the faces the game camera sees: both sides of `g12`, `g23`, `g3n`, near the entrance and the exit. The prefab's root lies on the wall, +Z away from it. `CctvSystem` (after `MissionSystem`) turns the heads after the
player, the lamp is red from level4, when Jody sits down at the screens.

**Open wall pipes (P1, P3).** Each is a 1 m drain pipe sticking 0.8 m out of the wall at floor level: a shell, a lip, a black mouth, and a slimy puddle in front. The pipes are solid in the bake, so agents walk around them. A spawn point sits 2.4 m from the wall centre line, in front of each mouth. These are the only spawn points on P1 and P3.

**Oil slicks (P3).** Prefab `_Prefabs/Props/OilSlick.prefab`. Anyone standing on a slick, the player or a mob, moves 25% slower.
- `OilSlick` (`OilSlick.cs`, `[ExecuteAlways]`) is a `ModifierZone` subclass (see `Docs/HockeyLevelFeature.md`). It builds an irregular black blob mesh on enable. The radius wobbles around `_radius` by seeded harmonics (`_irregularity`, `_seed`), and `Contains()` uses the same function, so the slow zone matches the visible shape. Its zone modifier is a `SpeedModifier` (id `SpeedOilSlick`, 0.75) with `_linger` 0.25 s.
- `ModifierZoneSystem` (registered right before `ModifiersSystem`) gives the modifier to the player or mob standing on a slick. It refreshes the modifier every frame instead of stacking new ones, and `ModifiersSystem` removes it after the linger time. `MoveSystem` and `PlayerMovementSystem` apply it through `GetModifier<SpeedModifier>`.
- The slick mesh is regenerated at runtime and isn't saved as an asset. The renderer keeps rendering layer 1, so decals don't draw over the oil.

## Stage script (`Level_Key.asset`)

| Stage | What happens | Ends when |
|---|---|---|
| level1 | Arrival dialogue (also why Jody left the shotgun behind: the recoil). P1 wave 1/2 while Jody works at the lock: Slow + Fast (a third of the slow ones are `SlowRotten`). 30 s. | All mobs are dead (`MobsCleared`). |
| level2 | P1 wave 2/2, denser, 40 s. Ammo, health and a grenade appear. | All mobs are dead. |
| level3 | The control room opens, Jody walks in. | The player came in and the briefing dialogue is over (`EscortBriefed`). |
| level4 | Breather: gate `g12` opens. On P2: SMG, 12ga and 9mm ammo, health. | At least 10 s **and** the player is on P2. `g12` shuts behind them. |
| level5 | P2 wave 1/2: Toxic + mold blobs (Jody's "slugs"; a bark when the first one is 11 m away), 35 s. | All mobs are dead. |
| level6 | P2 wave 2/2: FastToxic + mold blobs, 45 s. | All mobs are dead. |
| level7 | The key and reward loot appear, Jody speaks over the loudspeaker. | Gate `g23` is open. |
| level8 | P3 wave 1/2: Fast + Fatman. `g23` shuts once the player is on P3. | All mobs are dead. |
| level9 | P3 final wave: Fast + Fatman + ToxicHelmet. | All mobs are dead. |
| level10 | **Boss** «Большой засор» (`MoldBlobBoss`) surfaces from one of the oil slicks and spills toxic zombies; Ray: «Не зря просят не смывать всякий шлак в унитаз» (bark, `Key_Boss.asset`). Extra loot on P3. | The boss and everything it spilled are dead. |
| level11 | Gate `g3n` opens, Jody waits in the exit corridor. | The player is in the `exit` zone. |
| finish | — | Victory (`DifficultySystem`). |

Other rules:
- **Mob weapon drops.** `LevelConfig.AllowedMobWeaponDrops = [Rifle, SMG]`. Other weapons in mob loot tables roll as "no loot". The SMG on P2 is scripted loot.
- **Start weapon.** The Shotgun with 24 rounds, straight from the diner (`LevelConfig._startGun`).
- **Spawn points.** Each point only has presets for its own platform's stages. On P1 and P3, zombies come out of the open wall pipes. On P2, they climb out of the sewer hatches. The P2 cooldown is 5.5 s per hatch.
- **Spawn distance.** `LevelConfig.SpawnDistance` = 7…45 m. The default window is based on sector size and is too coarse for an arena.
- **Ammo fallback**, the same mechanism as the endless level: `AdditionalLoot` with the condition `LowAmmoNoneAround` (`NoAmmoAroundCondition`, `_sameCaliberOnly = true`, `_lowAmmoThreshold = 3`). When the current weapon's magazine + reserve is 3 or less and no ammo of that caliber lies on the map, 10 rounds of the current caliber drop at an `AdditionalSpawn`-tagged point. There are 2 points per platform (`AmmoFallbackPoints`). `AdditionalLootSpawnSystem` picks a free point inside the player's zone.

## Jody (escort NPC, reusable)

**Zombies at her.** `EscortAttackSystem` (after `CorpseEatingSystem`, before `MoveSystem`): a mob that has reached her while she is a target stops, faces her and hits her standing (Slow, Fast: the arm swings of `MobSwingSystem`) or bites (toxic ones: `Eat`, or Idle, which is their biting clip). It lets go when the player is closer. Visual and movement only, the damage is still `EscortSystem.Contacts`. Melee and ranged mobs, ticks and blobs are left alone.

`EscortNpc` (view + settings, on `_Prefabs/Npc/JodyEscort.prefab`, **Tools ▸ Crowds ▸ Content ▸ Build Jody Escort**) and `EscortSystem` (after `AllySystem`); the level part is `KeyLevelBuilder.Jody.cs`. Start the level alone: **Levels ▸ Play Key Level**.

A level that places and poses her itself sets `_placed` (Pit Stop, `Docs/LiquidatorLevelFeature.md`): then only health, targets and death work, from `_guardStage` until `_enterStage`.

| State | What she does |
|---|---|
| Working | At the lock, 300 HP, a target for mobs (`ZombieTargetComponent`); healed at every new stage |
| Entering | From `_enterStage` (level3): walks to `_waitSpot`, no longer a target |
| Talking | The player is in zone `control`: the `_briefing` dialogue |
| Waiting | At the desk; from `_exitStage` (level11) she stands at `_exitSpot` |
| Dead | The level is lost, the fail window says «ДЖОДИ ПОГИБЛА» (`FailWindow.Show(title)`) |

Dialogues: `_Data/Dialogues/Key_*.asset`. The builder creates them once and never overwrites them: edit the assets. Walls of the room are glass above 1 m; they stop bullets at full height.

## Mission layer (reusable)

| Piece | File | Role |
|---|---|---|
| `DifficultyStage.SpawnOnlyWhileTimer` | `LevelConfig.cs` | Wave mode. Spawning happens only while the stage timer runs (`IsSpawning`). After that, the stage waits for its `EndConditions`. Used by `SpawnPointSystem` and `GroupSpawnSystem`. |
| `DifficultyStage.Objective` | `LevelConfig.cs` | Text for the objective banner. |
| `LevelConfig._spawnDistance` / `_allowedMobWeaponDrops` | `LevelConfig.cs` | Spawn ring override, and the mob weapon-drop whitelist (filtered in `LootSystem`). |
| `LevelRoot._playerStart` | `LevelRoot.cs` | Player start pose. The camera keeps its offset (`EntryPoint.PlacePlayerAtLevelStart`). |
| `LevelGate` | `Mission/LevelGate.cs` | Door with a carving `NavMeshObstacle`. While closed, it blocks both the player and mobs. Opening modes: `OnStage` (at the start of a stage), `WithKey` (the player is within `KeyOpenRadius` and holds `RequiredKey`), or `Manual`. When it opens, the panel sinks into the floor (or swings up, `_swingAngles`, boom barrier; or folds into the walls, `_foldLeaves`, the tunnel's chain-link fence; or rolls away through a list of poses, `_rollPath`, with a fire that flares up, `_flare`: the burning car of the highway, whose obstacle goes only once it is out of the way) and the obstacle switches off. **Re-closing:** `CloseWhenPlayerInZone` (+ `CloseMinDistance`, `CloseMessage`). Once the player is in that zone and far enough from the gate, `Close()` turns the obstacle back on at once and raises the panel. The gate stays shut for good (`IsSealed`; it never reopens). The prefab root has a `NavMeshModifier` with Ignore From Build. A red lamp is shown on key gates. |
| `BulletBlocker` | `BulletBlocker.cs` | Box (local space; the defaults fit a scaled unit cube) that stops bullets of both teams. It needs no collider or layer. `BulletOverlapSystem` tests each bullet's per-frame path segment against every active blocker. On a hit, the bullet is disposed at the hit point, and the optional `ImpactEffectId` effect plays there. A static registry is kept by `OnEnable`/`OnDisable`, so a hidden gate panel stops blocking. |
| `LevelKeyPickup` | `Mission/LevelKeyPickup.cs` | Starts inactive. Appears on `AppearOnStage`, then spins and bobs. Picked up by proximity, which adds its id to `MissionComponent.CollectedKeys`. |
| `LevelZone` | `Mission/LevelZone.cs` | Named XZ box. Used by `PlayerInZoneCondition` and by gate re-closing, and makes the ammo fallback platform-aware. |
| `StageLoot` | `Mission/StageLoot.cs` | Loot spawned once at the start of a stage (`RequestLootSpawn`, Source = MapLoot, so it never despawns). |
| `MissionComponent` | `Components.cs` | Singleton holding the lists above plus `CollectedKeys` and `OpenedGates`. `OpenedGates` keeps a gate even after it re-closes. Filled by `EntryPoint.RegisterMissionObjects`, including inactive objects. It isn't created if the level has no mission objects. |
| `MissionSystem` | `ECS/MissionSystem.cs` | Runs after `LevelEventSystem`. Reacts to stage changes (opens gates, shows keys, spawns loot, sets the objective). Every frame it handles key pickup, key gates and gate re-closing. In wave mode, once spawning stops, it adds "Осталось: N" to the banner. `MissionSystem.IsInZone` is a public helper. |
| `TutorialArrow` / `InputHintFormatter` / `LootCollectedCondition` | see `Docs/TutorialLevelFeature.md` | Stage-bound scene hint arrows (`MissionComponent.Arrows`), `{Action}` key tokens in `Objective`, "loot picked up" stage condition. |
| `ObjectiveBanner` | `UI/ObjectiveBanner.cs` | Runtime top banner (UniText, 1100×96 pill). The text wraps and auto-sizes from 32 down to 16, so long objectives fit. The font is borrowed from the scene. Canvas `sortingOrder` is 450. |
| `MobsClearedCondition` / `GateOpenedCondition` / `PlayerInZoneCondition` | `SmartConditions/*ConditionWrapper.cs` | Stage end conditions. `MobsCleared` counts alive mobs plus pending spawn requests (`_maxAlive`, default 0). `PlayerInZone` latches once the zone is reached. |
| `NoAmmoAroundCondition` options | `SmartConditions/NoAmmoAroundConditionWrapper.cs` | `_sameCaliberOnly` makes only ammo loot of the current caliber (or `None`) count as "ammo around". With `_lowAmmoThreshold` > 0, the condition triggers on magazine + reserve ≤ threshold. The defaults keep the endless level's original rule. |
| Zone-aware fallback points | `ECS/AdditionalLootSpawnSystem.cs` | If a `MissionComponent` with zones exists and the player stands in a zone that holds `AdditionalSpawn` points, only that zone's free points are used. If none of them is free, the system waits. Outside such zones, it uses the free point nearest the player. Levels without mission zones keep the old "first free point" rule. |

## Props

- **SewerHatch.** An iron lid with a grate, a rim, and the Toxic zombie's green fog (`FogCalmGrey` from `ToxicMob.prefab`, copied with its overrides). It carries a `SewerHatch` ModifierZone: standing on the lid gives the player light poison (1 HP / 0.5 s), while mobs are immune. See `Docs/SewerHatchFeature.md`. `NavMeshModifier` Ignore From Build keeps it out of the bake.
- **KeyPickup.** A big flat golden key that reads well from the top-down camera, plus a floor glow and a point light.
- **LevelGate.** A 5 m steel panel with hazard stripes and a carving obstacle measuring 5.4 × 1.4. The door carries a `BulletBlocker`.
- **Crates on the level.** These are `Crate.prefab` instances with an added `NavMeshModifier` set to Ignore From Build. Without it, a crate placed before the bake would leave a permanent hole in the navmesh after it breaks.

## Not verified / limits

- Run in Play Mode by a script that teleports the player and kills the mobs (2026-12-18): all stages, dialogues, gates, the key, Jody's death. Not played by hand: balance, Jody's health, the respawn from a checkpoint.
- The boss stage ran in Play Mode by itself (**Debug ▸ Check Blob Boss In Play Mode**, 2026-12-20). Its balance (3500 HP) was not played by hand.
- Wave sizes come from paper math and need tuning after a playtest. Spawn cooldowns are in the builder (`p1Waves` / `p2Waves` / `p3Waves`). The fallback ammo amount is `FallbackAmmoCount` (10).
- Grenades and explosions ignore walls.
- If a mob stands in a doorway when its gate re-closes, the carving obstacle can push it off the navmesh. In this script the gates close only after the waves of that platform are cleared.
