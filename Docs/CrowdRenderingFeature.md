# Crowd Rendering (VAT) — Reference

Converts a regular rigged FBX mob (SkinnedMeshRenderer + Animator/Mecanim) into a **GPU-instanced
Vertex Animation Texture (VAT)** so a whole crowd of one mob type draws in ~1 draw call with **zero CPU
skinning and no Animator**. The animation is baked into a texture offline; at runtime a vertex shader
reads the pose from that texture and `Graphics.DrawMeshInstanced` draws every instance at once. This
doc is the source of truth so the code doesn't need re-exploring.

It is **opt-in per mob config and fully hybrid**: a mob uses VAT only if its `MobConfig` has a
`CrowdLibrary` assigned; every other mob keeps the classic skinned path unchanged. Movement, collision,
navmesh, health bars, death and pooling are untouched — only the *visual* layer is replaced.

## Model

| Thing | Where |
|---|---|
| `CrowdAnimationLibrary` | `Animation/Crowd/CrowdAnimationLibrary.cs` — baked asset: render mesh + position/normal maps + material + per-`AnimationType` clip table (`CrowdClip`). `GetFrame(clip, normTime)` → frame slot; `TryGetClip(type)`. |
| `CrowdClip` (struct) | same file — one baked clip: `Type`, `StartFrame`, `FrameCount`, `Loop` |
| `CrowdVat` shader | `Shader/CrowdVat.shader` — URP instanced; ForwardLit + ShadowCaster. Vertex stage reads the pose from `_PositionMap`. |
| `VatBakerWindow` | `_Scripts/Editor/CrowdVat/VatBakerWindow.cs` — the baker (**Tools ▸ Crowds ▸ Content ▸ VAT Baker**) |
| `CrowdInstanceComponent` | `ECS/Components.cs` — marks a VAT mob: `Library`, `CurrentClip`, `ClipTime`, `Initialized`, `Tint` (per-config `_InstColor`) |
| `CrowdRenderSystem` | `ECS/CrowdRenderSystem.cs` — batches VAT mobs per library, advances clips, issues `DrawMeshInstanced` |
| `MobConfig.CrowdLibrary` | `SO/MobConfig.cs` — optional `CrowdAnimationLibrary`; null ⇒ classic skinned path |
| `AnimationType` / `AnimationTypes` | `Animation/AnimationType.cs` — `TryFromStateName()` maps an Animator state name → `AnimationType` for the baker |
| `CrowdRenderTester` | `Animation/Crowd/CrowdRenderTester.cs` — standalone dev tool: draws a grid of instances to validate a bake without the game |
| baked assets | `_Data/Crowd/<Mob>/` — `<Mob>_VAT_Pos`, `<Mob>_VAT_Nrm`, `<Mob>_VAT_Mesh`, `<Mob>_VAT_Mat`, `<Mob>_CrowdLibrary` |

## VAT texture layout

The bake stores, per animation frame, every vertex's object-space position (and normal) as a texel.
Because a mob can have far more vertices than the 16384 GPU texture-width limit, the data is a **flat
`frame*vertexCount + vertexId` array wrapped into a fixed-width texture** (default width 8192):

```
texel index = frame * vertexCount + vertexId
   x = index % VatWidth      y = index / VatWidth      (point-sampled, clamp, RGBAHalf, linear)
```

- The render mesh carries the **raw vertex index in `uv2.x`**; the shader adds `frame*vertexCount`.
- Per-instance the shader gets `_Frame` (the current frame slot); the material carries
  `_VatWidth/_VatHeight/_VatVertexCount`. `CrowdRenderSystem` also pushes those three via the
  `MaterialPropertyBlock` each draw, so a stale/misserialized material can't silently break it (a 0
  there ⇒ `fmod(x,0)` = NaN ⇒ nothing renders).
- Positions/normals are baked in the **prefab-root local space** (the transform the runtime draws at),
  so the VAT mesh lines up with the mob's collider, health bar and the ground.

## Runtime flow

```
MobSpawnSystem.CreateMob (mobConfig.CrowdLibrary != null)
   │  add CrowdInstanceComponent { Library, CurrentClip=Run }
   │  DisableSkinnedView(mob)  → SkinnedMeshRenderer.enabled=false, Animator.enabled=false
   ▼
per frame:
   MoveSystem            moves/rotates the mob root transform (unchanged)
   AnimationSystem       SKIPS entities with CrowdInstanceComponent
   CrowdRenderSystem     requested = AnimationStateComponent.Requested (else Run)
                         if clip changed → reset ClipTime; else ClipTime += dt
                         frame = library.GetFrame(clip, ClipTime / clipDuration)
                         batch mob.transform.localToWorldMatrix + frame per library
                         DrawMeshInstanced(mesh, mat, matrices, count, mpb)   // ≤1023 per call
   ▼
DamageSystem (death)  → pool push + SetActive(false) + world.DelEntity
                         (entity gone ⇒ instance drops out of the crowd draw automatically)
```

