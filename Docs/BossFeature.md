# Bosses — top boss bar + tentacle strike

A boss is any object with health that carries a `Boss` component. While the player is on the boss's platform the
top of the screen shows the boss's **name and health bar**, and the boss's attacks are active. Today there is one
boss: the **tick nest** of "Комендантский час" (`Docs/CurfewLevelFeature.md`), with a flexible **tentacle** that
slams toward the player after a telegraph.

| Thing | Where |
|---|---|
| `Boss` MonoBehaviour | `_Scripts/Boss/Boss.cs` — `DisplayName`, `ZoneId` (LevelZone id of the platform), `EngageRadius` (fallback without a zone, XZ), `Tentacles` |
| `BossTentacle` MonoBehaviour | `_Scripts/Boss/BossTentacle.cs` — attack tuning (reach, width, damage, windup, commit time, strike/down/retract times, cooldown, first delay, impact/trail effect ids), shape (root height above the floor, idle/rear heights, radii), procedural tube mesh, ground telegraph |
| `BossComponent` / `BossTentacleComponent` / `BossTentaclePhase` | `ECS/Components.cs` (region Boss) |
| `BossSystem` | `ECS/BossSystem.cs` — engagement, bar, tentacle state machine + hit; registered after `TickSystem` |
| `BossBar` | `UI/BossBar.cs` — runtime overlay (own Canvas, sortingOrder 445), Neon style |
| Nest prefab | **Tools ▸ Crowds ▸ Content ▸ Build Tick Nest** (`TickNestBuilder`) adds `Boss` ("Гнездо клещей", radius 17), the `Tentacle` child and `TentacleTelegraph` (+ `_Materials/Fx/TentacleTelegraph.png/.mat`, `Props/Meshes/TentacleTelegraph_Strip.asset`) |

## Registration

`BreakableSpawnSystem.RegisterBreakable` (scene-placed and pooled breakables) calls `BossSystem.Register` when the
view has a `Boss`: `BossComponent` goes on the breakable's entity (its `HealthComponent` is the boss's health) and
one entity with `BossTentacleComponent` (packed reference to the boss) per tentacle. A mob boss would call the same
`Register` from `MobSpawnSystem` — nothing in `BossSystem` is breakable-specific.

## Engagement and the bar

- **Engaged** = the player is inside the `LevelZone` with `Boss.ZoneId` (looked up in `MissionComponent.Zones`), or,
  with no zone set / found, within `EngageRadius` of the boss. The Curfew builder sets `cf_alley` (the yard) on its
  nest instance; the prefab default is the 17 m radius, which also covers the yard of the current level prefab.
- **Bar**: the nearest engaged living boss. Name in upper case (Display font), pink fill + pale damage trail (catches
  up after 0.45 s), white flash per hit. Fades in/out (0.35 s, unscaled). Top offset 132 px under the objective
  banner on mission levels, 24 px otherwise. When the shown boss's entity disappears (destroyed) the bar drops to 0,
  holds 1.2 s and fades. Hidden at once during the fail sequence.

## Tentacle attack

`Idle → Windup → Strike → Down → Retract → Idle`:

| Phase | Default | What happens |
|---|---|---|
| Idle | cooldown 2–4 s (first strike 2 s after engaging) | sways, tip turns slowly toward the player; strikes only if engaged and the player is within reach (8.5 m from the root) |
| Windup | 1.25 s | rears up and trembles; ground strip (reach × 1.5 m) **orange while it tracks the player**, then for the last **0.6 s (CommitTime) red and pulsing with a fill growing to the tip — the aim is locked, step aside** |
| Strike | 0.16 s | whip slam (root first, tip last, arcing over). At the end: player inside the strip (± half width + 0.4 m) takes 30 damage (`RequestDamageComponent` with source → hit marker / vignette); `FatmanMelee` at the tip, `blood` along the line, plus a row of **blood-slime puddles** (`BloodTrail`, the blood blob's trail: slows the player, 4.5 s; `RequestMoldTrailComponent` → `MoldBlobSystem`'s pool) |
| Down | 0.7 s | lies on the ground, writhing |
| Retract | 1.6 s | slithers back like a snake: the root pulls first, the tip drags along the floor, side waves run down the body (`Slither*` constants) |

## Second phase (`Boss ▸ Rage`)

From 50 % health (`RageHealth`), while the player is on the platform:

- **Attack rate ×1.33** (`RageAttackRate`): a full tentacle cycle 6.7 → 5.0 s on average. Only the pause shrinks
  (`BossTentacle.NextCooldown(rate)`); the telegraph and the dodge window stay.
- **Blood blobs** (`Brood`): 2 at once, then one every 8 s; none while 4 (split pieces included) are alive. They fly out
  of the side facing the player. They and their pieces are `ExtraMobComponent`, so survivors locked in the yard don't
  hold the next waves.

When the boss dies the tentacle shrivels and sinks (0.6 s, `BossTentacle.Die`) and its entity is deleted. Paused /
frozen world = frozen tentacle (game delta time).

The tentacle has no collider: bullets pass it and hit the body. Its mesh (18 rings × 10 sides) is rebuilt every frame
in local space; the telegraph uses a `MaterialPropertyBlock` for its colours.

## Adding a boss

1. Put `Boss` on the object with health (a `Breakable` root today), set the name and the zone id / radius.
2. Optional attacks: a child with `MeshFilter` + `MeshRenderer` + `BossTentacle` (pivot = tentacle root, set
   `_baseHeight` = its height above the floor) and a telegraph child built like `TickNestBuilder` does; list it in
   `Boss._tentacles`.
3. New attack types: a new view + component + phase loop in `BossSystem` (or its own system), created in `Register`.

## Not checked

Compiled and the nest prefab was rebuilt, but the fight was **not played in Play Mode** yet: check the bar layout
under the objective banner, the tentacle look (poses, scale against the mound) and the dodge timing/damage.
