# Mobile performance (Android, Moto G31): status and next steps

The working log of the mobile frame-rate investigation. Read it before continuing. Tools: `Docs/HitchMonitor.md`
(`[Perf]` summary, `perf.txt` live overrides) and, since 2026-12-04, the repeatable device benchmark
`Docs/BenchmarkFeature.md` (`/adb` skill: `bash Tools/Android/bench.sh Tools/Android/bench/<preset>.txt`) — it replaces
`perf_ab.sh` with a still, spawn-free scene, percentiles and screenshots.

## Device and symptom

- **Device:** Moto G31 (moto g31(w)), Helio G85 + Mali-G52 MC2, Vulkan with an old 1.1.131 driver, Android 12,
  2400×1080, 60 Hz.
- **Frame rate in Development builds:** Tutorial 12–15 fps, Night survival ≈ 5 fps. "Uncomfortable to play".
- **Effects** all render correctly.

## Fixed on the way (commit 390114a)

- **APK build failures:**
  - `Library/ScriptAssemblies/Unity.Burst.dll` was locked after the editor upgrade 6000.3.10 → 6000.3.19. Fix: delete
    `Library/ScriptAssemblies` with the editor closed.
  - Active Input Handling was "Both", which Android refuses. Now it is Input System only.
- **Decals smeared up the VAT mobs' legs on mobile.** `Mobile_Renderer` decals are now DBuffer/Albedo. Details in
  `Docs/LevelRenderingPerf.md`. Blob shadows were still missing after that — a shader fog problem, fixed
  2026-12-04 (see "Blob shadows were invisible on the device" below).

**2026-12-21:** the level `Level_Tutorial` is deleted; the presets that used it (`smoke`, `render_ab`, `crowd`, `*_tutorial`…) now load
`Level_Tunnel`. The Tutorial numbers below stay as history and are not comparable with new runs.

## Measurements so far (Tutorial, dev build)

1. **Old build, `[Hitch]` lines.** Frame 85 ms, ECS 2 ms, 0 mobs. ECS is a small share of the frame.
2. **A/B run with `perf.txt` (2026-12-04).** Frame times are quantised to vsync: 33 / 50 ms = 2 / 3 refreshes.
   `gpu ?`: this device doesn't report GPU time through FrameTimingManager. `render ?` too.

| Situation | Draws | Frame | fps |
|---|---|---|---|
| Baseline, or one of post / shadows / decals / HDR off | 450–730 | 48–55 ms | 18–20 |
| All of them off, scale 0.65 Linear | 141 | 33 ms | 30 |
| All of them off, scale 0.80 FSR | 141 | 32 ms | 31 |

Conclusions:

- **Resolution and the upscaler barely matter.** Fill rate isn't the limit.
- **Single toggles barely matter.**
- **Frame time follows the draw count.**

The likely limit is the CPU side of rendering: culling and draw submission on Vulkan in URP, the render thread, maybe
the driver. The comparisons are noisy, because the player walked during the run and the scene changed with them.

## Benchmark results (2026-12-04, dev build, Tutorial, still scene, no mobs)

First runs of the device benchmark (`Docs/BenchmarkFeature.md`). Folders: `Builds/Bench/20261204-*`. Each run measured
every stage twice; the passes agreed within 1 %. Battery 19→21 °C, thermal status 0.

| Stage (preset) | fps | frame avg | draws |
|---|---|---|---|
| baseline: scale 0.8 FSR, HDR, shadows, post, TAA High, decals | 11.8 | 85 ms | 496 |
| no shadows / no decals / no HDR (each alone) | 12.0 | 83 ms | 354–496 |
| post off | 39.1 | 25.6 ms | 378 |
| post on, `aa=none` (FSR still on) | 16.8 | 60 ms | 398 |
| post on, `aa=none`, `upscale=linear` | 32.3 | 31 ms | 395 |
| post on, `aa=fxaa`, `upscale=linear` | 32.0 | 31 ms | 397 |
| post on, `aa=none`, `scale=1` (no upscale) | 14.3 | 70 ms | 398 |
| all off, scale 0.6 linear | 39.1 | 25.6 ms | 140 |

**Correction of the earlier conclusion.** Frame time does **not** follow draw calls. It is GPU-bound:
`waitPresent` / `RT.present` take 65 of 85 ms, while culling is 0.7 ms and ECS (Update) is 4 ms. There are no volume
effects in the Tutorial at all (`volumes: none`), so post-processing cost = the camera's passes:

- **TAA (camera `m_Antialiasing: 3`, quality High, SampleScene) ≈ 25 ms.**
- **FSR upscaling (`Mobile_RPAsset` upscaling filter FSR, scale 0.8) ≈ 29 ms.** It runs in the post pass at 2400×1080
  (EASU + RCAS); with post off URP falls back to a plain bilinear blit, which is why "post off" looked like the fix.
- Shadows, decals, HDR, render scale (with linear): within noise.

Linear upscale + FXAA looks almost the same as the baseline on the screenshots (slightly softer edges) at 2.7× the
frame rate.

