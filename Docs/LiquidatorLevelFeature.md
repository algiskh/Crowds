# "Пит-стоп" — the liquidators' level (was "Чистая работа")

Campaign level `Level_Liquidators` between «Перекличка» and «Холодный склад» (it stood before «Мейн-стрит» until «Перекличка» became the first meeting with
the liquidators, `Docs/RollCallLevelFeature.md`); here come the gunner and the sniper (`Docs/LiquidatorFeature.md`).
Built by **Tools ▸ Crowds ▸ Levels ▸ Build Liquidators Level** (`LiquidatorLevelBuilder`); rebuild instead of editing the prefab.

**Goal**: spikes on the road burst a tyre of the motorhome, the spare is already in use. Go round the liquidators' depot, take a wheel off their van, carry it
back past the barriers, hold the yard while Jody fits it, drive off together.

## The ring

−X is up on the screen. Floor x −84…0, z −32…32.

| Part | Where | What |
|---|---|---|
| Yard | x −24…0 | the motorhome (−9, 22) and Jody; road from +X; zombie entrances: the road, two holes in the +X fence, one in each side fence |
| Pit Stop | x −23.4…−17.7, z −3…11 | tyre shop (`LiquidatorLevelBuilder.PitStop.cs`): sign on the roof and on the wall to the road, a giant tyre, two heaps of tyres. Sign: `ArtSource/make_pit_stop_sign.py` |
| Left leg | z −32…−12 | open passage from the yard; the patrol |
| Camp | x −84…−60 | tents, hazmat vans, MRAP; the wheel at (−71.5, 17.5) |
| Right leg | z 12…32 | the road home; boom barriers `liq_camp` (−60, 22), `liq_home` (−22.85, 22; behind it in the line of the fence the chain-link gate `liq_home_fence`, both open in level6) and `liq_road` (−84, 22), where the road leaves the depot |
| Depot | the middle | ring of containers, nobody gets in; burning pit inside |

**The road** (`LiquidatorLevelBuilder.Road.cs`) is a checkpoint: no fence across it, three `RoadBarrier` (8 m boom, stop disc, lamps; `LevelGate` that swings;
people don't pass, bullets do; the post stands on the far side so the raised boom doesn't cross the picture) and twelve `SandbagWall` prefabs beside it (0.95 m high, a cover for both sides).

The lane z 19…25 from the motorhome past the home barrier stays free: the motorhome leaves there. Every cover and car has `LiquidatorCover` spots all round.

**Covers** show whose ground it is, all the size of the old concrete block (0.8 × 1.3 × 3 m, so Ray ducks behind them): in the yard walls of stacked tyres
(`TyreWall`), in the legs and the camp the liquidators' steel transport cases (`SteelCases`: two on one on a pallet, every third a big locker with yellow
bands). One mesh per part of the level. The probe scene keeps its concrete blocks.

## Stages

| Stage | Task | Who |
|---|---|---|
| tutorial | opening scene; reach the left leg | – |
| level1 | clear the patrol | 2 riflemen |
| level2 → level3 | reach the camp, clear it | 2 riflemen + gunner |
| level4 | pick up the wheel by the van (key id `wheel`, `KeyCollectedConditionWrapper`) | – |
| level5 | the camp barrier rises; carry the wheel there, drop it to fight, kill the squad | 2 riflemen + sniper |
| level6 | the home gate and barrier open, carry the wheel to Jody (key `wheel_home`); Jody can be hurt from here on | 27 in portions: 10 Slow, 10 Fast, 5 Toxic, 2 Fatman |
| level7 | dialogue, then hold the yard, cover Jody | 14 Slow + 9 Fast |
| level8 | the last squad, from both legs | 3 riflemen + gunner |
| level9 → level10 | get to the door; the motorhome leaves (5.5 s) → win | – |

Squads are `LiquidatorPost` markers with a stage (`_stage`), the stage until which they are needed (`_until`: on a checkpoint respawn later squads only) and
`_alerted`. Start gun AR + 150 rounds; mobs drop only the AR; no speed bonus, no blood pools.

Balance, measured by the self-check (a player who never hides, 40 % hits, 100 HP; damage per fight): patrol 63, camp 48–115, sniper 87–122, zombies 60–140,
last squad ~115 (227 with a fourth rifleman, so he was removed). Medkits and ammo lie before every fight (`Loot`).

## Carrying the wheel

`CarryLoad` (object `Wheel` under the mission root: places, stages, speed, ambushes) + `CarrySystem` (after `UnarmedSystem`), reusable for another load.

- The wheel is carried by hand all the way, ~62 m from the van to the wheel being changed (`_goal`, placed in `Story`), at 42 % of the speed (`_speed`, ~2.2 m/s).
  It lies by the van from level2 (`_appearStage`), can be taken from level4 (`_takeStage`): glow, arrow and a minimap dot, walking over it picks it up. Handed over only in
  level6 (`_deliverStage`).
