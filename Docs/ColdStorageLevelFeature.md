# Cold Storage level ("Холодный склад") and the warehouse fridge

The last campaign level: a linear run of corridors and halls with six platforms linked by gates. The theme is a cold-storage warehouse:
- fridges leak ice, and the player and mobs slide on it;
- the third platform has a key that lets the player leave early;
- the level ends in an underground parking garage with the strongest mobs.

Build it with **Tools ▸ Crowds ▸ Levels ▸ Build Cold Storage Level** (`Editor/Levels/ColdStorageLevelBuilder.cs`). Re-running it is safe: assets are rewritten in place and keep their guids.

| Output | Path |
|---|---|
| Level prefab | `_Prefabs/Levels/Level_08_ColdStorage.prefab` (+ `Meshes/Level_08_ColdStorage_Floor`, `_Paint`, `_Decor`) |
| Level config | `_Data/Levels/Configs/Level_ColdStorage.asset` |
| Menu entry | `_Data/Levels/Definitions/Level_ColdStorage.asset`, placed **last** by `CampaignSetup` (after Backyards); logo `Sprites/LevelIcons/Level_ColdStorage.png` |
| New props | `_Prefabs/Props/WarehouseFridge.prefab`, `WarehouseFridge_Open.prefab` (+ meshes `Levels/Meshes/Prop_WarehouseFridge*.asset`) |
| Conditions | `_Data/SmartConditions/Mission/PlayerInZone_CS_p2…p6`, `PlayerInZone_CS_exit` |
| Materials | `_Materials/Level/Cold_*` |

Prerequisites. Each one is optional, but without it the level loses that content:
- the Key level props (gate, key, hatch, oil slick): created if missing;
- the Mall pallets (**Build Mall Level**): crates are used in their place;
- the street vehicles (**Build Street Vehicles**): without them the parking is empty;
- the tutorial marker arrow (made by **Build Tunnel Level**): without it there is no arrow over the key;
- the MobOnly navmesh area (**Build Hockey Level**): needed for the parking doors.

## Warehouse fridge (new prefab)

A steel two-door cold-storage cabinet, 2.6 × 1.3 × 2.5 m. In the local frame the front faces +Z.

**Look.**
- blue header with a cyan temperature display;
- chrome handles and a yellow warning sticker;
- a frost rim at the door seals, frost patches and icicles under the header;
- a compressor with two fans on top and a copper line down the side (`Town_Utility` atlas via `UtilityAtlas`, material `Cold_Compressor` tinted steel grey: riveted panels all round, two fan faces on top).

**Open variant (`_Open`).** The right door is swung out 115°. Inside there is a glowing frosted interior with shelves of boxes, and a frost mound with ice chunks spills onto the floor.

**Structure.**
- The visual is one baked mesh.
- The root has a carving `NavMeshObstacle` and a `BulletBlocker` (`VenueKit.Solid`), so the fridge is solid and works as cover.
- **`IcePuddle`** is an `OilSlick` blob in front of the doors, with radius 1.45 m (1.9 m on the open variant) and scale 1.35 × 1.05.
  - It is also a `ModifierZone` with `TractionModifier` `TractionIce`, grip **3.5**, the same as the Mall ice patch.
  - Player and mobs both slide on it. The shared Id means overlapping puddles don't stack.
  - Material `Cold_Ice` uses the ice texture. The puddle doesn't receive decals, the same as oil.

**Per instance.** `PlaceFridge` sets each puddle's own `_seed` (shape). It also sets the puddle height, which cycles through 1.5 / 2.5 / 3.5 cm, so overlapping puddles of neighbouring fridges don't z-fight.

## Layout

The level runs toward −X (up the screen). Floor top is at y = −0.5. It is one `FloorSector` (Sliding) with walls of 2.2 m. Every wall and every closed gate stops bullets.

