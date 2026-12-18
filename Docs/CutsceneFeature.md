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
  step to the new place one after the other on bent knees (the upper of crossed legs first), the chest leans in, softer ease: between the sitting poses. `SetLayer(mask, cues)` puts parts of other clips on top: on the phone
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
| Ray: «Боб, час ночи», walking up to Bob (legs = walk, head and arms = `Ray_Talk` as a layer), the camera backs away before him | 56.8–59.0 | |
| Bob: «А газон, по-твоему…» | 59.0–65.2 | |
| The pickup backs over the sign «No parking» | 65.2–68.8 | |
| It leaves up the drive, Bob looks after it | 68.8–73.8 | |
| Bob with the crooked sign, «Ну и придурок!» ("What a dumb ass!"); two ticks climb the wall of his trailer; black | 73.8–80.0 | |

## Diner intro

`Cutscene_Diner.unity`, 20.6 s, before «Закусочная» (`Docs/DinerLevelFeature.md`). **Tools ▸ Crowds ▸ Cutscenes ▸ Build / Play / Film / Build and Film «Закусочная»** (`DinerCutsceneBuilder`, times in `T`). The set is an instance of the level prefab with its gameplay groups and `NightLighting` off, so the level builder rebuilds the scene. The crowd is `DineryLevelBuilder.StoryCrowd`: skinned bodies taken from the mob prefabs.

| Time | Shot |
|---|---|
| 0–7.8 | Dolly in behind Ray at the height of his hands: shotgun, lamps, neon, the crowd |
| 7.8–11.4 | From the side: zombies beat at the door, one with its head (`SlowZombie@Zombie Headbutt`, only in the cutscene, `HeadbuttAt`) |
| 11.4–15.6 | Ray walks: «Джоди, детка, я иду» |
| 15.6–20.6 | Over the shoulder: one zombie turns round, Ray raises the gun: «Ребята, кухня закрыта» |

Sounds: `diner()` in `ArtSource/make_cutscene_media.py`. The film starts through `playModeStartScene`, so the open scenes keep their unsaved changes.

K1 walk: `CutsceneCharacters.RelaxedWalk` (`armsDown`, `armsSwing`, `armsStride` = how far the arms swing). In the diner intro and K2
Ray walks like in the winter intro: `CutsceneCharacters.GunWalk` = `_Animations/Player/Unarmed_Walk.anim`. In the diner intro he carries the shotgun by its forend
(`CutsceneCharacters.CarryByForend`: fitted to the hand in one pose of a clip, nearly level, the stock behind the hip). It
is swapped for the game grip when he raises it. In K2 the AR he found on the diner level is on his back all the time
(`CutsceneCharacters.SlingOnBack`, on `Spine2`).

K1's mug on Ray's table and the crockery of the diner come from `DinerProps` (Docs/DinerLevelFeature.md ▸ Props).

## Night shift (K2)

`Cutscene_NightShift.unity`, 129.9 s, a draft, before «Запертая дверь» (`Level_Key._cutsceneBefore`, set by `Attach()` and by the level builder). **Tools ▸ Crowds ▸ Cutscenes ▸ Play / Film / Build and Film «Ночная смена»** (`NightShiftCutsceneBuilder`, the dining room in `.Room.cs`). All lines and moments are in `Script()`: a longer line moves everything after it. Text: `Docs/Story/Cutscenes.md`.

| From | Shot |
|---|---|
| 0 | Night, the front door: its −Z leaf (`DoorLeaf` of the level) opens a crack, the muzzle comes out at Ray; two dead zombies on the lot |
| 10.3 | The dining room (300 m aside in the same scene; only it or the street is in view) |
| 18.2 / 27.3 | Jody with the shotgun / Hale on the seat with the case |
| 43.8 | Ray's bite, the shotgun goes up again |
| 60.2 / 90.8 | Hale's plan, he dies / they wait, he doesn't rise |
| 102.3 / 109.5 | Dawn outside / the road, the mountain, the sewage plant |
| 119.8 | Jody, behind Ray's right shoulder since the dawn, leans in and hugs him (`Jody_Kiss` slowed and held in its middle, long fades, then her idle from `T.Part` before they go; her left hand on his shoulder, the right one on his upper arm: `Hold` + `AddHold`), they leave |