- Hints: the objectives of level4–6 (key name / «кнопка огня» on touch), Ray's bark, one line in the message log at the first pick-up and at the first drop.
- In the hands `world.IsCarrying()` → `world.IsUnarmed()` is true too: no fire, melee, reload, grenades; the crosshair stays. The player's own fire, melee or
  grenade press drops it (`RequestDropLoadComponent`, `InputSystem`) and the gun is back at once; auto-fire doesn't. Touch buttons stay on the screen.
- A dropped wheel isn't grabbed underfoot: step ~2 m away and return, or 0.8 s without shots and without a zombie within 8 m or a liquidator within 35 m. It never lands behind a fence.
- Zombies only once both are true: the wheel has been brought behind the camp barrier (`_ambushArea`) and the squad there is dead (level6). Then by the metres carried
  (`_ambushes`, the table in `Spawns`): the first hole of the right leg (`LegGaps`), from 16 m the second, from 31 m the yard. Mobs go for the nearest of Ray and Jody:
  a hole may be used only once he is nearer to it than she is, otherwise they kill her out of his sight. Who is left stays for level7.
- Pose: `PlayerAnimator.SetCarried` (short steps: `PlayerAnimationSystem.CarryStride`, both arms by IK, the flat side of the wheel to the front, so it reads as a wheel from above).
- Checkpoint: up to level5 the wheel lies by the van again, in level6 behind the camp barrier (`_checkpointPlace`). Death drops it.
- No own sounds yet (pick up, fall, roll).

## Scenes in the level

`WheelStory` (level root: references, timings, lines) + `WheelStorySystem` (before `UnarmedSystem`). No separate scene, the game's own models and camera.

1. The motorhome drives in, bursts a tyre, two lines.
2. The camera goes to the closed barrier, closer (`GateZoom`), one line. A liquidator (`WheelStory._lookout`) peers at the road through the gate
   (`Liquidator.Peer`: leans forward, turns the head); he notices the motorhome, turns and runs up the road toward the camp, where the wheel is
   (`Liquidator.SetSprint`: a full-body sprint clip, 6.8 m/s).
   The camera follows him a little (`Phase.Alarm`, 2.8 s); he is switched off once out of the picture. Ray and Jody get out meanwhile, unseen. (The shooting of two soldiers that
   was here is removed: it repeated the scenes of «Перекличка».)
3. Back to Ray and Jody: the plan. ~23 s in all; a press skips a line or hurries a wordless part.

`StorySceneComponent` = a scene is on (`world.IsStoryScene()`): input locked, HUD, crosshair, banner and minimap hidden, liquidators stand still. Not played on a
checkpoint respawn or in the benchmark. The motorhome's body is only a picture; its obstacle and bullet blocker stand fixed at the parking place.
The wheel: from level2 to level9 it is **off** the motorhome (in one frame, out of sight), a red jack with a yellow handle stands under the side, the burst wheel lies
near; the body is lifted a little. Nuts are heard while she works. Why no tyre from the shop fits: Ray and Jody say it in the plan dialogue.
Sounds: `Assets/_Sounds/Level/tyre_burst`, `lug_nuts` are picked up by the next rebuild (S-30, S-31 of `Docs/SoundPlan.html`); till then a shotgun shot and silence.
Jody: stands → from level2 kneels at the hub and works with a lug wrench → after the dialogue of level7 the new wheel slides onto the hub, she tightens its nuts through both
fights → gets up (level9) → drives. She doesn't hide.

**Covering her**: `EscortNpc` on her root with `_placed` (WheelStorySystem places and poses her, EscortSystem only does health, targets, damage and death): in level6 and level7
zombies go for the nearest of her and the player, 300 health, full again at the start of each stage, bar over her head; her death fails the level. The liquidators of level8 don't shoot at her.
Self-check: her least health 100–220 of 300.

**Her work** is one baked clip, `_Animations/Npc/WheelJody_Work.anim` (`LiquidatorLevelBuilder.Jody.cs`: Jody_Kneel + arms by IK on the handle + the back leaning into the stroke; the
wrench under her Animator turns by curves of the same clip). Rebuilt with the level; the build log says how far the fists are off the handle. Pictures:
**Debug ▸ Render Pit Stop Repair** → `Temp/Previews/PitStop_Repair.png`.

Dialogue texts: `_Data/Dialogues/Liquidators_*.asset`, created once and **never overwritten** by a rebuild: edit the assets. Portraits:
**Content ▸ Setup Dialogue Portraits**.

## Check

**Tools ▸ Crowds ▸ Debug ▸ Check Liquidators Level In Play Mode** (also `-executeMethod Crowds.EditorTools.LiquidatorLevelBuilder.CheckGameplay` in batch mode, without
`-quit`): plays the level by itself, respawns once from the checkpoint of level8, drops the wheel when a zombie is within 7 m; stops before the win is recorded; `[Liquidators level check]` lines +
`Logs/LiqLevel_NN_<stage>.png`, `LiqLevel_near_N.png` = the hands on the wheel, `LiqLevel_lookout_NN.png` = the lookout's run, `LiqLevel_ui_NN.png` = with the hints. The build log has the offline navigation check.