**Fix applied (2026-12-04):** `Mobile_RPAsset` upscaling filter FSR → Linear, and `MobileRenderDefaults`
(`Assets/_Scripts/MobileRenderDefaults.cs`, mobile platforms only) switches every TAA camera to FXAA on scene load, so PC
keeps TAA. Measured on device: Tutorial **11.8 → 32 fps** (`smoke` baseline 31 ms).

### After the fix: `crowd` (Tutorial, default mob Slow) and `night` (NightScroll)

| Stage | fps | frame avg / p95 | draws | tris |
|---|---|---|---|---|
| Tutorial crowd 0 | 32.1 | 31 / 34 ms | 397 | 24k |
| crowd 20 | 29.4 | 34 / 37 ms | 412 | 117k |
| crowd 40 | 22.7 | 44 / 51 ms | 416 | 212k |
| crowd 80 | 21.0 | 48 / 68 ms | 462 | 387k |
| crowd 80, post/shadows/decals/HDR off | 39.0 | 26 / 34 ms | 221 | 356k |
| Night, empty | 11.8 | 85 / 85 ms | 647 | 193k |
| Night, empty, all off | 14.0 | 71 / 85 ms | 224 | 78k |
| Night, crowd 40 (default = toxic mob) | 5.2 | 191 / 391 ms | 809 | 4.05M |
| Night, crowd 40, all off | 8.4 | 119 / 133 ms | 338 | 2.0M |

- **Tutorial crowd:** 80 mobs cost ~17 ms with full settings and almost nothing with the cheap ones, so the crowd cost is
  GPU passes over the mobs (shadow/post/decal passes), not CPU (Update 3.7 → 8.8 ms).
- **Night is a different problem.** It is GPU-bound at 85 ms on an empty street, and turning everything off saves only
  14 ms. Suspects: the many point lights (4 lamps per sector + the player light, Forward+), fog, the night volume
  (Bloom, Vignette, Tonemapping on `NightVolume`) and big lit surfaces.
- **The night crowd is not representative.** The default crowd mob was the first spawn point's id, a toxic mob from a
  hatch. Each one carries a green fog effect (overdraw, see the screenshot), and the frame shows 4M tris. Next run:
  `mob=Slow` (or the real late-game mix) plus light/fog toggles. That needs bench keys for lights and fog.

### Night breakdown (`night_breakdown`, 2026-12-04, dev build after the fix, `Builds/Bench/20261204-153000-*`)

First attempt (`…-152359-*`) was invalid: one toxic mob spawned while the level loaded, hit and pushed the player, and
the camera drifted to a new view every stage (frames got worse down the list, draws 613 → 915). The bench now kills
mobs already on the level at the start (`spawns=0`) and teleports the player back to the start point before every
stage. New render keys: `lights=0` (point/spot lights off), `sun=0`, `fog=0`. Battery 24.3 → 24.9 °C, thermal 0.

| Stage (NightScroll, empty street unless crowd) | fps | frame avg | draws | tris |
|---|---|---|---|---|
| base | 11.9 | 84 ms | 610 | 88k |
| `lights=0` (13 point lights: lamps + player light) | 19.2 | 52 ms | 610 | 88k |
| `fog=0` / `sun=0` / `fx.Bloom=0` / `fx.Tonemapping=0` / `shadows=0` | 11.4–12.0 | 83–88 ms | 394–610 | |
| `post=0` | 13.3 | 75 ms | 591 | 88k |
| `scale=0.5` | 24.9 | 40 ms | 610 | 88k |
| all off (lights, fog, post, shadows, decals, HDR) | 27.8 | 36 ms | 217 | 28k |
| crowd 40 Slow | 11.6 | 87 ms | 620 | 272k |
| crowd 40 Slow, `lights=0` | 17.1 | 59 ms | 617 | 272k |
| crowd 40 Slow, post/shadows/decals/HDR off | 13.8 | 72 ms | 248 | 217k |

- **Night is pixel-shading bound.** Half the resolution almost halves the frame (−44 ms); draw count doesn't matter
  (sun/shadows off removes 216 draws and nothing changes).
- **Point lights ≈ 32 ms.** Forward+ (`Mobile_Renderer` rendering mode 2) shades every lamp per pixel over the whole
  lit street. Fog, sun, bloom, tonemapping and shadows are free; post ≈ 9 ms.
- **A crowd of 40 Slow mobs costs ~nothing** (84 → 87 ms). The old 5 fps crowd number came from the toxic mobs' fog
  clouds (transparent overdraw) — worth its own check with `mob=Toxic`.
- Without lights the street is still 52 ms vs Tutorial's 31 ms: more lit screen area (lawns, houses), all on the
  `Crowds/Lit See-Through` shader.

### Night lights: Forward vs Forward+, lamp range (2026-12-04)

New keys `lightrange=k` (point/spot ranges × k) and `perobj=N` (additional lights per object, Forward only).
Lamps: 15 m range, intensity 4.5, 4.2 m high (`NeonUiBuilder.PlaceLamps`); the night player light 10 m.

