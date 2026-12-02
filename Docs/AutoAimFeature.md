# Auto-aim (mobile port prep)

The gun turns to the best visible enemy by itself. It's meant for the Android port (no mouse; touch
controls), but works on desktop too. The player switches it in **Settings ▸ Gameplay ▸ Автоприцел**
(`Docs/SettingsMenuFeature.md`).

## How it plugs in

All aiming already goes through one virtual cursor, `VirtualAimCursorComponent.ScreenPosition`:
`LookAtCursorSystem` turns the player toward the cursor ray's hit on the player-height plane (the muzzle,
and therefore the bullets, follow the player's rotation), `AimVisualizer` draws the crosshair there, and
`GrenadeThrowSystem` takes the throw direction from it. So auto-aim only **writes that cursor**, and
nothing else had to change.

- `AutoAimSystem` (`Assets/_Scripts/ECS/AutoAimSystem.cs`) is registered right **before**
  `AimVisualizerSystem`. When it has written the cursor it sets `AutoAimComponent.Engaged`.
- `AimVisualizerSystem` skips mouse and stick input while `Engaged` is set. It still records the mouse
  position into `PrevPosition`, so the cursor doesn't snap back to a resting mouse when auto-aim lets go.
  It also no longer crashes when `Mouse.current == null` (touch-only devices).

## Target selection

Every `RetargetInterval` the system scores the live mobs (`MobComponent` + `HealthComponent`, HP > 0,
GameObject active):

1. Within `Range` (XZ distance). The locked target is kept up to `Range × KeepRangeFactor`.
2. Inside the viewport, shrunk by `ScreenMargin`.
3. Line of sight: the segment at `SightHeight` must not cross any `BulletBlocker` (walls, closed gates).
   You can turn this off with `RequireLineOfSight`.
4. Score = `distance × (1 + AngleWeight × turnAngle/180°)`. The current target's score is multiplied by
   `StickyFactor`, so a new target has to be clearly better. The costly checks (screen, line of sight)
   run only for a candidate that would beat the current best.

The locked target is checked again every frame (it may have died, left range or the screen, or gone
behind a wall). The reference is an `EcsPackedEntity`, because mob ids are recycled.

## Aim

`AutoAimComponent.Direction` (flat) turns toward the target at `TurnSpeed`°/s. With no target it follows
the movement direction (`FollowMoveWithoutTarget`) or holds. The cursor is placed at the screen
projection of `player + Direction × max(MinAimDistance, targetDistance)` (or `IdleAimDistance` with no
target).

## Manual override

Manual aim gives the player control for `ManualOverrideTime` seconds. Manual aim means either of these:

- the mouse moved more than `MouseDeadZone` px in a frame;
- the aim action (`AimInputComponent.AimAction`, Look) was pushed past `StickDeadZone` from a device
  that isn't a mouse or pointer. That covers the gamepad and a future on-screen stick bound to the same
  action.

During the override `Direction` follows the player's real facing, so auto-aim resumes smoothly.

## Settings

- **Player option:** `Game.Settings.GameSettings.AutoAim` (`Assets/_Scripts/UI/Settings/GameSettings.cs`),
  stored in PlayerPrefs under `settings.gameplay.autoAim.v1` behind `IGameSettingsStore`. If the player
  never chose, the default is `Application.isMobilePlatform` (on for phones, off on desktop). The value is
  cached and read every frame, so changing it takes effect at once.
- **Tuning:** `PlayerConfig.AutoAim` (`AutoAimSettings`). `Enabled` is a design-side master switch.

## Hooks for the mobile port

- `AutoAimComponent.HasTarget` / `Target`: an auto-fire option or a highlighted on-screen fire button can
  read the lock.
- The on-screen sticks (`Docs/MobileSticksFeature.md`) are wired in. A deflected aim stick is manual
  override; holding it still fires at the auto target.