| Platform | Bounds (x, z) | Contents |
|---|---|---|
| P1 Loading corridor | −36…0, −6…6 | Start at (−3, 0). 4 wall pipes. Breakable pallets and crates. |
| P2 Cold corridor | −84…−36, −7…7 | 12 fridges along the walls (4 of them open). The ice puddles leave a dry lane about 3.5 m wide down the middle. 6 wall pipes. Insulated cold pipes on the walls. |
| P3 Freezer hall (key) | −116…−84, −15…15 | Two islands of back-to-back fridges (z ±6), a row on the north wall and a row on the south wall. The **key** lies on the ice at (−111, −11), in the far SW corner, under a marker arrow. 7 pipes. The key gate is in the NW, at (−116, 9). |
| P4 Service corridor | −160…−116, 3…15 | 6 sewer hatches. They are the only spawn points, and they poison the player. 2 oil slicks. Heating pipes on the north wall. |
| P5 Dispatch corridor | −196…−160, 0…18 | 5 breakable pallets, 3 crates, 2 open fridges, 5 pipes. |
| P6 Underground parking | −250…−196, −14…28 | Dark floor and white bay lines. Parked cars (`Sedan_*`, `Pickup_*`, nose-in or nose-out), with the stairwell approaches hatched yellow. Concrete columns with hazard guards: two rows on the bay fronts plus a centre row. Two abandoned cars and an ice-cream truck in the middle, plus jersey barriers (bullets fly over them) and a ticket booth with a raised boom. Spawns come from 4 stairwell doors and the street ramp, all `VenueKit.MobDoor` vestibules on the MobOnly area. |
| Exit ramp | −262…−250, −10…−2 | Green exit sign, ramp stripes and chevrons. Zone `cs_exit`. |

Gates:
- `cs_g1`, `cs_g2`, `cs_g4` and `cs_g5` open on their stage. Each shuts behind the player once the player is in the next zone; by then the platform has always been cleared.
- `cs_g3` is the key gate (`coldkey`). It **stays open**: when the player leaves the hall early, the survivors follow through it. A sealed door would leave mobs locked behind it, and the next `MobsCleared` would never finish.
- `cs_gx` is the exit, and it opens on the `boss` stage.

## Stage script

| Stage | Platform | What happens | Ends when |
|---|---|---|---|
| level1 | P1 | Quota 12 Slow + 6 SlowRotten + 8 Fast. 9mm at the start. | `MobsCleared` |
| level2 | → P2 | `cs_g1` opens. Shotgun, 12ga, 9mm and health at the P2 entry. | The player is in `cs_p2`. |
| level3 | P2 | Quota 26 Fast + 8 Slow + 4 SlowRotten + 3 Fatman, on the ice. | `MobsCleared` |
| level4 | → P3 | `cs_g2` opens. Ammo, health and a grenade at the P3 entry. | The player is in `cs_p3`. |
| level5 | P3 | **The key appears.** Quota 32 Fast + 20 Slow + 8 FastToxic + 5 Fatman + 5 ToxicHelmet. Ammo and health lie by the key. | **The player is in `cs_p4`.** Clearing the hall is optional: pick up the key and leave at any moment. The rest of the quota is dropped, and the live mobs follow. |
| level6 | P4 | Quota 14 Toxic + 14 FastToxic + 4 ToxicHelmet out of the hatches. Ammo and health at the entry. | `MobsCleared`, which counts the followers from P3 too. |
| level7 | → P5 | `cs_g4` opens. AR, 5.56 and health at the P5 entry. | The player is in `cs_p5`. |
| level8 | P5 | Quota 34 Fast + 10 Slow + 6 SlowRotten + 6 Fatman + 4 GunnerBare. | `MobsCleared` |
| level9 | → P6 | `cs_g5` opens. **MachineGun**, 7.62 × 120, health and a grenade at the parking entry. | The player is in `cs_p6`. |
| level10 | P6 | Quota 30 Fast + 12 SlowStrong + 8 ToxicHelmet + 3 FatmanStrong + 4 GunnerMob + 2 Grenadier. | `MobsCleared` |
| level11 | P6 | 10 s of rest, then a quota of 30 Fast + 18 FastToxic + 16 SlowStrong + 8 ToxicHelmet + 5 FatmanStrong + 6 GunnerMob + 4 Grenadier. At the start, loot drops in the centre: health, 2 grenades, ammo, a shield and rage. | `MobsCleared` |
| boss | P6 | `cs_gx` opens: "leave by the ramp". | The player is in `cs_exit`. |
| finish | — | Victory. | — |

