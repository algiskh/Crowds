# Pause menu

Esc (or gamepad Start, or the touch **II** button) during gameplay pauses the game and opens a menu with
**Продолжить** (continue), **Камера** (camera distance/tilt over the live level — `Docs/CameraSettingsFeature.md`) and
**Главное меню** (main menu). Esc again or Continue closes it; on the camera page Esc goes back to the card.

| Part | File | Role |
|---|---|---|
| `Pause` action | `Assets/InputSystem_Actions.inputactions` (Player map) | `<Keyboard>/escape`, `<Gamepad>/start`. Optional: without it `PauseMenuSystem` falls back to `Keyboard.escapeKey`. Shows up in the controls settings list like the other actions. |
| `PauseMenu` | `_Scripts/UI/PauseMenu.cs` | Runtime-built UGUI overlay (no prefab, like `LoadingScreen`): dim, title, two buttons with `UniText` labels (font borrowed from a scene label), sorting order 900 (below the fail veil 1000). Creates an `EventSystem` + `InputSystemUIInputModule` if the scene has none. Buttons only raise `ContinueRequested` / `MainMenuRequested`. A rounded frame matches the win/fail windows (`MPImage`: radius 25, 5 px black stroke) and has a **frosted-glass** inside. On open the canvas stays hidden until the end of the frame. Then the screen is captured once (`ScreenCapture.CaptureScreenshotIntoRenderTexture`, flipped where UV starts at the top), downsampled ×4 and blurred with a 3-level dual-Kawase chain (`Resources/Shaders/UIFrostBlur.shader`). The result is shown in a `RawImage` under an `MPImage` mask, with `uvRect` = the panel's screen rect, plus a dark tint. The world is frozen while paused, so the snapshot stays valid and the blur costs nothing per frame. The RT is released on close. |
| `PauseMenuSystem` | `_Scripts/ECS/PauseMenuSystem.cs` | Owns the menu (`PauseMenuComponent` singleton). Toggle → `RequestPauseComponent` / `RequestUnpauseComponent` with `SignalSource.UI`. Registered right before `PauseSystem`, so the pause applies the same frame. Doesn't open when the game is already paused (win/fail windows), during the fail sequence or while `InputLockComponent.Locked`. Main menu: `Time.timeScale = 1`, `SceneManager.LoadScene("MainMenu")`. |

The pause itself is the existing flag (`PauseStateComponent.IsPaused`, timeScale stays 1): every system already checks
it; the cursor is shown by `AimVisualizerSystem`, the player body freezes via `PlayerAnimator.SetPaused`.

## World freeze

The pause menu pause (`PauseStateComponent.PreviousSource == SignalSource.UI`) freezes the world:
`world.IsWorldFrozen()` / `world.GameDeltaTime()` (`ECS/Extensions.cs`, 0 while frozen) are used by `MoveSystem` and
`FollowSystem` (early return), `BulletSystem`, `BulletOverlapSystem`, `ModifiersSystem` (DoT/buff timers), `LootSystem`
(despawn timers), `EffectsSystem` (lifetimes/delays), `DecalSystem`, `CrowdRenderSystem` (VAT clip time);
`AnimationSystem` skips (its `SetAnimation` would reset `Animator.speed`). `WorldFreezeSystem` (registered last) sets
every playing `Animator` (except the player body — `PlayerAnimator` pauses itself) to speed 0 and pauses playing
`ParticleSystem`s, restoring exactly those on resume. Win/fail pauses (`SignalSource.EndGame`) don't freeze: mobs
finish switching to Idle there. Trails still fade during the freeze (their age is wall-clock).

## Shared frosted glass

The capture + blur lives in `_Scripts/UI/FrostGlass.cs` (`FrostGlass.CaptureBlurred` / `ScreenUv` / `Release`, `DefaultTint`), used
by `PauseMenu` and by `FrostGlassPanel` (`_Scripts/UI/FrostGlassPanel.cs`), which the **win/fail windows** attach in `Awake` to their
rounded `Panel` (`_glassPanel` field, empty → the child named "Panel"): the panel's MPImage turns into a shape-only `Mask`, children
`FrostGlass` (RawImage) + `FrostTint` go first, `FrostFrame` (stroke = the panel's old outline, `maskable = false`) last, all with
`LayoutElement.ignoreLayout` (the panel has a VerticalLayoutGroup). `Show()` → `FrostGlassPanel.Open(canvas)`: the window canvas is
hidden until the end of the frame, the snapshot is taken (with the fail veil in it), then the window appears. Win/fail don't freeze the
world, so whatever moves behind the panel isn't followed by the (static) glass.

