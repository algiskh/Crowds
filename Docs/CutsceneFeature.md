# Cutscenes

Story cutscenes as separate scenes, no ECS: camera shots, acting characters, a television that lights the room, caption, sound.
The plan and the lines: `Docs/Story/Cutscenes.md`. Done so far: **K1 «Звонок», all of it** (80 s), without voices: the lines are subtitles (now 80.6 s: 0.3 s of black before Bob at his trailer).

**In the campaign** K1 stands between the winter level and the tunnel: `LevelDefinition.CutsceneBefore` = the scene's name (set by the
level builder; `AndroidBuild.ApplyScenes` puts the scene into the build list). Everything that starts a level goes through
`LevelLauncher.Load`: it plays the cutscene the first time only (PlayerPrefs `cutscene.v1.<scene>`, set when it ends or is skipped),
always after the winter level; `CutscenePlayer` then goes on into the level. Started on its own it ends in the main menu.

**Two before one level.** `LevelDefinition` has `_cutsceneEarlier` in front of `CutsceneBefore` (`Cutscenes` = both in order): «Ключи Боба» → «9-й час» → Колонна,
«Сорок восьмой час» → «Крыша» → Мейпл-Корт. At the end of each one `CutscenePlayer` calls `LevelLauncher.AfterCutscene`, which plays the next or
loads the level. A builder attaches itself with `CutsceneListing.SetEarlier(level, scene)`. Checked in Play mode for both levels.

**Watching again** (T-014): the campaign list shows a narrow row (`CutsceneRow`: play sign, name, length) over a level whose `CutsceneBefore` was
watched or skipped (`CutscenePlayer.Seen`); before that there is no row. It calls `LevelLauncher.ReplayCutscene`: no level after it, no progress
changed. Name (ru / en) and length are on the `LevelDefinition`, filled by `CutsceneListing`: the length on every save of the cutscene scene, all of
it by **Tools ▸ Crowds ▸ Cutscenes ▸ Update Campaign List (Names + Lengths)**. A new cutscene: add its name to `CutsceneListing.Titles`.

## Watch, change, film

| What | How |
|---|---|
| Play it | **Tools ▸ Crowds ▸ Cutscenes ▸ Play «Звонок»** (Esc / Enter / Start / B skips; a touch or a click shows the button «ПРОПУСТИТЬ») |
| Look at one moment | open `Assets/Scenes/Cutscene_Call.unity`, object `Cutscene`, slider **Preview** |
| Move a camera | `Camera marks` ▸ `<number> <shot> from / to` (lost on a rebuild: copy the numbers to the builder) |
| Rebuild the scene | **Cutscenes ▸ Build «Звонок»** (`CallCutsceneBuilder` = shots, `.Room.cs`, `.Park.cs`, `.Night.cs` = the call, Bob, lines, sounds, all times in `T`) — makes the scene anew |
| Rebuild Ray and Bob | **Content ▸ Build Cutscene Characters** (also a part of the scene build) |
| Pictures and sounds of the TV | `py ArtSource/make_cutscene_media.py` (from `ArtSource/Cutscene`; floor, furniture, sofa, ceiling, phone from `ArtSource/Textures`) |
| Film, the Editor is open | **Cutscenes ▸ Build and Film «Звонок»** (or `Film`): frames in `Temp/Previews/film`, the sound is muted meanwhile, the scene that was open comes back. Single frames: a line `1.5,9,20` in `Temp/AgentBridge/stills.txt` (delete it for the film) |
| Film, the Editor is closed | batch mode without `-quit`: `-executeMethod Crowds.EditorTools.CutsceneRecorder.BuildAndFilm` (or `Film`), env `CROWDS_OUT` = folder; `CROWDS_STILLS=1.5,9,20` = single frames. Then `py ArtSource/cutscene_video.py <folder>/film out.mp4` |

## Parts

- `CutscenePlayer` — shots (`From`/`To` marks, fov, focus, street or room), caption, veil, sound, skip. The picture is a pure function of
  time, `Evaluate(t)`, so scrubbing and filming match Play mode. The caption has its own overlay camera in the stack (no depth of field on it).
- `CutsceneExhaust` — smoke from the pickup's pipe: puffs (`cloud_2x2_soft` of Epic Toon FX) left where the pipe was, a pure function of time, one mesh. Also breath in the cold (`CutscenePlayer._breaths`): `_throw` = the way of a puff, `_beat` = every x s for y s; the mouth is a fixed point, so stop it while the head moves far.
- `CutsceneBoard` — text on the `ArenaScoreboard` by time.
- `CutsceneStage` (editor) — what the newer builders share: lines that make the timing (`Say` / `Pause` / `Clock`), people (`Cast`, `Put` behind a cut, `Walk`), hands on things (`Spot` + `Hand`), `Shot`, `Dip`, light, saving. Start a new cutscene from it.
- `CutsceneLamps` — lamps that go out at given moments (their light + glowing heads through a `MaterialPropertyBlock`, a short warm afterglow), one of them flickering first; sparks thrown ballistically from it, all in one additive mesh, a pure function of time like the exhaust (K2 at dawn).
- `CutsceneMover` — anything that moves: keys (smooth, `Stop`, `Go` = the first / last key is passed at speed: the car that drives off, the ticks already crawling; `Cut` = a jump hidden by a change of the shot), `Shown` from–to, a shake
  (the buzzing phone), `SetWheels` (they roll by the way driven, summed from the last `Cut`). The pickup is Ray's own, `Pickup_Ray`
  (`Docs/VehiclesFeature.md`); its tail lamps are lit by `VehicleBuilder.CompactTailGlow`, the headlights by plates and beams placed by hand in `BuildLawn`. The builder cuts the wheels off the baked car with `VehicleDebrisBuilder.Wheels`.
