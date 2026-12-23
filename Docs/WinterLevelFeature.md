# Winter level ("Зимняя дорога")

`Level_11_Winter`, built by **Tools ▸ Crowds ▸ Levels ▸ Build Winter Level** (`WinterLevelBuilder`, safe to re-run). A snow
field at dusk, falling snow and a wrecked MRAP under snow with its headlights on. It is the **story intro**: the first launch
of the game starts it before the menu. First row of the campaign list; play it with
**Tools ▸ Crowds ▸ Levels ▸ Play Winter Level** (enters Play mode without the menu).

## The intro (`IntroLevel` on the level root + `ECS/IntroSystem`)

`IntroPhase`: **FlyIn** (camera from above out of a thick haze: `IntroEndScreen`'s veil + `Blizzard.Set(haze)`; controls locked; the HUD and the objective banner are hidden here and in the
cutscene) → **Approach** (no gun: `world.IsUnarmed()` blocks fire / melee / grenades / aiming, walking speed, floor arrows)
→ **Talk** (the dialogue `_Data/Dialogues/Intro`, `Docs/DialogueFeature.md`; the camera stays) → **Lookout** (one soldier's
second idle, `AllySoldier.SetIdleVariant`) → **Fight** (AR, `AmmoInventoryComponent.Infinite`, the soldiers join, the horde
starts) → **Ending** (death: `FailSequenceSystem` stands aside, soldiers still alive lose all their HP in `_allyDeathTime` 3 s, the second a bit later, the camera comes a little closer to the body (`_pushInTime`, `_pushIn`), then eases away up into the snow under
`IntroEndScreen`'s white veil and the story goes straight on: the level counts as completed, `GameSession.AdvanceCampaign`,
`LevelLauncher.Load(replayCutscene: true)` = cutscene K1, then the tunnel).

