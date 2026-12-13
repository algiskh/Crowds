# Hitch monitor (frame spike logger)

Finds the cause of random stutters. Every slow frame produces one `[Hitch]` warning in the console / `Player.log`.

| Part | File | Role |
|---|---|---|
| `ProfiledEcsSystems` | `_Scripts/ECS/ProfiledEcsSystems.cs` | `EcsSystems` subclass used by `EntryPoint`. While the monitor is on, `Run()` times every run system (Stopwatch) and wraps it in a `ProfilerMarker` `ECS.<SystemName>` (a second slot of the same type gets `#2`, e.g. `CameraShakeSystem#2`), keeping EcsLite's leak check. Off → plain `base.Run()`. |
| `HitchMonitor` | `_Scripts/ECS/HitchMonitor.cs` | Runtime object created by `EntryPoint` after `RegisterSystems` (editor and Development builds only). `DefaultExecutionOrder(-10000)`: in its `Update` it evaluates the frame that just ended. A frame is a hitch when it's ≥ threshold **and** ≥ 1.8× the running average (hitches don't feed the average; gaps > 3 s — editor pause, alt-tab — are ignored). |
| Settings | `EntryPoint` → Debug: `_logHitches` (default on), `_hitchThresholdMs` (default 40) | |
| Notes | `HitchMonitor.Note(text)` / `NoteInstantiate(kind, prefab)` | Heavy one-off events tagged on the current frame: runtime `Instantiate` on pool misses (mob, bullet, effect, decal, breakable), synchronous navmesh rebuild with its duration (`NavMeshManager.RebuildNavMesh`), sector shift. Free while the monitor is off. Add a note wherever you suspect a spike. |

Report line:

```
[Hitch] #3 frame 4512 t=81.2s: 74.3 ms (avg 16.9) | main 73.8 render 6.1 | ECS 58.2 | gc alloc 12 KB, collections 0 | entities 812, mobs 64
  systems: CheckSectorSystem 55.10; MobPathfindingSystem 1.20; ...
  notes: sector shift; navmesh sync rebuild 54.8 ms;
```

Where the platform reports it, `gpu~` (GPU time) and `wait~` (main thread waiting to present) follow `render`; they arrive a few
frames late, so read them as "around this frame". An `engine:` line lists the engine markers that took 3 ms or more. Grave
bursts write their own `[Burst]` line (stage, grave, mobs) and leave a note.

Steady-state summary, every 5 s (also only in the editor and Development builds), for devices where every frame is slow and
nothing counts as a hitch:

```
[Perf] #3 t=15s: 13.2 fps, frame avg 75.8 max 120 ms | main 70.1 render 40.2 gpu 68.0 | ECS 21.4 | draws 410 batches 380 setpass 95 tris 310k | entities 900, mobs 80
  device: motorola moto g31, Mali-G52 MC2, Vulkan, screen 2400x1080, quality Mobile, renderScale 0.80, HDR True, MSAA 1
  systems avg: MobPathfindingSystem 6.10; MoveSystem 3.20; ...
```

An `engine avg:` line follows with the per-frame time of Unity engine markers looked up by name (PlayerLoop, Update,
URP render loop, `CullScriptable`, present/render-thread waits, canvases, animators, particles, navmesh AI, audio) —
where the main thread goes outside the ECS systems. Missing markers are skipped (lookup retried twice).

`gpu` comes from `FrameTimingManager` (Player Settings ▸ Frame Timing Stats, which `AndroidBuild.ApplySettings` turns on);
`?` = the device/API doesn't report it. `gpu ≈ frame` and well above `main` → GPU bound (resolution, post, shaders,
lights); `main ≈ frame` → CPU bound (see `ECS` and the systems; the rest is Unity: animators, NavMeshAgents, rendering
submission). On a phone, read it with `adb logcat -s Unity`. The device line is printed once, in the first summary.

Live render experiments on a device (Development builds, not in the editor): `DevPerfOverrides` (attached by the
monitor) watches `/sdcard/Android/data/<package>/files/perf.txt` once a second and applies its `key=value` lines over the
build's settings: `scale`, `upscale=linear|point|fsr|auto`, `hdr`, `shadows=<distance, 0 = off>`, `shadowres`,
`post`, `decals`, `fps`. A removed key goes back to the build value; deleting the file restores everything. Each
`[Perf]` summary then carries a `render:` line with the live state. Push with
`printf "scale=0.6\nupscale=linear\n" | adb shell "cat > /sdcard/Android/data/com.ciprosoft.crowds/files/perf.txt"`.

Reading it: ECS ≈ frame → the top system is the culprit; `collections > 0` → GC pause; `main ≫ ECS` without GC → Unity work outside
the systems (rendering, physics, animators, navmesh carving, editor shader compile, console spam) — record the frame in the
Profiler, where the systems appear as `ECS.*` markers; `render ≫ main` → render thread / GPU. `main`/`render`/`gc alloc` come from
`ProfilerRecorder` and are missing (`?`) in non-development builds.
