# On-screen sticks and buttons (mobile port)

Touch controls drawn with MPUIKit in the "Diner neon" palette: two floating sticks and three action buttons.

- **Left (cyan):** movement.
- **Right (pink):** aim by direction (twin-stick) and fire while held.

## When they show

`MobileControlsSystem` creates the overlay when both of these hold:

- `MobileInput.Wanted`, meaning one of:
  - `Application.isMobilePlatform` (a phone or tablet, and also the Unity **Device Simulator**);
  - **Tools ▸ Crowds ▸ Debug ▸ Force Mobile Controls**: an editor-wide toggle kept in EditorPrefs. It
    works in any scene and can be switched during Play.
  - **EntryPoint ▸ Debug ▸ Force Mobile Controls**: read every frame, but stored in `SampleScene`. When the
    game starts from `MainMenu`, `SampleScene` is loaded from disk, so an unsaved checkbox has no effect.
    That is why the first try "did nothing"; prefer the menu toggle.
- `PlayerConfig.MobileControls.Enabled`.

The overlay is visible only in live gameplay. It hides on pause, when input is locked and during the fail
sequence, and hiding releases both sticks. `MobileInput.Enabled` mirrors the visibility.

## Pieces

| File | Role |
| --- | --- |
| `Assets/_Scripts/Input/MobileInput.cs` | Static bridge UI → ECS: `Move`, `Aim` (screen-space, 0..1 after the dead zone), `AimHeld`, `Fire`, `Aiming`, `Enabled`, `Forced`. No fake Input System gamepad, because a virtual `Gamepad` would switch the UI to gamepad navigation and make the aim cursor move by speed. |
| `Assets/_Scripts/UI/MobileStick.cs` | One floating stick on a transparent touch zone (see below). |
| `Assets/_Scripts/UI/MobileButton.cs` | Round action button that tracks its own `pointerId`. `Pressed` fires on touch down, `HeldChanged` while the touch lasts, `SetAvailable` dims the button, and the visual scales to 0.9 while pressed. |
| `Assets/_Scripts/Editor/MobileControlsMenu.cs` | The editor menu toggle that sets `MobileInput.ForcedInEditor`. |
| `Assets/_Scripts/UI/MobileControls.cs` | Runtime overlay (Canvas, sortingOrder 420, with a `GraphicRaycaster`), styled like the other runtime overlays. |
| `Assets/_Scripts/ECS/MobileControlsSystem.cs` | Creates the overlay and shows/hides it. Registered right before `InputSystem`. |

### `MobileStick`

- Handles `IPointerDown`/`IDrag`/`IPointerUp`.
- **Press:** the base jumps under the thumb, clamped inside the zone.
- **Drag:** the knob travels up to `Radius`. Past the radius the base follows the finger. The drag
  threshold is off, so the knob reacts to the first pixel of movement.
- **Release:** the stick snaps back to its rest spot (`RestPoint`, normalized in the zone and re-applied
  every frame, so it survives resolution changes) and dims to `IdleAlpha`.
- **Multi-touch:** each stick follows only its own `pointerId`.

### `MobileControls`

The two touch zones cover the lower `ZoneHeight` of the screen, each `ZoneWidth` wide; the top stays free
for the HUD. Each stick is built from:

- **base:** a soft halo (`FalloffDistance`), a dark disc, a neon ring (`StrokeWidth`) and a faint
  dead-zone ring;
- **knob:** a glow and a filled disc with a light outline. The aim knob also has a ring mark.

All shapes are `MPImage`s made with `NeonUi.Shape` (corner radius = half the size, which gives a circle).

### Action buttons

The buttons sit around the aim stick and are anchored to the bottom-right corner. They are later siblings
of the touch zones, so a touch on a button never grabs the stick.

| Button | Look | Action |
| --- | --- | --- |
| **УДАР** | Pink, bigger | `MobileInput.PressMelee` → `InputSystem` treats it like the Melee action (cooldown included). The button dims while melee is on cooldown. |
| **ГРАНАТА** | Amber | Shows the grenade count (`×N`) and dims at zero, at the limit `×N МАКС` in amber; the HUD grenade slot is hidden on touch (`UISystem`), the shrapnel perk changes this icon instead. Holding it sets `MobileInput.ThrowHeld`, which `GrenadeThrowSystem` treats like holding Throw: charge with the landing preview, throw on release. The throw goes toward the current aim point (the auto-aim target or the stick direction). |
| **ПЕРЕЗАР.** | Cyan | `MobileInput.PressReload` → `RequestReloadComponent`. Pulses (disc flashes cyan, full opacity, swells; `MobileButton.SetHighlighted`) while the magazine is at 40 % or less, there is spare ammo and no reload is running (`MobileControlsSystem.ShouldReload`). |

