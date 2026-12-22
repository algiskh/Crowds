# Campaign level "Трейлер-парк" (Level_01b_TrailerPark)

The sixth campaign level, after "Запертая дверь" (planned as the first after the tutorial, so its waves are light): an open trailer park on grass, three waves, a boom barrier, a parking lot with a
boss. Plan: `Docs/tasks/T-009.md`. References: `Assets/REFs/Props/trailer*.jpg`.

Built by **Tools ▸ Crowds ▸ Levels ▸ Build Trailer Park Level** (`TrailerParkLevelBuilder`, on `VenueKit`). Run
**Content ▸ Build Trailers** first if the trailer prefabs are missing. Safe to re-run. The same menu builds:

| Asset | What |
|---|---|
| `Props/BoomBarrier.prefab` | `LevelGate` with `_swingAngles`: the panel turns up instead of sinking and stays visible |
| `Suburb/Prop_PortaToilet.prefab` | portable toilet on the wheelie-bin plastic atlas (`LevelTextures.TrashCans`) |
| `Mobs/FatmanBoss.prefab`, `_Data/Mobs/FatmanBoss.asset` | the boss, a copy of `FatmanStrong` with his own model `Assets/Model/BigBobZombie` (added to `MobConfigHolder`); rebuilt alone by **Content ▸ Build Trailer Park Boss** |

## Layout (runs toward −X = up the screen)

- **Park** x −62…0, z ±24: a winding gravel drive that comes in from far across the field, crooked turn-ins to
  11 trailers and motorhomes on worn pads (`GroundPainter.Trail`), trodden soil paths from the drive through the fence
  holes to the edge of the field, darker grass patches and grass blades (`GrassTufts`, shared with Slow Swarms), picnic
  tables, grills, camp fires; two toilets at the far end. Mobs come through 4 m holes in the chain-link fence (MobOnly
  aprons outside): x −13 / −33 / −50 on −Z, x −24 / −45 on +Z. Caution signs along the whole boundary. Bare trees
  from Slow Swarms (`SwarmsLevelBuilder.BareTree`) only behind the far sides (−X, −Z): in front they would cover the view.
- **Barrier** at x −62: opens on level6, shuts for good once the player is in the `tp_lot` zone (4 m in).
- **Lot** x −104…−62: an open lot with 9 cars far apart (23 with closed pockets made it too easy to sit the boss out): 5 in the bays, tails
  against the fence so there is no lane behind them, 4 loose ones in the middle (one is a sheriff cruiser with its light bar on); bait (ammo,
  grenades, medkit, shield) lies beside two of them. The lane from the barrier to the west hole is free.
  The boss comes through the hole in the west fence; the asphalt road goes on through it.
- Ground layers (m over the floor): soil paths 0.012, drive 0.024, turn-ins and asphalt 0.036, pads and bay lines 0.048,
  tire tracks 0.062.

## Stages

| Stage | Content |
|---|---|
| level1 | quota: 18 Slow |
| level2 | 10 s: SMG, ammo, medkit, grenade on the drive |
| level3 | quota: 14 Slow, 10 Fast |
| level4 | 10 s: shotgun at the silver trailer |
| level5 | quota: 16 Slow, 14 Fast, 2 Fatman |
| level6 | barrier up, until the player is in the lot |
| level7 | quota: the boss "Большой Боб" + 8 Slow |

Below half health every charge that hits nothing ends with his Victory dance and two blood blobs (`Docs/BossFeature.md` ▸ Celebrate).
Boss: 5000 HP (about 16 s of nonstop SMG fire with reloads; 1300 was too easy), speed 3.1, scale 1.2, the fatman's swing plus a **charge** (`Docs/BossFeature.md` ▸ Charge). A fence or a car in its way
stuns it for 2.6 s, the car is smashed (`WreckableVehicle` on every car of the lot), so cover runs out; all pickups carry loot crates. Skinned, not VAT (`_crowdLibrary` empty): the cap is part of the model. His clips
(`_Animations/Mob/FatmanBoss_<state>.anim`) are the fatman's, moved to his rig by `MobClipRetargeter` on every build. `BossChargeSystem` plays Run in the windup, Sprint (Mixamo "Mutant Run") in the dash, Skid in the stun.

The level ends only after the boss has fallen (3.6 s); his body stays. Sounds: own heavy steps, a roar before the charge, metal + a big explosion
when he smashes a car, which flies apart (`Docs/BossFeature.md` ▸ Charge).

## Checks

`LevelNavCheck`: zones reachable, all park spawns reach the start with the barrier closed. `VehicleGapFixer` drops nothing.
Seen on the phone (bench, `mob=FatmanBoss`, `radius=13`): the boss bar, the charge with its strip, the swing, the cap.
In Play mode (bench, `wave=level7`): the car in pieces, the stun, the fall and the win window after it.
**Not verified yet**: balance, the barrier animation, the new sounds by ear. Frame rate on the
Moto G31: 39 fps, 37.7 with 32 mobs (`Docs/MobilePerf.md`).