- `CutscenePlayer.Lines` (subtitles: name, colour, text in Russian and English, from–to; the language is `GameLanguage` = the menu's picker) and `Noises` (a sound at a moment, never muffled); `thriller.ogg` peaks (2.45 s in) right before the cut to the street (`T.Bob - 2.6`); wok cartons = `SoftMesh.Carton` + `Wok_Box.jpg` (256 px, from `ArtSource/Textures/wok.png`); `phone_mess.ogg` = `ArtSource/Sounds/mess_sound1/2.mp3` looped together through a phone speaker, exactly as long as the call: re-make it (`phone_mess()` in the media script) if `T.Call` / `T.HangUp` move. `phone_scream.ogg` = a scream behind Jody in the last 2.6 s of the call.
- `CutsceneTv` — channels by time (picture, a zoom that grows till the end of the channel: `Zoom`, `ZoomAt`, sound, colours of the left / middle / right third measured from the picture by the builder,
  flicker, beat). Three spot lights with soft shadows across the screen + a weak bounce; outside the same colour glows in the trailer's
  windows (`_windowShares`: brightness and blinking of each; the door and the window next to it strong, the far one weak). A switch = `Crowds/Tv Screen` glitch + `tv_glitch` + a blink of the light.
- `CutsceneActor` — clips by time with cross-fades (Playables, no controller); `From` + `Span` of a cue = only a piece of the clip, there and back
  without a seam (Ray standing still = the end of `Ray_Argue`, 18.8–20.7 s). `Rate` = its speed. `Step` = within the fade the feet
  step to the new place one after the other on bent knees (the upper of crossed legs first), the chest leans in, softer ease: between the sitting poses. `Planted` = the feet stand on spots of the
  ground, whatever the clip and the turn of the root do: with a `Step` they go to this clip's stance one after the other, without it they stay and only the body moves over them (Jody's gun clips in K2). `SetLayer(mask, cues)` puts parts of other clips on top: on the phone
  his legs and back sit, head and arms are `Ray_Phone` 23.2–26.6 s, from «Что случилось?» on 7.5–8.1 s very slowly: the first part at 0.3 of its speed (at full speed the free hand jerked); the left hand lies still
  (`Ray_PhoneMask`). `Hold`: the phone is a child of the head, the arm is bent to it (two bones) and follows it when a mover takes it from the ear; `grip` / `gripTurn` in `.Night.cs` = where the phone lies in the palm, searched against the hand mesh (fingers sink in less than 1 mm): change the phone or the hand → search again. Also breathing, head sway, a tap on the remote.
- `RayHome.prefab` = Ray in this cutscene: T-shirt, sweatpants, sneakers; own Humanoid avatar, the same `Ray_*` clips. The model is
  `ArtSource/Mixamo/SurvivorHome.fbx` with the head of `Ray_Cutscene` grafted on by `ArtSource/Models/RayHead/build.py -- home` (Blender; T-023) → `Assets/Model/SurvivorHome` (one atlas at 2048; rebuild with the script, don't copy the Mixamo file over it; the white cloth darkened by ~40 % or the
  television burns it out).
