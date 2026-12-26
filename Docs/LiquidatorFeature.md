# Liquidators (probe)

Human enemies with tactics (T-013, `Docs/tasks/T-013.md`): few of them, but they take cover, peek out to shoot in short bursts, take
turns, flank and throw grenades at a player who camps. Three roles (rifleman, gunner, sniper): an experimental scene outside the campaign and
the campaign level «Пит-стоп» (`Docs/LiquidatorLevelFeature.md`); the player ducks behind low covers too (`Docs/CrouchFeature.md`).

## Build and play

| What | How |
|---|---|
| Model, controller, gun, config | **Tools ▸ Crowds ▸ Content ▸ Build Liquidator** (`LiquidatorBuilder`) |
| Probe scene | **Tools ▸ Crowds ▸ Levels ▸ Build Liquidator Probe** (`LiquidatorProbeBuilder`) → `Level_X_LiquidatorProbe`, config + definition `Level_LiquidatorProbe` «Проба: ликвидаторы» |
| Play it | **Tools ▸ Crowds ▸ Levels ▸ Play Liquidator Probe** (**(Night)** = the same lot under `NightLighting`); in the menu (Editor and development builds only) it is the last button of the campaign list (`LevelLibrary.DevLevels`) |
| Self-check | **Tools ▸ Crowds ▸ Debug ▸ Check Liquidators In Play Mode**: god-mode player walks in, wakes the squad, moves to their flank, kills them; `[Liquidator check]` lines + frames `Logs/Liquidators_NN_pX.png`; passes when all 6 spawned, a pair never reloads together, the gunner never reloads and fires at an edge, no shot goes into an obstacle at the muzzle or more than 25° off the player, they crouch for most of the time in cover (close-up `Logs/Liquidators_crouch.png`), the sniper has the laser before every shot, keeps ≥ 2 s and his `MinRange`, shots > 0, shooters ≤ `MaxShooters`, grenades + flanks > 0, cover moves > 0, all dead with bodies kept |
| Rush check | **Tools ▸ Crowds ▸ Debug ▸ Check Liquidator Rush In Play Mode**: a simulated player walks straight at them and shoots (AR, 75 % hits) without hiding; passes when 100 health are gone within 15 s (now 3–4 s) and nobody stands silent in sight closer than 10 m for more than 2.5 s (sniper 3.5 s) |

## Model and clips

`Assets/Model/Liquidator` (order M-01 in `Docs/ModelOrders.html`): `Liquidator.fbx` (4854 tris, 33 bones: only the index finger), textures from
`ArtSource/make_liquidator_textures.py`. The prefab = the soldier's parts (`AllySoldierBuilder.Assemble`) on this model.

- **Legs**: `Pro Rifle Pack`, walk (2.25 m/s) and run (5.6 m/s) in eight directions; the blend tree is laid out in m/s, so `Liquidator.SetPose`
  passes the velocity, not a direction. Crouched (`Crouch` state) =
  `idle crouching` + the crouched walks for the way back from a peek (`LiquidatorComponent.Duck`), bent 32° forward in code so that it reads from above. **Arms** (aim, fire, reload, hit) stay the soldier's, the throw is Survivor's.
- **Deaths**: six, picked by where the player stands (front, back, right, crouched).
- **Visor**: an emission map (day ×1). Dark levels (`NightLighting.Active`): `Liquidator_Night.mat` ×3 + `VisorGlow`, a small mesh bent like the visor, taken from
  the emission map (`LiquidatorGearBuilder.Visor`), shader `Crowds/Visor Glow`: sharp core + soft halo, no texture, one draw, pulled to the camera a little, goes out at death. No light source.
- **Radio**: a squad within 26 m that isn't fighting is heard every 7–13 s (`LiquidatorSystem.Radio`, sound id `liquidator_radio`; silent until S-32 of `Docs/SoundPlan.html` arrives).
- **For cutscenes**, imported on this skeleton (`Liq_*` clips): Button Pushing, Working On Device, Run And Throw Grenade, Driving, the Shooter
  Pack walks and `walking to dying`. All clips at a glance: **Debug ▸ Render Liquidator Sheet** → `Temp/Previews/Cutscene_Actors_Liquidator.png`.
- **Flight in a scene**: `Sprint` state (`sprint forward`), `Liquidator.SetSprint`; the arms' layer fades out, so the whole body moves by one clip. The lookout of «Пит-стоп».
- Unused so far: the other sprints, jumps, turns.
- `Liquidator.controller` is rebuilt over the old file: its guid must stay, actors standing in the levels reference it.

## How it works

