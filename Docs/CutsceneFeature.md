# Cutscenes

Story cutscenes as separate scenes, no ECS: camera shots, acting characters, a television that lights the room, caption, sound.
The plan and the lines: `Docs/Story/Cutscenes.md`. Done so far: **K1 «Звонок», all of it** (77 s), without voices: the lines are subtitles.

**Not connected to the game yet:** the scene isn't in the build settings and nothing starts it; at the end (or on skip) it loads the main menu.

## Watch, change, film

| What | How |
|---|---|
| Play it | **Tools ▸ Crowds ▸ Cutscenes ▸ Play «Звонок»** (Esc / Enter / Start / B skips) |
| Look at one moment | open `Assets/Scenes/Cutscene_Call.unity`, object `Cutscene`, slider **Preview** |
| Move a camera | `Camera marks` ▸ `<number> <shot> from / to` (lost on a rebuild: copy the numbers to the builder) |
| Rebuild the scene | **Cutscenes ▸ Build «Звонок»** (`CallCutsceneBuilder` = shots, `.Room.cs`, `.Park.cs`, `.Night.cs` = the call, Bob, lines, sounds, all times in `T`) — makes the scene anew |
| Rebuild Ray and Bob | **Content ▸ Build Cutscene Characters** (also a part of the scene build) |
| Pictures and sounds of the TV | `py ArtSource/make_cutscene_media.py` (from `ArtSource/Cutscene`) |
| Film, the Editor is open | **Cutscenes ▸ Build and Film «Звонок»** (or `Film`): frames in `Temp/Previews/film`, the sound is muted meanwhile, the scene that was open comes back. Single frames: a line `1.5,9,20` in `Temp/AgentBridge/stills.txt` (delete it for the film) |
| Film, the Editor is closed | batch mode without `-quit`: `-executeMethod Crowds.EditorTools.CutsceneRecorder.BuildAndFilm` (or `Film`), env `CROWDS_OUT` = folder; `CROWDS_STILLS=1.5,9,20` = single frames. Then `py ArtSource/cutscene_video.py <folder>/film out.mp4` |

## Parts

- `CutscenePlayer` — shots (`From`/`To` marks, fov, focus, street or room), caption, veil, sound, skip. The picture is a pure function of
  time, `Evaluate(t)`, so scrubbing and filming match Play mode. The caption has its own overlay camera in the stack (no depth of field on it).
- `CutsceneMover` — anything that moves: keys (smooth, `Stop`, `Cut` = a jump hidden by a change of the shot), `Shown` from–to, a shake
  (the buzzing phone), `SetWheels` (they roll by the way driven, summed from the last `Cut`). The builder cuts the wheels off the baked
  pickup with `VehicleDebrisBuilder.Wheels`.
- `CutscenePlayer.Lines` (subtitles: name, colour, text in Russian and English, from–to; the language is `GameLanguage` = the menu's picker) and `Noises` (a sound at a moment, never muffled).
- `CutsceneTv` — channels by time (picture, a zoom that grows till the end of the channel: `Zoom`, `ZoomAt`, sound, colours of the left / middle / right third measured from the picture by the builder,
  flicker, beat). Three spot lights with soft shadows across the screen + a weak bounce; outside the same colour glows in the trailer's
  windows. A switch = `Crowds/Tv Screen` glitch + `tv_glitch` + a blink of the light.
- `CutsceneActor` — clips by time with cross-fades (Playables, no controller); `From` + `Span` of a cue = only a piece of the clip, there and back
  without a seam (Ray standing still = the end of `Ray_Argue`, 18.8–20.7 s). `Rate` = its speed. `SetLayer(mask, cues)` puts parts of other clips on top: on the phone
  his legs and back sit, head and arms are `Ray_Phone` 23.2–26.6 s, from «Что случилось?» on 7.5–8.1 s very slowly: the left hand lies still
  (`Ray_PhoneMask`). `Hold`: the phone is a child of the head, the arm is bent to it (two bones). Also breathing, head sway, a tap on the remote.
- `RayHome.prefab` = Ray in this cutscene: T-shirt, sweatpants, sneakers; own Humanoid avatar, the same `Ray_*` clips. The model is
  `ArtSource/Mixamo/SurvivorHome.fbx` → `Assets/Model/SurvivorHome` (its textures at 1024, the white cloth darkened by ~40 % or the
  television burns it out).
- `Ray.prefab` (Humanoid, 1.72 m: `Ray_Sit`, `Ray_SitFacepalm`, `Ray_Phone`, `Ray_Argue`) and `Bob.prefab` (Generic, 1.9 m: `Bob_Idle`,
  `Bob_Talking`, `Bob_Pointing`, `Bob_AngryPoint`) in `Assets/_Prefabs/Npc`. Outside Ray wears his game outfit (`Ray.prefab`);
  he walks with the player's `Unarmed_Walk`, the mover's speed is measured from the clip's feet (`CutsceneCharacters.Stride`).
- `SoftMesh` — rounded boxes (`steps: 1` = a low-poly chamfer, used by the television) and takeaway cartons.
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
| Park at night, fire behind the forest | 3.4–7.8 | weather from 6.6, muffled by the wall |
| Room from behind the sofa | 7.8–12.2 | talk show 9.0, "Please Stand By" 11.2 |
| Side view through the left wall: bored, then leans back to the music | 12.2–17.2 | music 13.2, sign-off 17.0 |
| "Programming will resume tomorrow" | 17.2–20.0 | |
| From behind, hand back to the face; the phone buzzes from 22.9 | 20.0–24.6 | |
| The phone crawls on the table, «ДЖОДИ» | 24.6–27.6 | |
| The call on the sofa: from behind (leaning back), side view (sits up), from behind closer; beeps at 43.1 | 27.6–45.4 | |
| Ray walks up to the pickup on the lawn while Bob is already shouting; stops | 45.4–50.0 | street |
| Bob: «Это газон…» | 50.0–54.2 | |
| Ray: «Боб, час ночи» | 54.2–56.4 | |
| Bob: «А газон, по-твоему…» | 56.4–62.6 | |
| The pickup backs over the sign «No parking» | 62.6–66.2 | |
| It leaves up the drive, Bob looks after it | 66.2–71.2 | |
| Bob with the crooked sign, «Ну и придурок!» ("What a dumb ass!"); two ticks climb the wall of his trailer; black | 71.2–77.4 | |
