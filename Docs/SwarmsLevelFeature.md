# Survival level "Slow Swarms" — the old cemetery

`LevelSwarms`, built by **Tools ▸ Crowds ▸ Levels ▸ Build Slow Swarms Level** (`SwarmsLevelBuilder` + `.Scenery.cs`, on `VenueKit`).
Safe to re-run: rebuilds the prefab, keeps the stages of `Configs/LevelSwarms.asset` (30 s … 60 s, win after level7), only writes
its spawn window (`_spawnDistance` 12–62 m).

Replaced a bare 70 × 70 m plane whose bugs were: 5 of 10 spawn points 35 m under the floor (two of them also off the map), start loot
hanging 1 m above the ground, the `SlowStrong` preset on a stage that doesn't exist.

## Layout

- 68 × 68 m inside an old red brick wall: ~2.1 m on the far sides (−X/−Z, up on the screen), ~1.15 m on the camera sides.
  Stone caps, pillars, crumbled ends at the **8 breaches** (two per side, 5 m wide). The wall stops bullets.
- **No big obstacles on the field**: graves (ledgers, kerbs, mounds, fallen stones) are visual, ≤ 0.3 m, walked over. Standing
  headstones / crosses are a 1.9 m belt along the wall closed to everybody by one carving box per stretch (bullets fly over).
- Ground: soil, grass patches (`LevelTextures.Grass`) + tuft meshes, uneven gravel paths with flagstones meeting in a central clearing.
  Layer heights 0.01 / 0.02 / 0.04 — flat blood decals lie at 0.03 (`Docs/GraphicsQuality.md`).
- Outside (decor): the closed iron gate, a chapel, bare trees and stones, only behind the far walls.
- Cold dusk = `NightLighting` on the root; candles and grave lamps are emissive only, no extra lights.

## Spawns

One spawn point + a MobOnly apron outside each breach (the player can't leave through it). Cooldowns per breach: `Mobs()`.

| Mob | From stage |
|---|---|
| `Slow` | 1 |
| `NbcZombie` (orange suit, **not toxic**) | 2 |
| `SlowSoldier` | 3 |
| `SlowStrong`, `ZombieSoldier` (runs) | 4 |

Groups: `EarlySpawnSlowGroup` at 4 breaches (every 17 s in stage 2, then 26 → 22 s; set by the builder since 2026-12-13: expected inflow
1.7 mobs/s in wave 3 up to 2.3 in waves 6–7), `SoldierSquad` (3 × `SlowSoldier`, from stage 4) at 2.

**Graves that burst open** (`SwarmsLevelBuilder.Bursts.cs`): every fourth grave away from the edge is a `GroundBurstPoint` (bare mound with
a fallen wooden cross → pit, clods, coffin boards). At the start of waves 2–7 one of them blows up and 4–5 zombies climb out at once
(`BurstWaves`; two graves in waves 6 and 7). Mechanics: `Docs/LevelEventsFeature.md`. Effects `grave_burst` / `grave_rumble` are built from Epic Toon FX
`GibletExplodeDirt` + `DustDirtyPoof`.

## Rendering

`MergeDeco` turns ~2500 cubes into ~80 meshes: 17 m cells × flat (no shadows) / low / tall. `LevelRenderOptimizer` can't do it: its
reference scan treats every object that carries a `NavMeshModifier` as dynamic, so nothing under an "ignore" parent is merged.
