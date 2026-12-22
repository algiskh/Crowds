# Blob shadows for mobs

Mobs no longer cast real shadows. Each mob gets a soft dark disc on the ground under it instead. This applies on every level and in the main menu backdrop. The player, props, vehicles and houses still cast real shadows.

The point is performance. Each skinned or VAT mob body used to be drawn again into the shadow map, in both cascades, and VAT mobs outside the screen were also not culled so their shadows could reach into the frame. Now every blob on screen is drawn in a single instanced call.

## Parts

| | |
|---|---|
| `Assets/Resources/BlobShadow.shader` | "Crowds/Blob Shadow": URP, transparent (queue Transparent−100), ZWrite off, GPU-instanced, black with a radial falloff. Properties `_Opacity` (0.55) and `_Softness` (0.65). Fades with fog **by itself**: exp² from the global `_BlobFogDensity` (no `multi_compile_fog` / `MixFogColor` — on the Moto G31 that URP fog term came out ≈ 0 for these code-drawn quads, even with fog off, and the shadows were invisible on the device; see `Docs/MobilePerf.md`). |
| `Assets/Resources/BlobShadowMaterial.mat` | The material, instancing on: with Graphics ▸ Instancing Variants = Strip Unused a build keeps a shader's instancing variant only for material assets that enable it. |
| `Assets/_Scripts/BlobShadows.cs` | Static helper. It copies the material asset and builds a unit XZ quad; `Draw` sets `_BlobFogDensity` from `RenderSettings` (fog on → `fogDensity`, else 0). `Add(list, feet, radius)` queues one blob, `Draw(list, layer)` draws them with `Graphics.RenderMeshInstanced` in batches of 1023. `RadiusFor(prefab)` returns the `NavMeshAgent` radius × scale × 1.25, clamped to 0.4…1.6 (≈0.63 m for a regular mob, ≈1.25 m for a Fatman). `DisableRealShadows(go)` turns casting off on every renderer under `go`. |
| `ECS/BlobShadowSystem.cs` | One blob per active `MobComponent`, both skinned and VAT, at `transform.position`. Mobs outside the camera frustum are skipped (margin 1.5 m), and so are mobs wading deeper than 5 cm. Registered right after `CrowdRenderSystem`. |
| `MobSpawnSystem.SetupNewInstance` | Calls `BlobShadows.DisableRealShadows(mob)` on every new instance and on the pool prewarm, after the helmet is attached, so body, weapon and helmet all stop casting. |
| `CrowdRenderSystem` | VAT draws use `ShadowCastingMode.Off`. The frustum-cull margin went from 3.5 m to 1.5 m, because there is no longer a shadow that could reach into the view. |
| `MenuBackdrop` | VAT walkers draw without shadows. `DisableMobShadows` turns casting off on the skinned walkers and the posers, and `DrawBlobShadows` puts a blob under each walker and poser every frame. VAT radius = lane `Width`/2 × scale; skinned walkers use 0.62 m, posers (Fatmen) 1.2 m. |
| `ConvoyTraffic` | The army column and its infantry on Level_Convoy: `LateUpdate` queues a disc per soldier and an oval per vehicle (`Add(list, ground, rotation, size)`), also while paused. |

## Tuning

- **Opacity and softness:** the defaults of the shader properties.
- **Height above the feet:** `BlobShadows.Lift` (0.1 m). It must stay above the street layers (curbs and islands are up to 9 cm) and below the ankles.
- **Size:** `RadiusFor` for gameplay; the constants in `MenuBackdrop` for the menu.

## Not verified yet

The blobs haven't been built or seen in Play Mode yet. Check:
- how they look on ramps and stairs (the disc is flat);
- how they look under mobs lying dead;
- the frame time on the night level against the previous `[Hitch]` log.
