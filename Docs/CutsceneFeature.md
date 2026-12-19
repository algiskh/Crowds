# Cutscenes

Story cutscenes as separate scenes, no ECS: camera shots, acting characters, a television that lights the room, caption, sound.
The plan and the lines: `Docs/Story/Cutscenes.md`. Done so far: **K1 «Звонок», all of it** (80 s), without voices: the lines are subtitles.

**In the campaign** K1 stands between the winter level and the tunnel: `LevelDefinition.CutsceneBefore` = the scene's name (set by the
level builder; `AndroidBuild.ApplyScenes` puts the scene into the build list). Everything that starts a level goes through
`LevelLauncher.Load`: it plays the cutscene the first time only (PlayerPrefs `cutscene.v1.<scene>`, set when it ends or is skipped),
always after the winter level; `CutscenePlayer` then goes on into the level. Started on its own it ends in the main menu.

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
- `CutsceneExhaust` — smoke from the pickup's pipe: puffs (`cloud_2x2_soft` of Epic Toon FX) left where the pipe was, a pure function of time, one mesh.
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
  his legs and back sit, head and arms are `Ray_Phone` 23.2–26.6 s, from «Что случилось?» on 7.5–8.1 s very slowly: the left hand lies still
  (`Ray_PhoneMask`). `Hold`: the phone is a child of the head, the arm is bent to it (two bones) and follows it when a mover takes it from the ear; `grip` / `gripTurn` in `.Night.cs` = where the phone lies in the palm, searched against the hand mesh (fingers sink in less than 1 mm): change the phone or the hand → search again. Also breathing, head sway, a tap on the remote.
- `RayHome.prefab` = Ray in this cutscene: T-shirt, sweatpants, sneakers; own Humanoid avatar, the same `Ray_*` clips. The model is
  `ArtSource/Mixamo/SurvivorHome.fbx` → `Assets/Model/SurvivorHome` (its textures at 1024, the white cloth darkened by ~40 % or the
  television burns it out).
- `Ray.prefab` (Humanoid, 1.72 m: `Ray_Sit`, `Ray_SitFacepalm`, `Ray_Phone`, `Ray_Argue`, `Ray_Talk` = the gesture on "one in the morning", Bob's Talking clip as Humanoid) and `Bob.prefab` (Generic, 1.9 m: `Bob_Idle`,
  `Bob_Talking`, `Bob_Pointing`, `Bob_Inspecting`, `Bob_AngryPoint`) in `Assets/_Prefabs/Npc`. Outside Ray wears his game outfit (`Ray.prefab`);
  he walks with `Ray_Walk` (made by Build Cutscene Characters from the fatman's strut, arms lowered to the sides; the game's `Unarmed_Walk` is stiff in a close-up), the mover's speed is measured from the clip's feet (`CutsceneCharacters.Stride`).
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
| Room from behind the sofa | 7.8–12.2 | talk show 9.0, "Please Stand By" 11.2 |
| Side view through the left wall: bored, then leans back to the music | 12.2–17.2 | music 13.2, sign-off 17.0 |
| "Programming will resume tomorrow" | 17.2–20.0 | |
| From behind, hand back to the face; the phone buzzes from 22.9 | 20.0–24.6 | |
| The phone crawls on the table, «ДЖОДИ» | 24.6–27.6 | |
| The call on the sofa: from behind (leaning back), side view (sits up), from behind closer; beeps at 43.1, he takes the phone from his ear and looks at it: «Какого хрена?..» | 27.6–48.0 | |
| Ray walks up to the pickup on the lawn while Bob is already shouting; stops | 48.0–52.6 | street |
| Bob: «Это газон…» | 52.6–56.8 | |
| Ray: «Боб, час ночи», stands and spreads his hands (head and arms = `Ray_Talk` as a layer); the camera stays on one side of the line between them: Bob looks right, Ray left | 56.8–59.0 | |
| Bob: «А газон, по-твоему…» | 59.0–65.2 | |
| The pickup backs over the sign «No parking» | 65.2–68.8 | |
| It leaves up the drive, Bob looks after it | 68.8–73.8 | |
| Bob looks after the pickup, his hand on the crooked sign (`AddHold`), «Ну и придурок!» ("What a dumb ass!"); behind his back two ticks climb the wall of his trailer; black | 73.8–80.0 | |

## Diner intro

`Cutscene_Diner.unity`, 20.6 s, before «Закусочная» (`Docs/DinerLevelFeature.md`). **Tools ▸ Crowds ▸ Cutscenes ▸ Build / Play / Film / Build and Film «Закусочная»** (`DinerCutsceneBuilder`, times in `T`). The set is an instance of the level prefab with its gameplay groups and `NightLighting` off, so the level builder rebuilds the scene. The crowd is `DineryLevelBuilder.StoryCrowd`: skinned bodies taken from the mob prefabs.

| Time | Shot |
|---|---|
| 0–7.8 | Dolly in behind Ray at the height of his hands: shotgun, lamps, neon, the crowd |
| 7.8–11.4 | Close to the door: zombies beat at it, one with its head (`SlowZombie@Zombie Headbutt`, only in the cutscene, `HeadbuttAt`); those between the camera and the door (`In the way`) are hidden in this shot (`Shot.Hidden`) |
| 11.4–15.6 | Ray walks: «Джоди, детка, я иду» |
| 15.6–20.6 | Over the shoulder: one zombie turns round, Ray raises the gun: «Ребята, кухня закрыта» |

Sounds: `diner()` in `ArtSource/make_cutscene_media.py`. The film starts through `playModeStartScene`, so the open scenes keep their unsaved changes.