Each button shows a white icon tinted with its colour:

- **melee:** `Sword_Bright` from the *Modern GDR* atlas;
- **grenade:** `M-67` from *Navidtbt Game Weapon Icon Pack*, White/256, with the count under it;
- **reload:** `Reload_Bright` from *Modern GDR*.

The icons are set in `PlayerConfig.MobileControls` (`MeleeIcon`/`GrenadeIcon`/`ReloadIcon`, size
`IconScale`). An empty slot falls back to the text caption.

`MobileControlsSystem` updates the grenade count and the melee cooldown every visible frame. Presses are
counters consumed once per frame by `InputSystem` (`ConsumeReload`/`ConsumeMelee`).

## Gameplay wiring

- **`InputSystem`.** Move = the stronger of the Move action and `MobileInput.Move`, so a real pad still
  works.
  - Fire = `MobileInput.Fire`, which means the aim stick is held (`FireOnAimHold`), or auto-fire at the locked enemy
    (`Docs/AutoAimFeature.md` ▸ Auto-fire on touch).
  - While the sticks are on, the asset's `<Touchscreen>/primaryTouch/tap` Attack binding is ignored;
    otherwise every touch of a stick would shoot. The `<Mouse>/leftButton` binding is ignored for the same
    reason: when testing with the mouse, a click on a stick would shoot.
- **`AimVisualizerSystem`.** While the sticks are on, mouse and gamepad aim are skipped. A deflected aim
  stick sets a camera-relative flat direction. The cursor is the screen projection of
  `player + direction × AimDistance`, re-projected every frame, so after release the crosshair stays in
  front of the player.
- **`AutoAimSystem`.** With auto-aim on the right stick is only a fire button (`AutoAimSettings.LockOnTouch`,
  `Docs/AutoAimFeature.md`). With `LockOnTouch` off, a deflected aim stick counts as manual aim; the mouse is ignored.
  - **Touch-and-hold without dragging** fires at the auto-aim target.
  - **Dragging** aims manually for `ManualOverrideTime`.

## Settings

All in `PlayerConfig.MobileControls` (`MobileControlsSettings`):

- **Sticks:** `Enabled`, `FireOnAimHold`, `BaseSize`, `KnobSize`, `Radius`, `DeadZone`, `IdleAlpha`,
  `ZoneWidth`, `ZoneHeight`, `RestPoint`, `AimDistance`.
- **Buttons:** `ButtonSize`, `MeleeButtonSize`, `ButtonIdleAlpha`, `Melee/Grenade/ReloadButtonOffset`
  (offsets from the bottom-right corner, reference pixels of a 1920×1080 canvas), and
  `Melee/Grenade/ReloadIcon` + `IconScale`.

## Not done yet (next steps of the port)

- A button for weapon pickup (Interact; only needed if `WeaponPickupRequiresInteract` is on).
- ~~A pause button on the HUD~~ — done: round **II** button in the top-right corner (`MobileControls`, `MobileInput.PressPause`/`ConsumePause` → `PauseMenuSystem`), see `Docs/CameraSettingsFeature.md`. The Android Back key also arrives as `Escape`.
- Safe-area insets (notches).
- A sensitivity/size option in Settings ▸ Gameplay.

The weapon panel of the HUD stands 100 units further left while the touch controls are in use (`WeaponUIView.SetBesidePause`), beside the pause
button.

## Display cutout

The game draws under the cutout (`androidRenderOutsideSafeArea`). `SafeAreaInset` (`UI/SafeAreaInset.cs`) moves an element anchored to a screen side
in by the cutout on that side, live when the phone is turned round. It is on the round buttons, the scene HUD (`HudTopLeft`, weapon, grenades), the
minimap, the left panels of the pause menu, the corners of the main menu and the skip button of cutscenes. The touch zones of the sticks stay as wide
as the screen. A new element at a screen side: `SafeAreaInset.Attach(it)`; its parent must cover the canvas. To see it in the Editor: Device Simulator.
