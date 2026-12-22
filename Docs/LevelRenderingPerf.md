# Level rendering and runtime performance pass (28.11.2026)

Found by reading code and assets. Not measured in the Profiler yet: check with `HitchMonitor` and the Frame Debugger
(see `Docs/HitchMonitor.md`).

## Level prefabs — Tools ▸ Crowds ▸ Level Tools ▸ Optimize Level Rendering

`Assets/_Scripts/Editor/Levels/LevelRenderOptimizer.cs`. Levels are `Instantiate`d at runtime, so Unity's static
batching never applies. The builders produced hundreds of small primitives, almost all of them casting shadows. For
example, Tutorial had 304 renderers: 66 `Cage`, 53 `CentreDash` floor dashes, 48 `GateStripe`. Hockey had 495 (board
panels, rails, kicks).

The tool runs over Tutorial, Key, Hockey, Baseball, Mall, Cold Storage and Dinery
(`LevelRenderOptimizer.LevelPaths`). Running it again does no harm. The builders call it after a rebuild: directly
for Hockey, Baseball and Dinery, and through `LevelSurfaces.ApplyLevel` for the rest.

1. **Shadows off on flat or tiny renderers.**
   - Flat: bounds height under 8 cm (paint, dashes, stripes).
   - Tiny: largest size under 25 cm.

   Seen from the top-down camera, these cast no shadow you could notice.
2. **Static merge.** A renderer counts as static only if all of these hold:
   - it and its ancestors (below the level root) carry nothing but `Transform`, `MeshFilter`, `MeshRenderer` or
     `NavMeshModifier`;
   - no component in the prefab references it;
   - it has no tag;
   - it is not part of a nested prefab instance.

   Static renderers are merged into one mesh per **16 m cell × material × render settings**. The render settings in
   the key are:
   - shadow mode and receive shadows;
   - rendering layers (decals);
   - layer;
   - the NavMeshModifier ignore / area settings;
   - a **tall/low** flag. The see-through shader reads `unity_RendererBounds` to decide whether an occluder is tall
     enough to cut, so tall and low pieces must stay in separate renderers.

   The source GameObjects stay where they were, without their MeshFilter and MeshRenderer. The merged renderers go
   under `StaticMerged`, and their meshes into `Assets/_Prefabs/Levels/Meshes/<Level>_StaticMerged.asset`. A group
   with one renderer is left alone, except a lone cube whose ordered texture repeats along it (`OrderSurfaces.NeedsOwnMesh`):
   it gets a baked mesh, because the shared cube would show one stretched picture (the 18 m rink boards). The 16 m cells keep frustum culling useful.

## Runtime

| Change | Where | Why |
|---|---|---|
| Physics doesn't simulate: `Physics.simulationMode = Script` plus one `Physics.SyncTransforms()` per frame | `PhysicsSyncSystem` (before `BulletOverlapSystem`) | There are no Rigidbodies and no trigger/collision callbacks. PhysX used to step at 50 Hz and re-sync every moved mob collider on each step. Queries now also see this frame's positions. The previous mode is restored on destroy. |
| Shadows: 4 cascades → 2 (split 0.3), 50 m → 40 m, soft High → Medium | `Settings/PC_RPAsset.asset` | The camera is about 15 m from the player at FOV 60. Every caster, the VAT crowd included, was drawn once per cascade. |
| VAT crowd frustum culling (sphere at 0.9 m height, 3.5 m margin for shadows); animation time keeps running | `CrowdRenderSystem` | `DrawMeshInstanced` has no per-instance culling. Waves walk in from off screen (the spawn ring). |
| Path search budget: 24 per frame, round-robin | `MobPathfindingSystem` | Forced repaths (EnterChase, a breakable destroyed, a gate) all landed in one frame. |
| `BulletBlocker`: world→local matrix + world AABB cached per frame, AABB reject before the slab test | `BulletBlocker.Intersects` | Every bullet × every blocker (Dinery 64, Mall 57, Cold Storage 52) cost 2 `InverseTransformPoint` calls. |
| `ModifierZone`: per-frame world→local matrix (`ToLocal`) + XZ bounding-circle reject (`MayContain`, `LocalReach` per shape) | `ModifierZone` + `Hedge`/`IceRink`/`OilSlick`/`SewerHatch`/`ShallowWater`, `ModifierZoneSystem`, `WadeSystem` | Every frame tests (player + mobs) × zones. Infinite Scroll piles up hedges, hatches and blood pools. `BloodPoolZone` was already a cheap circle test. |
| Effect burst cap: free-standing effects of one id within 0.6 m in a frame merge into one; at most 10 per id per frame | `EffectsSystem` | A shotgun or MG volley into a crowd spawned and activated a particle system per pellet. |
| `.mesh` → `.sharedMesh` | `Utils/Extensions.IsWithinXZBoundsFromMeshes` | It cloned the floor meshes (a leak, and it broke batching). |
| No per-frame logs | `Modifier.TryIterate` (every DoT tick), `FragsCondition.Iterate` (every frame) | Each call allocated a string and captured a stack trace, in builds too. |
| UI writes only on change | `ValueBar` (fill/colour/SetActive/text), `PlayerStats.SetBonus` (cached second strings), `DifficultyTimerView` (formats once per second) | Writing the same value to an Image or text still dirties the canvas and rebuilds it every frame. |

## Still open (see `Docs/KnownIssues.md`)

- `NavMeshAgent` on mobs.
- Collider→entity maps rebuilt every frame.
- `PlayClipAtPoint`.
- `LookAtCameraSystem`: move the billboard into the shader.
- IL2CPP.
- GPU Resident Drawer.

## Mobile renderer: decals in DBuffer, not Screen Space (03.12.2026)

`Mobile_Renderer` ▸ DecalRendererFeature: technique **DBuffer**, surface data **Albedo** (the blood/scorch decals use
the default URP Decal graph with no normal map). With *Automatic* URP picks Screen Space on any mobile target (the
editor included when Android is the active build target). Screen Space decals paint over the finished colour wherever
the depth falls inside the projector box. `CrowdVat` writes no rendering layers, so decal layers can't filter VAT mobs
out, and a mob walking through a stain got it smeared up its legs in vertical streaks. In DBuffer only shaders that
read the DBuffer (Lit / Lit See-Through on decal layer 4) receive decals, as on PC. Blob shadows were also missing
under the Screen Space setup: check them after any change to the mobile decal technique.
