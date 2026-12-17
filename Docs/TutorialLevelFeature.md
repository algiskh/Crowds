# Tutorial level "Учебный тоннель" + campaign order and level logos

**Out of the campaign since 2026-12-18**, both tutorials (`CampaignSetup.Retired`): the tunnel and the highway teach the same. The levels stay in the project.

A straight service tunnel. It teaches the basics one lesson at a time: moving, shooting,
ammo, melee, poison and health, the shield (with a weapon pickup and a crowd), and the speed boost.

Hints use the existing UI:
- the objective banner (`DifficultyStage.Objective` → `MissionSystem` → `ObjectiveBanner`);
- the UI log (gate messages, pickup lines).

On top of that, **scene arrows** show where to go.

Build it with **Tools ▸ Crowds ▸ Levels ▸ Build Tutorial Level** (`Editor/Levels/TutorialLevelBuilder.cs`). Re-running is safe: assets are rewritten in place and keep their guids.

| Output | Path |
|---|---|
| Level prefab | `_Prefabs/Levels/Level_00_Tutorial.prefab` (+ floor mesh `Meshes/Level_00_Tutorial_Floor.asset`) |
| Level config | `_Data/Levels/Configs/Level_Tutorial.asset` (rewritten on every run, like the Key level) |
| Menu entry | `_Data/Levels/Definitions/Level_Tutorial.asset`, not in `CampaignLevelLibrary` any more |
| Arrow prefabs | `_Prefabs/Props/TutorialArrow_Floor.prefab`, `TutorialArrow_Marker.prefab` (+ meshes in `_Prefabs/Props/Meshes`) |
| Melee-only crate | `_Data/Breakables/TutorialCrate.asset` (a copy of `Crate`, id `TutorialCrate`, 50 HP, melee only) |
| Conditions | `_Data/SmartConditions/Mission/`: `PlayerInZone_Tut*`, `LootCollected_*`, `BreakablesCleared_TutorialCrate` |
| Materials | `_Materials/Level/Tutorial_*` |

The builder reuses the Key level's kit: walls (`BulletBlocker`), `LevelGate`, sewer hatches, open wall pipes, zones and
`StageLoot`. If the hatch or gate prefab is missing, the builder creates it.

## Layout

The floor top is y = −0.5. The tunnel is 10 m wide (z −5…5) and runs from x = 0 to x = −160, which is **up the
screen**. It is one `FloorSector` in `Sliding` mode. Six gates (`tg1`…`tg6`) split it into rooms. Each gate opens on its
stage and **stays open**: a lagging zombie can always reach the player, so the level can't softlock.

| Room | x | Contents |
|---|---|---|
| S0 | 0…−16 | Start (−3, 0) facing −X. Zone `t_move` in front of `tg1`. |
| S1 | −16…−40 | 3 open wall pipes (spawn points: Slow). Ammo at (−30, 0). |
| S2 | −40…−60 | Melee-only crate at (−50, 0) on a yellow floor plate. |
| S3 | −60…−88 | A collapsed section: two concrete blocks leave a 3 m lane (x −66…−76) over **5 strong toxic hatches** (5 HP / 0.4 s, player only), with hazard bands at both ends. Zone `t_toxic_exit` is past the lane. Medkit at (−83, 0). |
| S4 | −88…−116 | Shield at (−94, 0). Shotgun + 12ga at (−97, 0). 4 wall pipes (Slow / Fast). |
| S5 | −116…−150 | Speed boost at (−121, 0). |
| Exit | −150…−160 | Green exit marker, zone `t_exit`. |

Dressing is visual only and excluded from the bake:
- painted lines: a dashed yellow centre line and white edge lines;
- cable trays on both walls and two service pipes on the north wall;
- caged emissive wall lamps every 7 m;
- hazard stripes under every gate.

## Stage script

| Stage | Objective (banner) | Ends when |
|---|---|---|
| tutorial | "Учебный тоннель. {Move} — ходить, мышь — целиться. Иди по стрелкам к воротам" | The player is in `t_move`. |
| level1 | "Зомби! Наведи прицел и стреляй — {Attack}. Убей всех". Quota: 3 Slow. | `MobsCleared` |
| level2 | "Патроны на исходе — подбери коробку с патронами. Перезарядка — {Reload}" (9mm × 20 appears) | `LootCollected_Ammo` |
| level3 | "Пули этот ящик не берут. Подойди вплотную и ударь — {Melee}" | `BreakablesCleared_TutorialCrate` (drops 9mm × 15) |
| level4 | "Люки впереди ядовиты, обойти их нельзя. Пробеги — не задерживайся" | The player is in `t_toxic_exit`. |
| level5 | "Яд отнял здоровье — подбери аптечку" (Health 50) | `LootCollected_Health` |
| level6 | "Щит на время поглощает урон — подбери его" | `LootCollected_Shield` |
| level7 | "Возьми дробовик и отбейся от толпы, пока держится щит". Quota: 6 Slow + 2 Fast. | `MobsCleared` |
| level8 | "Ускорение — подбери его, впереди забег" | `LootCollected_SpeedUp` |
| level9 | "Беги к выходу! За тобой погоня — черлидерши не отстанут". The chase lasts 12 s, and spawning speeds up ×2 over that time (`SpeedMultiplier` 2, inter-spawn 0.3 s). Fast zombies (1.3 s) and zombie cheerleaders `CheerZombie` (1.8 s) pour out of the 4 S4 pipes behind the player. Two more pipes ahead at x −138 send cheerleaders (3.5 s) across the run. | The player is in `t_exit`. |
| finish | — | Victory. |

