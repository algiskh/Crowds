# Graphics quality (Низкое / Среднее / Высокое)

`GraphicsQuality` (static, `Assets/_Scripts/GraphicsQuality.cs`) says what each level means; the player's choice is
`GameSettings.Graphics` (PlayerPrefs `settings.graphics.quality.v1`), picked on **Настройки ▸ Графика ▸ Качество**
(`SettingsMenu.BuildCameraTab`, main menu only). A match reads it while it loads, so a change works from the next level.

| | Low | Medium | High |
|---|---|---|---|
| Blood stains | flat quads, one mesh (`FlatDecals`) | projectors | projectors |
| URP decal pass on the game camera (phones) | no | yes | yes |
| Stain budget (`DecalsConfigHolder`) | 150, lifetime ×0.35 | 150, ×0.35 | 400, ×1 |
| Point/spot light range (`NightLighting` levels) | ×0.4 at most | phone: the level's `_mobileLightRangeScale`; PC: ×1 | ×1 |
| Frame cap | 30 | 60 | 60 |
| Render scale, phone (pipeline asset: 0.8) | 0.7 | 0.8 | 1.0 |
| Render scale, PC | 0.75 | 1.0 | 1.0 |
| Post on the game camera | no | no | yes |

Textures and shadows aren't in the table on purpose: smaller mips gained nothing on the Moto G31, shadows little
(`Docs/MobilePerf.md`).

**Default** (`Detect`, until the player picks): PC = High. Phone = Low on a weak GPU (`IsWeak`: PowerVR Rogue, Mali-T/4xx,
G31/G51/G52/G57/G71/G72, Adreno below 620), otherwise Medium. High is never automatic on a phone: no strong phone was
measured yet. In the Editor the render scale isn't touched (it would change the pipeline asset on disk).

## Flat stains (`FlatDecals` + `Resources/FlatDecal.shader`)

- `Decal.Show(flat)` puts the decal into the batch of its material and disables its `DecalProjector`. The component keeps
  the size, atlas cell and fade, so `DecalSystem`, `BloodPoolSystem` (sucking stains in) and the Infinite Scroll sector
  carry-over work on it unchanged.
- One mesh and one draw call per decal material. `LateUpdate` rewrites only stains that moved or faded.
- Floor height: `FootstepSurfaceMap` (the baked visible surface), else the navmesh; no floor = no stain. **Re-bake footstep
  surfaces after changing level geometry**, or stains hang at the old height.
- Differences from projectors: lies at one height (doesn't climb curbs and walls), lit by ambient + sun only, receives no
  shadows (a little brighter in shade).
- Blood pools are flat too (`FlatDecals.CreateQuad`, a quad of their own with the pool's texture), so on Low a match has
  no projector at all.

## No decal pass on Low

The URP decal feature (DBuffer) draws the whole scene once more (depth + normals) and into extra full-screen targets, even
with no decal in sight. On Low the game camera switches to the second renderer of `Mobile_RPAsset`,
`Mobile_Renderer_NoDecals` (`GraphicsQuality.SetDecalPass`, from `EntryPoint`); the menu keeps the first one. **Keep the
two renderers the same apart from the decal feature.** Two traps, which were the old "black floors without decals":

- the pass switches the global keyword `_DBUFFER_MRT1` on and never off: `SetDecalPass` clears it;
- if every renderer of the pipeline has decals, the build strips the shader variants without them. That's why this is a
  second renderer and not `SetActive(false)`.

## Measuring

`quality=low|medium|high` in a bench preset sets the level for one run without saving it; `flatblood=0|1` is a live key.
Preset: `Tools/Android/bench/winter_fight.txt`. Results: `Docs/MobilePerf.md` ▸ Quality levels.
