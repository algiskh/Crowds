# See-through occluders (hole around the player)

When the player is behind something (a car, crate, house or wall), the occluder gets a soft round **hole** around
the player, so you can always see yourself. The surface stays opaque: there is no transparency sorting and no
extra pass. The rim is dithered (interleaved gradient noise). The game camera (`Main Camera` in `SampleScene`) uses
**TAA**, and the noise pattern shifts every frame (`5.588238 × (frame % 64)`), so the temporal accumulation turns
the dither into real partial coverage: a smooth, blurred rim. Without TAA on the camera the offset stays 0 and the
rim is a static dither (no shimmer).

**Ghost zone behind buildings.** A small round hole is not much use when the player is behind a whole building. So big
occluders also get a wide **dithered** zone (`GhostRadius`, share of screen height, default 0.3) where only
`GhostCut` (default 65 %) of the pixels are cut. The building reads as half-transparent around the player, and the inner
hole (`Radius`) stays fully open. Only occluders whose bounds top is at least `GhostMinOccluderHeight` (2.6 m) above the
feet get it: buildings and walls, not cars or crates. Globals: `_CrowdsSeeThroughHeight.zw` = ghost radius / cut,
`_CrowdsSeeThroughOccluder.w` = ghost top threshold. `SeeThroughCulling` uses `max(Radius, GhostRadius)` as the hole
radius, so more renderers near the player keep the discarding material (watch the Mali frame time).
Set `GhostCut` to 0 to turn it off.

**Low occluders are not cut.** An occluder gets a hole only if its top, read from the renderer's world bounds
(`unity_RendererBounds_Max.y`), reaches `MinOccluderHeightShare × PlayerHeight` above the player's feet (default
2/3 × 1.8 m), with a `OccluderHeightFade` ramp. Crates, kerbs and low fences leave the upper body visible anyway.
This works per renderer: in a combined mesh the low parts are cut if the mesh as a whole is tall. If the bounds are
missing (min == max) the occluder counts as tall.

| Part | File | Role |
|---|---|---|
| Shader | `Assets/Shader/CrowdsLitSeeThrough.shader` (`Crowds/Lit See-Through`) | A copy of URP 17.3 `Lit`. ForwardLit, GBuffer, DepthOnly and DepthNormals call `CrowdsSeeThroughClip(positionCS)` before the stock fragment. ShadowCaster is untouched, so cut parts still cast shadows. It has the same properties and inspector as Lit, so swapping the shader keeps every setting. Generated from the package `Lit.shader`. When URP is updated, regenerate it the same way: rename the shader, swap 4 `#pragma fragment` lines for wrappers, and include the hlsl. |
| Clip function | `Assets/Shader/CrowdsSeeThrough.hlsl` | Cuts a fragment only if it is **inside the circle** around the player's screen position, **closer** to the camera than the player (eye depth − margin, with a fade), and **above the player's feet** (world Y reconstructed from depth, with a fade). The floor in front of the player therefore survives, so floors can share the shader. Strength 0 makes it plain Lit (menus, edit mode). |
| Globals | `Assets/_Scripts/Utils/SeeThroughShader.cs` | Shader name, property ids (`_CrowdsSeeThrough`, `_CrowdsSeeThroughParams`, `_CrowdsSeeThroughHeight`, `_CrowdsSeeThroughOccluder`: min occluder top Y, its fade, per-frame noise offset), `FindLit()` (falls back to URP Lit) and `Disable()`. |
| System | `Assets/_Scripts/ECS/SeeThroughSystem.cs` | Registered **last**, after the final `CameraShakeSystem`. Each frame it projects the player's chest (`WorldToViewportPoint`) and sets 4 global vectors. The noise offset is non-zero only when the camera's `UniversalAdditionalCameraData.antialiasing` is TAA. On destroy (scene change) it calls `Disable()`. |
| Settings | `PlayerConfig.SeeThrough` (`SeeThroughSettings`) | Enabled, Radius (share of screen height), EdgeSoftness, FocusHeight, PlayerHeight, MinOccluderHeightShare, OccluderHeightFade, DepthMargin/DepthFade, HeightOffset/HeightFade, FadeSpeed, GhostRadius, GhostCut, GhostMinOccluderHeight. |

**Which materials.** These use the see-through shader: every environment material in `_Materials/Level`, `_Materials/Suburb` and `_Materials/Vehicles`, plus `Crate`, `Floor` and `Ground01`. New materials made by `SuburbBuilder.SMat`, `VehicleBuilder.VMat` and `KeyLevelBuilder.Mat` get it too.

Not converted:

- characters, because a mob in front of the player would get a hole: `Model/*`, `GunnerBody`, `Headwear`, `Npc`;
- weapons: `Weapons/*`;
- `GrenadeTrace`;
- the unlit `Level_TunnelBlack`.

**Cost.** 4 `SetGlobalVector` calls per frame, plus about 20 ALU per fragment on these materials. That includes one matrix multiply for the world-Y reconstruction, and the early-outs skip pixels outside the circle.

**Discard and `SeeThroughCulling`.** The cut is a `clip()`, and a discarding shader disables early depth rejection on
tile GPUs (Mali/PowerVR): on the Moto G31 that cost 22 ms of a 61 ms Night frame (`Docs/MobilePerf.md`). So the
shader has a local keyword `_CROWDS_NO_CUT` (no cut, no discard), and `ECS.SeeThroughCulling`, run by
`SeeThroughSystem` every frame, swaps each renderer to a cut-free runtime copy of its materials (`"<name> (no cut)"`,
shared, `DontSave`) whenever the hole can't touch it: bounds top below `max(feet + HeightOffset, occluder
threshold)`, nearest bounds point behind the player minus `DepthMargin`, or the bounds' screen rectangle farther than
the hole radius from the hole. Otherwise the original material (with the cut) goes back. Conservative, so the picture
is identical. Renderers are found by a scan for the shader every 5 s (inactive too, for Sliding sectors and pooled
breakables); materials are restored on `Destroy`. Big merged renderers (`StaticMerged`, 16 m cells) near the
player keep the cut. Bench key `cut=1` = always cut (old behaviour), `cut=0` = never.

**Split draw (2026-12-12).** Renderers the hole does reach used to draw with the discarding material on their whole
surface. A building over the screen then made the GPU shade everything hidden under it: 25 of 48 ms on Main Street's
second platform (Moto G31). Now `SeeThroughCulling` splits them (`Split`):

1. a disc (`Resources/SeeThroughMask.shader`, queue Background) marks the hole's circle in stencil bit 1;
2. the renderer gets an "(outside)" copy: stencil NotEqual, no discard in the forward pass (`_CROWDS_NO_CUT_FORWARD`; the
   depth passes keep the cut);
3. the "(hole)" copy, stencil Equal, with the cut, is drawn on top by `Graphics.RenderMesh` (forward pass only).

The picture is the same. Renderers with a MaterialPropertyBlock or without a MeshFilter keep the old way. Bench key
`split=0` = the old way. The stencil test is the shader property `_CrowdsHoleComp` (8 = Always on the assets).

**CPU.** Renderers away from the hole are asked for their state and bounds once in 16 frames (`RefreshFrames`), the ones
at the hole every frame. So an occluder that moves or switches on can be up to half a second late with its hole.

**Limits.**

- The Scene view uses the same globals during Play, so it shows the hole at the Game camera's player position.
- The pause blur snapshot includes the hole.
- Mobs standing in front of the player are not cut.
- TAA (camera-wide) adds about 0.3–1 ms on PC and can leave slight ghosting behind fast-moving mobs.
  `m_TaaSettings` on the camera tune it.