Config rules:
- **Start state.** The player starts as usual: Pistol, 10 rounds, reserve `MainHolder.StartAmmo` (0). So after the first fight the magazine really is low, and the ammo lesson makes sense.
- **Mob drops.** Weapons are blocked (`AllowedMobWeaponDrops = ["__none__"]`). Bonuses are blocked (`shield`, `speedup`, `rage`). Ammo and health drops are still allowed.
- **Ammo fallback.** The same as the other levels (`LowAmmoNoneAround`, 10 rounds). There are 6 `AdditionalSpawn` points, in zones `t_s1`, `t_s2`, `t_s4` and `t_s5`.
- **Spawn window.** `_spawnDistance` = (2.5, 40).
- **End of the chase.** level9 has `DifficultyStage.EndOnConditions`: it ends on entering `t_exit`, not after the 12 s of spawning. The exit zones of both tutorials reach from wall to wall.

## New runtime pieces (reusable)

| Piece | File | Role |
|---|---|---|
| `TutorialArrow` | `Mission/TutorialArrow.cs` | A scene hint visible only during its `_stages`. `Floor` style: a flat orange chevron that swells and nudges forward. Chains pulse one after another (`_phase`). `Marker` style: a big arrow floating above a target, pointing down, bobbing and spinning. The object is simply switched on and off, so hidden arrows cost nothing. The prefabs are saved inactive. |
| Key markers | `MissionSystem.DismissMarkersAt` | When a key is picked up, every `Marker` arrow within 2.5 m of it is dismissed for the rest of the run (`TutorialArrow.Dismiss`, `ApplyStage` won't show it again). Cold Storage's key marker belongs to a stage that goes on after the pickup. |
| `MissionComponent.Arrows` | `Components.cs`, `EntryPoint.RegisterMissionObjects` | Found together with the gates, keys, zones and stage loot, including inactive objects. `MissionSystem.OnStageStart` calls `ApplyStage(level)` on each arrow. |
| `InputHintFormatter` | `UI/InputHintFormatter.cs` | Replaces `{ActionName}` tokens in the objective text with the current key names. Rebinds are respected. Keyboard and mouse are preferred; if the gamepad was used last, its bindings are shown. Examples: `{Move}` → "WASD", `{Attack}` → "ЛКМ", `{Melee}` → "СКМ (колесо)", `{Reload}` → "R". `MissionSystem` formats the text once per stage, and the "Осталось: N" counter reuses the formatted text. Unknown tokens are left as they are. |
| `LootCollectedCondition` | `SmartConditions/LootCollectedConditionWrapper.cs` | Fulfilled once matching map or stage loot (`_lootType`, optional `_id`) has appeared and none is left. Mob drops are ignored, since they carry a `LifeTimeComponent` and may simply expire. It uses the same latch as `BreakablesCleared`, which covers the frames before the stage loot actually spawns. |

## Tutorial 2 "Учебный полигон"

The second campaign level teaches what the first one skips: slippery and slowing floors, grenades, toxic zombies and
the Rage bonus. Build it with **Tools ▸ Crowds ▸ Levels ▸ Build Tutorial 2 Level** (`Editor/Levels/Tutorial2LevelBuilder.cs`).
It reuses the first tutorial's kit (`TutorialLevelBuilder` helpers are `internal`: `Quota`, `LootCollected`,
`TunnelGate`, `PipeSpawn`, `Chain`, `Marker`, `BuildDressing(root, xStart, xEnd, gateLines)`).