| Build / stage (NightScroll, empty street) | fps | frame avg |
|---|---|---|
| **Forward** (`Mobile_Renderer` rendering mode 0), perobj 4 (`…-160109-night_lights`) | 10.0 | 100 ms |
| Forward, `lightrange=0.5` | 10.5 | 95 ms |
| Forward, `perobj=2` / `perobj=1` | 12.0 / 13.8 | 84 / 73 ms |
| **Forward+** (as shipped) base (`…-160439-night_range`) | 11.9 | 84 ms |
| Forward+, `lightrange=0.7` / `0.5` / `0.35` | 13.7 / 16.3 / 16.8 | 73 / 61 / 60 ms |
| Forward+, `lights=0` | 19.6 | 51 ms |
| Forward+, crowd 40 Slow / + `lightrange=0.5` | 11.5 / 15.8 | 87 / 63 ms |

- **Forward is worse than Forward+ here** (100 vs 84 ms): the big street meshes touch every lamp, so each gets the
  per-object maximum; range doesn't help it. Reverted, `Mobile_Renderer` stays Forward+.
- **In Forward+ the range is what costs** (light volumes are culled per tile/cluster): ×0.5 saves 23 of the 33 ms the
  lights cost, and the screenshots look the same (the lamp pools are faint from the game camera).

**Fix applied:** `NightLighting._mobileLightRangeScale = 0.5` — on mobile platforms, point/spot light ranges under the
LevelRoot (street lamps) and the player light are halved in `OnEnable` (restored in `OnDisable`). Verified
(`…-160900-night_range`): Night empty **11.9 → 16.3 fps (84 → 61 ms)**, crowd 40 Slow **11.5 → 15.5 fps (87 → 65 ms)**.
The menu backdrop lamps (`MenuBackdrop`) are not scaled.

### Toxic mobs (`toxic`, 2026-12-04, NightScroll after the lamp fix, `Builds/Bench/20261204-161820-toxic`)

New key `particles=0` (every ParticleSystemRenderer off; the bench re-applies stage keys once a crowd has spawned, so
it reaches the new mobs).

| Stage | fps | frame avg / p95 | tris |
|---|---|---|---|
| empty street | 16.3 | 61 / 68 ms | 88k |
| 20 Toxic | 8.3 | 120 / 236 ms | 2.08M |
| 20 Toxic, particles off | 9.7 | 103 / 204 ms | 2.09M |
| 40 Toxic | 5.4 | 187 / 476 ms | 4.04M |
| 40 Toxic, particles off | 7.7 | 130 / 238 ms | 4.09M |
| (reference: 40 Slow, `night_range`) | 15.5 | 65 / 68 ms | 272k |

- **The fog clouds** (`ToxicMob.prefab` → nested `Epic Toon FX/…/FogCalmGrey.prefab`: ~13 particles/s × ~8 s life,
  1.75 m soft quads, per mob) cost **~17 ms at 20 mobs, ~57 ms at 40** — transparent overdraw.
- **The bigger cost is the body: Toxic mobs are not VAT.** `Toxic`, `FastToxic`, `ToxicHelmet` and `SlowRotten` have
  no `CrowdLibrary` (`ToxicMob_CrowdLibrary.asset` is baked but assigned to nothing), so each is a skinned
  ~100k-triangle mesh with an Animator: 40 of them = 4M triangles and +65 ms over 40 VAT Slow mobs, with 200–480 ms
  spikes.
- Fix candidates (not applied): assign `ToxicMob_CrowdLibrary` to the toxic configs (ToxicHelmet's helmet needs bones
  — check `Docs/HelmetFeature.md` / VAT first); a lighter cloud for mobs (fewer, smaller particles, or one soft
  billboard / ground decal), at least on mobile.

### Cost per mob type (`mob_types`, Tutorial, `Builds/Bench/20261204-165423-mob_types`)

