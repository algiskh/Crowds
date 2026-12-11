# Campaign level "Комендантский час" + tick nest

The level after Main Street, in the same small-town style but harder. The army held two wide streets with sandbag
positions and armour, and the dead have overrun them: gunners, grenadiers (one elite), ticks, and fatmen later on.
Between the streets the player goes through the inner yard of the block. In the yard sits a **tick nest**, an
immobile blob with a lot of HP. Ticks crawl out of it, and the key to the next gate lies inside it.

| | |
|---|---|
| Builder | **Tools ▸ Crowds ▸ Levels ▸ Build Curfew Level** (`Editor/Levels/TownLevelBuilder.Curfew.cs`, a `partial` of `TownLevelBuilder`: it shares `Building`/`Bld`, `Barricade`, `Sandbags`, `Jersey`, waves `QuotaOf`/`MobsFor`, materials) |
| Prefab | `Assets/_Prefabs/Levels/Level_10_Curfew.prefab` (+ `Meshes/Level_10_Curfew_*`, minimap, footstep maps) |
| Config / definition | `Assets/_Data/Levels/Configs/Level_Curfew.asset`, `Definitions/Level_Curfew.asset` |
| Campaign | after "Мейн-стрит", before "Холодный склад" (`CampaignSetup.KnownOrder`) |
| Icon | `Assets/Sprites/LevelIcons/Level_Curfew.png`, drawn by `ArtSource/make_curfew_icon.py` |
| Tick nest | **Tools ▸ Crowds ▸ Content ▸ Build Tick Nest** (`TickNestBuilder`, also run by the level builder) → `_Prefabs/Breakables/TickNest.prefab`, `_Data/Breakables/TickNest.asset` (id `tick_nest`) |

The builder is safe to re-run. Like Main Street, it runs `DumpsterBuilder.Build`, `LevelRenderOptimizer.Optimize`,
`FootstepSurfaceBaker.Bake` and `CampaignSetup.Apply`. **Run these first:** Build Street Vehicles (MRAP / Humvee /
hazmat trucks), Build Blood Blob (the nest uses its materials) and Build Key Level (the `KeyPickup` prefab; it is
built if missing).

`_meshPrefix` names the baked building meshes per level. Main Street resets it, so the two levels don't overwrite
each other's meshes.

## Layout (two parallel streets; screen-up = −X, screen-right = +Z)

Street A runs up the screen and ends in a road block. The yard opens on the right at its end. Through the yard the
player reaches street B, which runs parallel to street A, one block to the right, and has the same shape.

| Part | Rect (x, z) | Content |
|---|---|---|
| Army line A | x 0…12 | Behind the start (`ArmyBlock`): jerseys across the street, sandbags, a burnt MRAP, a Humvee, a hazmat tent. No spawns. |
| Street A | x −70…0, z −12…12 | 18 m road + 3 m sidewalks. Sandbag nests (U shapes open toward the player) and walls, MRAP / Humvee / wreck. One-storey north row (A_N1, A_N2), 2–3-storey south row with storefronts and tick perches. 2 waves. |
| Road block A | x −77…−70 | NBC `Barricade` (Humvee, hazmat truck, MRAP) across the street end, no gate. Street A's mobs spawn behind it. Painted street A continues beyond it (backdrop). |
| Yard | x −68…−44, z 12…44 | 24 × 32 m dirt yard, brick walls (3.2 m) toward both streets with a gate each. East side = A_N2's back with 2 mob doors, west side = Blk_W with 2 mob doors and 3 tick perches. Nest at (−58, 31), 5 tick spawns in a ring. Burnt MRAP, sandbags, crates, dumpster. |
| Army line B | x −42…−30 | Behind street B's entry (`ArmyBlock` without spawns): the army's second line. |
| Street B | x −132…−42, z 44…68 | Like street A, a bit wider: sandbag nests, MRAP / Humvee / hazmat / wreck, sedan. South row = the block between the streets (Blk_W, B_S2, B_S3: storefronts, 2–3 storeys, perches). North row B_N1…B_N4: one storey (camera side). 2 waves. |
| Exit | road block B at x −139…−132 (`Barricade` with a gate), open road `WestRdB` x −168…−139 | Gate `cf_g_exit` opens at `boss`. Exit zone + marker on the road. |

