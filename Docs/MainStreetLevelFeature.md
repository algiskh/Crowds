# Campaign level "Мейн-стрит" + reinforced dumpster

A small American downtown: two- and three-storey brick blocks (refs `Assets/REFs/Buildings/Building*.jpg`, `buildings2.png`,
`building_windows*.jpg`). The player fights through a maze of back alleys behind the shops to a big crossroads that the
National Guard has closed with NBC barricades. The final battle happens there. Then the soldiers open a gate in the west road block, and the player leaves along the
open Main Street road beyond it.

| | |
|---|---|
| Builder | **Tools ▸ Crowds ▸ Levels ▸ Build Main Street Level** (`Editor/Levels/TownLevelBuilder.cs`, `KeyLevelBuilder` + `VenueKit` helpers) |
| Prefab | `Assets/_Prefabs/Levels/Level_09_MainStreet.prefab` (+ `Meshes/`, minimap, footstep maps) |
| Config / definition | `Assets/_Data/Levels/Configs/Level_MainStreet.asset`, `Definitions/Level_MainStreet.asset` |
| Campaign | after "Задние дворы", before "Холодный склад" (`CampaignSetup.KnownOrder`) |
| Icon | `Assets/Sprites/LevelIcons/Level_MainStreet.png` (drawn: crossroads, blocks, barricades) |
| Gate prefab | `Assets/_Prefabs/Props/ChainLinkGate.prefab`: an 8 m chain-link `LevelGate` that sinks when it opens, using the hockey net texture |

The builder is safe to re-run. It also runs `DumpsterBuilder.Build()`, `LevelRenderOptimizer.Optimize` (static merge,
flat shadows off, minimap bake), `FootstepSurfaceBaker.Bake` and `CampaignSetup.Apply`. **Build Street Vehicles must be
run first** (cars, sheriff cruisers, hazmat trucks).

## Layout (runs toward −X = up the screen)

