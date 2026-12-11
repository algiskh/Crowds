# Survival level "Night Street" (night Infinite Scroll)

The Infinite Scroll street at night. It plays like Infinite Scroll, but instead of a win it ends in an endless wave of the toughest mobs, so the run always ends in death. The score is how long you survive.

| | |
|---|---|
| Builder | **Tools ▸ Crowds ▸ Levels ▸ Build Night Infinite Scroll** (`Editor/Levels/NightScrollLevelBuilder.cs`) |
| Prefab | `Assets/_Prefabs/Levels/Level_S_NightScroll.prefab`, a copy of `Level_01.prefab` |
| Config | `Assets/_Data/Levels/Configs/Level_NightScroll.asset`, a copy of `Level1.asset` |
| Definition | `Assets/_Data/Levels/Definitions/Survival/NightScroll.asset`, appended to `SurvivalLibrary` |
| Icon | `Assets/Sprites/LevelIcons/NightScroll.png`, generated from the Infinite Scroll logo (violet tint plus a crescent moon) |
| Lighting | `NightLighting` on the LevelRoot (`Assets/_Scripts/NightLighting.cs`) |

The builder is safe to re-run, and you should **re-run it after any change to Level_01 or Level1**:
- the prefab is overwritten with a fresh copy of Level_01 (`File.Copy`, so its guid is kept);
- the config is re-synced with `EditorUtility.CopySerialized`.

Run it after Neon UI ▸ Build Main Menu, because it needs `MenuBackdropProfile.asset` for bloom and vignette, and after Build Suburb Levels, because it needs `Prop_StreetLamp`.

## Night look (as in the main menu)

`NightLighting` applies the menu's `NeonUiBuilder.SetupLighting` values when the level spawns, and restores the previous values when it is destroyed:
- **Directional light:** violet, intensity 0.75 (0.55 in the menu, because the top-down camera sees mostly ground).
- **Ambient:** trilight (sky/equator/ground) via `DynamicGI.UpdateEnvironment`.
- **Fog:** exp², density 0.0125, colour 0x1A1430.
- **Camera:** background is a solid fog colour, post-processing on.
- **Post volume:** a global volume with priority 10 and `MenuBackdropProfile` (bloom, vignette, neutral tonemapping).
- **Player light:** a soft warm point light (range 10) follows the `Player`, so the hero stays readable between the lamps. Set intensity to 0 to turn it off.

**Street lamps.** Every `FloorSector` gets the menu's lamps from `NeonUiBuilder.PlaceLamps`, now `internal`:
- cyan lamps on the far grass strip, pink on the camera-side strip, 4 per sector, kept off the ranch driveways;
- they recycle together with their sector;
- they are visual only: a `NavMeshModifier` with ignoreFromBuild, and no collider.

## Balance

All Infinite Scroll stages up to `level8` are copied unchanged, with the same spawn points, groups, loot and hatches. The winning `finish` stage is replaced by the endless **"night of the dead"** stage `level9`:

| | |
|---|---|
| Timer | 36000 s, hidden, so it never ends |
| Rest | 6 s at the start |
| Inter-spawn cooldown | 0.2 s |
| Loot | dry (`DifficultyStage.NoLootDrops`): no mob drops, no ammo fallback |
| Street spawn points | `CheerZombie` (weight 1, every 4 s), `FatmanStrong` (0.8, 6 s), `GunnerMob` in a helmet (0.8, 5 s) |
| Sewer hatches (toxic points) | `ToxicHelmet` (every 6 s) |

The builder appends these spawn configs to every `SpawnPoint` of the copy, with a preset for `level9` only. A point counts as a toxic point if it already spawns anything with "Toxic" in its id. The existing configs have no `level9` preset, so in that stage only the top mobs spawn. Group spawn points (`GroupSpawnConfig.TryGetCooldown`) are silent in `level9`.

To tune the balance, edit the `StreetMobs`/`HatchMobs` tables and the final stage in `BuildConfig`, then re-run the builder. To keep drops on in the final stage, set `NoLootDrops = false`.

## Campaign order

Infinite Scroll (`LevelDefinition`) is now the **last** campaign level: `CampaignSetup.KnownOrder` and `CampaignLevelLibrary.asset` were changed. Its night twin is in the survival list next to Dinery and Swarms.

## Not verified yet

The level hasn't been built or played yet. Check:
- the brightness from the game camera (sun intensity, player light);
- that the lamps don't block the view;
- that spawning works in `level9` and how quickly the run ends.
