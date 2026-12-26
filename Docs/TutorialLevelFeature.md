# Tutorial: the tunnel, first-encounter hints, campaign order and level logos

The two old tutorial levels ("Учебный тоннель" `Level_Tutorial`, "Учебный полигон" `Level_Tutorial2`) were **deleted on 2026-12-21** with their
builders, configs and icons (git history has them). What the story levels use of them stays in `Editor/Levels/TutorialLevelBuilder.cs`
as helpers: `Quota`, `LootCollected`, `Marker`, `SetupArrow`, the arrow prefabs and the `Tutorial_*` materials.

## First-encounter hints

`ECS/FirstHintSystem.cs` (before `UILogSystem`): one line in the UI log, 9 s, once per player (PlayerPrefs `hint.first.<id>`), on any level.
It does not pause the game and waits while a dialogue or a bark is on. Off in a benchmark.

| Id | When | Text |
|---|---|---|
| `toxic` | a mob whose attack poisons (`DamageModifier` in `MobConfig.AttackModifiers`) within 11 m | Ядовитый! Яд жжёт и после удара — стреляй издалека |
| `shield` | the shield bonus is active | Щит: урон по тебе втрое меньше — прорывайся |
| `rage` | the rage bonus is active | Ярость: удар в разы сильнее! Бей вблизи — {Melee} (touch: Жми кнопку удара) |

A log slot is 410 × 77: two rows, about 60 characters. "Втрое" follows `shield.asset` (0.33). A longer line on the screen: `RequestUILogComponent.Lifetime`.

## Tunnel "Тоннель под шоссе" (Level_00_Tunnel)

The story tutorial that replaced both old ones. Built by **Tools ▸ Crowds ▸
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

## New runtime pieces (reusable)

| Piece | File | Role |
|---|---|---|
| `TutorialArrow` | `Mission/TutorialArrow.cs` | A scene hint visible only during its `_stages`. `Floor` style: a flat orange chevron that swells and nudges forward. Chains pulse one after another (`_phase`). `Marker` style: a big arrow floating above a target, pointing down, bobbing and spinning. The object is simply switched on and off, so hidden arrows cost nothing. The prefabs are saved inactive. |
| Key markers | `MissionSystem.DismissMarkersAt` | When a key is picked up, every `Marker` arrow within 2.5 m of it is dismissed for the rest of the run (`TutorialArrow.Dismiss`, `ApplyStage` won't show it again). Cold Storage's key marker belongs to a stage that goes on after the pickup. |
| Hints that are done | `MissionSystem.OnLootTaken`, `TutorialArrow._target` | A `Marker` within 1 m of a `StageLoot` goes when the first entry of that loot is picked up (the AR of the diner, the SMG of the highway; no setup needed, so **put the thing the marker is about first in the list**). An arrow with a `_target` (`SetupArrow(…, target)`) goes when that `Breakable` is broken: the markers and the `MeleeMark` discs at the tunnel's parcels, each with its own stack. |
| `MissionComponent.Arrows` | `Components.cs`, `EntryPoint.RegisterMissionObjects` | Found together with the gates, keys, zones and stage loot, including inactive objects. `MissionSystem.OnStageStart` calls `ApplyStage(level)` on each arrow. |
| `InputHintFormatter` | `UI/InputHintFormatter.cs` | Replaces `{ActionName}` tokens in the objective text with the current key names. Rebinds are respected. Keyboard and mouse are preferred; if the gamepad was used last, its bindings are shown. Examples: `{Move}` → "WASD", `{Attack}` → "ЛКМ", `{Melee}` → "СКМ (колесо)", `{Reload}` → "R". `MissionSystem` formats the text once per stage, and the "Осталось: N" counter reuses the formatted text. Unknown tokens are left as they are. |
| `LootCollectedCondition` | `SmartConditions/LootCollectedConditionWrapper.cs` | Fulfilled once matching map or stage loot (`_lootType`, optional `_id`) has appeared and none is left. Mob drops are ignored, since they carry a `LifeTimeComponent` and may simply expire. It uses the same latch as `BreakablesCleared`, which covers the frames before the stage loot actually spawns. |

## Campaign order and level logos

`Editor/Levels/CampaignSetup.cs` adds the menu item **Tools ▸ Crowds ▸ Levels ▸ Update Campaign (Order + Icons)**. It also runs at the end of the level builders. It does two things:

- **Order.** Levels are sorted by difficulty using `KnownOrder`: Winter (the intro) → Tunnel → Highway → Diner → Key → Trailer Park → Baseball → Mall → Hockey → Cul-de-sac → Backyards → Cold Storage → Infinite Scroll (the finale). A level is included if it is built or already in the library. Any other library entries follow in their current order.
- **Icons.** `Assets/Sprites/LevelIcons/<DefinitionAssetName>.png` (256², drawn logos) is imported as a single sprite (no mips, uncompressed) and assigned to the matching `LevelDefinition`. Current logos:
  - `LevelDefinition` (Infinite Scroll): a suburban street with an ∞ badge;
  - `Level_Key`: a hazard gate, a red lamp and a golden key;
  - `Level_Hockey`: a rink with crossed sticks;
  - `Level_CulDeSac`: a turnaround with an island tree and a barricade;
  - `Level_Backyards`: yards with a pool, a trampoline and a shed by the gravel alley.
  - `Level_Baseball`: an infield diamond with a bat and ball;
  - `Level_Mall`: rack aisles seen from above with a big shopping cart.

  Survival levels instead use crops of in-game shots: `ArtSource/LevelShots/<Definition>.jpg` → `ArtSource/make_survival_icons.py` → 512² PNG with mipmaps (`CampaignSetup.LoadShotIcon`).

  The logos were drawn by a script outside the project. To replace one, overwrite the PNG and re-run the menu item.
