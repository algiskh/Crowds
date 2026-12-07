# Street vehicles — Reference

Parked and abandoned vehicles that dress the endless suburb (`Docs/SuburbFeature.md`) and other levels, and work as **solid, indestructible obstacles**. Primitive-style low-poly models after the 3D references in `ArtSource/3dREFS` (`Pickup1` = late-'60s F100, `Pickup2` = square-body C10, `sedan` = '00s compact photoscan, `MailTruck` = LLV kit, `Humvee_models`), recognisable by silhouette and details, **no brands, logos or lettering**. The ice-cream van still follows `Assets/REFs/icecream_truck1-3`.

## Building

- **Tools ▸ Crowds ▸ Build Street Vehicles (Infinite Scroll)** (`Editor/Levels/VehicleBuilder.cs`) — models + prefabs + placement in `Level_01`. Run it **after** *Build Suburb*: the driveway spots are read from the ranch houses.
- **Tools ▸ Crowds ▸ Build Street Vehicle Models Only** — models + prefabs, placements in all levels kept.
- **Tools ▸ Crowds ▸ Render Vehicle Previews** (`VehiclePreviewRenderer`) — one contact sheet per prefab (front 3/4, rear 3/4, side, front, top, game angle, on a 1 m grid) in `Temp/VehiclePreviews/<name>.png`. Batch: `-executeMethod Crowds.EditorTools.VehiclePreviewRenderer.BuildModelsAndRender` (or `BuildAllAndRender` with the placement).

Re-running is safe: meshes and prefabs are rewritten in place (same guids). The builder:

1. builds each model with `VehicleMeshKit` (`VehicleMesh`): flat-shaded boxes, low-segment cylinders, lofts through cross-sections (`Body`: key sections along Z interpolated, bottom raised over wheel arches — round or flat-topped superellipse, `ArchSamples` = 6 sections per arch spaced by angle from where the arch leaves the body bottom; greenhouse lofts with per-band glass/paint/pillars), `Wheel` (10-sided tyre with a shoulder and a flat on the ground, dished rim, hub cap, optional whitewall, no inner face: ~76 triangles), `ArchLip` (flare lip following an arch), dark underbody + wheel wells so nothing shows through;
2. writes **one mesh with one material per vehicle**: every face's UV points at a slot of an 8×8 palette (`Sw` enum: Paint, Paint2, Paint3, Glass, Tire, Chrome, ...). A variant = palette material `Assets/_Materials/Vehicles/Veh_<Prefab>.mat` with two 32×32 point-filtered textures in `Palettes/` (albedo; metallic R + smoothness A, `_METALLICSPECGLOSSMAP`). **1 draw call per vehicle** (was ~14 submeshes). 1.1–1.7k triangles each (wheels and arches were the bulk before). Old per-colour `Veh_*` materials are deleted;
3. saves the prefabs in `Assets/_Prefabs/Vehicles/` (meshes in `Meshes/`);
4. re-derives `Truck_Hazmat` (`SuburbLevelsBuilder.BuildHazmatTruck`, a variant of `Truck_Mail` with the `Veh_Truck_Hazmat` palette + biohazard emblems);
5. (full build) places the vehicles in `Level_01`: every `FloorSector` gets a `Vehicles` child (re-created on every run), so the cars ride along when the sector recycles. It also removes the untextured ProBuilder placeholder walls (`Wall1`, `Wall1 (1)`).

## Matching a reference (measuring kit)

`ArtSource/VehicleRef/vref.py` reads a reference (binary FBX / OBJ, no Blender) into the builder frame and renders
matching orthographic views of it and of our mesh (`sheet`: left/right/front/rear/top + silhouette overlay with IoU),
cross-sections (`sections`), the side profile (`profile`) and zoomed side-by-side details with 0.1 m ticks (`closeup`).
Photoscans: `--drop` cuts the ground patch, `--length` scales. The workflow (measure → builder constants → rebuild →
compare) is the `/vehicle-ref` skill. Done so far: `Pickup` (C10), `Sedan`.

