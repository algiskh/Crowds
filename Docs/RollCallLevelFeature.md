# Campaign level "Перекличка"

The level after «Комендантский час»: the first signs of the liquidators, the first fight with them, and what is known about curing Jody.
The same downtown by day. Built by **Tools ▸ Crowds ▸ Levels ▸ Build Roll Call Level** (`Editor/Levels/TownLevelBuilder.RollCall.cs`, a
`partial` of `TownLevelBuilder`); rebuild instead of editing the prefab.

| | |
|---|---|
| Prefab | `Assets/_Prefabs/Levels/Level_12_RollCall.prefab` |
| Config / definition | `Assets/_Data/Levels/Configs/Level_RollCall.asset`, `Definitions/Level_RollCall.asset` |
| Campaign | after «Комендантский час», before «Пит-стоп» (`CampaignSetup.KnownOrder`). «Пит-стоп» moved here from its place before «Мейн-стрит»: this level is the first meeting with the liquidators |
| Icon | `TownLevelBuilder.RollCallIcon` (`CampaignShots`, actors of the scenes are posed) |
| Start gun | AR, 120 rounds |

## Layout

−X is up on the screen, +Z is on the right.

| Part | Where | What |
|---|---|---|
| Street | x −58…0, z −12…12 | the wall with five shot soldiers (x −20.6, z −12), three waves; 6 mob doors |
| Gate | x −58 | chain link, opens on level4, closes behind the player |
| Square | x −106…−58, z −26…26 | aid station of the Guard: hazmat tents and van, Humvee, MRAP; 16 planters; 6 mob doors, spawns in the road block |
| Exit | x −113, z 15 | gate in the NBC road block, opens on boss |

## Stages

| Stage | Task | Who |
|---|---|---|
| tutorial | scene 1: the shot soldiers | – |
| level1–level3 | hold the street, 3 quota waves | Slow, Fast, SlowSoldier, SlowStrong, Fatman, gunners, a grenadier |
| level4 | go through the gate | – |
| level5 | scene 2: two liquidators question captain Ross, the doctor, and shoot him | – |
| level6 | the two of the scene, from where they stood | 2 riflemen |
| level7 | the second squad, through the road block | 3 riflemen |
| level8 | go up to the doctor | – |
| level9 | scene 3: what Ross knows about the treatment | – |
| level10 | the shooting drew the block: last quota wave | Fast, SlowSoldier, SlowStrong, Fatman, GunnerMob |
| boss | leave by the west road | – |

Only riflemen here: the gunner and the sniper are introduced in «Пит-стоп».

## The cover: `StreetPlanter`

`Assets/_Prefabs/Props/StreetPlanter.prefab` (`BuildPlanterPrefab`): a concrete street planter with a clipped shrub and flowers, 1.1 × 3.1 m,
1.3 m high. `BulletBlocker` + carving obstacle, one baked mesh. The height is inside `PlayerConfig.Crouch` (0.8…1.5 m), so Ray ducks behind it by
himself and shoots over it. Liquidators use the `LiquidatorCover` spots round it (`LiquidatorProbeBuilder.CoverAround`), which belong to
the level, not to the prefab: a new place for a planter needs both. Sandbags don't stop bullets and are not a cover.

## Scenes on the level

Reusable, no code per level:

- `LevelScenes` (level root): a list of scenes. Each has a stage, the camera focus and zoom, lines there, optional victims / shooters / blood,
  lines after the shots, lines once the camera is back.
- `ECS.LevelSceneSystem` (after `WheelStorySystem`) plays the scene when its stage starts. `StorySceneComponent` hides the HUD and holds the
  liquidators, the input is locked, any "next" key hurries the camera.
- `SceneOverCondition` (`_stage`) ends the stage. **A scene needs a stage of its own**, so the fight after it is a clean checkpoint.
- After a respawn the scenes of earlier stages, and the one of the restored stage, are only shown as over: the victims lie, the blood is there.
- Shooters disappear with their stage; put `LiquidatorPost`s of the next stage on the same places.
- Victims need a controller with the states `idle` and `fall` (`LiquidatorLevelBuilder.Controller` / `Unarmed` / `Questioner`).

Dialogue assets (`_Data/Dialogues/RollCall_*`) are created once and never overwritten: edit the text in the asset, not in the builder.
Speakers `Speaker_Medic` / `Speaker_MedicWounded` (the same man on two sides of the screen) use the soldier's portrait for now.

## Check

**Tools ▸ Crowds ▸ Debug ▸ Check Roll Call Level In Play Mode** (`TownLevelBuilder.RollCall.Check.cs`): plays the level to the end, respawns
once on level6, hides behind a planter on level7. Frames `Logs/RollCall_*.png`, log `[Roll call check]`. The bot can't be killed, so it says
nothing about the balance. In batch mode the frames have no dialogue panel.