+10 mobs of each type in turn (they stay, so each row's delta is that type). Noisy: frame times snap to vsync steps,
and grenadiers killed a few mobs (27 left instead of 40).

| +10 of | VAT | triangles per mob (baked mesh / measured) | Δ frame | Δ draws |
|---|---|---|---|---|
| Slow (`Mob`) | yes | 4.6k / ~4.7k | +2.3 ms | +4 |
| Fatman | yes | 4.9k / ~5k | +5.4 ms | +73 |
| GunnerMob | no (weapon IK) | — / ~19k | +1.7 ms | +437 |
| Grenadier | no | — / ? (mobs died) | +13 ms | — |
| FastToxic | no | — / ~49k | +22.5 ms | — |
| Toxic (`ToxicMob`) | no (`ToxicMob_VAT_Mesh` baked at 50k, unused) | — / ~99k | ≈0 (vsync step) | — |

The night run is the cleaner number for the heavy model: 40 Toxic with clouds off = 130 ms vs 40 Slow = 65 ms.
Decision pending: the user may remodel the heavy mobs to ~5k triangles like Slow/Fatman/Fast/Cheer.

### New toxic models on VAT (2026-12-05)

The user remodelled Toxic (`WorkerZombie/ToxicZombie`, also SlowRotten), FastToxic and Grenadier to ~4.7–4.9k
triangles (Mixamo rig). `Toxic`/`SlowRotten` → `ToxicMob_CrowdLibrary`, `ToxicHelmet` → `ToxicMob_HardHat_Construction`
(helmet baked into the VAT, `Docs/HelmetFeature.md`), `FastToxic` → `FastToxicMob_CrowdLibrary`; Grenadier stays skinned
(hand bone for the grenade). Unity verts: 6.9k / 9.1k (with helmet) / 7.8k; `walk`/`victory`/`die` not baked (memory).
Dev build, battery 23–24 °C, thermal 0 throughout.

| Preset (folder) | Stage | before (2026-12-04) | now |
|---|---|---|---|
| `toxic` NightScroll (`…-122839-toxic`) | empty | 61 ms | 39 ms |
| | 20 Toxic | 120 ms, 2.08M tris | 46 ms, 193k tris |
| | 40 Toxic | 187 ms (5.4 fps), 4.04M tris | **60 ms (16.6 fps)**, 292k tris |
| | 40 Toxic, particles off | 130 ms | 50 ms |
| `mob_types` Tutorial (`…-122632-mob_types`) | Δ +10 Grenadier | +13 ms | +2 ms |
| | Δ +10 FastToxic | +22.5 ms | +14 ms |
| | Δ +10 Toxic | ≈0 (vsync step) | +19 ms (heap of 60 by then) |

Per-type deltas depend on the order (each stage adds to one growing heap in front of the camera): `toxic_vat` with
particles off, Toxic → ToxicHelmet → FastToxic gave +6 / +22 / +15 ms per 20; reversed (ToxicHelmet → FastToxic →
Toxic) +9 / +2 / +8 ms. So the three VAT toxics cost about the same as other VAT mobs; the helmet variant (+30 % verts)
isn't noticeably dearer. The fog clouds now cost little (40 Toxic: 60 vs 50 ms).

### Status per factor (`status_night` / `status_tutorial`, 2026-12-05, dev build 9ff76d3a)

`pin=1`, empty level first, each key alone, then a crowd (20 Slow + 20 Toxic). Battery 21 °C, thermal 0.
Frames snap to 60 Hz vsync steps (17/34/51 ms).

| Stage | Night avg ms (fps) | Tutorial avg ms (fps) |
|---|---|---|
| base (empty) | 39.3 (25.5) | 32.1 (31.1) |
| `lights=0` | 34.1 | 32.0 |
| `decals=0` (renderer feature off — **level goes black**, number invalid) | 35.4 | 29.0 |
| `shadows=0` | 38.3 | 30.9 |
| `post=0` | **30.0** | **25.7** |
| `texlimit=1` | 39.2 | 32.0 |
| `scale=0.7` | 32.6 | 28.2 |
| all cheap (lights, decals, shadows, post off) | 25.6 (39) | 25.6 (39) |
| + 20 Slow | 41.8 | 36.4 |
| + 20 Toxic (40 mobs) | 43.0 | 49.2 → 93 (grows, see below) |

- **Mobs are cheap now:** Night 40 mobs +3.7 ms over empty.
- **Decals grow without a cap.** Blood stains are URP `DecalProjector`s with a 60 s lifetime (`DecalsConfigHolder`)
  and no count limit. On levels without blood pools (`LevelConfig.AllowBloodPools` = 0: Tutorial, Key, Hockey, Mall,
  ColdStorage) a crowd on the (god-mode) player piles ~28 stains/s: entities 74 → 1 400, frame 49 → 93 ms (GPU:
  `waitPresent` 24 → 63 ms). Night (pools on) stays at ~108 entities and 38–43 ms.
- **Post** = the biggest fixed cost left (6–9 ms); bloom/tonemapping alone were free, so it's the uber/FXAA pass and HDR.
- Lights (Night) 5 ms after the range fix; shadows ~1 ms; texture mip limit 0 ms (not bandwidth-bound).
- 200–1 900 ms spikes every ~9.4 s are the bench's own stage switches (screenshot, settings, texture reload).

### Decal budget + no post on the game camera (2026-12-05)

**Decals.** `DecalsConfigHolder` Budget: on mobile max 150 live decals (the oldest start fading early), lifetime
×0.35 (60 → 21 s); PC 400, ×1. Bench `decals_new` vs `decals_old` (`base=decalcap=0,decallife=1`), Tutorial (no
blood pools), 40 mobs on the god-mode player, 8 s slices:

| Slice | old ms | new ms |
|---|---|---|
| empty | 25.6 | 25.6 |
| 40 mobs t1 | 33.2 | 30.4 |
| t3 | 61.0 | 29.8 |
| t5 | **87.1** (1 537 entities, growing) | **29.9** (~260, flat) |

**Post.** `post_mobile_*` (what the post pass costs): the pass itself is the cost — `post=0` −9.3 ms Night /
−6.4 Tutorial; `hdr=0` −0.8/0; `aa=none` (FXAA off) −2.5/−0.6; bloom / vignette / tonemapping off: 0 (bloom off on
Night even +3.5 ms, noise or a different path). Screenshot without post: barely different (a bit lighter, no FXAA).
Decision: `MobileRenderDefaults` turns post off on the game camera on mobile (`GamePostProcessing`, the main menu keeps
it; `NightLighting` no longer forces it on), edges from MSAA. `post_msaa_*`:

| Stage | Night ms | Tutorial ms |
|---|---|---|
| no post, MSAA 1 | 30.1 / 31.8 | 25.7 / 25.6 |
| no post, MSAA 2 | 30.1 / 30.4 | 25.6 / 25.6 |
| no post, MSAA 4 | 34.1 / 34.5 | 25.6 / 25.6 |
| old: post + FXAA | 39.5 / 39.5 | 32.2 / 32.2 |

→ `Mobile_RPAsset` MSAA ×2 (free). Net: Night 39.5 → 30.4 ms (25 → 33 fps), Tutorial 32.2 → 25.6 ms (31 → 39 fps).

### Blob shadows were invisible on the device (fixed 2026-12-04)

Diagnosed with temporary bench keys (magenta / no-depth / no-fog modes, `Builds/Bench/20261204-16*-blobs`): the discs
were drawn in the right place, size and depth, but the shader's URP fog term (`multi_compile_fog` +
`ComputeFogFactor` / `MixFogColor`, Unity 6 dynamic fog keywords) came out near zero on the Moto G31 (Vulkan) for
these code-drawn quads — even in Tutorial, where fog is off — so alpha ≈ 0. The shader now fades with fog itself
(exp² from a `_BlobFogDensity` global that `BlobShadows.Draw` sets from `RenderSettings`), and the material comes
from `Resources/BlobShadowMaterial.mat` (instancing on, so `Strip Unused` keeps the instancing variant; not the cause
here, but a runtime-only material shouldn't rely on it). Verified on device (`…-164056-blobs`): soft discs under the
mobs. Details: `Docs/BlobShadowFeature.md`.

Also seen: `decals=0` alone now turns Tutorial black too (`…-163619-blobs/big-nodecals.jpg`), see the black-scene
note below.

Still open for Night: without any lights the street is 51 ms (Tutorial 31 ms) — more lit surface on the
`Crowds/Lit See-Through` shader; render scale 0.5 halves it. (Mostly the see-through discard, fixed below.) Candidates: a lower render scale for night levels, a
cheaper shader for big surfaces, the toxic-mob fog clouds (`mob=Toxic`).

### See-through cut = discard on every floor and wall (fixed 2026-12-04)

`Crowds/Lit See-Through` (floors, walls, houses, cars) ended every fragment with `clip()`, even where the hole can't
be. A discarding shader turns off early depth rejection on Mali (FPK / early-Z), so the GPU shaded hidden pixels.

| Preset (dev, Vulkan) | Stage | Tutorial avg / p95 ms | Night avg / p95 ms |
|---|---|---|---|
| `lowend_*` (`…-171633`, `…-171920`) | base | 35.0 / 51.0 | 61.4 / 68.2 |
| | `cut=0` (no hole at all) | 29.8 / 34.2 | 39.4 / 51.1 |
| | `texlimit=1` (one mip down) | 35.1 / 51.0 | 61.3 / 68.2 |
| | `hdr=0` | 34.9 / 51.0 | 61.4 / 68.2 |
| | `scale=0.7` | 29.8 / 34.2 | 49.5 / 51.2 |
| | `cut=0,texlimit=1,hdr=0` | 29.9 / 34.2 | 38.7 / 51.1 |
| `seethrough_*` (`…-172912`, `…-173825`) | old (`cut=1`, always cut) | 35.1 / 51.0 | 61.2 / 68.2 |
| | **culled (the fix)** | **32.0 / 34.2** | **39.5 / 51.1** |
| | `cut=0` | 30.0 / 34.2 | 39.3 / 51.1 |

The fix (no gameplay or picture change): local keyword `_CROWDS_NO_CUT` compiles the shader without the cut, and
`ECS.SeeThroughCulling` (inside `SeeThroughSystem`) gives each renderer the cut-free material copy whenever the hole
can't reach it (bounds top below the cut height, behind the player, or off the hole on screen). Screenshots: the hole
in the Tutorial wall looks the same as before (`…-172912-seethrough_tutorial/old.jpg` vs `culled.jpg`). Night 16 →
25 fps. Texture mip limit and HDR off: no effect (not bandwidth-bound). Render scale 0.7: helps, but costs sharpness;
not applied.

**GLES3 vs Vulkan** (`build-dev-gles3`, `…-173348`, `…-173535`): Tutorial culled 30–31 ms (same), Night culled
42.7 / p95 68 ms (worse than Vulkan's 39.5 / 51). Vulkan stays.

### Gunner props and toxic fog (2026-12-04)

**Gunner:** the rifle was 15 primitive renderers and the PASGT helmet 9, each drawn per pass. `PartsMerger` (editor)
now bakes them in `WeaponModelBuilder` / `HelmetModelBuilder`: every gun is 1–2 renderers (body + magazine), every
helmet 1 (submesh per material). `gunner` preset (Tutorial, `pin=1`, `…-193923-gunner`): 10 Gunners add +199 draws
over 10 Slow (old `mob_types`: +437), ~20 draws per Gunner instead of ~44. Frame time unchanged within noise
(Tutorial is GPU-bound here); the gain is CPU-side draw submission.

**Toxic fog:** `MobCloudThinningSystem` scales each mob cloud's emission rate by `min(1, 3 / n)`, n = cloud mobs
within 2.5 m. `clouds` preset (NightScroll, 40 Toxic, `pin=1`, `…-194035-clouds`), alternating to cancel the pack
tightening over time:

| Stage | avg ms | p95 |
|---|---|---|
| full40 / thin40 | 169 / **108** | 423 / **119** |
| full40b / thin40b | 222 / **123** | 558 / **241** |
| noparticles40 | 93 | 102 |

The clouds' own cost drops from ~75–130 ms to ~15–30 ms. Look (screenshots): the pack is still one green cloud,
slightly thinner in the middle. 20-mob stages were noisy (mobs still converging during the measurement).

**Seen on the way:** the stage `post=0,shadows=0,decals=0,hdr=0` renders the level floors and walls almost black
(`Builds/Bench/20261204-123908-smoke/lite.jpg`), while each key alone looks normal. Probably the void mask or
see-through shader reacting to the missing shadows or DBuffer at runtime. Not investigated.

## Winter intro (2026-12-12, dev build, `Builds/Bench/20261212-104118-winter`)

Preset `winter`, one pass, Moto G31, battery 22.7 → 23.6 °C, thermal 0. Frame times snap to vsync steps (17 ms), so small
differences are noise.

| Stage | fps | avg ms | p95 | draws |
|---|---|---|---|---|
| calm / calm without snow | 20.0 / **31.9** | 50.1 / 31.3 | 51 / 34 | 99 / 97 |
| storm | 19.7 | 50.7 | 51 | 110 |
| storm, no flakes, no drift | 31.6 | 31.7 | 34 | 108 |
| storm, no ground drift only | **31.1** | 32.2 | 34 | 109 |
| storm, no prints | 19.8 | 50.6 | 51 | 109 |
| storm, no lights (3) | 24.5 | 40.7 | 51 | 110 |
| 25 mobs (twice) | 17.2 / 17.0 | 58.1 / 59.0 | 68 | 155 / 148 |
| 25 mobs, no snow | **27.9** | 35.8 | 51 | 121 |
| 25 mobs, no decals / no shadows | 19.4 / 16.9 | 51.5 / 59.3 | 68 | 124 / 129 |
| fly-out | 19.0 | 52.7 | 68 | 96 |

GPU-bound (the main thread waits 36–38 ms for the present). The ground drift quad (`Crowds/Snow Drift`) alone costs
~18 ms, in calm weather too: it covers the whole screen and computes 4 procedural noises (16 hashes) per pixel. Flakes, prints and shadows
cost nothing measurable; the lights ~10 ms, decals ~7 ms with 25 mobs.

**Fix:** the drift's noise comes from a 256 x 256 texture of random values (`Blizzard.BuildNoise`), the axes from the vertex
shader; the same look. Second run (`Builds/Bench/20261212-104904-winter`, battery 24.7 → 25.4 °C): the drift costs ~5 ms.

| Stage | before, fps / ms | after, fps / ms |
|---|---|---|
| calm | 20.0 / 50.1 | 27.4 / 36.5 |
| storm | 19.7 / 50.7 | 26.9 / 37.1 (again: 26.9) |
| 25 mobs | 17.2 / 58.1 | 23.9 / 41.8 (again: 23.8) |
| fly-out | 19.0 / 52.7 | 26.4 / 37.9 |
| storm, no lights / light range x0.5 | 24.5 / 40.7 | 35.2 / 28.4, 33.0 / 30.3 |
| 25 mobs, no lights / no decals | – / 19.4 | 31.2 / 32.0, 28.9 / 34.6 |

Next candidate: the range of the point/spot lights on phones (x0.5 on top of the level's `_mobileLightRangeScale` 0.8, i.e. 0.4 = ~7 ms in the storm).

### Winter fight: stains, light range, texture size (2026-12-12, `Builds/Bench/20261212-112036-winter_ideas`)

25 mobs, worst of the blizzard, two passes, battery 28 °C. ">50 ms" = share of slow frames (Google Play's slow-session limit is 25 %).
The stains were taken away with `decallife=0.01`: `decals=0` turns the snow black, so the earlier "no decals" numbers are invalid.

| Stage | avg ms, pass 1 / 2 | >50 ms, pass 1 / 2 |
|---|---|---|
| base | 40.1 / 43.7 | 34 / 46 % |
| no stains | 39.7 / 37.7 | 27 / 21 % |
| stain cap 60 (now 150) | 40.2 / 44.0 | 36 / 57 % |
| light range x0.5 | 37.7 / 39.5 | 18 / 30 % |
| **light range x0.5 + no stains** | **32.9 / 33.2** | **3 / 3 %** |
| textures one / two mips down | 53.7, 60.2 / 52.2, 52.1 | no gain |

### Quality levels (2026-12-12, `winter_fight`, `Docs/GraphicsQuality.md`)

25 mobs at the storm's worst, two passes (`Builds/Bench/20261212-115706-winter_fight`, `…-120918-winter_fight_medium`),
battery 28-29 °C. The G31 gets Low by default.

| Level | avg ms, pass 1 / 2 | >50 ms, pass 1 / 2 |
|---|---|---|
| Medium (as before the levels) | 39.4 / 44.7 (22-25 fps) | 31 / 61 % |
| **Low** (30 fps cap) | **34.0 / 34.0 (29.4 fps)** | **0 / 0 %** |
| Low, cap lifted | 28.6 / 28.4, again 28.1 / 29.3 | 1-2 % |
| Low, cap lifted, projector stains | 28.9 / 32.3 | 1-3 % |

So the flat stains alone give 0-4 ms at Low; most of the gain is the light range and the render scale together.
Night Street (one pass, the view drifted between runs): Low 34.0 ms with no slow frames, empty and with 40 mobs;
Medium 29.9 ms empty, 33.3 ms with 40 mobs, 4 % slow frames.

### Re-check of all three levels (2026-12-21, dev APK of 12-20, `Builds/Bench/20261221-*-winter_t006_low|medium|high`)

Moto G31, one pass per level, battery 20.7 → 24.2 °C, thermal 0. fps, in brackets the share of frames over 50 ms.

| Stage | Low (30 fps cap, default here) | Medium | High |
|---|---|---|---|
| calm | 29.4 (0 %) | 29.0 (11 %) | 15.3 |
| storm | 29.3 (0 %) | 28.7 (6 %) | 14.8 |
| 25 mobs, twice | 29.4 / 29.2 (0 / 1 %) | 19.2 / 24.4 (70 / 36 %) | 8.2 / 7.8 |
| fly-out | 29.2 (0 %) | 28.4 (12 %) | 11.5 |

Low with the cap lifted, 25 mobs: 36.1 fps, 2 % slow frames. No regression since 12-12. High is not for this class of phone; `GraphicsQuality.Detect`
never picks it on a phone.

`…-120210-winter_fight_medium` and both `…-winter_base` runs are invalid: the camera looked at the horizon. That was a
game bug (NaN at the end of the intro's fly-in, 16-40 % of starts), fixed the same day.

## Next step (older plan, partly done by the benchmark above)

`HitchMonitor` now adds an `engine avg:` line to each `[Perf]` summary. It shows the per-frame time of Unity markers:

- PlayerLoop, Update / LateUpdate;
- the URP render loop and `CullScriptable`;
- waiting: PresentAfterDraw, WaitForPresentOnGfxThread, WaitForRenderThread, render-thread Present / idle;
- canvases, UI overlay;
- animators, particles, navmesh AI, audio.

This build is not compiled yet. Steps:

1. Build: **Tools ▸ Crowds ▸ Build Android** (dev).
2. Install: `adb install -r Builds/Android/Crowds-0.1.0-1-dev.apk`.
3. Raise the log buffer: `adb logcat -G 16M`.
4. Enter Tutorial and **stand still** at the start.
5. Run `bash Tools/Android/perf_ab.sh` (about a minute; `STEP=` sets seconds per step).

   It writes `perf.txt` → sleeps 16 s → next step. The steps are baseline → all off
   (`post=0 shadows=0 decals=0 hdr=0`) → all off + `scale=0.4 upscale=linear` → baseline again (the last step checks
   for thermal drift). At the end it prints the `[Perf]` / `render:` / `engine avg:` / `systems avg:` lines from
   logcat. Edit `steps=(...)` in the script for other variants.

   `perf.txt` lives in `/sdcard/Android/data/com.misharee.crowds/files/perf.txt`. Write it with
   `printf "…\n" | adb shell "cat > …"`.
6. Read `engine avg`:
   - big `URP`/`cull` → CPU render cost: cut renderers and draw calls (LevelRenderOptimizer merge, LOD, culling
     distance, fewer passes: depth prepass for decals, shadow caster pass);
   - big waits for present / render thread → render thread or GPU: try GLES3 instead of Vulkan (Player Settings ▸
     Graphics APIs, old Mali Vulkan driver), fewer passes;
   - canvases / animators / particles → their own fixes.
7. Then repeat on **Night survival**, the 5 fps case: lights, fog, crowd.
8. Make a **low-end mobile quality preset** from the numbers and check a **release** build: the dev build plus the
   profiler hook add overhead.

adb: `E:\Unity\6000.3.19f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe` (Unity's SDK; nothing
to install). The phone needs USB debugging on and the PC authorised.

## Suspects still on the table

- **Draw calls:** 450–730 in Tutorial, with SRP batches ≈ draws.
- **Extra passes:** a DepthNormals prepass for decal layers, the shadow caster pass.
- **Forward+** on this GPU.
- **Vulkan driver age.**
- **The dev build itself:** EcsLite sanitize checks run after every system, plus the per-system Stopwatch.

## See-through split + no decal pass on Low (2026-12-12)

Preset `status_mainstreet` (`Builds/Bench/20261212-132324-status_mainstreet`), Low, uncapped, Moto G31. "Old" =
`split=0,decals=1`. p2 = standing under a building on Main Street's second platform (the see-through hole is open).

| Main Street | old | no decal pass | split hole | both (shipped) |
|---|---|---|---|---|
| p2, empty | 50.0 ms, 20 fps | 42.6 | 30.2 | **25.7 ms, 39 fps** |
| p2, 30 mobs | 58.5 ms, 17 fps | | | **27.4 ms, 36 fps** |
| start | 33.0 | | | 25.5 |
| crossroads | 29.3 | | | 25.6 |

Night Street: 25.7 → 25.6 empty, 27.9 → 26.3 with 42 mobs (no tall occluders there, the hole is rarely open).
Draws −27 % everywhere. Shadows are free again (25.6 without them). What was wrong: `Docs/SeeThroughFeature.md` ▸ Split
draw, `Docs/GraphicsQuality.md` ▸ No decal pass on Low. The split works at every quality level and on PC. The dev APK grew by
29 MB (shader variants without decals).

2026-12-12, later: `SeeThroughSystem` asks renderers away from the hole once in 16 frames (`Docs/SeeThroughFeature.md` ▸ CPU).

## Slow Swarms cemetery (2026-12-12, Moto G31, preset `swarms`, Low, 60 fps cap)

| Stage | fps | draws | p95, ms |
|---|---|---|---|
| empty field, centre | 39.0 | 375 | 34.2 |
| main gate | 39.1 | 247 | 34.1 |
| crowd 30 (2 runs) | 39.0 / 38.8 | 390 | 34.1 |
| crowd 60 (2 runs) | 38.1 / 36.9 | 415 | 34.1 |

Level with Main Street and Night. Survival stages open the perk window (pause) at 30 s: crowd stages must finish before it.

## Black screen for 5 minutes at launch (2026-12-12)

One launch of the dev APK without adb stood still for 291 s between creating the swap chain and loading the first scene, then went on
by itself; no errors. The build had `ConnectWithProfiler`: the player looks for the Editor PC while starting (127.0.0.1, then every IP
of the PC). Relaunches without adb: +10 s with that flag, 0 without it. The 5 minutes did not reproduce; suspect = that connection going
through the VPN on the phone (released ~300 s after it was opened, like an idle timeout) — not proven. The flag is removed from
`AndroidBuild`; attach from the Profiler window instead. Seen again without the flag → the cause is elsewhere, pull logcat
(`logcat -d -v time`) before relaunching.

## Tunnel and trailer park (2026-12-13, Moto G31, presets `status_tunnel` / `status_trailerpark`, Low, 60 fps cap)

Dev build, one pass, level spawns off, battery 23.5 °C, thermal 0.

| Level | Stage | fps | draws | p95 / p99, ms |
|---|---|---|---|---|
| Tunnel | start / parcels / ice / oil / run | 39.0 / 39.1 / 38.7 / 39.0 / 39.1 | 181 / 188 / 191 / 187 / 152 | 34 / 34–51 |
| Tunnel | run + 30 mobs | 38.1 | 182 | 34 / 51 |
| Trailer park | start / park / barrier / lot | 39.1 / 39.2 / 38.9 / 39.1 | 163 / 191 / 173 / 129 | 34 / 34 |
| Trailer park | park + 32 mobs | 37.7 | 218 | 34 / 51 |

Shadows, lights and the see-through hole off change nothing measurable. `lot-crowd` is not valid: the crowd stayed in the park, off screen.
Not covered: the boss with his wave, level6's blackout, Medium/High.

## Convoy and Key level (2026-12-21, Moto G31, presets `status_convoy` / `status_key` / `key_boss`, Low, 60 fps cap)

Dev build, battery 27–29 °C, thermal 0.

| Level | Stage | fps | draws | p95 / p99, ms |
|---|---|---|---|---|
| Key | p1 / p2 / p3 | 38.8 / 38.5 / 38.2 | 346 / 283 / 259 | 34 / 35–51 |
| Key | p1 + 25 mobs | 37.3 | 421 | 34 / 85 |
| Key | boss / boss below 25 % + 21 mobs | 38.5 / 37.6 | 363 / 551 | 34 / 51 |
| Convoy | gate / start, calm pass | 37.3 / 36.1 | 289 / 263 | 34 / 68, 51 |
| Convoy | gate + 30 mobs (2 passes) | 31.6 / 33.4 | 342 / 335 | 35 / 119, 34 |
| Convoy | gate + 33 mobs, no shadows | 38.3 | 220 | 34 / 51 |
| Tunnel (same evening) | all stages, 30 mobs included | 38.6–39.1 | 127–188 | 34 / 34–51 |

**Convoy dips.** In all but the calmest runs the fps falls for 5–30 s to 9–20 (frames of 100–370 ms), then recovers in the same scene: runs
`20261221-141234` (gate 13 fps), `-141944` (10.8), `-142257` (three dips), `-142646` (28 fps average). Not the shadows (a dip with them off too),
not heat, not ECS (3–10 ms); the time is spent waiting for the GPU. In the monitored run (`-142257`) the dips came together with the phone writing
to swap (SwapFree −100…−200 MB in a few seconds, MemAvailable down to 170 MB). Memory of the game is the same on every level (~1 GB PSS:
Convoy 1028, Key 1027, Main Street 1040, Tunnel 985 MB), so the level is not the one using more. Not proven: that swapping is the cause, and
why Convoy shows it most (its share of triangles is 450k against 26–88k on Key / Tunnel). Next: repeat after a phone reboot, a release build.

Cheap win for Convoy: the shadows of the column and its infantry (32.5 → 38.3 fps with a crowd, 450k → 210k triangles without mobs). Done on 2026-12-21 (blob shadows in `ConvoyTraffic`), not measured on the phone yet.
