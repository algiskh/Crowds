# Crouching behind cover

The player ducks behind a low cover **by himself**: the same on a PC, a gamepad and a phone, no new button.
`PlayerCrouchSystem` (between `InputSystem` and `PlayerSystem`), state in `CrouchComponent { Cover, Down, Low }`, settings `PlayerConfig.Crouch`.

## Rules

| What he does | What happens |
|---|---|
| stands still within 1.1 m of a cover 0.8–1.5 m high, a shooter behind it (≤ 30 m) | ducks after 0.12 s |
| fires | rises above the cover (~0.2 s), the shot waits for that; the bullet leaves over the edge |
| lets go, or the magazine runs out | down again (0.35 s after the last shot; at once when reloading) |
| auto-fire on touch | stays up while there is a target; a hit puts him down for 1.2 s |
| moves, strikes, charges a grenade, a zombie within 4 m | on his feet |

- Cover = any `BulletBlocker` of that height (`Top`, `FlatSqrDistance`). Shooter = a liquidator or a ranged mob. Without shooters nothing changes, so
  the levels with zombies only play as before.
- While down: bullets that came over **his** cover miss (`IsPlayerCovered` in `BulletOverlapSystem`); from the side or the back they hit. Grenades hit always.
- The liquidators see his chest at 0.7 m down and 1.5 m up (`LiquidatorSystem._chest`), so a hiding player is flanked and gets grenades.
- Auto-aim looks from above the cover (`AutoAimSystem`).
- One hint at the first time (`FirstHintSystem`, key `cover`).

## Animation

**Tools ▸ Crowds ▸ Content ▸ Setup Player Crouch** (`PlayerCrouchSetup`) adds the `Crouch` parameter and state to `Player.controller`; only adds, safe to
re-run, needed again if the controller is made anew. Legs: the liquidators' `idle crouching`; the arms keep the gun (upper-body layer), the back bends 14° in code.

## Check

**Debug ▸ Check Player Crouch In Play Mode** (`PlayerCrouchCheck`): on the liquidator probe with the touch controls; `[Crouch check]` in the console, frames
`Logs/Crouch_*.png`. 2026-12-24: 11.8 of 12 s down, ~100 shots at him, no bullet hit, 2 grenades did (114 HP): hiding for long doesn't pay. 0.18 s from the
press to the first shot, down 0.36 s after the release. The feel on a phone and with a mouse is not checked yet.
