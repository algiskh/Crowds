# "Пит-стоп" — the liquidators' level (was "Чистая работа")

Campaign level `Level_Liquidators` between «Перекличка» and «Холодный склад» (it stood before «Мейн-стрит» until «Перекличка» became the first meeting with
the liquidators, `Docs/RollCallLevelFeature.md`); here come the gunner and the sniper (`Docs/LiquidatorFeature.md`).
Built by **Tools ▸ Crowds ▸ Levels ▸ Build Liquidators Level** (`LiquidatorLevelBuilder`); rebuild instead of editing the prefab.

**Goal**: spikes on the road burst a tyre of the motorhome, the spare is already in use. Go round the liquidators' depot, take a wheel off their van, come
back through the gate, hold the yard while Jody fits it, drive off together.

## The ring

−X is up on the screen. Floor x −84…0, z −32…32.

| Part | Where | What |
|---|---|---|
| Yard | x −24…0 | the motorhome (−9, 22) and Jody; road from +X; zombie entrances: the road, two holes in the +X fence, one in each side fence |
| Pit Stop | x −23.4…−17.7, z −3…11 | tyre shop (`LiquidatorLevelBuilder.PitStop.cs`): sign on the roof and on the wall to the road, a giant tyre, two heaps of tyres, two tyre walls as covers. Sign: `ArtSource/make_pit_stop_sign.py` |
| Left leg | z −32…−12 | open passage from the yard; the patrol |
| Camp | x −84…−60 | tents, hazmat vans, MRAP; the wheel at (−71.5, 17.5) |
| Right leg | z 12…32 | the road home; gate `liq_camp` (−60, 22), gate `liq_home` (−24, 22) |
| Depot | the middle | ring of containers, nobody gets in; burning pit inside |

The lane z 19…25 from the motorhome through the home gate stays free: the motorhome leaves there. Every block and car has `LiquidatorCover` spots all round.

## Stages

| Stage | Task | Who |
|---|---|---|
| tutorial | opening scene; reach the left leg | – |
| level1 | clear the patrol | 2 riflemen |
| level2 → level3 | reach the camp, clear it | 2 riflemen + gunner |
| level4 | take the wheel (`WheelPickup`, key id `wheel`, `KeyCollectedConditionWrapper`) | – |
| level5 | the camp gate opens, break through | 2 riflemen + sniper |
| level6 | the home gate opens, bring the wheel | – |
| level7 | dialogue, then hold the yard | 14 Slow + 9 Fast |
| level8 | the last squad, from both legs | 3 riflemen + gunner |
| level9 → level10 | get to the door; the motorhome leaves (5.5 s) → win | – |

Squads are `LiquidatorPost` markers with a stage (`_stage`), the stage until which they are needed (`_until`: on a checkpoint respawn later squads only) and
`_alerted`. Start gun AR + 150 rounds; mobs drop only the AR; no speed bonus, no blood pools.

Balance, measured by the self-check (a player who never hides, 40 % hits, 100 HP; damage per fight): patrol 63, camp 48–115, sniper 87–122, zombies 60–140,
last squad ~115 (227 with a fourth rifleman, so he was removed). Medkits and ammo lie before every fight (`Loot`).

## Scenes in the level

`WheelStory` (level root: references, timings, lines) + `WheelStorySystem` (before `UnarmedSystem`). No separate scene, the game's own models and camera.

1. The motorhome drives in, bursts a tyre, two lines.
2. The camera goes to the closed gate, closer (`GateZoom`), one line; Ray and Jody get out meanwhile, unseen. (The shooting of two soldiers that
   was here is removed: it repeated the scenes of «Перекличка».)
3. Back to Ray and Jody: the plan. ~20 s in all; a press skips a line or hurries a wordless part.

`StorySceneComponent` = a scene is on (`world.IsStoryScene()`): input locked, HUD, crosshair, banner and minimap hidden, liquidators stand still. Not played on a
checkpoint respawn or in the benchmark. The motorhome's body is only a picture; its obstacle and bullet blocker stand fixed at the parking place.
The wheel: from level2 to level9 it is **off** the motorhome (in one frame, out of sight), a red jack with a yellow handle stands under the side, the burst wheel lies
near; the body is lifted a little. Nuts are heard while she works. Why no tyre from the shop fits: Ray and Jody say it in the plan dialogue.
Sounds: `Assets/_Sounds/Level/tyre_burst`, `lug_nuts` are picked up by the next rebuild (S-30, S-31 of `Docs/SoundPlan.html`); till then a shotgun shot and silence.
Jody: stands → kneels at the wheel (level7) → under the motorhome during the fights → drives. She can't be hurt.

Dialogue texts: `_Data/Dialogues/Liquidators_*.asset`, created once and **never overwritten** by a rebuild: edit the assets. Portraits:
**Content ▸ Setup Dialogue Portraits**.

## Check

**Tools ▸ Crowds ▸ Debug ▸ Check Liquidators Level In Play Mode** (also `-executeMethod Crowds.EditorTools.LiquidatorLevelBuilder.CheckGameplay` in batch mode, without
`-quit`): plays the level by itself, respawns once from the checkpoint of level8, stops before the win is recorded; `[Liquidators level check]` lines +
`Logs/LiqLevel_NN_<stage>.png`. The build log has the offline navigation check.
