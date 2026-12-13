# Pixel minimap

A small pixel-art map in the top-left corner on finite levels, above the health strip. The level layout is baked
offline. At runtime it shows the player, mobs (red dots), loot and keys (yellow), and closed gates.

## Cost

- **Runtime:** two point-filtered `RawImage`s (the baked map, a dots texture) plus a few one-colour `Image` squares,
  on its own canvas with `RectMask2D`. That is about 1–2 draw calls. No camera and no render texture. `RectTransform`s
  are only written when a value changes: the player moves to another texel, the facing changes, or a gate or key
  changes. The dots texture is 80×80 (the view plus an 8-texel margin), redrawn 15 times a second: one pass over the
  live mobs and the floor loot, then a 25 KB upload.
- **Memory:** one RGBA32 texture per level, up to 264×46 (Cold Storage), so tens of KB.
- **Load:** nothing. The map is part of the level prefab.

## Bake — Tools ▸ Crowds ▸ Level Tools ▸ Bake Minimaps

`MinimapBaker` (Editor) handles every prefab in `Assets/_Prefabs/Levels/` whose `LevelConfig.SectorMode` is `Sliding`.
Infinite Scroll levels (`Level_01`, `Level_S_NightScroll`) are skipped: there is no fixed layout to draw.

1. **Navmesh from the prefab.** The prefab is loaded with `LoadPrefabContents`, and sectors that are switched off are
   turned on for the bake. A navmesh is built with the gameplay `NavMeshSurface` rules: render meshes on layers
   0/1/2/4/5, the nearest `NavMeshModifier` (ignore / area override), objects with a `NavMeshAgent` or
   `NavMeshObstacle` skipped, agent type 0, min region 2. The sources are collected by hand:
   `NavMeshBuilder.CollectSources` returns nothing in a prefab-contents preview scene.
   `LevelGate`, `Breakable`, `LevelKeyPickup`, `TutorialArrow`, `MapLoot` and `Loot` are left out. As a result, gates
   read as open passages and crates don't punch holes.
2. **Raster.** `NavMesh.CalculateTriangulation` is drawn into a 1 m/texel grid with 4×4 samples, and a texel needs 2
   samples to count. MobOnly triangles (mob tunnels and vestibules) don't count. Only triangles inside the build bounds
   are used, so another navmesh that happens to be open in the Editor doesn't leak in.
3. **Reachable floor only.** A flood fill runs from `LevelRoot.PlayerStart` (8-neighbour, height step ≤ 1.5 m).
   Wall tops, roofs and closed rooms such as the diner interior drop out.
4. **Solid obstacles.** Carving `NavMeshObstacle`s other than gates and breakables are cut out: street vehicles,
   fridges, props.
5. **Paint.** Floor is a dark violet two-tone checker (`#2A2148` / `#2F2550`). Every other texel touching the floor
   becomes a one-texel neon cyan outline (`#3FE0D0`). The rest is transparent. The result is written to
   `Assets/_Prefabs/Levels/Minimaps/<Level>_Minimap.asset` (RGBA32, point filter, clamp).
6. **Component.** A `LevelMinimap` is added to the level root (or updated) with the texture, the root-local XZ origin
   of texel (0, 0) and the metres per texel. Then the prefab is saved.

`LevelRenderOptimizer.Optimize(path)` re-bakes the map, so builders that call it get the map back after a rebuild:
Tutorial, Tutorial 2, Key, Hockey, Baseball, Mall, Cold Storage and Dinery. `SuburbLevelsBuilder` (Cul-de-sac, Backyards) calls
the bake itself. **After editing a level by hand, run Bake Minimaps again**; **Bake Missing Minimaps** touches only the finite
levels that have no map.

## Runtime

