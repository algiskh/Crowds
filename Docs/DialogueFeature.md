# Dialogues

Lines at the bottom of the screen with the speaker's face, over the live world: the camera doesn't change, mobs don't
stop (start dialogues in quiet moments). The player can't move, shoot or turn, only skip.

## Use

`world.StartDialogue(config)`; while it runs `world.IsDialogueActive()` is true.

- `DialogueSpeaker` (Create ▸ Crowds ▸ Dialogue ▸ Speaker): name, portrait, accent colour, side of the screen. **No portrait
  yet = the first letter of the name**; put a square sprite into the `Portrait` field.
- `DialogueConfig` (… ▸ Dialogue): the list of lines (speaker + text). Long text shrinks to fit.
- Assets: `_Data/Dialogues`. `Intro` and its speakers are created once by **Build Winter Level** and never overwritten.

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
