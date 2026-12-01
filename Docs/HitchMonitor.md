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

Reading it: ECS ≈ frame → the top system is the culprit; `collections > 0` → GC pause; `main ≫ ECS` without GC → Unity work outside
the systems (rendering, physics, animators, navmesh carving, editor shader compile, console spam) — record the frame in the
Profiler, where the systems appear as `ECS.*` markers; `render ≫ main` → render thread / GPU. `main`/`render`/`gc alloc` come from
`ProfilerRecorder` and are missing (`?`) in non-development builds.