## Prefabs

| Prefab | Mesh | Notes |
|---|---|---|
| `Pickup_Teal`, `Pickup_Red` | `Pickup` | '80s square-body regular-cab pickup (C10), **measured off the reference mesh** (`ArtSource/3dREFS/Pickup2`, skill `/vehicle-ref`): built at the reference's narrow game-model width (1.52 m), then stretched across by `ScaleX` to the real width (body 1.98, ~2.3 over the mirrors, which are added after the stretch); length 4.74, height 1.59, wheelbase 2.88, tyre r 0.335, flat-topped arches, hood 1.07 at the cowl dropping to 0.95 at the nose, raked windshield, body-line band (second colour: same teal on `Pickup_Teal` like the reference, white on `Pickup_Red`), one rounded side glass panel (`SideGlass`) leaving a paint sail at its foot for the mirror, door seams at z 0.89 / −0.12 (the rear one up to the roof) + above the sill, handle under the glass, bed flush with the cab, rails level with the cowl, open underneath. Silhouette IoU vs the stretched reference: side 0.95, front 0.94, top 0.98. Pivot not centred: the bumper ends at z +1.66 (driveway spots park nose to the garage), footprint centre z −0.71. |
| `PickupOld_Teal`, `PickupOld_Rust` | `PickupOld` | Late-'60s pickup (F100 bumpside), 4.7 × 2.0 × 1.8 m. Round headlights in chrome bezels inside a full-width grille frame, side crease nose to tail, round arches, steep small windshield, narrow rounded roof in the second colour (white / primer), wood plank bed with steel strips, whitewalls + dog-dish caps, patina patches (`Paint3`: rust brown / orange). Same pivot rule as `Pickup`. |
| `Sedan_Red`, `Sedan_Silver`, `Sedan_Navy` | `Sedan` | '00s compact sedan, **measured off the reference photoscan** (`ArtSource/3dREFS/sedan`, ground patch cut, scaled to 4.55 m — wheelbase 2.61 like the real car; skill `/vehicle-ref`): 4.59 × 1.74 × 1.50 m, wheels r 0.31 at z +1.34 / −1.27, round arches, belt rising toward the C pillar, roof peak 1.50 at z −0.3, raked windshield, long rear window down to a short deck with a lip spoiler, sunroof, hood dropping to a low nose, headlights + thin grille + wide intake on the nose face, wrap-around head/taillights, door seams at z 0.88 / −0.17 / −1.18, door mirrors, chrome moulding. IoU vs the scan: side 0.86, front 0.83, top 0.81 (the scan has no glass and some ground junk). |
| `Truck_Mail` | `Truck_Mail` | Postal delivery van (LLV), 4.45 × 1.9 × 2.12 m. One tall flat-sided box with a sloped windshield, short nose module with a black grille and square headlights, front wheel under the nose, heavy black bumpers, big mirrors on arms, door window, rear door with window and stacked round lights. White with a rub strip, a thin red stripe and a blue band (no eagle/lettering). |
| `Truck_Hazmat` | `Truck_Mail` | Variant of `Truck_Mail` (SuburbLevelsBuilder): `Veh_Truck_Hazmat` palette (yellow, black band, orange stripe) + biohazard emblems on both sides and the roof. |
| `Truck_IceCream` | `Truck_IceCream` | Step van, about 5.4 × 2.2 × 2.8 m. White body fading to blue in 3 bands. Serving window with an insect screen and counter on the **right (+X)** side, pink/white striped awning, menu tiles, and a giant waffle cone with two scoops on the roof. |
| `Humvee_Olive` | `Humvee` | Military light utility truck, 4.6 × 2.18 × 1.77 m (+ antenna), **remodelled by measurement** from `Humvee_models/Humvee.obj` scaled to 4.6 m (axles +1.72 / −1.58, sills 0.42, hood 1.29 → 1.09, windshield z 0.66…0.86, flat roof 1.77 to z −0.74, long slant to the 1.29 rear deck; IoU side 0.92 / front 0.84 / top 0.96). Wide flat hood over the wheels with a raised panel and vent, vertical grille slots between round headlights, upright split windshield, 4 doors with hinges, slant-back hardtop with a rear window, big tyres in flat-topped arches, black bumpers/hardware. Monotone olive except glass, lights, tyres and black parts. **Not placed** — for other locations. |