- **Gates** (ChainLinkGate):
  - `cf_g_alley` (−62, 12): street A → yard, `OnStage` level3, closes behind the player in `cf_alley` (= the yard).
  - `cf_g_key` (−51, 44): yard → street B, `WithKey` `cf_alley_key`, closes behind in `cf_b`.
  - `cf_g_exit`: `OnStage` boss.
- **Zones:** `cf_a`, `cf_alley` (the yard; the id is kept from the first layout), `cf_b`, `cf_exit`. Floating markers
  at the yard gate (level3), over the nest (level4), at the key gate (level5) and at the exit (boss).
- **Stages:**

  | Level | What happens | Ends when |
  |---|---|---|
  | level1 | Quota WA1: 12 Slow, 10 Fast, 3 GunnerBare, 1 Grenadier, 3 Tick | quota cleared |
  | level2 | Quota WA2 (reduced from 41 mobs to 25): 14 Fast, 4 SlowStrong, 1 Fatman, 2 GunnerMob, 2 Grenadier, 2 Tick | quota cleared |
  | level3 | Step: the yard gate opens | player enters the yard |
  | level4 | **Nest stage:** no quota, `SpawnOnlyWhileTimer` off, so ticks keep coming from the ring and the yard doors | `BreakablesCleared(_configId = tick_nest)` |
  | level5 | The key appears in the nest's remains (`LevelKeyPickup._appearOnStage`); no spawns | player enters street B |
  | level6 | Quota WB1: + GrenadierElite | quota cleared |
  | level7 | Quota WB2: FatmanStrong, ToxicHelmet, 2 GrenadierElite | quota cleared |
  | boss | Step | player reaches the exit |
  | — | Finish | |

- **Loot:** stage loot at the start, wave 2, the yard entry (grenades), the nest reward (MachineGun + ammo + health),
  street B entry, the central sandbag nest of street B (shield), and 3 extra hearts (40 HP) across street B for the last
  wave: east end, middle, west end (`B_Heart_*`, level7: they appear in the breather after wave 1). Dumpsters in both streets and the yard; ammo
  fallback points along the route.
- **Weapon-drop whitelist:** Pistol, SMG, Shotgun, AR, Revolver, MachineGun. Blood pools off.
- **Mob door clearance:** the builder runs `TownLevelBuilder.CheckDoorClearance` before merging the decor. It warns
  ("Door clearance: <building>/<side>@<pos> ← …") about anything inside a mob door's frame or the 1.6 m walkway in
  front of it: other buildings, props, vehicles, barriers, walls, gates. It also warns about a tick perch overlapping a
  door on the same face. Tall-door lintels no longer clash with a one-storey cornice: `Facade` splits the cornice and
  the string course around tall doors (`Band`). After a re-run the builder deletes baked meshes of buildings that are no
  longer in the layout (`DeleteStaleCurfewMeshes`).

## Tick nest

- **Model:** the blood blob's `LumpySphere` mesh, now internal, plus its materials (`BloodBlob.mat`,
  `BloodBlob_Meat.mat`). A flattened breathing mound (`TickNestPulse`: heartbeat-like squash/stretch, visual only)
  with 9 egg sacs around the base and up the flank. The debris is a flat puddle of the same flesh.
- **Breakable:** 5000 HP, hit by bullets, explosions and melee. Hit effect `blood`. Destruction effects:
  `zombie_dead_fatman`, `zombie_dead_poison`, `zombie_dead_fatman` at 3 points, staggered. No loot (the reward is the key
  + stage loot). Box collider and carving obstacle 3.4 × 1.6 × 3.4 m, removed with the debris so the key spot is
  walkable. Registered in `BreakableConfigHolder`, so other levels can spawn it by id.
- **Boss:** a `Boss` ("Гнездо клещей", zone `cf_alley`) — the top boss bar shows its health while the player is in the
  yard, and a tentacle slams toward the player after a telegraph. Below half health it also throws out blood blobs
  and strikes 33 % more often (Docs/BossFeature.md).
- **Reuse:** place the prefab, put tick `SpawnPoint`s around it (≥ `TickNestBuilder.Radius` + 1 m), end a stage with
  `BreakablesClearedCondition` (`_configId = tick_nest`), and put the reward (key / loot) at its position for the
  next stage.

## Not checked

The new layout was not played in Play Mode yet. What was checked: the nav check (all zones reachable, every spawn
reaches the start with the gates closed), the door clearance check (all clear) and the preview renders. Balance (nest HP vs the tick spawn rate, the WB2 size) is a
first guess.