- `Ray.prefab` (Humanoid, 1.72 m, the detailed model `Assets/Model/Ray_Cutscene` (T-023, textures 2048²; the clips stay on the game model's avatar and are retargeted): `Ray_Sit`, `Ray_SitFacepalm`, `Ray_Phone`, `Ray_Argue`, `Ray_Talk` = the gesture on "one in the morning", Bob's Talking clip as Humanoid) and `Bob.prefab` (Generic, 1.9 m: `Bob_Idle`,
  `Bob_Talking`, `Bob_Pointing`, `Bob_Inspecting`, `Bob_AngryPoint`) in `Assets/_Prefabs/Npc`. Outside Ray wears his game outfit (`Ray.prefab`);
  he walks with `Ray_Walk1` (`Ray_Cutscene/Walking.fbx`, a Mixamo walk made on this very model, 1.44 m/s; `Walking_v2.fbx` = `Ray_Walk2`, the shoulders turn twice as much, not used), the mover's speed is measured from the clip's feet (`CutsceneCharacters.Stride`).
- `SoftMesh` — rounded boxes (`steps: 1` = a low-poly chamfer, used by the television) and takeaway cartons, `Phone`: the outline measured from the front view of `ArtSource/Textures/cell_phone.png`, the six
  views packed into one 512 px atlas `Cell_Phone.jpg` (`PHONE` in the media script; its boxes are repeated in `SoftMesh.Phone`). On the table and in the hand.
- `Shot.Hidden` — a set piece removed for one shot: the side view looks through `LeftSide` (the left wall and all that hangs on it).

## Rules of the picture (user's decisions, `Docs/tasks/T-010.md`)

- Ray and Bob only from behind or from the side, small in the frame (at Bob's lawn also half-turned, from the thighs up at the closest): the models aren't made for close-ups of faces and hands.
- Props no more detailed than the models of the game: the television is a case, a frame, a speaker, two knobs and an antenna.

- **The room is the trailer seen from the street**: door and windows are on the same sides, with the same sizes and distances as in
  `VehicleBuilder.BuildTravelTrailer` (`Windows`, `DoorZ`, `ShiftZ` in `.Room.cs`); only the width is 3 m instead of 2.4.
  Change the trailer → change them too.

## Gotchas

- Ray takes the call sitting; that he gets up and dresses is hidden by the cut to the street: there is no clip for it.

- **Own graphics settings** `Cutscene_RPAsset` (PC + shadows from lamps), set by `CutscenePlayer` in `Awake` and returned in `OnDestroy`.
  With the Android target the Editor runs the Mobile level, which has no lamp shadows, so the room loses all its depth. Before a build:
  the asset must be in the build's quality setup or its shader variants are stripped, and the phone needs a measured cheaper version.
- The edit-mode slider shows the current quality level, so without the shadows of Play mode.
- `SurvivorHomeMaterial` has no environment reflections, like the room: with them the sky tints his shadow side green.
- Two single-pose clips (`Ray_Sit*`) are alive only through `CutsceneActor`'s breathing.

## Timeline of K1

| Shot | s | Channel |
|---|---|---|
| 0.6 s of nothing but the colour the winter intro ends in (`IntroEndScreen.Snow`), then static, caption «Шестью месяцами ранее» | 0–3.4 | static |
| Park at night, fire behind the forest; Bob kneels at the pickup and inspects it | 3.4–7.8 | weather from 6.6, muffled by the wall |
| Room from behind the sofa; the VCR and microwave clocks go from 1:17 to 1:18 at `T.Clock` = 10.1 | 7.8–12.2 | talk show 9.0, "Please Stand By" 11.2 |
| Side view through the left wall: bored, then leans back to the music | 12.2–17.2 | music 13.2, sign-off 17.0 |
| "Programming will resume tomorrow" | 17.2–20.0 | |
| From behind, hand back to the face; the phone buzzes from 22.9, he turns to it and starts to reach (`ReachForPhone`; the cut comes in the middle) | 20.0–24.6 | |
| The phone crawls on the table, «ДЖОДИ»; no hand in the picture | 24.6–27.6 | |
| The call on the sofa: from behind (leaning back), side view (sits up), from behind closer; beeps at 43.1, he takes the phone from his ear and looks at it: «Какого хрена?..» | 27.6–48.0 | |
| Ray walks up to the pickup on the lawn while Bob is already shouting; stops | 48.0–52.6 | street |
| Bob: «Это газон…» | 52.6–56.8 | |
| Ray: «Боб, час ночи», stands and spreads his hands (head and arms = `Ray_Talk` as a layer); the camera stays on one side of the line between them: Bob looks right, Ray left | 56.8–59.0 | |
| Bob: «А газон, по-твоему…» | 59.0–65.2 | |
| The pickup backs over the sign «No parking» | 65.2–68.8 | |
| It leaves up the drive, Bob looks after it | 68.8–73.8 | |
| 0.3 s of black (`_blackouts`) and a fade in; Bob rocks the crooked sign from side to side and pushes it into the ground, his hand goes with it (`AddHold` on a point of the sign), «Ну и придурок!» ("What a dumb ass!"); behind his back two ticks climb the wall of his trailer; black | 73.8–80.6 | |

## Diner intro

`Cutscene_Diner.unity`, 20.6 s, before «Закусочная» (`Docs/DinerLevelFeature.md`). **Tools ▸ Crowds ▸ Cutscenes ▸ Build / Play / Film / Build and Film «Закусочная»** (`DinerCutsceneBuilder`, times in `T`). The set is an instance of the level prefab with its gameplay groups and `NightLighting` off, so the level builder rebuilds the scene. The crowd is `DineryLevelBuilder.StoryCrowd`: skinned bodies taken from the mob prefabs.

| Time | Shot |
|---|---|
| 0–7.8 | Dolly in behind Ray at the height of his hands: shotgun, lamps, neon, the crowd |
| 7.8–11.4 | Close to the door: zombies beat at it, one with its head (`SlowZombie@Zombie Headbutt`, only in the cutscene, `HeadbuttAt`); those between the camera and the door (`In the way`) are hidden in this shot (`Shot.Hidden`) |
| 11.4–15.6 | Ray walks: «Джоди, детка, я иду» |
| 15.6–20.6 | Over the shoulder: one zombie turns round, Ray raises the gun: «Ребята, кухня закрыта» |

Sounds: `diner()` in `ArtSource/make_cutscene_media.py`. The film starts through `playModeStartScene`, so the open scenes keep their unsaved changes.

Ray's walk: `CutsceneCharacters.RayWalk`, at its own speed in K1 (he hurries to Bob); in the diner intro and K2 at `CalmWalk` = 0.7 of it (1.01 m/s: the cameras there are laid out for
a slow walk; `Stride(…, rate)` gives the speed and the footsteps, the cue has the same `Rate`). Compare the two walks: **Debug ▸ Render Ray Walks**. In the diner intro he carries the shotgun like the
soldiers of the winter intro: their calm upper body (`AllySoldierBuilder.LowReady`: `Rifle Idle` on the player's upper body mask) as a layer over the walk, the gun lowered in
both hands (`CutsceneActor.LongGun`, as Jody's), `LookAt` turns his head to the diner; at `T.Raise` the same gun goes up at the zombie that turned round. In K2 the AR he found on the diner level is on his back all the time
(`CutsceneCharacters.SlingOnBack`, on `Spine2`).
Ray standing: `Ray_Stand` (`CalmStand`, made by Build Cutscene Characters from a calm piece of his arguing clip): the forearms are turned until both palms look at the thighs; in the clip they were turned out.

**Hands on a long gun** (Ray, Jody): the clip says where the gun is, then both arms reach for it. The right hand closes round the small of the stock, right behind the
trigger guard, the left one round the forend from below. Ray's lowered gun lies as in the clip, moved so that the stock goes inside the arm (`LowShift`), the elbow over it. Jody's is put
by the line of her shoulders (`LowGrip`, `LowBarrel`: low ready, the butt at the shoulder, the elbow down at the ribs; her arms are short, 33 cm, so the gun can't go lower: the left
hand would lose the forend). The numbers are in `CutsceneCharacters.RayHold` / `JodyHold` (axes of the gun; fitted so that the fingers touch the mesh and at most 6–7 mm of a
knuckle is inside). Ray's model has all the fingers, so his hold is `Posed`: the fingers come from `HandPoser` (thumb over the stock by `ThumbUnder`, the rest in a fist).
Another gun needs a hold of its own. A planted cue: `Spread` = how far apart the feet, `Knees` = the knees look ahead instead of apart.

K1's mug on Ray's table and the crockery of the diner come from `DinerProps` (Docs/DinerLevelFeature.md ▸ Props).

## Night shift (K2)

`Cutscene_NightShift.unity`, 116.5 s, a draft, before «Запертая дверь» (`Level_Key._cutsceneBefore`, set by `Attach()` and by the level builder). **Tools ▸ Crowds ▸ Cutscenes ▸ Play / Film / Build and Film «Ночная смена»** (`NightShiftCutsceneBuilder`, the dining room in `.Room.cs`). All lines and moments are in `Script()`: a longer line moves everything after it. Text: `Docs/Story/Cutscenes.md`.

| From | Shot |
|---|---|
| 0 | Night, the front door: its −Z leaf (`DoorLeaf` of the level) opens a crack, the muzzle comes out at Ray; two dead zombies on the lot |
| 10.3 | The dining room (300 m aside in the same scene; only it or the street is in view) |
| 18.2 / 26.5 | Jody with the shotgun / Hale on the seat with the case |
| 37.7 | Ray's bite, the shotgun goes up again |
| 54.0 / 75.1 | Hale's plan, he dies / half a second of black (`_dips`), dawn in the windows; he doesn't rise, Ray tells Jody off for racking the gun |
| 88.7 | 1.8 s of black (`_blackouts`), the dining room gives way to the street |
| 90.5 | Dawn, from behind: Jody's head lies on Ray's right shoulder already |
| 96.9 | Both at full height, 2.8 s: he just stands, she is up on her toes («Tiptoe», the user likes it) |
| 99.7 | The road, the mountain, the sewage plant; the camera is low, so they stand above the subtitle |
| 108.9 | From the front, «Пошли»; at `T.Part` from behind: she lets go, they leave |

- Hale: `Hale.prefab` (**Content ▸ Build Hale**, `CutsceneCharacters.BuildHale`, Humanoid from `Assets/Model/Hale`, clips `Hale_Sit`, `Hale_SitBack`,
  `Hale_Walk`, `Hale_InjuredWalk`; sheet: **Debug ▸ Render Hale Sheet**). He sits in `Hale_Sit`, the case at his right with the right hand
  on its lid, the left forearm on the table; the shot «Over» (from Hale's «Материалы ищите…» to Hale's «Я учёный…», `T.Over`–`T.Back`) shows
  Ray once from above and behind Hale's seat (his back, the case on the right, Jody at the left edge), lit by a fill lamp shown only then; while he speaks he straightens up and turns head and chest to Ray (`CutsceneActor.LookAt`: target, spans, yaw
  limit, raise, chest share). Hale's chest share is 0 = only the head turns: his hand lies on the case, and a turning chest took the arm along and tipped the hand up.
- The crates of the level (on the lot and in the pickup beds) are switched off in the set: blown up in the fight.
- Jody's shotgun: `CutsceneActor.Carry` with `CutsceneCharacters.LongGun`: a fist round the grip (finger joints bent from the T-pose), the left wrist always
  on the forend; lowered = the barrel goes between the hands of `Jody_RifleIdle`, aimed = the chest turns until the barrel points at the target (Ray, the dead Hale). The spans of `Aim` repeat the times of her cues.
- Jody with the gun lowered: `Jody_RifleIdle` while she speaks, `Jody_Tablet` ("Standing Using Touchscreen Tablet") in silences of 3 s and more
  (legs, body, head); the arms are a layer (`ArmsMask`) that stays in `Jody_RifleIdle`. The spans come from `Lines` (`Calm()` in `Jody()`).
  Clips added to `JodyClips` later are imported by `ImportJodyClips()` without rebuilding the prefab.
- The booths at −Z (`Booth(…, -1f, …)`): the outer two are in the shell, the middle one (`NearBoothX`) with its crockery is in `_nearSide`, hidden
  in the shot «Enter», which looks through there. No lamps of their own.
- The room: plain windows (no boards, no blinds); the front pane at `DineryLevelBuilder.BrokenWindowZ` is shot out, what stands behind it
  blocks it (`DinerProps.BrokenWindow`, the same pane is broken on the level): a table top without its leg on two
  crates, propped by a stack of cardboard boxes (the materials of `Crate` and of the pallets' boxes); vinyl booths, formica tables, mugs, plates,
  glass and broken plates on the floor (`Crockery()`); the front doors seen from inside, jammed with a chair under their push bars
  (`FrontDoors()`), the +Z leaf cracked (`DinerProps.CrackedDoor`, on the level too); the empty booth's table on a snapped leg, its wall end on the bracket, the other on the floor (`BrokenTable()`); a pane
  over it cracked round a bullet hole (`DinerProps.CrackedGlass` = middle of `Windshield_Cracks.png`); blood under Hale, on his seat,
  drops from the door, by the window and the kitchen (`Blood()`: one mesh on `Sprites/Blood.png`).
- Blood drips from the aisle end of Hale's table into the pool under him (`Drip()`, runtime `CutsceneDrip`: the drop swells, falls, splashes; a pure
  function of time, evaluated only inside). One drop lands in the silence after his last words, then they come slower. Spot: `DripX`, `DripZ` (the run on the
  table and the pool follow it). The material is unlit: the drops fall in the shadow of the table. Sounds `blood_drip_1..3.wav` (`ArtSource/make_drip_sounds.py`), volume per shot.
- Ray in the dining room stands in `Ray_StandEven` (`CutsceneCharacters.RayStandEven()`, made at every build from `Ray_Stand`: straight legs and hips of the T-pose, left and right
  evened out, half of the movement). At the door and at dawn he keeps `Ray_Stand`: the hands and Jody's head are fitted to it.
- Outside: four dead zombies (`Bodies()`, mob bodies in the last frame of `die`, lowered onto the lot by the lowest point of the baked
  skin, `BodyScale` = 1/1.15 of their size in the game); Jody's shotgun is shown only until `T.Dawn`. Jody's bandage is not made yet (TODO in `Docs/Story/ModelsNeeded.md`).
- `CutsceneActor.Hold(…, fade, to)` and `Slump(at, upright)` were added for it. Subtitles longer than 60 characters get a taller plate (all cutscenes).
- `CutsceneCharacters.BuildJody()`: Jody has 11 materials = 11 draw calls.
- `JodyModelFix` (AssetPostprocessor on `Jody.fbx`): the left apron strap of the model is mirrored with its faces inward; on import its
  triangles are turned back (winding + normals), for both Jody prefabs.

**Diner intro, the crowd.** The head-butting zombie is pushed back from the door until no vertex of it passes the door face (x 11.27) in
any of 16 samples of its clip. Three Fast runners cross the lot to the crowd (shown from their start, run → attack → idle) and a layer of
existing sounds (death moans from `_Sounds/Deaths`, the winter roar, `Crowd/zombie_run_loop`) makes the crowd sound bigger than it looks.

**K2, she leans on him** (`Jody()` ▸ `LeanOn`, `CutsceneActor.Rest`, from `T.Dawn` to `T.Part`): over her idle the heels are raised (`Heels`, the toes
stay flat on the ground), the whole body leans forward over the toes (`Lean`), the legs follow, the back brings the head bone to
`HeadOnShoulder`: a point on Ray's Spine2 found by `Shoulder()` from the top of his jacket, so her left cheek lies on it. The arms are holds
(left high on his back, by the neck, the elbow hanging, right on his chest: «HugBack», «HugChest»; his right arm hangs, the hand in front of the thigh: «HandHangs»; `AddHold(…, atOnce, elbow)`: held from the cut on,
`elbow` = where the elbow points, else as in the clip). Her arm is only 33 cm long and her left shoulder is right behind his: a spot too near it folds the arm in two. `JodyLean` is how far she stands from him: at 0.52 m her head and chest sank 5–7 cm into him, at 0.585 the head lies beside the shoulder. She is 1.6 m
here (`JodyScale`): at 1.68 she would stoop to his shoulder instead of reaching up.

**K2, the pump** (`LongGun.Pump`, `Racks`, `Travel`): the forend of `Shotgun_Cutscene` is a part of its own (**Content ▸ Build Cutscene Weapons**); at each of `Racks` (the start of
`shotgun_clock.mp3`, whose clicks are at 0.04–0.12 s and 0.28–0.38 s) it slides back with the left hand and forth again. A shell flies out (`Shells()`: a `CutsceneMover` with a computed fall,
to her left, where the camera is) and stays on the floor. `Cue.Spread` brings the feet of a planted stance together (0.5 for `Jody_RifleIdle`), `Cue.Straight` straightens the knees (0.8 in all her stances with the gun).

**K2, the crack of the door** (`Set()`): the leaf opens `Gap` = 14°, just the 4 cm of the shotgun's pump between the leaves; the gun goes through the middle of the crack.
Behind it `DoorGlow`: the lamplit room as one even orange (`Dinery_Door_Glow`, from `make_dinery_textures.py`), no lamp. The leaves wear `Diner_DoorGlassMatt`: no glare of the lamp over the door. **Hale** wears `Hale_UnderLamp` in this scene:
matt and darker than his own material, or the lamp right over him burns him out. The backs of the booths are wood (`Diner_BoothWood`), vinyl and leather only on the cushions.

**K2, night and dawn**: `CutscenePlayer._earlier` = another sky, sun, fog and ambient of the street until a moment (the door at night, `T.Enter`); `_dips` = moments when the picture goes
through black. Jody wears copies of her materials without sky reflections (`Matt()`, `K2_*.mat`): they made her hair grey. `CutsceneActor.Bow` bends chest and head over something.
The dining room is one window (1.5 m) longer than the diner is outside (`X1`), so that a whole booth fits behind Hale's (`LastBoothX`, a dim lamp of its own). In it `Policeman()`: a dead
zombie sheriff (the model of `Gunner`) with his back to us, seen only by the arm on the table and the legs (his cap lies in the aisle); one baked mesh in Hale's sitting pose, the forearm and the palm laid on the table by the mesh itself.
Opening the case isn't shown: that they took only the notes and an ampoule is to be told later in the game. Seats and edges of the backs: `DinerProps.Leather`; the front of the backs: `DinerProps.Vinyl` (channels with a normal map), `SoftMesh.Upholstered`. One bar stool lies on the floor.

**K2, the lamps go out at dawn** (`NightShiftCutsceneBuilder.Lamps.cs` ▸ `DawnLamps`, runtime `CutsceneLamps`): the lamp heads of the level are baked into its merged
meshes, so the builder finds them by the material `Diner_LampGlow` (vertices of that submesh clustered into heads, heads into poles), puts
`Diner_LampOff` in that slot of the set and a glowing cube over each head; the level's `LampLight` next to a pole is its light on the asphalt.
14 poles (9 with a light). The pole best seen in the shot «Dawn» (the far one at x −48.4, left of Ray's head) flickers from the first frame of the
dawn (steps of 1/17 s, ever more often dark), throws a few sparks at 91.05 s and dies at 96.54 s with a shower of them. Moments: only the
gaps between the lines get a sound (`lamp_relay.wav` per lamp or group of lamps, louder for the near ones; `lamp_sparks.wav` on each burst):
90.75–91.67 and 96.51–97.40 s; the second pole of «Dawn» goes out right before the cut, the one of «Tiptoe» in it (97.18 s); poles out of
the frame go out silently at uneven moments all through. All dark by `LampsOutBy` = 97.4 s (T-021's C-130 comes after). A longer line moves
the gaps, the log line `[NightShift] Dawn lamps: …` lists them. Sounds: `ArtSource/make_lamp_sounds.py`.

**Traces of the shooting** — `BulletMarks` (**Content ▸ Build Bullet Marks** → `_Prefabs/Props/BulletMarks`): low-poly casings, one by one and in handfuls
(`Casings_Rifle`, `Casings_Shotgun`, one mesh each), `BulletHole_1..4` = quads on `Textures/Bullet_Holes.png` (`ArtSource/make_bullet_holes.py`).
Placed by `Marks()` (the lot and the outside of the diner, only in the cutscene, not on the level) and `Holes()` (the walls inside).

The whole part outside at dawn was cut from 51 s to about half: four lines instead of eleven, the way to Bob's park in two of them. The menu boards over the counter are textured: `Dinery_menu_1..3` (chalk, items and prices, 512 px, drawn by
`ArtSource/make_dinery_textures.py`, material `DinerProps.MenuBoard(n)`, a little self-lit).

**K2, the barrel in the crack** (`Ray()`, from `starts` = `T.Muzzle` + 0.12 to `T.Known`): Ray starts back half a step (0.2 m, the feet `Planted` in the pose of that moment), `CutsceneActor.Startle`
(when, degrees: the chest snaps back, the head makes up for it), the palms come up and go down when she knows him. The right hand stays low: the barrel is seen past it.

## Wrists

Retargeted clips and holds used to bend and twist the wrists (Ray's right one most). `CutsceneActor` corrects them at the end of `Evaluate`
(`_naturalWrists`, on by default, no rebuild needed): the elbow swings round the shoulder–wrist line, the hand's bend is limited, the forearm takes
65 % of the twist. With a long gun only the elbows move, the hands stay on it. A hand held too close to the body still bends to the limit:
fix the hold's point then (`HandHangs` in K2).

## Roof («Крыша»)

`Cutscene_Roof.unity`, 45 s, before Мейпл-Корт (`Level_CulDeSac`). **Tools ▸ Crowds ▸ Cutscenes ▸ Build / Film / Play «Крыша»**,
`RoofCutsceneBuilder` (script, cast, shots) + `.Town.cs` (the town). User's decisions: a small low-rise town in blocks, far away and simple; the
camera low behind the couple; they sit on the long side of the motorhome, the AR (`AR_Cutscene`, via `CutsceneWeapons.Model`) and a spare magazine by the lantern; a pulsing flash behind
the mountains, then the blocks go dark one after another; two fires with smoke; Jody without the apron.

- **Shots:** "Watch" (behind, low) → "Faces" (front 3/4, the flash lights the faces) → "Dark" (behind, the blackout). All times are in `T`.
- **Town:** 700–1170 m away and 118 m below the roof: plain boxes and gables, brick downtown up to 4 storeys, primitive cars, some of them moving.
  ~19k triangles. The near road (~118 m) has cars from the prefabs and two real lamps (`Traffic`).
- **Flash:** `CutsceneFlash` on the player (`CutscenePlayer._flash`): a list of pulses → glow quads, a directional light, ambient and fog, all a
  function of time. The times in `Pulses` match `far_flash.wav` (`ArtSource/make_roof_sounds.py`).
- **Blackout:** ~45 light meshes (windows, lamps, pools), hidden one by one by `CutsceneMover.Shown` from `T.Out` to `T.Last` (14.5 s), far → near, with a
  flicker and a clunk. Her line, the lean and the hug (`T.Guard`, `T.Lean`, `T.Hug`) happen while the blocks still go out; then 3.6 s of dark.
- **Near road:** the lanes (±2 m) belong to the moving cars, the broken-down ones stand on the shoulder (≥ 5.4 m from the axis).
- **Fires:** the left one small with a big column of smoke, the right one big with little smoke (`Fire(at, size, smoke, wind)`). Epic Toon FX prefabs, prewarmed (`Fires`); the only thing here that isn't a pure function of time.
- **Pose:** `SitOnEdge()` fits `Ray_SitEdge` / `Jody_SitEdge` from `Hale_Sit` by humanoid muscles. Fit the spine against the hips and turn the
  whole body by its root (`Lean`): straightening the spine alone tips the hips and the body stands up.
- **No apron:** `CutsceneCharacters.TakeApronOff(jody)` drops the apron submeshes (with the tag and pins) into an own mesh; the T-shirt and
  skirt under it are complete. Also used in «Счётчик» and on the Convoy level.

## Bob's keys («Ключи Боба»)

`Cutscene_Keys.unity`, 99 s, after the trailer park (earlier cutscene of `Level_Convoy`), morning. **Build / Play / Film «Ключи Боба»**, `KeysCutsceneBuilder`;
the set is the level's prefab without the game in it (`CutsceneStage.Level`). Text: `Docs/Story/Cutscenes.md`.

- **Bob** is `FatmanBoss` at the end of his "die" clip, let into the asphalt by `Sink` (the clip lets him balance on his belly). `Lying`
  makes `Bob_Lies.anim` of it: the head and every joint of the limbs are turned down until the skin touches the asphalt (logged). He is only in the part with the keys.
- **The keys** are put on Ray's index finger as the hand is at `T.Tag` and ride on its bone (`Keys`); the ring looks along the finger, the tag at his eyes.
- Jody keeps her apron on through the whole scene.
- **The pines** round the park leave the drive, the road and the paths free (`TrailerParkLevelBuilder.Pines`) and have bark on the trunks (`SoftMesh.PineTrunkShape`):
  **Level Tools ▸ Refresh Trailer Park Pines** redoes only them in the built level.
- **The motorhome** (`Van`) drives a spline by its front axle, the rear one is pulled behind; the wheels are cut off the baked mesh, and so is the step under the door
  (`Step`), which is gone when the engine starts.
- Sounds, the ambience and the tag: `py ArtSource/make_keys_dose_media.py` (for both new cutscenes).

## Hour 48 («Сорок восьмой час»)

`Cutscene_Dose.unity`, 105 s, after the ice arena (earlier cutscene of `Level_CulDeSac`). **Build / Play / Film «Сорок восьмой час»**, `DoseCutsceneBuilder`; the set is
the arena without the cheerleaders. The scoreboard counts the hours since the bite (`Board`).

- Two sets with their own axes, ahead is +Z, put to their places at the end of the build: `_ice` at the west boards, `_stage` on the front edge of the musicians' stage
  (`MusicStage` of the level, between the monitor and the guitar; `Edge`, `SeatY` = the deck in the axes of the set). The last shot looks along the edge: the scoreboard is behind them.
- **The plaid** (`Plaid`) under her has the material of the blanket in the motorhome; its folds lie flat under the skin of whoever is on it.
- **Breath** tells the story: Ray has it from the start, Jody only after the dose works.
- **Her pose** `Jody_SitOnIce` = a frozen moment of `Jody_Crawl` with the legs fitted by angles (`Climb`), not by heights: a height has two solutions.
- **The syringe** is simply in Ray's hand (`Grip`). The injection isn't shown: the shot `Count` is on her face, his hand is under the frame; after it the empty syringe lies in the case.

### Future fixes (Keys, Hour 48)

- [ ] The animations of both scenes are a bit crooked (the user, 2026-12-26): poses, wrists, Jody's hands on the plaid and Ray's grip of the syringe. No detailed action is needed, only cleaner poses.
- [ ] Jody covers Bob with her apron: taken out, the apron was too big for the moment. Put back later with a smaller one (over his face); then she is without it by the motorhome.
  Sounds left for it: `cloth.wav`, `sign_down.wav` (the NO PARKING sign at his head went out with it).
- [ ] Bark on the pines of the other levels (tunnel, highway, diner, convoy, Pit Stop, suburb): so far only the trailer park has it. `VenueKit.PineBorder` gives it to Dinery and the diner at their next rebuild.

## Counter («Счётчик»)

The two days of Hale's ampoule in four short scenes between the levels; they replace «Двое суток». `Cutscene_Counter1..4.unity`,
**Tools ▸ Crowds ▸ Cutscenes ▸ Build «Счётчик»** (all four), **Film / Play «Счётчик» 1..4**. `CounterCutsceneBuilder` (script, cast, shots, light) +
`.Cab.cs` (cab, saloon, road, arena).

| # | Hour | Before | Length | Outside |
|---|---|---|---|---|
| 1 | 9 | `Level_Convoy` | 25 s | sun, shadows of the trees |
| 2 | 19 | `Level_Baseball` | 22 s | night, street lamps run over the faces |
| 3 | 29 | `Level_Mall` | 21 s | rain, wipers |
| 4 | 41 → 47 | `Level_Hockey` | 57 s | parked at night, then dawn and the arena's sign |

- **One camera** in front of the windshield for all four. Before it the hour on black (`CutscenePlayer._titleOverVeil` = caption over the veil) and a
  close shot of the glass while she draws the stroke.
- **Strokes:** red marker on the inside of the glass (`StrokeAt(index)`, fives), so the count is in every frame. A new one is eight pieces shown one
  after another under the tip. The later the hour, the farther the next stroke: she leans over on the pivot "Jody leans".
- **Cab coordinates:** floor y 0, forward +Z, driver at −X. The road moves (`Loop`: one 32 m stretch over and over), not the car.
- **Part 4:** `_earlier` = the night until `T.Dawn`, one dip through black there. Ray's forehead on the wheel (`Ray_OnWheel`), Jody in the saloon behind him;
  the focus goes from the strokes to her.
- **Poses:** `SitPoser` (from `Hale_Sit` by humanoid muscles; also used by the roof): `Back` → `Legs` → `Head` → `HipsTo` → `Save`. Keep the hips of one
  person equal in all the poses, or a blend slides them off the seat. Seat with the sitting cue first, then set the list of cues.
- **Hands:** the cutscene model of Ray (`Ray.prefab`, T-023) has full Mixamo finger chains, so «Счётчик» and «Крыша» use it directly (the old
  `RayFingers.prefab` with the hands of `RayHome` grafted on is gone). `HandPoser` computes the (the thumb bends about axes taken from the hand itself: toward the base of the little finger on the palm side, "under" = toward the palm; models rest their thumbs differently)
  finger bends from the T-pose: `Bar` (a rim in the fist), `Pen` (three-finger hold); they go into `CutsceneActor.AddHold(…, fingers, drum)`. `Settle()` then
  moves the spot until what the hand holds is in place after the wrist limit; it logs "off by … mm" (the final value should be < 10).
- **Gaze:** `CutsceneActor.Watch(face, gazes)` turns the head and eyes' direction to a moving target: Jody looks at the tip of the marker while she draws.
- **Driving (parts 1–3, `HoldWheel`):** the hands 62° from the top of the rim, the elbows out and down (`ElbowsDown`). The hand is laid along the forearm of the elbow we want: a hand turned otherwise
  pulls the elbow back to the body through `_naturalWrists`. The bends of the fist are set by hand (`fist.Curl`). Part 4 keeps its own grips.
- **After the stroke:** the hand comes down through a point on the way, the look follows it, the body comes back in steps. Parts 1, 2: `Drop()` = she drops the marker by the mug (falls, hops, lies).
  Part 3: she turns to the window (road first, then window: `LookAt(…, step)` = the turn in two steps), leans there (`LeanAt`, `LeanTurn`), the elbow on the door (`ElbowOnDoor`, logs when it doesn't reach).
- **Props by part:** the mug is on the dashboard only in parts 1, 2; part 3 has one box of the supplies on the floor behind.
- **Asleep on the table (part 4, `OnTable`):** measures the skin of her hands over the table and lifts the hand that sinks in.
- **Asleep at the wheel (part 4):** Ray's right hand has a second hold, "Right grip asleep" (`HoldWheel`, 74° from the top of the rim instead of 52°), until
  `T.Wake`: held at ten and two with the back bent, the elbow stuck out to the side.
- **Supplies (part 4, `Supplies` in `.Cab.cs`):** after the store: five boxes (one open, with cans) and the AR on its stock at the back wall. Textures of the
  project (`Cardboard_Marked`, `Cardboard_Plain`, `Carton_White`); the rifle has a copy of its material without sky reflections (`Counter_Rifle`),
  a weak "BackMoon" light shows them at night. **Build «Счётчик» 4 only** rebuilds just this part.
- **Heads that lie:** `LayHead()` moves the head along a direction until its mesh touches the wheel / the forearm instead of going through
  (`OnWheel`, `OnArms`, held by `LeanOn`).
- **Rain (part 3):** `Crowds/Wiped Glass`: drops and runs are a function of the global `_CutsceneTime` (set by `CutscenePlayer`), the sectors of the two blades
  are wiped in step with the wiper movers. Pivots, reach, angles and swing are the `Wiper*` constants in `.Cab.cs`, shared by the mesh and the shader.
- In edit mode only the first clip of an actor's cue list is posed right: give it one cue while measuring (`Settle`, `OnArms`).
- **Films on the glass** (drops, reflections, rain): URP Particles/Unlit ignores the tiling of the material, the repeat is in the UVs of the plate
  (`Tiled`). The way of a loop must be a whole number of repeats.
- **Media:** `py ArtSource/make_counter_media.py` (engine, rain with wipers, marker, drops).
- **Arena sign:** `MappleArena_Sign.png` + `MappleArena_Cheerleader.png` (from `ArtSource/Textures/IceArenaBillBoard_part1/2.png`): a board and a cardboard
  cut-out fixed to its right side, head and raised arm above the board. The text of the red strip is condensed to the left so that she doesn't cover it.
  What stands above the board is bent toward the viewer in one arc (`bow` degrees, `Sheet`); the shade of the bend is painted into
  `MappleArena_Cheerleader_Shaded.png`, which the builder makes from the picture (`Shaded`).
- Not measured on the phone.

## Elbows and jerks

- `CutsceneActor.Hold(…, elbow)`: where the elbow of the holding arm points, in the axes of the character. By itself it does little: `_naturalWrists` swings the elbow to where the wrist is straight. To lower an elbow, turn the held thing (the phone at Ray's ear is turned by 20°, his elbow went from 46° aside and above the shoulder to about 17° aside, level with it).
- **Tools ▸ Crowds ▸ Debug ▸ Measure Cutscene Jerks** (`CutsceneJerks`): writes the speed of the main bones between two moments and the places where they jump → `Temp/Previews/jerks.txt`. The job is `Temp/AgentBridge/jerks.txt`: `scene path|from|to`.
