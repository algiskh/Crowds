# Level surfaces: textures + void around closed levels

**Tools ▸ Crowds ▸ Level Tools ▸ Apply Level Surfaces** (`Assets/_Scripts/Editor/Levels/LevelSurfaces.cs`). You can run it again
at any time. The Tutorial, Key, Mall and Cold Storage builders call `LevelSurfaces.ApplyLevel(path)` after a rebuild,
and the Dinery builder calls `ApplyMaterials()`.

## Textures

The textures are seamless, 512² (grass 256²) and stored in `Assets/Textures`. `ArtSource/make_level_textures.py` makes them
from the photos in `Assets/REFs`. To run it: `py -I ArtSource/make_level_textures.py` from the repo root (needs
Pillow + numpy).

| Texture | Source | How it's made | Used on |
|---|---|---|---|
| `Concrete.jpg` (grey) | `NEW_Floor_Texture.jpg` | square crop, low-frequency light flattened, half-roll blend per axis | `Level_Wall`, `Level_WallCap`, `Cold_Concrete`, `Diner_Concrete` — 3 m per texture |
| `Asphalt.jpg` (grey) | `asphalt.jpg` | same, +35 % contrast | parking: `Diner_Asphalt`, `Diner_AsphaltPatch`, `Cold_ParkingFloor` (Cold Storage P6) — 3 m |
| `Tile_White.jpg` (grey) | `old-white-tile-wall.jpg` | **regular 8×8 grid**: each cell is a real tile cut out of the photo (cells that straddle a joint are dropped), randomly rotated, light-grey grout on the cell borders, so it wraps by construction | `Surface_FloorTile` (0.5 m tiles), `Surface_FloorTileStore` (Mall, 0.6 m) |
| `Grass.jpg` (colour-neutral, **256²**) | `grass.jpg` | lighting flattened, colour divided by its mean (≈ grey on average, hue spread halved), contrast ×0.8, slight blur — patches, not single blades | every grass material: `Suburb_Grass`/`Suburb_GrassAlt` (lawns, Infinite Scroll + suburb levels + menu backdrop), `Diner_Grass`, `Ball_Grass`/`Ball_GrassAlt` — 3 m, via `LevelSurfaces.ApplyGrass` (run by `ApplyMaterials` and `SuburbBuilder`, which resets the suburb colours) |
| `Hedge.jpg` (colour-neutral, **256²**) | `ArtSource/Textures/bush.jpg` | like the grass: lighting flattened, colour divided by its mean (hue spread ×0.6), contrast ×0.9, slight blur, made seamless | `Suburb_Hedge` / `Suburb_HedgeTop` (hedge walls: Infinite Scroll, suburb levels, menu backdrop) — 1.2 m, world UVs, via `LevelSurfaces.ApplyStreet` (**Tools ▸ Crowds ▸ Apply Street Textures**; also run by `SuburbBuilder`) |
| `Tile_Broken.jpg` (colour) | `tile_wall_broken.jpg` | same grid, cells sorted by how yellow (intact) they are: 72 % intact glazed, 28 % broken (brick or plaster showing), toned down for a floor | `Surface_TileBroken` — the floor and walls of rooms with sewer hatches |
| `Brick_Red.jpg` (colour, 512) | `ArtSource/Textures/vintage-red-brick-wall_boracity_1k` | seamless crop + half-roll blend | `Town_BrickRed` (Main Street), `Suburb_Brick` — 2 m |
| `Brick_Painted.jpg` (grey, 256) | `white-bricks-pbr-texture-seamless.jpg` | greyscale, tinted per material | `Town_BrickCream/Sage/Slate/Tan`, `Diner_KitchenBrick` — 2 m |
| `Metal_Corrugated.jpg` (grey, 256) | `metalwall.jpg` | ribs along V | `Town_Corrugated` (lot fences), `Suburb_ShedRed` — 1.5 m |
| `Sandbags.jpg` (grey, 256) | `Assets/REFs/Textures/sandbags_texture.jpg` | square crop, flattened, wrapped | `Town_Sandbag` (Main Street barricade walls, khaki tint) — 1.4 m |
| `Glass_Frosted.jpg` (grey, 256) | `glass.jpg` | | `Town_GlassShop` (shop windows) — 1.5 m |
| `Roof_Clay.jpg` (colour, 256) | `roof2.png` (top half) | | not used yet (spare for pitched roofs) |
| `Dumpster.jpg` (colour atlas, 512) | `Assets/REFs/Props/dumpster*.jpg` | front / side / lid / steel quadrants | `Prop_Dumpster` (`DumpsterBuilder`, mesh UVs, not world UVs) |
| `Town_Stencils.png` (1024, RGBA, 4 rows 1024×256) | drawn (Impact + stencil bridges, chipped paint in alpha) | MAPLE GARAGES, HOLT & SONS, ROOMS $2, DRINK FIZZ | Main Street stencil ads on brick walls (`TownLevelBuilder` `Bld.Stencil`, own importer: alpha from input, coverage-preserving mips) |
| `Town_Signs.png` (1024, 2×8 boards) | drawn (Unbounded/Manrope) | HARDWARE, PHARMACY, … QUARANTINE, ROAD CLOSED, CAFE | Main Street signboards (`TownLevelBuilder.SignQuad`) |