`CrowdRenderSystem` is registered right after `AnimationSystem` in `EntryPoint.RegisterSystems()`, so
transforms are current for the frame. Order matters: it must run after movement.

## One-click model pipeline (new/replaced FBX)

For a new or replaced rigged (Mixamo) model, use a **`MobModelSetupPreset`** asset
(`Assets/_Data/Crowd/Setup/<Prefab>_ModelSetup.asset`, create via *Create ▸ Crowds ▸ Mob Model Setup Preset*)
and press **Run Setup**.
`MobModelPipeline` (`_Scripts/Editor/CrowdVat/`) then does everything below in one go, idempotently:

1. textures: Normal → NormalMap; URP Lit material (BaseColor + Normal) next to the model, remapped onto every
   material of the FBX (embedded texture paths from exporters usually don't resolve);
2. Generic import; one clip per `Clips[]` entry named `<Visual>_<state>` with its loop flag; if the hips
   travel on XZ (Mixamo "In Place" off) an in-place copy `<Visual>_<state>_InPlace.anim` is written;
3. `Assets/_Animations/Mob/<Visual>.controller` with the states (names = `AnimationType` names);
4. prefab: old visual removed (incl. a missing nested prefab after the FBX was deleted), new one scaled to the
   old visual's height (or `TargetHeight` / `HeightReference`), Animator + `SimpleAnimator`, `Mob._animator`;
5. `VatBakerWindow.Bake(prefab)` (static, also used by the window) and `CrowdLibrary` on every `Configs[]` entry.

Extras for non-crowd / armed mobs: `BakeVat` off (skinned only); `RemoveObjects` (delete placeholder children)
and `HideRenderers` (keep e.g. a collider capsule, hide its mesh); one FBX may back several states (imported once —
useful as a placeholder clip); **weapon**: `WeaponPrefab` (`MobWeapon`) is instantiated under `WeaponBone`
(default `mixamorig:RightHand`), sized to `WeaponScale` in world units, aligned so the barrel points along the
character's forward in frame 0 of `WeaponAlignState` (default `aim`), and assigned to `Mob._weapon`. A weapon already
in the prefab keeps its hand-tuned local pose on re-runs. Example: `Gunner_ModelSetup`.

Per-clip fixes (written to `<Visual>_<state>_Fixed.anim`, after the in-place step): **`GroundFeet`** re-bakes the hips
position every frame so the lowest point of the skinned mesh (bones if there's no skin) stays at its bind-pose height —
soles on the floor, never through it (for takes that float/sink — e.g. Mixamo "Falling From Losing Balance" as Slow's
`skid` floated ~1.1 m, "Teeter" as Fatman's `skid` ~0.6 m); **`FlattenFeet`** (with GroundFeet) first rotates a planted
foot (its skin near the frame's lowest point, weight fading out as it lifts) so the sole is level as in the bind pose and
re-bakes the foot rotation curves; **`LoopBlendFrames`** (looping clips) appends N eased in-between frames (quaternion
slerp for rotations) from the last pose to the first plus a closing frame equal to the first, removing the snap at the
loop seam (clip grows by N+1 frames). Examples: `Mob_ModelSetup` (Slow), `Fatman_ModelSetup`.

Preset extras: **`MaterialOverride`** — the visual's renderers in this prefab use the given material instead of the
generated one (a tinted variant for a stronger mob sharing the FBX, e.g. `FatmanStrong_ModelSetup` →
`FatmanZombieStrongMaterial`; the VAT bake takes its colour from it; keep `MaterialName` the same in both presets so the
FBX remap agrees). **`VatSkipStates`** — states kept in the skinned controller but not baked (long cutscene-only clips:
Fatman's `victory`, `charge`); a VAT mob requesting a missing state isn't drawn, so only skip states gameplay never requests.
`AnimationType` gained `Victory` and `Charge` (appended; Victory loops in VAT).

Batchmode (Editor closed): `Unity.exe -batchmode -projectPath <proj> -executeMethod
Crowds.EditorTools.MobModelPipeline.RunFromCommandLine -mobPreset Assets/_Data/Crowd/Setup/<X>.asset -quit`.

A preset reference whose fileID doesn't resolve (hand-written YAML; an FBX root's fileID differs per file) is
recovered by the guid in the preset's YAML (`Recovered reference …` in the log) and saved back.

**Reference check:** the preset's *Reference check* section (`ReferenceImage` — e.g. a Figma frame export in
`Assets/REFs/`, `ReferenceView` Front/Back/Left/Right, `ReferenceMode` Overlay/SideBySide, opacity/scale/offset/flip)
+ **Show Reference** / **Hide Reference** → `MobReferenceOverlay` opens the prefab in Prefab Mode, sets an
orthographic Scene camera from that side and lays the picture over the model as a `DontSave` sprite (never saved
into the prefab): margins trimmed by alpha or the corner colour, drawn character scaled to the visual's height and
stood on its feet. Inspector changes update it live. Logs with `[MobRef]`.

All steps log with `[MobModel]` (verts/tris, scale, clip bindings, drift). Example: `FastMob_ModelSetup`
(ZombieFemale 5k). A project skill `mob-model` (`.claude/skills/`) describes the agent-side workflow.

**`LegsFromState`** composes a clip: the upper body (above `mixamorig:Spine`) from the entry's FBX, the legs and hips from an
earlier state of the list, length = whole cycles of that state (`<Visual>_<state>_Composed.anim`). Used for `run_attack` = the
attack over the run.

With the Editor open, presets run without the inspector: **Tools ▸ Crowds ▸ Content ▸ Run Mob Presets (Job File)** reads
`Temp/AgentBridge/mobpresets.txt` (one preset path per line). Poses of a state: job line `anim|<mob prefab>|<state>` of
**Render Prefab Previews** (twelve frames from the side).

## Arm swings of contact mobs (`MobSwingSystem`)

Slow / SlowStrong and Fast swing their arms. A mob takes part when its VAT library has both `Attack` and `RunAttack`, and it has no
melee / ranged / tick component. On the run: `RunAttack` starts about 0.6 s before the target is in reach, on a border of the run
cycle, then pauses 0.4–1.4 s. Standing in contact: `Attack`, over and over. Changing speed mid-swing switches the clip at the same
share of the swing. Mobs stuck behind the front row keep running in place. Targets: the player, `ZombieTargetComponent`.
**Visual only**: the damage is still `CollisionSystem`'s (by distance, every 0.5 s), so it is not tied to the blow's frame.
Helper for optional clips: `MobClips.Has`. Not covered (other rigs, no clips): SlowRotten, SlowSoldier, toxic mobs.

## How to convert a mob to VAT

1. **Bake.** Open **Tools ▸ Crowds ▸ Content ▸ VAT Baker**. Assign the mob **prefab** (the one that gets spawned,
   e.g. `Mob.prefab` — *not* the raw FBX; the bake is stored in that prefab's root space). Set FPS
   (30 is fine), Bake Normals on, leave Texture Width 8192. Click **Bake**. Assets land in
   `_Data/Crowd/<prefab>/`.
   - The baker enumerates the Animator **controller states**, maps each state name to an `AnimationType`
     (`idle/walk/run/attack/die/throw/throw_cooldown`), and bakes each distinct clip once. States that
     reuse a clip share its rows.
2. **(Optional) Validate** with `CrowdRenderTester`: put it on an empty GameObject, assign the
   `<Mob>_CrowdLibrary`, pick a clip, Play — you should see a grid of animated instances.
3. **Wire it in.** Assign `<Mob>_CrowdLibrary` to the mob's `MobConfig.CrowdLibrary` field (e.g.
   `Slow.asset`). Play — that mob type now renders via VAT; its Animator + SkinnedMeshRenderer are
   switched off at spawn.

## Constraints & gotchas

- **Vertex count = GPU cost.** VAT removes CPU skinning and collapses draw calls, but the vertex shader
  still processes `instances × vertexCount` verts. The big crowd win comes from baking a **decimated
  low-poly** skinned mesh (a few thousand verts). The baker reads whatever SkinnedMeshRenderer the
  prefab has, so decimation is content-side — **no code change**: point it at a low-poly prefab, re-bake,
  reassign.
- **Bake from the spawned prefab**, not the FBX, or the mesh won't align with the runtime root
  (scale/rotation/offset drift → floating or mis-sized mob).
- **Two Animators.** A prefab that nests an FBX can have a controller-less Animator; the baker picks the
  Animator that actually has a controller (searching inactive children too).
- **No live bone sockets.** A VAT mob can't expose a runtime bone (e.g. a grenade throw origin, a held
  weapon). Such mobs stay on the classic path — the hybrid is intentional. `Grenadier` is a current
  example that should NOT get a `CrowdLibrary`.
- **No cross-fade.** Clip changes are a hard cut, not a Mecanim blend. Fine for run→attack→die.
- **One-shot clips** (attack/die/throw) clamp on the last frame; looping clips (idle/walk/run) wrap.
- **Unbaked states** (preset `VatSkipStates`, e.g. `die`/`walk`/`victory` that gameplay never plays on a VAT mob —
  they only cost texture memory) fall back to the `run` clip in `CrowdRenderSystem` instead of hiding the mob.
- **Rigid attachments (helmets).** `Bake(headwear:, assetName:)` appends a helmet fitted on the Head bone to the
  mesh: per frame its vertices follow the bone rigidly; the mesh becomes one submesh, vertex colour = part colour with
  alpha 0 (body: white, alpha 1), material keyword `_VERTEX_TINT` → `lerp(vertexColor, texture, alpha)`. The pipeline
  does it per distinct `MobConfig.Headwear` in the preset's configs (see `Docs/HelmetFeature.md`).
- **Per-instance tint.** `_InstColor` is fed per-instance from `CrowdInstanceComponent.Tint` (seeded from
  `MobConfig.Tint` at spawn — see *Per-config variants* below). White = unchanged. A future hit-flash would
  compose on top of this base tint.
- **Culling** is per-instance via the render mesh bounds (baked to cover all frames). Good enough for
  top-down; there is no GPU culling yet.

## Per-config variants (tint & scale)

One Mob prefab (or one VAT bake) can back **many `MobConfig`s** that differ only in colour and size — a
cheap way to get "red brute", "green runt", "big boss" without new art. Two `MobConfig` fields, both
applied by `MobSpawnSystem.CreateMob` every spawn (so pooled reuse re-establishes them):

| Field | Effect |
|-------|--------|
| `Tint` (Color, default white) | **Multiplies** the mob's colours. White = unchanged; `(1,0.6,0.6)` = redder, `(0.6,1,0.6)` = greener. VAT mobs: written to `CrowdInstanceComponent.Tint` → the `_InstColor` per-instance array (still one draw call — tint does **not** split batches). Skinned mobs: a `MaterialPropertyBlock` multiplies `_BaseColor` (no material instances). |
| `Scale` (float, default 1) | `mob.transform.localScale = Vector3.one * Scale`. Free for VAT (goes through the per-instance `localToWorldMatrix`) and scales the collider so bullet hits stay correct. |

Notes:
- **Pooling is keyed by `MobConfig.Id`.** Give each variant its own `Id` so variants pool separately and
  never mix a red instance into a green pool. (Tint/scale are re-applied every spawn regardless, so even a
  shared `Id` self-corrects — separate ids are just cleaner.)
- `HitRadius`, health, speed, loot etc. are already per-config — a bigger visual variant should usually bump
  `HitRadius` to match.
- Very large `Scale` can desync the NavMeshAgent radius and enlarge/offset the health bar (it's a child of
  the scaled root). Keep scales moderate, or compensate on the prefab if you go extreme.
- Skinned tint assumes a URP-Lit-style `_BaseColor` property; a mob on a custom shader without it is left
  untinted (VAT path is unaffected — `CrowdVat` always has `_InstColor`).

**Clips posed in Blender** (`BlenderClipImport`, called from code): Blender's
FBX exporter always adds the armature object as an extra root node (`Armature/mixamorig:Hips/...`) and, with
*Add Leaf Bones*, `*_end` bones — such a clip doesn't bind to a Mixamo model. `BlenderClipImport.Import(fbx, model,
out.anim, loop)` aligns the import scale with the model (`MobModelPipeline.SetupClip`), writes an `.anim` copy with
the root node removed and `_end` bones dropped; curves on the model root itself (path "": Blender's baked armature
object transform, scale 0.01 — it shrank the mob to nothing) are always dropped. The Blender file's hips-parent space (Unity often turns the
`Armature` node into the asset root, so the paths bind but its rotation/scale sit outside the clip) is expressed in the
model's hips-parent space and folded into the hips curves (scale → every bone position); the remaining unit factor is the median
ratio of the model's bone lengths to the clip's (Mixamo bones are rigid); the still tail of Blender's scene range (250 frames by default)
is trimmed; hips yaw vs the reference clip is checked (a 90°-multiple export axis mismatch is rotated out) and the clip is
grounded (forward kinematics from the curves + model bind pose, no scene sampling; hips shifted so the lowest foot/toe point over the
clip stands where the reference clip's feet do — Blender's rest pose may keep the hips at the origin). Then it makes the
clip in-place, validates bindings and logs the hip height next to a reference clip
(`[BlenderClip]`); `SetState` adds/repoints one controller state. Used for `Zombie1_skid.anim` → `Zombie1.controller`; Zombie1 is the first zombie's visual (`Mob.prefab` with the
`Model/Zombie1` "Zombie Running" model, configs Slow/SlowStrong), so the import menu then re-bakes its VAT
(`Mob_CrowdLibrary`, re-bake in the VAT Baker).
