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
`Register` from `MobSpawnSystem` — nothing in `BossSystem` is breakable-specific. Since 2026-12-13 it does: a mob prefab
with `Boss` is registered in `MobSpawnSystem.CreateMob` (first one: `FatmanBoss`, `Docs/TrailerParkLevelFeature.md`).

## Engagement and the bar

- **Engaged** = the player is inside the `LevelZone` with `Boss.ZoneId` (looked up in `MissionComponent.Zones`), or,
  with no zone set / found, within `EngageRadius` of the boss. The Curfew builder sets `cf_alley` (the yard) on its
  nest instance; the prefab default is the 17 m radius, which also covers the yard of the current level prefab.
- **Bar**: the nearest engaged living boss. Name in upper case (Display font), pink fill + pale damage trail (catches
  up after 0.45 s), white flash per hit. Fades in/out (0.35 s, unscaled). Top offset 132 px under the objective
  banner on mission levels, 24 px otherwise. When the shown boss's entity disappears (destroyed) the bar drops to 0,
  holds 1.2 s and fades. Hidden at once during the fail sequence.

A mob boss has no health bar over its head: `MobSpawnSystem.CreateMob` hides it, the HUD bar is the only one.

## Tentacle attack

`Idle → Windup → Strike → Down → Retract → Idle`:

| Phase | Default | What happens |
|---|---|---|
| Idle | cooldown 2–4 s (first strike 2 s after engaging) | sways, tip turns slowly toward the player; strikes only if engaged and the player is within reach (8.5 m from the root) |
| Windup | 1.25 s | rears up and trembles; ground strip (reach × 1.5 m) **orange while it tracks the player**, then for the last **0.6 s (CommitTime) red and pulsing with a fill growing to the tip — the aim is locked, step aside** |
| Strike | 0.16 s | whip slam (root first, tip last, arcing over). At the end: player inside the strip (± half width + 0.4 m) takes 30 damage (`RequestDamageComponent` with source → hit marker / vignette); `FatmanMelee` at the tip, `blood` along the line, plus a row of **blood-slime puddles** (`BloodTrail`, the blood blob's trail: slows the player, 4.5 s; `RequestMoldTrailComponent` → `MoldBlobSystem`'s pool) |
| Down | 0.7 s | lies on the ground, writhing |
| Retract | 1.6 s | slithers back like a snake: the root pulls first, the tip drags along the floor, side waves run down the body (`Slither*` constants) |

## Charge (mob bosses)

`BossCharge` (view + tuning) next to `Boss` on a `MeleeMobConfig` mob's prefab, `BossChargeComponent`, `BossChargeSystem`
(after `BossSystem`, before `MoveSystem`). `Idle → Windup → Dash → Recover | Stun | Celebrate → Idle`:

- **Idle**: the normal chase and swings. A charge starts when the cooldown (5–7.5 s, the first after 2.5 s) is over, the player
  is 5–19 m away and nothing on the navmesh is between them.
