# Camera settings (distance + tilt)

The player chooses how far the camera sits from the player and how steeply it looks down. The options are on PC and
Android, in two places:

- main menu ▸ **Настройки ▸ Графика**: − / + rows plus a live preview of a standing zombie;
- pause menu ▸ **Камера**: the same rows over the live, frozen level, so the player with their gun is seen in the new
  framing at once.

The options are offsets from each level's own framing (the scene camera), so a level keeps its look at the defaults.
Yaw never changes. The levels are dressed for one viewing direction: camera-side house rows, the void mask, spawns just
off screen. Rotating around the player would show their unfinished sides.

## Options (`GameSettings`, PlayerPrefs)

| Option | Key | Steps | Meaning |
|---|---|---|---|
| `CameraDistanceStep` | `settings.camera.distanceStep.v1` | −5..+3, 5 % each (75 %..115 %) | Offset length relative to the level's framing |
| `CameraTiltStep` | `settings.camera.tiltStep.v1` | −3..+6, 4° each (−12°..+24°) | Pitch change; + = steeper, closer to top-down |

`GameSettings.ResetCamera()` sets both back to 0. `GameSettings.Version` goes up on every change, so per-frame
readers compare it instead of subscribing to `Changed`.

Zooming out is capped at +15 %: mobs spawn just off screen, and a wider view would show them appearing.

## Math: `CameraView` (`_Scripts/CameraView.cs`)

`Compute(baseOffset, baseRotation, out offset, out rotation)`:

- **Tilt** orbits the camera around the player, about the camera's horizontal right axis. Offset and rotation turn
  together, so the player stays at the same place on screen. The final pitch is clamped to 28°..80° (or to the base
  pitch, if that lies outside this range).
- **Distance** scales the offset. The camera slides along its line to the player, which again keeps the player in
  place on screen.

`DefaultOffset` / `DefaultRotation` / `DefaultFieldOfView` hold SampleScene's framing: camera minus player =
(10.13, 11.01, 1.45), pitch ≈ 44°, ~15 m, FOV 60. The menu preview uses them. If the scene camera moves, update them.

## Gameplay: `CameraViewSystem` + `CameraViewComponent`

- `EntryPoint` creates the `CameraViewComponent` singleton next to the camera follower. It holds the camera, the
  player, the follower entity (`EcsPackedEntity`), the base offset/rotation read from the scene at start, and
  `AppliedVersion = -1`.
- `CameraViewSystem` is registered after `CameraShakeSystem(apply: false)` and before `FollowSystem`. When
  `GameSettings.Version` changes, and once at the start, it:
  1. writes the new offset into the follower's `FollowerOffset`;
  2. snaps the camera (position + rotation).

  The snap is what makes the pause-menu preview work: the world is frozen there, so `FollowSystem` returns early.
- **Follow lag scales with the distance.** The camera follower moves at `MainHolder.CameraSpeed` (4.1 m/s, slower than
  the player's 5.5), so while running it trails by up to `FollowTarget.MatchSpeedDistance` (3 m, set in `EntryPoint`).
  A fixed 3 m let the player run almost to the screen edge at 75 %. `CameraViewComponent.BaseLag` / `BaseThreshold`
  keep the level's values, and `CameraViewSystem` sets `MatchSpeedDistance` and `Threshold` to them × (offset length /
  base offset length): the player keeps the same share of the screen at any zoom.
- Systems that work from the camera follow automatically: camera-relative movement in `InputSystem`, billboards in
  `LookAtCameraSystem`, `SeeThroughSystem`, the aim ray.

## UI

- **`SettingsStepperRow`** (`UI/Settings`, runtime-built by `Create`): row body + name, round – / + `NeonButton`s
  around the value.
  - `Bind(get, set, min, max, format)` connects it to a value.
  - At the end of the range a button is dimmed (CanvasGroup 0.35) but stays selectable, so the gamepad focus never
    falls out of the row.
  - `SetVertical(up, down)` sets the gamepad navigation to the rows around it.
- **`CameraSettingsPanel`** (`UI/Settings`): the shared block. It holds the optional "КАМЕРА" caption, the Дистанция
  (`100 %`) and Наклон (`+8°`) rows, and a Сбросить ghost button. It refreshes itself on `GameSettings.Changed`.
  `FirstSelectable`, `ResetButton` and `LinkOutside(above, below)` handle gamepad navigation.
- **Main menu.** `SettingsMenu.BuildCameraTab()` runs in Awake, at runtime, so there is no scene rebuild. It finds
  the tab view named `_cameraViewName` (`GraphicsView`), removes the "Настроек графики пока нет" placeholder and adds:
  - on the left (fixed 484 wide): the **Качество** row (`Docs/GraphicsQuality.md`), the panel, a hint;
  - on the right: a rounded frame with **`CameraPreview`**.

  The tab's `FirstSelectable` becomes the quality – button.
- **`CameraPreview`** (`UI/Settings`, on a RawImage). While enabled, i.e. only while the Графика tab is open, it
  builds a stage at y = −400, out of every other camera's view:
  - a 40 m Lit grid floor with 1 m cells (procedural texture);
  - a warm point light;
  - a copy of a standing menu mob (`MenuBackdrop.PreviewMobTemplate()`: the first poser's mob root) playing Idle,
    turned toward the camera, with a blob shadow;
  - a camera rendering into a RenderTexture the size of the image.

  Fog is switched off for that camera only (`RenderPipelineManager` begin/end callbacks); post and shadows are off.
  Everything is destroyed on disable.
- **Pause menu** (`PauseMenu`). The card got a **Камера** button between Continue and Main menu; the card is now 455 px
  tall and gamepad navigation wraps around. The camera page is a panel on the left with the title, the
  `CameraSettingsPanel`, a hint and **ГОТОВО**. While it is open, the card is hidden and the dim is cleared (it still
  blocks clicks), so the level and the player stay in view. `CloseCameraPage()` (Готово, or Esc/Start through
  `PauseMenuSystem`) returns to the card and retakes the frosted-glass snapshot, since the view behind it changed.
- **Mobile pause button.** The touch controls had no way into the pause menu except the system Back button (= Esc).
  `MobileControls` now adds a round **II** button in the top-right corner (`PauseButtonOffset` −72, −72; size 84).
  It goes through `MobileInput.PressPause` / `ConsumePause` (read by `PauseMenuSystem.PausePressed`), and is hidden
  with the rest of the controls while paused.

## Not verified yet / things to check

- Nothing here has been run in the Editor or on a device yet: written and reviewed only.
- Main menu ▸ Настройки ▸ Графика:
  - the rows fit the panel;
  - the preview shows the zombie and the grid (the template comes from the menu posers);
  - the – / + buttons change the preview.
- Pause ▸ Камера on a level: the camera moves at once while paused; Готово / Esc returns to the card; the glass is
  fresh.
- The mobile pause button doesn't overlap the HUD in the top-right corner. Move it via `PauseButtonOffset` if it
  does.
- Extreme settings (75 %, +24°; 115 %, −12°): spawns stay off screen, and see-through still works.
