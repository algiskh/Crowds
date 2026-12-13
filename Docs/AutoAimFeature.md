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

An enemy behind a breakable (crate, dumpster) has its score multiplied by `CoveredFactor`: the cover would take the
bullets, so anyone in the open goes first.

**Breakables.** A crate, dumpster, fence section and so on becomes the target when its nearest side is within
`BreakableRange` (4 m) and no valid enemy is within `ThreatRange` (9 m). Only those that bullets can damage count
(`BreakableDamageSources.Bullet`). A boss that is a breakable (the tick nest) is picked from the full `Range` and gives
way only to enemies within `BossThreatRange` (5 m). The gun points between the nearest side and the middle.

## Target marker

`TargetMarkerSystem` (right after `AutoAimSystem`) + `TargetMarker` + `Resources/TargetMarker.shader`: a ring on the floor
and an arrow over the target that shows through a crowd, red for enemies, amber for breakables, with a short pop on a
new target. Two unlit meshes = two draw calls. On touch the crosshair is hidden while a target is locked.

## Aim

`AutoAimComponent.Direction` (flat) turns toward the target at `TurnSpeed`°/s. With no target it follows
the movement direction (`FollowMoveWithoutTarget`) or holds. The cursor is placed at the screen
projection of `player + Direction × max(MinAimDistance, targetDistance)` (or `IdleAimDistance` with no
target).

## Hard lock on touch

With the on-screen controls (`MobileInput.Enabled`) and `AutoAimSettings.LockOnTouch` there is no manual override: the right
stick is a fire button (`MobileStick.ButtonOnly`, the knob doesn't move). Before that a thumb sliding a little on the fire
button counted as manual aim and switched auto-aim off for a second. Players who want to aim by hand turn auto-aim off.

## Auto-fire on touch

`GameSettings.AutoFire` (on by default, row **Автоогонь** in the gameplay settings and the pause menu, touch only):
`InputSystem` fires by itself while `AutoAimComponent.CanFire` is set. `AutoAimSystem` sets it when the locked enemy is
within `AutoFireAngle` (10°) of the barrel and within the gun's reach (bullet speed × lifetime; shotguns only
`AutoFirePelletReach` = 60 % of it). Crates are never shot by themselves (ammo), bosses are. No auto-fire while a
grenade is being aimed. The fire button works as before.

A gun loaded shell by shell (the shotgun): while it reloads, auto-fire waits for half the magazine (`AutoFireShellShare`) instead of
firing every single shell, unless the locked mob is closer than `AutoFireShellBreakRange` (2 m). The player's own fire press
interrupts at once (`RequestFireComponent.Auto`, `WeaponFireSystem.HoldAutoFire`).

**Reloading is the player's call.** Nothing reloads early by itself; a low magazine (≤ 40 %) with spare ammo makes the touch
reload button pulse (`Docs/MobileSticksFeature.md`). Only an empty magazine is still reloaded by the trigger / auto-fire.

## Manual override (mouse, gamepad)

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
  override only with `LockOnTouch` off; holding it fires at the auto target.