Model local frame: the front faces +Z, ground at y = 0. New colour variant: add a `Variant("<Prefab>", overrides)` + `SaveVehicle` with the same mesh.

### What every vehicle carries

| Component | Effect |
|---|---|
| `NavMeshObstacle` (box, **carving**, `carveOnlyStationary = false`) | Cuts a hole in the navmesh. The player (whose `NavMeshAgent` keeps it on the navmesh) and the mobs (`NavMesh.CalculatePath`) **can't pass**. The hole re-carves straight after the sector leap-frogs. |
| `BulletBlocker` (body box, `wall_spark`) | Bullets of both teams stop on the vehicle with sparks. |
| `NavMeshModifier.ignoreFromBuild` | The body isn't baked, so the roof never becomes walkable navmesh. The obstacle does the cutting. |
| *(no `Breakable`)* | Can't be damaged or destroyed. |

## Placement in Level_01

Sectors are sorted by Z (0 = z −50 / `Row_A`, 1 = z 0 / `Row_B` / player start, 2 = z +50 / `Row_C`). Coordinates are sector-local. The road spans x −11…3, and the houses are on the −X side.

| Sector | Vehicle | Where |
|---|---|---|
| 0 | `Truck_Mail` | Road, west lane (−7.3, 12), heading −Z |
| 0 | `Pickup_Teal` | Ranch driveway (x −23.4, z from the garage), nose to the garage |
| 1 | `Truck_IceCream` | Road, east lane (−0.6, −17), heading +Z, so the serving window faces the camera. It stands where the bare `Wall1` was. |
| 1 | `Sedan_Red` | Kerb on the houses' side (−9.95, −20.5) |
| 2 | `Truck_Mail` | Road, east lane (−0.7, −12), heading +Z |
| 2 | `Sedan_Silver` | Ranch driveway |
| 2 | `PickupOld_Teal` | Kerb on the houses' side (−9.95, −2) |

That is 3 vans on the road and 4 cars parked by the houses. `Sedan_Navy`, `Pickup_Red`, `PickupOld_Rust` and `Humvee_Olive` are not placed in `Level_01` (other levels use some of them: Humvees stand at the Main Street barricades).

The spots keep clear of the sectors' spawn points, loot points, breakable spawns and the pre-placed loot. On every run the builder checks this again and logs a warning if any of those points is less than 2 m from a vehicle footprint. The `Placements` table at the top of `VehicleBuilder` sets the layout.

## Limits / not verified

- The 2026-12 remodel was checked on the preview sheets only, not in Play Mode. Check:
  - the look from the game camera at night (Night Street) — the palette has no emissive lights;
  - that the player and mobs are blocked and path around the vehicles, including just after a sector recycles;
  - that bullets spark on the bodies.
- Loot never lands inside a vehicle. `LootSystem.ResolveSpawnPosition` moves a drop point that falls in a navmesh hole to the nearest walkable spot (`Docs/LootFeature.md`).
- The ice-cream van is 2.8 m tall (3.8 m to the top of the cone), so they can briefly hide mobs on their −X side from the fixed camera.
- Other levels (Cul-de-sac, Backyards, Cold Storage, Dinery, Night Street, the menu backdrop) reference the prefabs and pick up the new models automatically, but their builders were not re-run: `Pickup_*` is 0.3 m longer at the back than the old short model and `Truck_Mail` is smaller than the old step van — glance at tight spots.
- `Level_01` warns that `FloorSectorRight/Truck_Mail` is 0.1 m from `SpawnPoints` — that is the container object at the sector edge (the old, longer van overlapped it too), not a spawn point itself.