| Part | Rect (x, z) | Content |
|---|---|---|
| S1 Back alley | x −30…0, z −4…4 (+ fenced yard x −22…−12, z 4…12) | start, fire escapes, dumpsters, pallets; wave 1 comes out of back doors |
| S2 Alley maze | x −62…−30, z −26…22 | a ring of alleys around a block; chain-link fences create dead-end pockets, each with a dumpster; wave 2 |
| S3 Service alley | x −118…−62, z −26…−18 | a long narrow run toward the crossroads; wave 3 |
| S4 Crossroads | Main St x −150…−96, z −10…10 × Elm St x −138…−118, z −40…40 | storefronts with signs, abandoned cars, traffic lights, lamps; two big waves. The east arm (x −118…−96, closed by houses behind the BarE road block) is a **parking lot** (`ParkingLot`): no centre line, 5 perpendicular 2.7 m stalls along each kerb (x −112…−98.5, 4.7 m deep) with concrete wheel stops, 4 parked cars (`ParkedCars`, free stalls between them, ~6 m clear of the road block's mob gaps) |
| Exit | gate `ms_gx` in the middle of the outer jersey line of the west road block (`ExitGate` x −157.35), open road `WestRd` x −186…−157 | `Barricade(..., gateHalf)` leaves a gap in the outer line for the gate, and on that side skips the sawhorses and the back Humvee. The vacant lot x −150…−138, z −40…−10 is closed scenery (solid fences). |

- **Gates:** `ms_g1` (−30, 0), `ms_g2` (−62, −22), `ms_g3` (−118, −22) and the exit `ms_gx`, all `OnStage`.
- **Zones:** `ms_s1…ms_s4` and `ms_exit`.
- **Stages:**
  1. Quota W1
  2. Step into S2
  3. Quota W2
  4. Step into S3
  5. Quota W3
  6. Step into S4
  7. Quota W4 (wave 1/2)
  8. Quota W5 (final wave, stage loot in the middle)
  9. `boss` step: reach the exit zone; a floating `TutorialArrow` marker points at the gate; the exit zone is 8 m beyond it on the road
  10. Finish
- **Waves:** they get harder level by level, from Slow/Fast at the start to Fatman / Gunner / Grenadier / ToxicHelmet by
  W5. W5 spawns at one mob per 0.4 s (was 0.22; 7 deaths in a row on the phone, 2026-12-12). The weapon-drop whitelist is Pistol, SMG, Shotgun, AR and Revolver.

**Camera rule.** The camera looks toward −X −Z at 47°. A building whose −X or −Z side faces a play area would hide that
area, so those buildings are one storey. Two- and three-storey buildings stand only where the play area lies on their
+X or +Z side. Only the +X and +Z facades are dressed; backdrop buildings outside the play area have no solids.

**Buildings.**
- **Walls:** world-UV brick (`Town_BrickRed` plus the painted tints Cream, Sage, Slate and Tan) or stucco.
- **Fronts:** shop windows (`Glass_Frosted`), awnings, and signboards from the `Town_Signs` atlas (`SignQuad`).
- **Stencil ads ("ghost signs"):** old painted adverts on blank brick end walls — `Bld.Stencil(side, index, at, y, width)` puts a quad (height = width / 4) from the `Town_Stencils` atlas 1.2 cm off the face (material `Town_Stencils`: alpha clip, chipped paint shows the brick, mips keep coverage). Rows: 0 MAPLE GARAGES / TIRES · BATTERIES · TOWING, 1 HOLT & SONS / FEED · SEED · HARDWARE, 2 ROOMS $2 / HOT BATHS · STEAM HEAT (yellow), 3 DRINK FIZZ / 5¢ · ICE COLD. Placed: `S1S_Corner` +X end wall facing the street left of the start (MAPLE GARAGES), `BG_S1_N` +X, `BG_N_E` +X, `BG_S2_South` +X. New ad: add a row to `STENCILS` in `ArtSource/make_level_textures.py` (4 rows fit; more → change `StencilRow`), `py ArtSource/make_level_textures.py stencils`, then `.Stencil(...)` on a camera-facing (+X / +Z) blank face.
- **Upper floors:** windows, a cornice and a parapet with coping. Unlit windows are photo quads from the
  `Town_Windows` atlas (`AtlasQuad`, refs `Assets/REFs/Buildings/window1..5.png`: shutters, two wooden sashes, boarded up, dark
  casement), each at its photo's aspect, 1.95 m tall: one style per face (sash or casement), ~10 % boarded, ~10 %
  shuttered. Lit ones (~14 %) keep the emissive glass in a painted frame.
- **Fire escapes** fit the window grid: the landings end on piers between windows (two windows wide centred on a pier, or one window wide when the windows are > 3.1 m apart), so the side rails never run into a window frame.
- **Backs:** fire escapes, back doors, vents, a garage shutter. Wall utility boxes (`UtilityBox`, 1 in 5 back-face slots) are atlas boxes on `Town_Utility.jpg` (`make_level_textures.py utility`, cells mirrored in `UtilityAtlas`, which also builds the condensers for Dinery and the Cold Storage fridges): a meter bank (2 × 3 meters), a grey plastic enclosure (photo `REFs/Buildings/utility box on brick wall RAW texture.png`) or a rusty panel with a high-voltage sign, each with a galvanized conduit up to under the string course. The meter bank and the rusty panel are painted procedurally after `REFs/Buildings/multiple electric meters on brick wall.png` / `electricitybox1.png` — those refs are watermarked stock previews and are not copied. Drain pipes are galvanized cylinders (`Metal_Galvanized.jpg`, `make_level_textures.py galvanized`, from `REFs/Textures/galvanized conduit.jpg` with the tubes' shading removed), as are roof vents and the chain-link posts / gate tubes (`Town_PostMetal`). Curbs and wheel stops are textured concrete. Fake (non-opening) steel back doors are photo quads from
  the `Town_Doors` atlas (refs `door1..4.png`). Atlases: `ArtSource/make_level_textures.py town_doors town_windows`
  (n equal cells side by side, 1024×512; aspects mirrored in `TownLevelBuilder.DoorAspects/WindowAspects`).
  Fences / sheet walls are built before the buildings; facade decor keeps ±1 m clear around every fence end that meets
  a wall (`WithFenceEnds` adds them to the mob-door spans), so no fake door / window sits behind a fence post.
- **Roofs:** gravel roof (light grey, so it doesn't read as floor), condensers (1.2 × 0.9 × 1.2 m atlas boxes, one fan picture per unit: half are top-discharge with the fan from `REFs/Buildings/ac_texture2.png` on top and plain riveted panels round, half side-discharge with the grille outlet from `REFs/Buildings/ac_texture.png` (colour-matched to its beige) on one face turned to one of 4 sides and a plain top), water tanks (old-boards texture tinted brown, staves upright, two iron hoops).
- **Mesh and collision:** each building is baked into one mesh. It is solid through carving obstacles and `BulletBlocker`
  boxes, with channels cut out for the doors.
- **Mob doors:** `VenueKit.MobDoor` vestibules work as spawn points (dark doorway, MobOnly area).
  - Most doors are **low** (2.2 m, `VenueKit.MobDoor(..., fatmen: false)`; the agent is 2 m tall); their spawn lists have no `Fatman*` ids
    (`NoFatmen`).
  - Four **fatman doors** (3.6 m, no signs over them) carry the full list: S2C_South (−38, −10) and Mid_North (−62, 13)
    for S2; SE1_East (−70, −26) and Mid_South (−82, −18) for S3. In S4 fatmen come from the barricade aprons.
  - The facade is the building's outer face, so the door is set half a wall (0.4 m) in: `VenueKit.MobDoor` expects
    the centre line of a 0.8 m wall, and without the shift the frame stood ~0.5 m proud of the facade.
  - The channel is cut through the whole ground floor, so a wall block (`OverDoor`) fills it above the lintel. Signs
    never span a door: a storefront sign sits over the widest bay, and a back-face sign moves off the door spans.

**Barricades** close the road ends N, S, W and E:
- **Blockers:** vehicles (sheriff cruiser, some with the light bar working, and hazmat truck; Humvees only on Curfew) or jersey barriers, with monolithic sandbag walls (one textured block
  + a narrower top course, `Sandbags.jpg` from `Assets/REFs/Textures/sandbags_texture.jpg`) and QUARANTINE / ROAD CLOSED signs on
  stands. Sawhorses, a hazmat tent and a sheriff cruiser stand behind them.
- **Apron:** each line leaves 2.6 m gaps. Behind it is a 7 m apron of ordinary floor that the player can walk on, so
  loot from mobs killed there stays reachable. It is closed by a U of jersey barriers (an outer line and two short
  sides).
- **Spawns:** 4 per barricade, right in front of the closed outer line, behind the gaps. They have full lists, fatmen
  included.

**Spawning behind a closed gate.** `SpawnPointSystem` skips any spawn point that has no complete navmesh path to the
player (all areas; cached per point for 1.5 s, at most 4 path checks per frame). In development builds it logs
`[Spawn] <point> paused: no path to the player`. This applies on every level: a platform sealed off behind a gate no
longer spawns mobs that can't reach the player.

**No blood pools** (`LevelConfig.AllowBloodPools = false`): pools in the narrow alleys raised blood blobs on platforms
the player had already cleared.

**Ground:** paint layers are at least 1 cm apart (`Ly*` constants: dirt 1, lines and crosswalks 3, grass 6,
sewer covers 7, sidewalks 8, curbs 9 cm), and the centre lines stop short of the crosswalks. The
cornice and the string course end flush with the face, with no overhang into a neighbour's band. Both used to
flicker.

- Sidewalks, curbs, lane lines, crosswalks and sewer covers are drawn with `GroundPainter`. The old flat black
  asphalt patches, puddles and oil stains are gone (they read as black islands). Sewer covers (Main Street + Curfew)
  come from the `Town_Sewer` atlas (`ArtSource/make_level_textures.py sewer`, refs `Sewer2` / `SewerSmall1` /
  `Sewer1`, material `Town_Sewer`): round manholes in the roads (`Manhole`, `GroundPainter.TexDisc`), square rusty
  drains in the alleys (`AlleyDrain`) and long storm grates in the gutters against the curbs (`StormGrate`), both
  `GroundPainter.TexRect` (painter polygons can now carry their own UVs). No alpha: each cell is mapped onto a
  shape of its own outline. Note: `SewerSmall1.jpg` is a watermarked stock preview (faint "vecteezy" on the grate).
- **Warning signs + barrier tape** (`WarningKit`, also used by Curfew and Backyards): one atlas
  `Assets/Textures/Warning_Atlas.png` (`make_level_textures.py warning`: CAUTION / DANGER / RESTRICTED AREA
  BIOHAZARD from `REFs/Props/warning_sign*.jpg|png` + a grey back cell, and 4 seamless tape rows from
  `REFs/Props/warning_tape.png`), material `Warning_Signs`. `WarningKit.Batch` collects flat quads (sign plates with a grey
  back, posts, tape stuck flat in pieces of one atlas row so the print repeats, sagging tape lines, stake cordons) and
  emits one in-memory mesh under a temp root that the builder bakes. Main Street: signs on some chain-link fences
  (`FenceSign`, list in `BuildFences`), DANGER signs on both sides of the `ChainLinkGate` panel; storefronts
  (`Storefront`, so Curfew too): about half of the bays taped — neat bands, a neat X or crooked strips
  (`WarningKit.TapeOver`, style by hash), some doors only, plus ~16 % of the upper windows on shop faces.
- **Gate sound:** `LevelGate` has optional `_openSound` / `_closeSound` (own AudioSource, spatial blend 0.75,
  linear rolloff 22–70 m from the listener on the camera, paused with the world by `MissionSystem`). The
  `ChainLinkGate` (Main Street, Curfew) uses `Assets/_Sounds/Gate/gate_steel_open|close.wav` made by
  `ArtSource/make_gate_sounds.py` from `ArtSource/Sounds/metalDoorOpen.mp3` (start of a take crossfaded into its
  stop + ring-out, 2.8 s) and opens over 2.4 s.
  Sidewalks run along both sides of every arm, through the barricade aprons and on beyond them. No grass islands.
- Traffic lights are out of service: the amber lamp flashes (`BlinkingLamp`: material swap on/off, 1.2 s, all in
  sync; the component keeps it out of the static merge), red and green are dark.
- Street lamps and traffic lights stand on the curb side of the sidewalks (0.45 m in from the curb), arms over the road,
  never against a facade or in front of an awning.
- Shop signboards stand proud of the cornice (0.33 m out): on one-storey buildings the cornice shares their height.
- Biohazard waste bags (`Prop_HazmatBags`, stench zone + fog) lie against the crossroads walls.
- The alleys have dirt and stains.
- A ground plane covers everything outside the floor.

**Mobs stuck at the first gate (fixed, all levels).** Mobs carry an enabled `NavMeshAgent`; a plain
`transform.position` write makes the agent slide there along the navmesh and stop at the first closed gate. Fresh
instances come out of `Instantiate` at the origin (inside S1 here), so pool misses in the big crossroads waves piled up
at the S1 side of `ms_g1` (x −28.9), and the stranded watchdog "relocated" them back to the same spot. Now
`Mob.Teleport` warps the agent; `MobSpawnSystem` instantiates mobs inactive and places them with it, and the stranded
relocation uses it too and only picks spawn points of the current wave.

## Navigation check: Tools ▸ Crowds ▸ Level Tools ▸ Check Level Navigation

`LevelNavCheck` checks a level prefab without Play mode:
- **Bake:** it bakes the prefab's navmesh the way the minimap baker does, with gates left out (open), then stamps every
  carving `NavMeshObstacle` in as a not-walkable box.
- **Spawn paths:** every `SpawnPoint` must reach `PlayerStart`. Mobs may use any area.
- **Zone paths:** `PlayerStart` must reach every `LevelZone` without using MobOnly.
- **Gates closed:** a second pass stamps the gates in too and lists the spawns that still reach `PlayerStart`
  (only the first platform's own spawns should).
- **Notes:** it lists any spawn that the player can walk to. On Main Street that is expected for the 16 barricade apron
  spawns.

The level path is read from `Temp/AgentBridge/navcheck.txt` (Main Street if the file is missing). The report goes to
`Temp/AgentBridge/navcheck_result.txt` and the console. `path|x0,x1,z0,z1` instead of the path also draws the navmesh of that rectangle as text. Main Street: status=ok.

## Preview renderer: Tools ▸ Crowds ▸ Debug ▸ Render Prefab Previews

`PrefabPreviewRenderer` reads job lines from `Temp/AgentBridge/preview.txt` and writes PNGs to `Temp/Previews`:
- `prop|<prefab>[!debris]` renders 6 views of a prop. The `!debris` suffix shows a breakable's debris state.
- `level|<prefab>|x,z;x,z` renders a top orthographic view plus game-camera views at the listed points.

It needs no scene and no Play mode.

## Reinforced dumpster: Tools ▸ Crowds ▸ Content ▸ Build Dumpster

`Editor/Levels/DumpsterBuilder.cs` builds a reusable breakable for any level: `DumpsterBuilder.Place(parent, pos, yaw)`.
Main Street and Dinery use it.

- **Model:**
  - A custom mesh after `Assets/REFs/Props/dumpster*.jpg`: a slanted green body (1.9 × 1.2 m, 1.18 m high at the front and
    1.38 m at the back), two lids, fork pockets and casters.
  - UVs map into the `Dumpster.jpg` atlas (front, side, lid, steel), material `Prop_Dumpster`, one draw call. The lid
    strip is drawn (`dumpster_lid()` in `make_level_textures.py`: black plastic, rim, four front-to-back ribs, a
    handle slot), not cropped from the photo, whose lids were a perspective trapezoid with grey edges.
  - The debris variant has one lid flung open just past upright, one lid lying on the ground, and rounded trash bags.
    The body is pushed 0.3 m forward so the open lid doesn't sink into the wall behind.
- **Config:** `Assets/_Data/Breakables/Dumpster.asset`, id `dumpster`.
  - 1500 HP. Damaged by bullets, explosions and melee. Hit effect `wall_spark`.
  - On destruction: explosion + `box_break`. The debris keeps the navmesh obstacle.
  - Registered in `BreakableConfigHolder`, so it can be spawned at runtime with `world.RequestSpawnBreakable("dumpster", pos)`.
- **Loot:** 4 rolls (at most one weapon, see `Docs/BreakableFeature.md`) from a valuable table: AR, MachineGun, Shotgun, Rifle, grenades, Health 50, the shield, rage and
  speed-up bonuses, and Ammo 60.
- **Files:** prefab `Assets/_Prefabs/Breakables/Dumpster.prefab`; meshes `Assets/_Prefabs/Props/Meshes/Dumpster_Intact/Debris.asset`.

## Textures still missing (order list)

The level works without these; each one would replace a flat colour:

1. **Storefront interior / shop display** (shelves behind glass), 512×256, a few variants. The windows are frosted glass
   tinted dark for now.
2. **Striped awning fabric** (seamless, red/white and green/white). Awnings are flat colour now.
3. **Roll-up shutter** (metal slats, seamless vertically). Garage doors are a flat grey now.
4. **Graffiti / poster decals** (alpha, 4–8 pieces) for the alley walls.
5. **Asphalt with cracks and patches** (a large 1024 seamless tile) for the streets. Asphalt is fine aggregate now.
6. **Military camo / olive drab paint** for the Humvees (Curfew) and sandbag canvas, if they should look less flat.
7. **Wood planks (fence boards)** seamless, natural colour. The suburb fences use painted white wood tinted brown for now.

**Exit fence:** the exit road block (`Barricade` with `gateHalf > 0`, also Curfew) has a 2.6 m chain-link fence over the
jersey line on both sides of the gate and along the sides of the apron.

## Wall art

Graffiti and torn posters on the alley walls and at the crossroads: `WallArt` (**Tools ▸ Crowds ▸ Level Tools ▸ Apply Wall
Art**; called by the level builder after the tire tracks, safe to re-run without a rebuild).

- One table per level: wall (only +X and +Z walls face the camera), wanted place, picture, size, tilt. The picture slides up
  to 4 m along the wall to the nearest spot with bare wall behind it and nothing within 1.6 m in front; graffiti may also
  shrink and go low, under the barred windows. No room → left out with a `[WallArt]` warning.
- Green arrows point −X: the way through the alleys to the crossroads.
- Atlas `Assets/Textures/Order/Wall_Art.png` (graffiti + posters, `make_order_textures.py`), one cut-out material
  `Town_WallArt`, one mesh per 24 m of wall, no shadows, not in the navmesh.