- Hale: `Hale.prefab` (**Content ▸ Build Hale**, `CutsceneCharacters.BuildHale`, Humanoid from `Assets/Model/Hale`, clips `Hale_Sit`, `Hale_SitBack`,
  `Hale_Walk`, `Hale_InjuredWalk`; sheet: **Debug ▸ Render Hale Sheet**). He sits in `Hale_Sit`, the case at his right with the right hand
  on its lid, the left forearm on the table; the shot «Over» (from Ray's «Где их взять?» to Hale's «Я учёный…», `T.Over`–`T.Back`) shows
  Ray once from above and behind Hale's seat (his back, the case on the right, Jody at the left edge), lit by a fill lamp shown only then; while he speaks he straightens up and turns head and chest to Ray (`CutsceneActor.LookAt`: target, spans, yaw
  limit, raise, chest share).
- Jody's shotgun: `CutsceneActor.Carry` with `CutsceneCharacters.LongGun`: a fist round the grip (finger joints bent from the T-pose), the left wrist always
  on the forend; lowered = the barrel goes between the hands of `Jody_RifleIdle`, aimed = the chest turns until the barrel points at the target (Ray, the dead Hale). The spans of `Aim` repeat the times of her cues.
- Jody with the gun lowered: `Jody_RifleIdle` while she speaks, `Jody_Tablet` ("Standing Using Touchscreen Tablet") in silences of 3 s and more
  (legs, body, head); the arms are a layer (`ArmsMask`) that stays in `Jody_RifleIdle`. The spans come from `Lines` (`Calm()` in `Jody()`).
  Clips added to `JodyClips` later are imported by `ImportJodyClips()` without rebuilding the prefab.
- The booths at −Z (`Booth(…, -1f, …)`): the outer two are in the shell, the middle one (`NearBoothX`) with its crockery is in `_nearSide`, hidden
  in the shot «Enter», which looks through there. No lamps of their own.
- The room: plain windows (no boards, no blinds); the front pane at `DineryLevelBuilder.BrokenWindowZ` is shot out, a table turned over on
  another one blocks it (`DinerProps.BrokenWindow`, the same pane is broken on the level); vinyl booths, formica tables, mugs, plates,
  glass and broken plates on the floor (`Crockery()`); the front doors seen from inside, jammed with a chair under their push bars
  (`FrontDoors()`), the +Z leaf cracked (`DinerProps.CrackedDoor`, on the level too); the empty booth's table on a snapped leg, its wall end on the bracket, the other on the floor (`BrokenTable()`); a pane
  over it cracked round a bullet hole (`DinerProps.CrackedGlass` = middle of `Windshield_Cracks.png`); blood under Hale, on his seat,
  drops from the door, by the window and the kitchen (`Blood()`: one mesh on `Sprites/Blood.png`).
- Outside: four dead zombies (`Bodies()`, mob bodies in the last frame of `die`, lowered onto the lot by the lowest point of the baked
  skin); Jody's shotgun is shown only until `T.Dawn`. Jody's bandage is not made yet (TODO in `Docs/Story/ModelsNeeded.md`).
- `CutsceneActor.Hold(…, fade, to)` and `Slump(at, upright)` were added for it. Subtitles longer than 60 characters get a taller plate (all cutscenes).
- `CutsceneCharacters.BuildJody()`: Jody has 11 materials = 11 draw calls.
- `JodyModelFix` (AssetPostprocessor on `Jody.fbx`): the left apron strap of the model is mirrored with its faces inward; on import its
  triangles are turned back (winding + normals), for both Jody prefabs.

**Diner intro, the crowd.** The head-butting zombie is pushed back from the door until no vertex of it passes the door face (x 11.27) in
any of 16 samples of its clip. Three Fast runners cross the lot to the crowd (shown from their start, run → attack → idle) and a layer of
existing sounds (death moans from `_Sounds/Deaths`, the winter roar, `Crowd/zombie_run_loop`) makes the crowd sound bigger than it looks.

**K2, the hug** is filmed from the front, off Jody's side («Hug», `T.Go` → `T.Leave + 0.9`), both faces in the frame; then «Go» from
behind as they leave. Both arms are nearly straight and the hands lie in line with them (left around his back, right on his
chest: «HugBack», «HugChest» on his Spine2); a spot too near her shoulder folds the elbow and the wrist. `LookAt` brings her face down to his.
The whole part outside at dawn was cut from 51 s to about half: four lines instead of eleven, the way to Bob's park in two of them. The menu boards over the counter are textured: `Dinery_menu_1..3` (chalk, items and prices, 512 px, drawn by
`ArtSource/make_dinery_textures.py`, material `DinerProps.MenuBoard(n)`, a little self-lit).
