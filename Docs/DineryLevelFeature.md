# Survival level "Dinery"

The second survival level. It's a huge roadside parking lot with a small chrome diner in the middle. There's no win condition: the difficulty climbs until a final stage that nobody outlasts, and the score is how long you survive.

| | |
|---|---|
| Builder | **Tools ▸ Crowds ▸ Build Dinery Survival Level** (`Editor/Levels/DineryLevelBuilder.cs`, built on `VenueKit` + `KeyLevelBuilder` helpers) |
| Prefab | `Assets/_Prefabs/Levels/Level_S_Dinery.prefab` |
| Config | `Assets/_Data/Levels/Configs/Level_Dinery.asset` |
| Definition | `Assets/_Data/Levels/Definitions/Survival/Dinery.asset`, appended to `SurvivalLibrary` |
| Icon | `Assets/Sprites/LevelIcons/Dinery.png` (256², imported as a sprite by the builder) |

The builder is safe to re-run: assets are rewritten in place and keep their guids. **Run Build Street Vehicles first**, otherwise the lot has no cars. The MobOnly navmesh area must also exist (see `Docs/ArenaLevelsFeature.md`).

## Layout

The lot is x −65…65 by z −50…50. The diner sits at the origin, with its entrance facing +X (toward the camera).

- **Perimeter.** A concrete sound barrier. The far sides (−X/−Z) are 2.4 m high; the camera sides (+X/+Z) are 1.3 m, so they don't hide the player.
- **Spawns (12).** Mobs enter through 10 alley gaps, each 4 m wide: 3 on each long side (x −40/0/40) and 2 on each short side (z ±25). Each gap leads to a dark `VenueKit.MobDoor` vestibule on the MobOnly area, and has yellow keep-clear hatching in front of it. Two more spawns sit just outside the diner doors — kitchen back door (−12.5, −1.2) and front entrance (12.5, 0) — with the gates' mob list (`DineryDoorSpawns.DoorSpawns`). The outer-row light poles in line with the N/S gates (x −40/0/40, z ±38.5) are gone: mobs leaving a gate walked right past them and looked like they spawned from the lamps. **Tools ▸ Crowds ▸ Dinery ▸ Diner Door Spawns** (`DineryDoorSpawns`) patches the built prefab in place (copies a gate's spawn list, deletes the pole bases and the pole triangles from the combined mesh, re-bakes the minimap); the builder does the same on a rebuild.
- **Diner.**
  - About 18 × 10 m: a steel skirt with red stripes, a band of warm windows with chrome mullions, a barrel roof with AC units (condensers on the `Town_Utility` atlas via `UtilityAtlas.Condenser`, material `Diner_ACUnit`: top-discharge: fan on top, plain riveted panels round — see `Docs/MainStreetLevelFeature.md`), a kitchen block at the back (−X) and an entrance vestibule with a red awning and an "OPEN" neon.
  - The neon **"DINERY"** roof sign uses a 5×7 block font made of cubes. It faces +X, so it reads left to right on screen.
  - All the visuals are one combined mesh (`Level_S_Dinery_Diner`). Three solid boxes (body, kitchen, vestibule) carve the navmesh and stop bullets.
  - Around it: a concrete apron with curbs and grass. Behind the kitchen are 2 reinforced `Dumpster` breakables (`DumpsterBuilder.Place`, 1500 HP, valuable loot — see `Docs/MainStreetLevelFeature.md`) and 4 `Crate` breakables. Sound barrier and kitchen are textured (concrete / painted brick, `Docs/LevelSurfacesFeature.md`).
- **Pylon sign** at (−24, 9.5): a tall pole with a lit DINERY box. Only its foot is solid.
- **Parking.**
  - Double bay rows at z ±20.5 and ±38.5 (x −58…58), plus one double row on each side of the diner in the middle band. Bays are 2.7 × 5.4 m.
  - Cross aisles at x −40/−20/0/20/40. Lanes between the rows are about 7 m wide.
  - About 22% of bays hold a parked car (`Sedan_*` / `Pickup_*`, deterministic hash), so most of the lot stays open for running.
  - 6 abandoned cars sit askew in the lanes, plus the mail van and the ice-cream truck. All vehicles are solid (see `Docs/VehiclesFeature.md`).
  - No false passages: `VehicleGapFixer` removes a parked car when two vehicle obstacles leave a gap of 0.15–1.15 m (looks open, but carving + the 0.5 m agent radius shut it). It runs in the builder and as **Tools ▸ Crowds ▸ Fix Dinery Car Gaps** on the existing prefab (+ minimap re-bake).
  - Light poles stand on the row-end islands and at the cross aisles. Their visuals are one combined mesh (`Level_S_Dinery_LightPoles`); each base is a small solid.
- **Paint** (`Level_S_Dinery_Paint`, decal-receiving `GroundPainter`): bay lines, row dividers, lane arrows, the apron, and darker asphalt patches.

## Difficulty: an endless ramp

Stages are timed (`ShowTimer`), with no quotas. Spawning speeds up within each stage (`SpeedMultiplier`), and from level3 on each stage opens with a 5 s rest while its stage loot appears.

| Stage | Starts at | Length | Mobs added | Stage loot |
|---|---|---|---|---|
| level1 | 0:00 | 60 s | Slow, Fast | 9mm + health at the start |
| level2 | 1:00 | 75 s | SlowStrong | — |
| level3 | 2:15 | 90 s | Fatman | Shotgun + 12ga + health at the entrance |
| level4 | 3:45 | 90 s | GunnerBare | AR + ammo at the back door |
| level5 | 5:15 | 90 s | Grenadier, FatmanStrong | 2 grenades, health, shield at the pylon |
| level6 | 6:45 | 90 s | GunnerMob | "last order": ammo, health, grenade, rage at the entrance |
| **level7 — rush hour** | **8:15** | endless | everything, at peak rate | none |

**Rush hour** is what makes the level impossible to finish:
- the timer is 36000 s and hidden, so the stage never ends (the `DifficultySystem` loop back to the first stage never triggers);
- the inter-spawn cooldown is 0.1 s, with the shortest per-point cooldowns;
- it is a **dry stage** (`DifficultyStage.NoLootDrops`, see below): mobs drop nothing and the ammo fallback stops. Ammo and health run out, and the run ends.

There are **no toxic mobs** (Toxic, FastToxic and ToxicHelmet are not in the spawn lists).

Other settings:
- Mob weapon drops are limited to Pistol, SMG, Shotgun and AR. No bonus is banned.
- The spawn window is 12…75 m.
- The ammo fallback is the standard `VenueKit.Config` one, with 8 points.
- The player starts at (15, 0), in front of the entrance.

## `DifficultyStage.NoLootDrops` (new, generic)

When this is set on a stage:
- **Mob drops.** `LootSystem` empties the mob drop table (`LootSystem.IsDryStage`).
- **Ammo fallback.** `AdditionalLootSpawnSystem` doesn't start new fallback requests.

Map, stage and breakable loot are not affected. Any level can use it.

## Survival records

See `Docs/LevelProgressFeature.md` ▸ Survival. The best run per survival level is kept in PlayerPrefs and shown on the level button in the menu. The fail window shows the time survived and whether it set a new record.

## Not verified yet

The level hasn't been built in Unity or run in Play Mode. Check:
- the navmesh through the alley gaps and the MobOnly vestibules;
- the barrel roof and roof sign placement, and that the neon text reads correctly from the game camera;
- performance with about 80 carving car obstacles;
- the balance, especially when the ramp becomes deadly (target: most runs end between 6 and 9 min) and whether rush hour is really unbeatable with melee only.