- **Always lost, in well under a minute** (about 30 s in an automated run): stages of 14 s + 14 s + endless with denser and denser spawns
  (`WinterLevelBuilder`), and from 22 s the player freezes (slower over 16 s, then 8 HP/s). No loot, no perk cards, no blood pools.
  All timings: `IntroLevel` (defaults in code, the builder doesn't override them).
- **Blizzard** (`Blizzard` + `Snowfall.SetStorm` + ground drift quad `Crowds/Snow Drift`, full screen, so kept cheap: noise from a texture made by `Blizzard`): over `_stormTime` (40 s) more and
  faster flakes, wind streaks over the snow, thicker and lighter fog.
- **Sound** (`StormAudio` next to `Blizzard`, clips from `ArtSource/make_winter_sounds.py` → `Assets/_Sounds/Winter`): the
  wind loop all the time, louder with the storm; a muffled `inhuman_roar` after the dialogue and, `IntroLevel._roarLead` 1.3 s later, `snowstorm_turn` as the soldier looks round (Lookout);
  `human_cry` 0.9 s after the player's death (`StormAudio._cryDelay`), while the soldiers fall (fades into the storm by itself, the fade is baked by the script to fit `_flyOutDelay`);
  `reload_voice_1/2`: each soldier calls out his reloads in his own voice (`AllySoldier._reloadVoice`, set per instance);
  `snowstorm_gust` in the fight (`IntroLevel._gustTimes`: 8 and 20 s) and when the camera leaves. At that moment `StormAudio.MuteScene` fades out every
  other sound in 2 s (`AudioListener.volume`, which the storm's sources ignore; back to 1 when the level is unloaded).
- **Mobs** (**Tools ▸ Crowds ▸ Content ▸ Build Intro Mobs**, `IntroMobsBuilder`): `ZombieSoldier` (SoldierUCP body, zombie
  texture, Fast stats, 120 HP) and `NbcZombie` (FastToxic's hazmat visual without gas or poison), 3 : 1, ×1.2
  and ×1.1 in size (`MobConfig` scale). Plus `SlowSoldier` for any other level (not in any spawn list yet): the same soldier
  with the Slow gait, SlowStrong's stats and loot, 230 HP.
- **Eating the fallen** (`ECS/CorpseEatingSystem`, any level): a mob within 1 m of the dead player or a dead allied soldier
  stops and plays `AnimationType.Eat` (Toxic's "Zombie Biting" take). Only mobs whose view has the clip: Slow / SlowStrong, these two and
  FastToxic. The dead player's NavMeshAgent is switched off, so the body isn't pushed; mobs that can't reach the body through
  the crowd stand idle. Dead players no longer take contact hits.
- **First launch**: `LevelLibrary.Intro` (campaign library, set by the level builder) is started by the preloader without loading the menu
  (`Docs/LoadingScreenFeature.md` ▸ Preloader; by `MainMenuController` when Play mode starts from `MainMenu`) while `IntroLevel.Seen` (PlayerPrefs `intro.v1.seen`) is unset. Delete the key to see it again. The menu's Play button skips it once any campaign level is completed.
- **Names**: Рэй (the player), Дойл (sergeant), Пит (private); Ray speaks here as `Speaker_HeroWinter` (portrait in
  the uniform), in the tunnel as `Speaker_Hero`.

## What's in it

- **Ground**: one 120 × 120 m `FloorSector` (`Snow_Ground`: `Assets/Textures/Snow.jpg`, made from `Assets/REFs/Textures/snow.jpg` by
  `py ArtSource/make_level_textures.py snow`), continued 80 m further by `FarField` (visual only) into the fog; `SnowSwells` —
  low visual mounds. Footsteps: materials with "snow" in the name → `Snow` in `FootstepSurfaces.Classify`
  (own steps for the player, the nearest zombies and the crowd: `Docs/FootstepsFeature.md`).
- **`Mrap_Snow.prefab`** (`_Prefabs/Vehicles`): the nested `Mrap_Wreck`, sunk and tilted, plus
  - `Snow` — one mesh: lumpy pads on the roof, the hood and against the windshield + caps on every small upward face of the
    wreck (`SnowMesh.Caps` finds them in the mesh, so it follows a remodelled MRAP; the pads use the roof/hood constants);
  - `Drifts` — mounds round the hull; `Headlight_L/R` — lens, `Beam` cone (`Crowds/Light Beam`), spot light (no shadows).
  - Everything but the wreck is ignored by the navmesh (`NavMeshModifier` on the root); the wreck's obstacle cuts it.
- **Dusk**: `NightLighting` on the level root with brighter, blue values (`WinterLevelBuilder.Dusk`).

## Footprints (reusable)

`SnowPrints` on an empty object with the `Crowds/Snow Print` material (`Snow_Print`); `SnowPrintSystem` adds a print every
0.75 m walked by the player, the allies and the mobs within 26 m, where the baked `FootstepSurfaceMap` says Snow (its height
too). Not `DecalSystem`: a projector per print is far too dear. All prints are **one mesh, one draw call**, a ring of 1400
(half on phones): a new print uploads 4 vertices, the fading (28 s, or the ring's end) is in the shader. Look: the material.
`SnowPrintSystem.LayTrail` lays the prints of somebody who has just arrived: in the intro the player has come 30 m
(`IntroLevel._trailLength`) from below the screen; the trail stays during the fly-in and melts, far end first, once the
camera is down.

## Snowfall (reusable on any level)

`Snowfall` component + `Crowds/Snowfall` material (`Snow_Fall`). One mesh of quads built once (4500 flakes, half on
phones), **one draw call and no CPU work per frame**: the vertex shader moves every flake (fall, wind, sway) and wraps it into
a box around what the camera looks at, so the snow goes on wherever the player walks. It stops with the pause (`_Time`).
With the camera higher than 15–28 m (`_Air`) up to 80 % of the flakes move into an 80 × 50 × 80 m box hanging from the camera
(`_AirBox`), so the fly-in and the fly-out go through the snow instead of looking down at a patch of it.
Flakes inside the beams of up to 2 listed spot lights light up (positions are read once, on enable: static lights only).

To add it to a level: an empty object with `Snowfall`, the `Snow_Fall` material, optionally the lights. Tuning on the
material: `_Wind` (x, fall speed, z), `_Size`, `_Color`, `_Box`, `_GroundY`. No depth texture and no URP fog needed
(the Mobile pipeline has none of the former).

`Crowds/Light Beam` — additive cone for a visible headlight beam: fades with distance, at its silhouette and near
`_GroundY`.

## Not done yet

The final dialogue text and portraits, a measurement on the phone (preset `Tools/Android/bench/winter.txt`, stage key
`intro=fight|storm|ending`: the benchmark skips the walk and the dialogue).

## Player skin

The player wears the soldier's uniform here: `LevelConfig.PlayerBody` = `PlayerBody_Soldier.prefab`
(see "Скин игрока на уровне" in `Docs/PlayerAnimation.md`); `WinterLevelBuilder.BuildConfig` sets it on a rebuild.
Model `Assets/Model/Ray_Winter` = the uniform of `SoldierUCP_Survivor` + the head of the cutscene Ray (`ArtSource/Models/RayHead/build.py -- winter`,
12 k triangles, T-023); the ally `AllySoldier_Survivor` keeps the old model. Portrait: `ArtSource/Persons/Ray/tools/ava_winter.py`.