- **Windup** 1.3 s: stands, the ground strip (21 × 2.2 m, the tentacle's mesh and material) tracks the player and ends at the first
  obstacle in its way; locked and
  red for the last 0.55 s.
- **Dash** 15 m/s along the strip: 35 damage, once per run. The boss's `NavMeshAgent` is off meanwhile (`BossCharge.SetRunning`), so it
  runs over the player; with it on, a player pressed against a car held the boss on the spot and the car survived. Plays `AnimationType.Sprint` if the view has it, otherwise Run. All
  fatmen share `FatmanZombie.controller`, so it already has the state; it is not baked into their VAT (`VatSkipStates`):
  a VAT fatman that charges needs "sprint" taken off that list and its preset run.
- **Stun** 2.6 s if it ran into the edge of the navmesh (a car, a fence, a wall); **Recover** 0.8 s if it hit nothing. An
  obstacle up to 3 m past the end of the run is still run into (`BossChargeSystem.RunLength`): before that he often stopped right at
  the fence with his length used up and was not stunned. Checked in Play mode (bench): fence → stun 2.6 s.

**Smashed cars.** A vehicle with `WreckableVehicle` that stops the charge is gone for good: `VehicleWreckSystem.Wreck` frees its navmesh
hole and bullet blocker at once, a big explosion goes off (effect `vehicle_explosion` = Epic Toon FX "NukeConeExplosionFire" +
"MetalExplosionBig", built by `CombatSoundSetup`; visual only, no damage) and the body bursts into pieces: `VehicleDebris`, made per
model by `VehicleDebrisBuilder` (4 wheels + the body cut by a 3 × 2 × 2 grid, `_Prefabs/Vehicles/Debris/`). The pieces fly along the
charge, bounce, lie and shrink away within 2–2.7 s; plain transforms, no rigidbodies, no shadows. Cargo in its bed
breaks and drops its loot. So every car stuns the boss once. The component is added by the level builder to the placed cars (trailer
park lot); vehicles without it stay indestructible. A checkpoint respawn brings the cars back. The minimap keeps showing
them. Seen in Play mode (bench); a pickup with cargo being rammed is not checked yet.

**Sounds** (clips by `ArtSource/make_combat_sounds.py`, wired by `TrailerParkLevelBuilder`): a random `BossCharge._attackSounds`
roar at the start of the windup, `_vehicleHitSounds` (metal) when he hits a car, own step recordings `MobConfig._heavySteps`
instead of the shared low-pitched ones, played when a foot really lands (`StepTrack`, `Docs/FootstepsFeature.md`).

**Death.** `MobConfig.KeepBody` + `DeathAnimationTime`: he falls (state `die` of `FatmanBoss.controller` = the fatman's controller +
the fall), the body stays until the level ends, and the wave counts him as alive until the fall is over (`WaveQuota.AliveRequired`), so
the win window opens only after it. The fatman had no fall: `MobClipRetargeter` moves Toxic's "Zombie Dying" to the rig of
Big Bob (`Assets/Model/BigBobZombie`), and the fatman's other clips too (`keepAir`: a run keeps its airborne phase). World-space turns
from the T-pose, arms and legs aligned to the source's T-pose first, lifted by the lowest vertex so the belly lies on the floor.
For another mob without a clip: the same call.

**Celebrate** (second phase only, `Boss ▸ Brood After Charge`): after a run that hit nothing he turns to the player, plays Victory for 2.6 s
(`BossCharge._celebrateTime`) and 0.7 s into it lets out `Brood Burst` blood blobs (2) instead of the timer brood; none over the limit of
alive ones (8 with split pieces). A stun gives no blobs. Seen in Play mode (bench, `hurt=0.45`).

**Seams.** A navmesh raycast that runs exactly along an edge between polygons reports a hit in the open: he got stunned on flat asphalt.
`BossChargeSystem.Blocked` ignores a hit with navmesh right behind it.

While it lasts `MeleeAttackerComponent` is held in `Cooldown`: no walking, no swings. Checked on the phone, except the stun.

## Spilling mobs (`BossSpill`)

`BossSpill` (tuning on the boss's prefab), `BossSpillComponent`, `BossSpillSystem` (after `DamageSystem`, before `MoldBlobSystem`). Every 10 % of
health lost throws out 2 `Toxic`, while fewer than 10 of them are alive; below 25 % 10 `MoldBlobSmall` come out once. They fly out
with a hop and count toward clearing the wave. In the same finale 2 `MoldBlobSmall` pour out of every `BossPipe` (a marker at the mouth of
an open wall pipe, +Z = out; the Key level puts one at each of the 5 pipes of P3), and `FinaleLoot` drops around the boss: 60 × 9 mm, 16 shells,
40 HP, a grenade. A boss killed in one hit from above 25 % skips the finale. Used by the blob boss of the Key level (Docs/MoldBlobFeature.md).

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