| Output | Path |
|---|---|
| Level prefab | `_Prefabs/Levels/Level_00b_Tutorial2.prefab` (+ floor / void mask / merged meshes in `Meshes/`) |
| Level config | `_Data/Levels/Configs/Level_Tutorial2.asset` |
| Menu entry | `_Data/Levels/Definitions/Level_Tutorial2.asset`, **second** in the campaign (`CampaignSetup.KnownOrder`) |
| Logo | `Assets/Sprites/LevelIcons/Level_Tutorial2.png` (grenade over a crate barricade and an ice patch) |
| Barricade crate | `_Data/Breakables/TutorialBarricade.asset` (a copy of `Crate`, 30 HP = the grenade's edge damage, explosions only, no loot) |
| Conditions | `PlayerInZone_Tut2*`, `LootCollected_Grenade`, `LootCollected_Rage`, `BreakablesCleared_TutorialBarricade`, `NoGrenades_TutorialBarricade` |

The tunnel is the same 10 m wide, x 0 … −170, gates at −16 / −56 / −84 / −120 / −156.

| Stage | Room | Objective / what happens | Ends when |
|---|---|---|---|
| tutorial | S0 | walk to the gate | in `t2_move` |
| level1 | R1 | an ice patch x −20…−34 (`IceRink` zone, grip 3 like the hockey rink, pale glossy slab); 9mm × 30 behind it | in `t2_ice_exit` |
| level2 | R1 | 5 oil slicks (−25 % speed for everybody) in front of 2 pipes: 3 Fast wade through them | quota + `MobsCleared` |
| level3 | R2 | 3 grenades appear at x −61 | `LootCollected` Grenade |
| level4 | R2 | a barricade of 9 grenade-only crates in two staggered rows at x −76 / −77.3 fills the tunnel; "hold {Throw}, aim, release" | `BreakablesCleared` TutorialBarricade |
| level5 | R3 | AR + 5.56 × 90 + medkit 40 + a grenade; 3 Toxic from two pipes (broken tiles in this room) | quota + `MobsCleared` |
| level6 | R4 | Rage at x −125 | `LootCollected` Bonus `rage` |
| level7 | R4 | 10 Slow from six pipes: melee under Rage (one strike each) | quota + `MobsCleared` |
| level8 | exit | walk out | in `t2_exit` |

**No softlock on the barricade.** `NoGrenadesCondition` (`SmartConditions/NoGrenadesConditionWrapper.cs`): no grenade
in hand, none lying on the map, and a breakable with `_whileBreakableId` still stands. It latches on only after the
player has had a grenade, so nothing drops before the lesson. It is an `AdditionalLoot` entry next to the ammo fallback
→ one grenade at a free `AdditionalSpawn` point.

**Void.** Both tutorials are in `LevelSurfaces.Levels` and `LevelRenderOptimizer.LevelPaths`. The first tutorial's
prefab had been built before the surfaces pass and had no void; it was re-applied with
`LevelSurfaces.ApplyFromCommandLine -surfaceLevel <prefab>` (batch mode, one level only).

## Tunnel "Тоннель под шоссе" (Level_00_Tunnel)

One story level meant to replace both tutorials (they stay in the campaign until it is checked in game). Built by **Tools ▸ Crowds ▸
Levels ▸ Build Tunnel Level** (`TunnelLevelBuilder`; the street in front = `TunnelLevelBuilder.Street.cs`): a night road in front of the
portal (x > 0), then a jammed road tunnel, 156 × 14 m toward −X, the way winds between cars. It comes right after cutscene K1
(`LevelDefinition.CutsceneBefore`, `Docs/CutsceneFeature.md`).

| Stage | Lesson |
|---|---|
| tutorial | Ray's lines (`Tunnel_Arrival`), no gun: from his pickup through the jam to the sheriff's car; ends on taking the pistol |
| level1 | lines `Tunnel_Pistol`, walk into the tunnel (zone `tn_inside`) |
| level2 | the entrance caves in, lines `Tunnel_CaveIn`; walk between the cars (zone `tn_move`) |
| level3 | a Slow eats a road worker in the middle of the road (`FeastPoint`); lines `Tunnel_FirstZombies`: on the second one it gets up and looks at him, after them it attacks, 2 more Slow come out of a service door; after the first shot the bark `Tunnel_FirstShot` (the game goes on) |
| level4 | pick up ammo, reload |
| level5 | parcels block the gap: `TunnelParcels`, melee only; one of the two stacks is enough (`BreakablesClearedCondition._anyOne`) |
| level6 | overturned ice cream truck: ice, 4 Fast |
| level7 | overturned pickup: oil + grenades, 10 Slow |
| level8 | blackout with a scream (`TunnelLights._blackoutSound`, `tunnel_scream.ogg`, `_blackoutSoundDelay` 1.2 s, as the lamps die), 2.7 s later a horde from behind, shotgun + speed boost; ends on reaching `tn_exit` (`EndOnConditions`) |

Reusable pieces made for it:

- **Unarmed start**: `LevelConfig.StartUnarmed` → `UnarmedComponent`, `UnarmedSystem` (walking pace, no shooting / melee / grenades, no
  weapon panel, only the moving stick on touch; `world.IsUnarmed()`). The first gun picked up ends it, with a full magazine
  (`CollisionSystem`). A respawn at a checkpoint is always armed.
- **Lines at a stage start**: `DifficultyStage.Dialogue` + `DialogueDelay`, started by `MissionSystem` once the loading curtain is gone.
  `Tunnel_*` in `_Data/Dialogues` are made once and never overwritten.
- **`FeastPoint`** + `ECS/FeastSystem`: the zombie is an ordinary Slow created at level2 (or level3 after a respawn), counted by
  MobsCleared. It eats until line `_wakeLine` of the stage's dialogue, a hit, or the player within 2.5 m; disturbed before the dialogue, the lines
  are skipped (`Spoiled`). While it eats and rises it is drawn with the skinned body (cross-fade; VAT clips snap), then goes back to VAT.
  Auto-aim ignores it until it attacks. The worker is a static mesh baked from the last frame of the death clip (`FallenBody`).
- **Cars** (`Dress`, by the car's x): hazard lights, 7 of them with a running engine, shattered windscreens — `CarDressing`, `Docs/VehiclesFeature.md`.
- **`TunnelCollapse`**: slabs fall and a carving block closes the road at its stage, with dust, sound and a shake; after a respawn at a
  later checkpoint it already lies there.
- **`OutdoorLight`**: blends `NightLighting` between the street and the tunnel by the player's position and fades the portal's roof.
- Signs and the rumble: `ArtSource/make_tunnel_media.py`. The town is spelled MAPPLEBERRY on them.

- **Separate touch text**: `DifficultyStage.ObjectiveTouch`, picked by `MissionSystem` while the on-screen controls are used; empty = `Objective`.
- **No fences, cones or barricades**: nobody had the time to put them up. The player can run ahead of the lessons (only the parcels block
  the way); the stages still end in order and the markers show where to go.
- **Blood** (`BuildBlood`): stains of `Sprites/Blood.png` on the asphalt and the far wall, quads in one mesh (no projectors).
- **Light straight from above** (`NightLighting._sunOverhead`): shadows stay under the feet; on the street the scene's direction comes back.
- **`TunnelLights`**: lamps blink, go out with a flicker at level8 and dim the level through `NightLighting.SetBrightness`.
- Pile-ups: cars must touch or leave at least 1.15 m, otherwise `VehicleGapFixer` removes one.
- Checked in Play by a script (2026-12-14: street, cave-in, checkpoint respawn, every stage starts, win → next level), not by hand and not
  on a device since the street was added. The script stood still at level3 and died with 10 rounds spent on 3 Slow. Frame rate preset: `Tools/Android/bench/status_tunnel.txt`.

## Campaign order and level logos

`Editor/Levels/CampaignSetup.cs` adds the menu item **Tools ▸ Crowds ▸ Levels ▸ Update Campaign (Order + Icons)**. It also runs at the end of the tutorial and suburb-level builders. It does two things:

- **Order.** Levels are sorted by difficulty using `KnownOrder`: Winter (the intro) → Tunnel → Highway → Diner → Key → Trailer Park → Baseball → Mall → Hockey → Cul-de-sac → Backyards → Cold Storage → Infinite Scroll (the finale). A level is included if it is built or already in the library. Any other library entries follow in their current order.
- **Icons.** `Assets/Sprites/LevelIcons/<DefinitionAssetName>.png` (256², drawn logos) is imported as a single sprite (no mips, uncompressed) and assigned to the matching `LevelDefinition`. Current logos:
  - `Level_Tutorial`: a tunnel with orange chevrons and a hazard gate;
  - `LevelDefinition` (Infinite Scroll): a suburban street with an ∞ badge;
  - `Level_Key`: a hazard gate, a red lamp and a golden key;
  - `Level_Hockey`: a rink with crossed sticks;
  - `Level_CulDeSac`: a turnaround with an island tree and a barricade;
  - `Level_Backyards`: yards with a pool, a trampoline and a shed by the gravel alley.
  - `Level_Baseball`: an infield diamond with a bat and ball;
  - `Level_Mall`: rack aisles seen from above with a big shopping cart.

  Survival levels instead use crops of in-game shots: `ArtSource/LevelShots/<Definition>.jpg` → `ArtSource/make_survival_icons.py` → 512² PNG with mipmaps (`CampaignSetup.LoadShotIcon`).

  The logos were drawn by a script outside the project. To replace one, overwrite the PNG and re-run the menu item.

## Not verified yet

- The level has not been built in Unity or run in Play Mode yet. Check:
  - the navmesh (the lane between the concrete blocks, the pipes);
  - that the arrows show and hide per stage, and that the marker arrows hover above the loot icons;
  - the poison amount in the lane: about 20–25 HP at a run. To tune it, change `stench.Value` / `Interval` in the builder;
  - the pace of the final run.
- Key names come from the "Player" action map. A gamepad shows its own names (for example "Right Trigger") through `InputControlPath`.