**Street materials** (`LevelSurfaces.ApplyStreet`, table `StreetMaterials`;
also run by `ApplyMaterials`, `SuburbBuilder` and `BaseballLevelBuilder`, which reset these colours): `Suburb_Asphalt`
(Asphalt 3 m), `Suburb_Sidewalk`/`Curb`/`Driveway`/`PoolCoping`/`Soil` and `Diner_Curb` (Concrete), `Suburb_Gravel`
(Asphalt 1.2 m), `Suburb_Brick` (Brick_Red), `Suburb_PorchWood` (Wood_PaintedWhite tinted
brown), `Suburb_ShedRed` (corrugated), `Ball_Dirt` (Concrete), `Ball_WarningTrack` (Asphalt), `Ball_Concrete`. Dinery:
`Diner_SoundBarrier`/`Diner_BarrierCap` (Concrete 2.5/1.5 m), kitchen block `Diner_KitchenBrick`.

The greyscale textures are tinted per material (`LevelTextures.TintFor`, means in `LevelTextures.Mean`), so each
material keeps its old average colour.

**World UVs.** Every textured surface material enables the `_CROWDS_WORLD_UV` keyword of `Crowds/Lit See-Through`
(`Assets/Shader/CrowdsLevelSurface.hlsl`). The vertex shader box-projects the world position onto the plane of the
dominant normal axis: floors use XZ, walls use ZY or XY. The stretched primitive-cube walls, the floor meshes and the
ground paint therefore share one metric scale, continuous from piece to piece. Tiling = `1 / metres per texture`.
Only the ForwardLit pass applies it, because the renderer is Forward+.
Geometry that moves through the world while the camera stays still (the main-menu street, `MenuBackdrop`) would
slide under a fixed texture. To prevent that, `MenuBackdrop` adds every scroll step to the global
`_CrowdsWorldUvOffset`, and the projection is shifted by it. The offset wraps at 1200 m, a multiple of every tile
size, so the wrap is seamless. It is reset to zero in `OnDisable`, so gameplay never sees an offset.

Tree bark: `Bark.jpg` (256, greyscale, from `REFs/Textures/bark-texture-seamless.jpg`), on `Suburb_Bark` (all suburb
trees) and `Grave_Bark` (bare trees of Slow Swarms and the trailer park), 1.4 m per tile.

## Ordered textures

The 57 pictures of `Docs/TextureOrder.html` (`ArtSource/Textures/Order`) for surfaces that used to be one flat colour.

1. `py -I ArtSource/make_order_textures.py [Name ...]` → `Assets/Textures/Order` (256 px; sheets 512, vending front 256×512).
   Grey pictures get an even brightness, visible seams are blended, words are written on the posters, the rink boards and the
   vending machine. `Paint_Road` is opaque on purpose (worn spots = dark grey): a discard is dear on phones.
2. **Tools ▸ Crowds ▸ Level Tools ▸ Apply Ordered Textures** (`OrderSurfaces`): one table, material → texture, UV mode, metres,
   average colour to keep. Safe to re-run after changing the table or a picture; no level rebuild needed.

| UV mode | How | Used for |
|---|---|---|
| `World` | `_CROWDS_WORLD_UV` | seamless textures on things that stand still |
| `Mesh` | the mesh's own UVs | cutscene boxes (UVs in metres), gates, seats, moving trucks |
| `Box` | metric box UVs written into the mesh | URP Lit pines, shelf decks (alpha clip needs the same UVs in every pass) |
| `Picture` | every face larger than `MinWidth` × `MinHeight` gets the whole picture upright, the rest a calm patch | windows, doors, fridges, containers, boards, awnings |
| `Plank` | each face gets a random board of the texture | privacy fences |

`Box`, `Picture` and `Plank` rewrite the UVs of baked mesh assets. Rebuilds keep the look: `LevelRenderOptimizer.Optimize`,
`SuburbBuilder.Bake` and the cutscene builders call `FitMeshes` / `FitMesh`, and the material makers (`Mat`, `SMat`, `PMat`,
cutscene `Lit` / `Plain`) call `Dress`.

`Window_House`, `Window_Lit` and `Shop_Display` are plain panes (no frames or rooms in the picture: the frames are geometry);
`Window_Lit` tiles. `Arena_Entrance` is cropped to the double door.

Different from the order: `Shop_Display` is on `Town_GlassShop`, not on the small door and transom glass; `Mall_FreezerBody` has the wall panel, not a door; the hazard stripes are separate yellow and black boxes, so they
got `Metal_Painted_Worn`.