| Piece | Role |
|---|---|
| `LevelMinimap` (level root) | Holds the baked data. `WorldToTexel` and `WorldYaw` work in the root's local frame, so the instance may sit anywhere. |
| `ECS.MinimapSystem` (after `UILogSystem`) | Finds `LevelMinimap` once. With no map it does nothing more. Each frame it feeds the view: the player texel, the facing snapped to 8 directions, the map turn (camera forward snapped to 90°), the keys (`MissionComponent.Keys` while `IsAvailable`) and the gates (`MissionComponent.Gates`: footprint = the carving obstacle box in texels, cached). Every 1/15 s (unscaled) it redraws the dots: live mobs (`MobComponent` + `HealthComponent` > 0, active), then loot (`LootComponent` + `DisposableComponent` not disposed), so loot wins over a crowd. The map is hidden during the fail sequence. The dots texture is freed in `Destroy`. |
| `MinimapView` (runtime UI) | Own canvas: sorting order 440, `pixelPerfect`, the HUD's scaler (1920×1080, match width). `NeonUi` glass panel, 192 px map + 6 px rim, at (50, −50) in the top-left corner. Content scrolls so the player texel is centred, inside a rotator that turns in 90° steps. On create it pushes the scene's `HudTopLeft` column down by the panel height + 12 px. |

Markers are one-colour squares on the texel grid, at 3 UI px per texel:

- **Player:** pink 3×3, plus a pale facing pixel two texels ahead.
- **Mob:** red one-texel dot (`#FF3B3B`).
- **Loot** (any pickup on the floor, map loot included): yellow one-texel dot (`NeonPalette.Ammo`).
- **Key:** yellow 3×3 that blinks (unscaled time). When out of view it is pinned to the panel edge in its direction.
- **Closed gate:** a cyan bar, like a wall. A gate waiting for a key is a yellow bar, the key's colour. An open gate is
  not drawn, and the baked gap shows the passage.

## HUD column — Tools ▸ Crowds ▸ Neon UI ▸ 5. HUD Layout (SampleScene)

`HudLayoutBuilder` is a one-off scene step: it runs after "4. Restyle HUD", and is skipped once `TopLeftHud` exists.
It moves the top-left HUD into a `HudTopLeft` column at (50, −50). On levels with a map, `MinimapView` pushes that
column down below the map (`PushDown` is absolute, so it can't add up; the scene reloads on restart anyway).

| Item | Layout |
|---|---|
| Health strip (`HealthPanel`, 300×56, `PlayerStats`) | A heart icon (`PlayerStats._heart`) and a horizontal bar `HeartBar` (`ValueBar`, MPImage track + horizontal filled fill). The heart is pink, and red while HP ≤ `_lowHealth` (0.3 of max); it is recoloured only when the state flips. The bar is pink, red at ≤ 30 % (fixed gradient). |
| Timer pill (`DifficultyTimerView`, 236×56, right of the strip) | A cyan ring (MPImage circle with a stroke, radial fill = `_image`) over a dim ring, the time (Numbers 22) and the level (TextStrong 13, muted). `Hide`/`Show` now switch the whole object (a stage without a timer hides the pill, level included). |
| Bonus row (`BonusRow`, `HudBonusRow`, under the timer) | Speed / shield / rage as separate 64×64 glass popups. The old icon bar (track + filled icon) sits inside as `Icon`, with a `Seconds` caption. The `ValueBar` moved to the popup root, so the whole popup hides when the bonus ends, and the `HorizontalLayoutGroup` lines up the active ones from the left. It sits at −66 under the timer and slides to 0 (the strip's line) while the timer pill is hidden. A newly shown popup pops in (scale 0.6 → 1.1 → 1, 0.25 s). |
| Kills pill, UI log | Below the strip (−66, then −120). |

"4. Restyle HUD" finds the panels anywhere under the Canvas and leaves the bars inside the column alone. Re-running it
after step 5 restyles the timer labels back to auto-size, so run 5 last.

## Tuning

- Size and position: `MinimapView.ViewSize`, `Position`, `PixelsPerTexel` (3 → a 64 m view).
- Colours: `MinimapBaker.FloorA/FloorB/Wall` for the baked texture; `MinimapView.*Color` for the markers
  (`NeonPalette`).
- Resolution: `MinimapBaker.MetresPerTexel`, then re-bake. 1 m keeps 3 m aisles (Mall) readable.

## Not done (ideas)

- A settings toggle (`GameSettings`, Gameplay tab).
- Mob dots by type (Gunner / Fatman), dots for breakables.
- Infinite Scroll: a radar-only mode, or a per-sector map that scrolls with the recycled sectors.
- Objective zones (`LevelZone`), the exit, ammo on the floor.
- A tap to open a large map on pause.