`SlowRotten` (`Assets/_Data/Mobs/SlowRotten.asset`) is a Slow with the Toxic model (`ToxicMob.prefab`) but none of the toxicity: Slow HP/speed/damage/loot, no poison attack modifier, regular `zombie_dead` death effect, skinned (no VAT library). It only adds variety to the slow crowd in the corridors (P1, P2, P5). It is kept out of the hatch corridor P4 and out of the Tutorial, where the green look must still mean "toxic". Its id has no "Toxic" in it, so id-based toxic checks (e.g. `NightScrollLevelBuilder`) skip it.

Spawn points come from `MobsFor(waves)`. Each platform's points list every mob id of that platform's waves, with one preset (cooldown) per wave. This way a quota id can always spawn somewhere; a quota id without a spawn point would block `MobsCleared` forever.

Config:
- spawn window 4…50 m;
- mob weapon drops limited to Pistol, SMG, AR, Rifle and Shotgun; no bonus bans;
- blood pools off;
- the usual ammo fallback (`LowAmmoNoneAround`), with 2 points per platform.

**Parking doors (fixed).** The stairwell and ramp vestibules are only 2.1 m high, close to the 2 m agent height.
Two parts over that height were in the navmesh bake:
- **The lintel over the doorway.** Its underside failed the clearance test, so the bake cut the navmesh right in the
  opening. Each vestibule became an island: mobs spawned in it, walked to the edge and stood there.
- **The vestibule ceiling.** Its top became walkable navmesh, and spawns sampled up there got stuck on the roof.

`VenueKit.MobDoor` now keeps both out of the bake (`NavMeshModifier.ignoreFromBuild`) for every level. Taller doors
(Mall, Baseball) were not affected.

The level prefab must be rebuilt (**Build Cold Storage Level**) after this fix: a prefab baked before it still has the
lintel in the bake, and its parking spawns stay islands.

**Vestibule vs wall geometry (fixed).** `WallX`/`WallZ` segments run `WallThickness / 2` past their ends, so the
wall ends already line the doorway. The vestibule sides and ceiling used to start inside the wall, and the jambs
sat flush with the wall ends: coplanar faces z-fought with the wall ends and the wall top. Now the sides and ceiling
start behind the wall (`z = WallThickness / 2`), and the frame stands proud of the wall face with its inner face 4 cm
inside the opening. Wall caps get a fixed 3 cm lip (`KeyLevelBuilder.WallBox`) instead of 4 % of the segment length,
which overhung the doorways by up to half a metre on long segments.

**Stranded mobs (fixed).** A playtest got stuck on the first parking wave (`level10`): two Fast ended up behind
the sealed P5/P6 gate with the player unable to reach them. `MobsCleared` counts every live mob, so the wave never
finished. The log showed `mobs 2` for the last 45+ s. The relocation in `MobPathfindingSystem` did not fire: it only moves
mobs that are off screen, to off-screen spawn points, and has no last resort. Now, for every level:
- **No progress.** A non-ranged mob more than 8 m from the target that stays within 1.5 m of one spot for 10 s counts
  as stranded, even with a formally complete path (pinned against a closed gate, wedged in geometry).
- **Forced.** After 20 s stranded, the mob is moved even while on screen, to any reachable spawn point in the ring
  (off-screen ones are preferred). If there is none, it is removed quietly: no loot, no frag.
- Each relocation and removal is logged as `[Stranded] <id> at <pos> (...)`, so the next case shows where it happened.

## Not verified yet

The level has not been built in Unity or run in Play Mode yet. Check:
- the navmesh in the 0.4 m gaps between island fridges, around the pipes next to fridges, and in the parking vestibules;
- that the overlapping puddles have no z-fighting, and how the slide feels in the P2 lane;
- the wave balance, especially P3 (70 mobs) and the two parking waves;
- the car positions in the bays, since the pickups are longer than the sedans.