`Graffiti_Sheet` + `Posters_Sheet` are joined into `Wall_Art.png` and placed on Main Street by `WallArt` (`Docs/MainStreetLevelFeature.md`
▸ Wall art).

Made but not placed yet: `Hazard_Worn`, `Asphalt_Cracks`, `Floor_Stains`, `Leaves_Litter` (2×2 cells with alpha).

## Tire tracks

**Tools ▸ Crowds ▸ Level Tools ▸ Apply Tire Tracks** (`TireTracks`): flat strips along curves, one mesh and one draw call
per level (per `FloorSector` on Infinite Scroll and Night Street, which share the meshes). The curves are a table in the
code; kinds: `Car`, `Truck` (wider), `Dirt` (brown, for gravel and mud). Texture `Tire_Tracks.png` = 4 treads from
`REFs/Textures/tire_prints_ref.png` (`make_level_textures.py tire_tracks`). Shader `Crowds/Tire Tracks`: unlit, transparent,
fog through the material's `_FogDensity` (one material per density). Height 0.062 m over the floor, above the ground
paint; visual only, ignored by the navmesh. Levels: Infinite Scroll, Night Street, Tunnel, Trailer park, Cul-de-sac,
Backyards, Main Street, Curfew, Dinery. The builders of these levels call `TireTracks.Apply(prefabPath)` as the last
step, because a rebuild drops the child. After moving cars or roads, check that the curves still fit.

## Per level

| Level | Floor | Broken-tile room (`ToxicRooms`) | Void |
|---|---|---|---|
| Tutorial | white tiles | toxic lane x[−76.6, −65.4] (the lane blocks too) | on |
| Key | white tiles | P2, the hall with the 6 hatches | on |
| Mall | store tiles | — | on |
| Cold Storage | white tiles (P6 is covered by the asphalt paint) | P4 service corridor | on |
| Dinery | asphalt (material only) | — | off |

- **Floor split.** The `FloorMesh` asset is rewritten in place. The skirts are kept. The top quads are cut by the
  toxic rects into submesh 0 (base floor) and submesh 1 (`Surface_TileBroken`). The geometry is the same, so the
  navmesh is unaffected.
- **Walls.** A renderer with `Level_Wall` whose footprint lies at least 75 % inside a toxic room (expanded by 0.5 m)
  gets `Surface_TileBroken`. Caps stay concrete. Long walls shared with other rooms stay concrete, and so does any
  wall with a face onto a regular platform (probe 0.3 m beyond each long face): the cross walls between a toxic room
  and its neighbour, e.g. Cold Storage P3|P4 beside the key gate. Walls of different materials must not overlap
  coplanar (flicker): the Cold Storage long walls end 1 cm inside the cross walls instead of running through them.
- To add a room or level, edit `LevelSurfaces.Levels`.

## Void: hiding what lies outside the platforms

On closed levels the camera used to see past the outer walls: cut wall ends, floor skirts and the grey background.

- **Mask.** `BakeMask` writes `Assets/_Prefabs/Levels/Meshes/<Level>_VoidMask.asset`, an R8 texture at 2 texels/m
  that reaches 6 m past the floor rects. A texel is 1 within 0.55 m of a platform, which covers the 0.8 m walls on
  the boundary lines, then fades smoothly to 0 over 1.8 m.
- **Runtime.** A `LevelVoidMask` component on the level root sets the globals in `OnEnable` and clears the strength
  in `OnDisable`:
  - `_CrowdsVoidMask`;
  - `_CrowdsVoidRect` (XZ min, 1/size);
  - `_CrowdsVoidColor` (rgb in linear space, a = strength).

  In the see-through ForwardLit pass, `CrowdsApplyVoid` lerps the final colour toward the void colour by
  `1 − mask`. It gets the world position from depth, like the see-through clip does.
  **Outward faces.** The outer sides of the boundary walls stand inside the mask's wall margin, so a side face
  (|normal.xz| > 0.7) also samples the mask 1 m in front of itself (`CROWDS_VOID_FACE_PROBE`). If that point is already
  fading out (mask ≤ 0.8 → fully void, ≥ 0.95 → fully visible), the face gets the plain void colour: no light and no
  reflections. Inner faces probe into the platform (mask 1) and stay lit. Wall tops and floors are not affected.
- **Background.** `VoidPlane` is a child of the level root: a large unlit plane in the same colour (`Level_Void.mat`),
  0.6 m below the floor (under the skirts). It has no collider, has `NavMeshModifier.ignoreFromBuild` set and casts
  no shadows.
- **Cost.** With the void off (menus, open levels), the cost is one uniform branch. With it on, it is one bilinear
  sample plus a world-from-depth reconstruction per lit level pixel. There are no extra passes or objects, apart
  from the plane.
- **What it doesn't cover.** Characters, mobs, VFX and decals use other shaders and are not darkened. Mobs walking
  out of a dark doorway is intended. Edit mode is not darkened either (no `ExecuteAlways`), so levels stay editable.
