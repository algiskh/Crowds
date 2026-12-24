# Dialogues

Lines at the bottom of the screen with the speaker's face, over the live world: the camera doesn't change. Running mobs stop
and stand idle and nothing spawns until it ends (`MobPathfindingSystem.HoldForDialogue`, `SpawnPointSystem`); shots, leaps and
strikes already begun go on, so still start dialogues in quiet moments. The player can't move, shoot or turn, only skip.

## Use

`world.StartDialogue(config)`; while it runs `world.IsDialogueActive()` is true.

- `DialogueSpeaker` (Create ▸ Crowds ▸ Dialogue ▸ Speaker): name, portrait, accent colour, side of the screen. **No portrait
  yet = the first letter of the name**; put a square sprite into the `Portrait` field.
  **Content ▸ Setup Dialogue Portraits** (`DialoguePortraits`) puts them onto all the speakers.
  Portraits: `Assets/Sprites/Portraits/` (512², rounded corners, background tinted by the speaker colour), made by
  `ArtSource/Persons/Avatars/` (model renders) or `ArtSource/Persons/Ray/tools/ava.py` (from a painted portrait); `ava_winter.py` there = Ray in the uniform, a render
  of `Ray_Winter` (`Speaker_HeroWinter`, the intro).
- `DialogueConfig` (… ▸ Dialogue): the list of lines (speaker + text). Long text shrinks to fit.
- Assets: `_Data/Dialogues`. `Intro` and its speakers are created once by **Build Winter Level** and never overwritten.

## Barks

`world.StartBark(config)` shows the lines in the same panel, smaller, over the running game: no input lock, no clicks, each line goes away after
2.5–6 s by its length. A dialogue or the player's death removes it. `DifficultyStage.ShotDialogue` = a bark after the player's first shot of
the stage (once its `Dialogue` is over); not repeated after a checkpoint respawn. First used in the tunnel (`Tunnel_FirstShot`).
`DifficultyStage.NearMobDialogue` = a bark once a mob `NearMobId` comes within `NearMobDistance`; `DialogueAsBark` shows the stage's `Dialogue`
itself as a bark. Both used on the highway (`Highway_Fatman`, `Highway_Smg`).

## Controls

| | Next line | Skip it all |
|---|---|---|
| Mouse / touch | anywhere | button «ПРОПУСТИТЬ» |
| Keyboard | Space, Enter, E | Esc (Android back) |
| Gamepad | A | B, Start |

A line ignores presses for 0.25 s after it appears, so that a double click doesn't eat the next one.

## Code

`ECS/DialogueSystem` (before `IntroSystem`) owns the `DialogueComponent` singleton (exists only while a dialogue runs),
holds `InputLockComponent` and restores its previous state 0.2 s after the end (the last press isn't a shot or a
pause). `UI/DialogueView`: runtime canvas. `LookAtCursorSystem` / `AimVisualizerSystem` / `MissionSystem` stand aside (no
turning, no crosshair, no objective banner). The player's death ends the dialogue. Pausing isn't possible during it.

Used by the intro's `Talk` phase (`IntroLevel ▸ Dialogue`, `Docs/WinterLevelFeature.md`) and by any stage of a level:
`DifficultyStage.Dialogue` + `DialogueDelay` (the tunnel, `Docs/TutorialLevelFeature.md`).

**First bite.** `LevelConfig._firstBiteDialogue` is a bark said once, after the first hit from a mob on the level (`FirstBiteSystem`; poison doesn't count, it waits for other lines to end). Used in the tunnel: «Укусил. Он меня укусил!»