K1 walk: `CutsceneCharacters.RelaxedWalk` (`armsDown`, `armsSwing`, `armsStride` = how far the arms swing, `shoulders` = how far hips and chest turn, `palmIn` = the right palm to the thigh). In the diner intro and K2
Ray walks with it too (the game's `Unarmed_Walk` lifts the knees 18 cm, this one 7). In the diner intro he carries the shotgun like the
soldiers of the winter intro: their calm upper body (`AllySoldierBuilder.LowReady`: `Rifle Idle` on the player's upper body mask) as a layer over the walk, the gun lowered in
both hands (`CutsceneActor.LongGun`, as Jody's), `LookAt` turns his head to the diner; at `T.Raise` the same gun goes up at the zombie that turned round. In K2 the AR he found on the diner level is on his back all the time
(`CutsceneCharacters.SlingOnBack`, on `Spine2`).
Ray standing: `Ray_Stand` (`CalmStand`, made by Build Cutscene Characters from a calm piece of his arguing clip): the forearms are turned until both palms look at the thighs; in the clip they were turned out.

**Hands on a long gun** (Ray, Jody): the clip says where the gun is, then both arms reach for it. The right hand closes round the small of the stock, right behind the
trigger guard, the left one round the forend from below. Ray's lowered gun lies as in the clip, moved so that the stock goes inside the arm (`LowShift`), the elbow over it. Jody's is put
by the line of her shoulders (`LowGrip`, `LowBarrel`: low ready, the butt at the shoulder, the elbow down at the ribs; her arms are short, 33 cm, so the gun can't go lower: the left
hand would lose the forend). The numbers are in `CutsceneCharacters.RayHold` / `JodyHold` (axes of the gun; fitted so that the fingers touch the mesh and at most 6–7 mm of a
knuckle is inside). Another gun needs a hold of its own. A planted cue: `Spread` = how far apart the feet, `Knees` = the knees look ahead instead of apart.

K1's mug on Ray's table and the crockery of the diner come from `DinerProps` (Docs/DinerLevelFeature.md ▸ Props).

## Night shift (K2)

`Cutscene_NightShift.unity`, 114 s, a draft, before «Запертая дверь» (`Level_Key._cutsceneBefore`, set by `Attach()` and by the level builder). **Tools ▸ Crowds ▸ Cutscenes ▸ Play / Film / Build and Film «Ночная смена»** (`NightShiftCutsceneBuilder`, the dining room in `.Room.cs`). All lines and moments are in `Script()`: a longer line moves everything after it. Text: `Docs/Story/Cutscenes.md`.

| From | Shot |
|---|---|
| 0 | Night, the front door: its −Z leaf (`DoorLeaf` of the level) opens a crack, the muzzle comes out at Ray; two dead zombies on the lot |
| 10.3 | The dining room (300 m aside in the same scene; only it or the street is in view) |
| 18.2 / 26.5 | Jody with the shotgun / Hale on the seat with the case |
| 37.7 | Ray's bite, the shotgun goes up again |
| 54.0 / 75.1 | Hale's plan, he dies / half a second of black (`_dips`), dawn in the windows; he doesn't rise, Ray tells Jody off for racking the gun |
| 88.7 | Dawn, from behind: Jody's head lies on Ray's right shoulder already |
| 94.7 | Both at full height, 2.8 s: he just stands, she is up on her toes («Tiptoe», the user likes it) |
| 97.5 | The road, the mountain, the sewage plant; the camera is low, so they stand above the subtitle |
| 106.7 | From the front, «Пошли»; at `T.Part` from behind: she lets go, they leave |

- Hale: `Hale.prefab` (**Content ▸ Build Hale**, `CutsceneCharacters.BuildHale`, Humanoid from `Assets/Model/Hale`, clips `Hale_Sit`, `Hale_SitBack`,
  `Hale_Walk`, `Hale_InjuredWalk`; sheet: **Debug ▸ Render Hale Sheet**). He sits in `Hale_Sit`, the case at his right with the right hand
  on its lid, the left forearm on the table; the shot «Over» (from Hale's «Материалы ищите…» to Hale's «Я учёный…», `T.Over`–`T.Back`) shows
  Ray once from above and behind Hale's seat (his back, the case on the right, Jody at the left edge), lit by a fill lamp shown only then; while he speaks he straightens up and turns head and chest to Ray (`CutsceneActor.LookAt`: target, spans, yaw
  limit, raise, chest share).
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
(left high on his back, by the neck, the elbow hanging, right on his chest: «HugBack», «HugChest»; his right hand over hers: «HandOverHers»; `AddHold(…, atOnce, elbow)`: held from the cut on,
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

**Traces of the shooting** — `BulletMarks` (**Content ▸ Build Bullet Marks** → `_Prefabs/Props/BulletMarks`): low-poly casings, one by one and in handfuls
(`Casings_Rifle`, `Casings_Shotgun`, one mesh each), `BulletHole_1..4` = quads on `Textures/Bullet_Holes.png` (`ArtSource/make_bullet_holes.py`).
Placed by `Marks()` (the lot and the outside of the diner, only in the cutscene, not on the level) and `Holes()` (the walls inside).

The whole part outside at dawn was cut from 51 s to about half: four lines instead of eleven, the way to Bob's park in two of them. The menu boards over the counter are textured: `Dinery_menu_1..3` (chalk, items and prices, 512 px, drawn by
`ArtSource/make_dinery_textures.py`, material `DinerProps.MenuBoard(n)`, a little self-lit).