- A liquidator is a **mob** (`MobSpawnSystem.CreateMob`): bullets, auto-aim, the health bar, kills and loot work as for any mob. `LiquidatorSystem`
  (right after `AllySystem`) spawns them from `LiquidatorPost` markers, takes away mob steering (`PathRecalculation`, modifiers, move speed 0) and
  drives the `NavMeshAgent` itself; `LiquidatorComponent` holds the state. Contact damage, ally melee, escort attacks and corpse eating skip them.
- Death goes through a hook at the top of the death branch of `DamageSystem` (`LiquidatorSystem.Die`): the body stays, it is never pooled.
- Tracers are red like the zombie gunner's (`GunConfig._bulletColor` of the three guns, set by **Build Liquidator**). The last of a squad drops a perk card (`Docs/PerkFeature.md`).
- Config `LiquidatorConfig : MobConfig` (`_Data/Mobs/Liquidator.asset`): gun `LiquidatorAR` (copy of the ally's AR, 7 damage), 2 grenades of the
  grenadier, ranges (alert 22, fire 18, preferred 11, too close 5), cover wait, run/peek speed, burst 3–5, aim time, `MaxShooters` = 2, camp
  time before a grenade, flank interval.
- **Posts by stage**: `LiquidatorPost._stage` (default = at once), `_until` (after a checkpoint respawn only squads still needed appear), `_alerted` (comes already
  fighting). They stand still during dialogues and story scenes. Shooter tokens are recounted every frame, so a dead shooter frees his.
- **Squad**: all wake up together when the player comes within the alert range or one of them is hit. Callouts in the log line («Ликвидатор: «…»», throttled).
- **States** Idle → Move → Cover ⇄ Peek, Throw, Stand (rushed). Cover: an exposure check every 0.25 s (seen 0.4 s or the player too close → find another cover),
  a reload (see Roles), a grenade when the player stays in one place (`CampTime`), a flank when allowed (a cover ≥ 50° round from the
  current one), otherwise it asks for a **shooter token** (at most `MaxShooters` fire at once) and steps out to a peek spot (sideways offsets
  checked on the navmesh and for line of sight); aim, burst of `BulletTeam.Enemy` bullets, back. Hit while peeking: 50 % ducks back.
- **Cover choice** (`PickCover`): `LiquidatorCover` markers (placed by hand or by the builder around cars and blocks); a cover counts when a
  crouched head (0.9 m) is hidden from the player's chest (1.2 m) by a `BulletBlocker`, no squad mate is within 2.6 m and it has a peek spot;
  score = |distance − preferred| + travel × 0.5.
- `Liquidator` view: `PlayerAnimator` parameters (move, fire, reload, throw, dead) + `Crouch`; the collider is 1.15 m crouched, 2 m standing.
- `LiquidatorSystem.Stats` counts spawned / shots / grenades / flanks / cover moves / deaths / peeks / max shooters for the check.

## Roles (T-024)

`LiquidatorConfig.Role`; one prefab, gun and config each, all made by **Build Liquidator**. The suit is orange on
all of them (tint white); the accessories tell them apart, the gunner is also 12 % bigger.

**Accessories** (`LiquidatorGearBuilder.Dress`, called for each prefab; assets in `Assets/Model/Liquidator/Gear`):

| Role | Mesh | What |
|---|---|---|
| Rifleman | `Gear_Vest` (900 tris) | vest with pouches, a short bottle on the back |
| Gunner | `Gear_HeavyVest` (~1900) | thick vest, collar, ammo box + belt, pauldrons, bracers, thigh plates (from the front the arms hide the vest) |
| Sniper | `Gear_SniperHelmet` (576) | closed helmet with one long lens; its `Lens` child is where `Liquidator._lens` puts the halo on dark levels |

- The plates are laid over the body mesh by rays in the bind pose, so a new body model only needs a rebuild.
- Vests are skinned (weights of the nearest trunk vertices); pouches, box and bottle move as rigid pieces; limb plates hang on one bone in the
  same mesh. Their meshes and the palette material `Liquidator_Gear` are only sources for the bake below.
- **Baked** (`LiquidatorBaker`, last step of each prefab; assets in `Assets/Model/Liquidator/Baked`): body + accessories + the role's gun = one skinned mesh, one
  renderer, one material (6.3–9.2k tris); all three roles share `Liquidator_Atlas` (flat colours of the gear and guns sit in free cells of the suit's texture) and
  `Liquidator_Baked` / `_Night`. The gun is glued to the right hand's bone, its emptied `WeaponModel` stays there for the muzzle and the left hand
  (`PlayerAnimator._heldModel`: `GunConfig.Model` is not instantiated); the magazine is a bone, scaled to zero while reloading (`WeaponModel._magazinesAreBones`).
  A new gun or accessory = change it and run **Build Liquidator**. Not a crowd texture (VAT): layered arms, IK and the aimed barrel need live bones, and there
  are at most six of them. The actors standing in «Перекличка» are older copies in separate parts until that level is rebuilt.
- Look at them: **Debug ▸ Render Liquidator Gear** → `Temp/Previews/LiquidatorGear.png` (walk, crouch, fall × four views).

| | Rifleman (`Liquidator`) | Gunner (`LiquidatorGunner`) | Sniper (`LiquidatorSniper`) |
|---|---|---|---|
| Health, run speed | 420, 4.2 | 1200, 2.2 | 280, 4.2 |
| Gun | `LiquidatorAR`, bursts 3–5 | `LiquidatorMG`, bursts 12–15 | `LiquidatorRifle`, one shot, at least 2 s apart |
| Reload | every 30 rounds, reserve endless | never | never |
| State | Peek | Suppress | Snipe |

- **Pairs**: `PairUp` joins the nearest riflemen at the spawn and again after a death. `ShouldReload`: at an empty magazine, never while the partner
  reloads; both at 10 or less → one of them early. While the partner reloads or runs, the other doesn't flank and peeks twice as soon. Covers
  farther than 4 m from the partner score worse; after a flank the partner follows (`Regroup`, `PairRange` 9 m).
- **Gunner**: stands beside his cover. Turns slowly (110°/s). A hidden player: `FindShelter` = the `BulletBlocker` nearest to the player on the line,
  `TryEdge` = its corner nearest to the player + 0.45 m; narrower than `SmallCover` 3.5 m → the two edges in turn. Only an edge within 5 m of the
  player and 18° of the direction to them (`NearPlayer`), re-picked when the player moves on to another shelter; after `EdgeBursts` (2) bursts he
  holds fire with the gun on the edge. Hidden for `SuppressTime` 5 s → another spot, one more burst there. Sound `mg_shot` (`ar_shot`, lower).
- **Corners** (all roles): a peek spot has 0.35 m of clear view to both sides (`ClearSight`), he steps all the way out to it, and no shot is fired
  unless the line chest → muzzle → target is free (`ClearShot`); blocked for 0.8 s → back to cover.
- **Sniper**: the farthest cover with a line of fire within 34 m, never running past the player; closer than 9 m and out of sight → moves away (auto-aim reaches
  14 m, so a phone player gets to shoot first). Laser for 1.1 s, then the aim locks for 0.25 s (thick line) and he fires where it points. A hit
  before the lock sends him back to cover. Damage: `DamageShare` 80 % of `PlayerConfig.MaxHealth`, 50 % on easy (`DifficultyRules.SoftSniper`),
  through `RequestSpawnBulletComponent.DamageOverride`; armour perks still reduce it.
- **Rushed** (`Stand`, all roles): a player in sight who comes straight at him (> 2 m/s, closer than `RushRange`: 16 / 20 / 18 m), is within 6 m, or
  catches him in the open within 10 m, is met standing: no cover, no `MaxShooters` turn, a hit doesn't send him away or spoil the aim. First burst after
  `RushAimTime` 0.35 / 0.45 / 0.6 s, riflemen and the gunner lead the target; the sniper still shows the laser and locks it, steps back between shots;
  riflemen step back from 4.5 m. Ends 0.8 s after losing sight or 2 s after the player stops coming.
- **Every bullet counts**: `GunConfig.IgnoresInvulnerability` on their three guns → `RequestDamageComponent.IgnoresInvulnerability`. With the usual
  0.4 s of invulnerability after a hit the whole squad did at most 2–3 hits a second, and a sniper shot could be lost behind a 6 HP bullet.
- `MaxShooters` limits only the riflemen.
- Cover choice by role: only a flank runs past the player (`PassBy` 7 m); the gunner walks little and also takes a cover that merely holds an edge
  (`HoldsEdge`); the sniper wants 0.5 m of clear view to both sides and no spot nearer than 16 m unless he retreats.

## Probe scene

A walled lot 48 × 34 m toward −X: six street vehicles and six concrete blocks as cover, cover spots every ~2 m round each (0.85 m out), six
posts at the far end (two pairs, the gunner, the sniper), the player starts at x −3 with an AR and 240 rounds; ammo fallback points by the start. Stages: 3 s breather, then
`MobsCleared`, then the win. Checkpoints, perk cards and blood pools are off.

## Open questions

What the probe should answer (on PC and on the phone with auto-aim): does the tactic still read, is the peek-and-burst rhythm fair, are
grenades readable; then decide on crouching and the level (T-013).
