# Device benchmark (agent-driven graphics testing)

A repeatable in-game benchmark that an agent (Claude Code, the `/adb` skill in `.claude/skills/adb/`) starts on an
Android phone over adb, without touching the phone: build → install → run stages → read numbers and screenshots →
change something → repeat. Investigation log and past numbers: `Docs/MobilePerf.md`.

## How a run works

1. The host pushes a config to `/sdcard/Android/data/com.ciprosoft.crowds/files/bench.txt` and launches the app
   (`Tools/Android/bench.sh`).
2. `MainMenuController.Start` → `BenchConfig.TryConsume()` reads and **deletes** the file (the next normal launch is a
   normal game), finds the level by `LevelDefinition.Id` (asset name) in the campaign or survival library and plays it
   like the menu button would. `level=menu` benchmarks the menu itself (3D backdrop).
3. `EntryPoint.InitializeAsync`, after the curtain lifts → `BenchRunner.StartIfPending(world, player)`.
4. `BenchRunner`:
   - `spawns=0` (default): deletes the `SpawnPointComponent` / `GroupSpawnPointComponent` entities, so no level mobs
     appear; `god=1` (default): player health pinned at 1e6 every frame. Nobody touches the phone → the player stands
     still at `LevelRoot.PlayerStart`, the camera at its normal framing.
   - warmup → for each stage (× `repeat`): apply render keys (`base` + stage, through
     `DevPerfOverrides.ApplyLines` — build settings first, then the keys; `perf.txt` is ignored during the run), crowd
     (`crowd=N`: spawns up to N mobs on a golden-angle ring of `radius` m via `MobSpawnSystem.CreateMob`, 8 per frame;
     mobs are never removed, so crowd stages go last), teleport (`at=x:z`) → settle → measure → screenshot (pass 1).
   - Writes `files/bench/result.txt`, `summary.csv`, `<stage>.jpg`, then `done.txt` (`ok` or `fail: reason`), logs
     `[Bench] DONE`, `Application.Quit()` (`quit=0` keeps it running).
5. The host polls `done.txt` (or the process dying = crash), pulls the folder to `Builds/Bench/<time>-<preset>/` with
   `logcat.txt`, `crash.txt`, `device.txt` (battery temperature and thermal status before/after).

Measured per stage: fps, frame avg / p50 / p95 / p99 / max (unscaled delta), frames > 50 ms, main / render thread
(`ProfilerRecorder`), GPU (FrameTimingManager — `?` on the Moto G31), draws / batches / setpass / triangles, GC
alloc per frame, mob count, the live render config (`DevPerfOverrides.Describe`) and the `engine avg` marker line
(`HitchMonitor.EngineMarkers`: URP loop, culling, present waits, canvases, animators, particles, navmesh…). Render
counters and thread markers need a Development build; a release build still gives the frame-time numbers.

Config format: the summary of `Assets/_Scripts/Bench/BenchConfig.cs`. Render keys: those of `perf.txt` (scale,
upscale, hdr, shadows, shadowres, post, decals, fps) plus `aa=none|fxaa|smaa|taa` (game camera AA) and
`fx.<VolumeComponent>=0|1` (e.g. `fx.Bloom=0`, every Volume in the scene; the result header lists the volume components
in use), `lights=0|1` (every point/spot light), `sun=0|1` (directional lights), `fog=0|1` (RenderSettings.fog), `lightrange=k` (point/spot ranges × k),
`perobj=N` (additional lights per object; Forward path only), `cut=0|1` (see-through hole: 0 = never cut, 1 = always
cut, i.e. without `SeeThroughCulling`), `split=0` (occluders over the player cut on their whole surface), `texlimit=N` (global texture mip limit), `cloudthin=0` (mob fog clouds at full rate, no `MobCloudThinningSystem`), `particles=0|1` (every particle system renderer; crowd
stages re-apply their keys once the crowd has spawned, so object keys reach the new mobs), `hide.<ObjectName>=1` (the
renderers under the scene objects of that name), `flatblood=0|1` (new stains as projectors / one flat mesh). `quality=low|medium|high` (whole run, not saved) sets the
graphics quality (`Docs/GraphicsQuality.md`); without it the phone's own setting is measured. Stage keys besides `crowd`, `at`, `mob`: own `settle=` / `measure=`, and
`intro=fight|storm|ending` on the story intro (the run also finds it, though it is in no level list; god mode covers the
allied soldiers too and ends with `intro=ending`); with `spawns=1`: `wave=level7` jumps to that stage of the level, `hurt=0.45` = every mob down to that share of its health at the start of the measure, `kill=30` = from
that second of the measure on every mob dies (ends the wave / the boss; the win of a bench run is not recorded).
Presets: `Tools/Android/bench/*.txt` (`smoke`, `render_ab`, `post_breakdown`, `post_upscale`, `crowd`, `menu`,
`night`, `night_breakdown`, `night_lights`, `night_range`, `toxic`, `mob_types`, `lowend_tutorial` / `lowend_night`,
`seethrough_tutorial` / `seethrough_night`, `winter`, `winter_fight`, `clouds`, `gunner`, `blobs` / `blobs_night` — a screenshot of mobs
spread on a ring, settle 0.3 s, for ground-level visuals under them). With `spawns=0` the run also kills mobs already on the level when it starts, and every
stage begins with the player teleported back to the start point (mobs push the player and the camera follows);
config `pin=1` holds the player there every frame, so a crowd can't move the camera during a stage. First findings: `Docs/MobilePerf.md` ▸ Benchmark results.

**Without a phone** (gameplay checks, not numbers): write the preset to `Temp/AgentBridge/bench.txt`, then
`editor_build.sh "menu:Tools/Crowds/Debug/Play Bench Request"` (`BenchPlayMode`): Play mode from the menu scene, muted, in the background,
leaves by itself; output in `persistentDataPath/bench`. `film=4` (any run) saves that many pictures per second of the measures.

Host shell note: in this repo's Git Bash, `\\n` inside a heredoc-fed Python script reached Python as a real newline
(that broke a C# string once). Edit C# with the Edit tool, not with inline Python replacements.

Render keys work on device builds only (in the editor they would change the URP asset on disk; the run logs a
warning and measures the build settings). The bench itself works in release builds too (`DevPerfOverrides.Ensure`).

## Building from the agent while the Editor is open

Batch mode can't open a project the Editor holds. `AgentBuildBridge` (Editor, `[InitializeOnLoad]`) polls
`Temp/AgentBridge/request.txt` once a second: `compile` | `build-dev` | `build-release` (a `-gles3` suffix builds with
OpenGL ES 3 instead of Vulkan; the API list is restored and saved after) | `menu:<Editor menu path>` (compile,
then run that menu item, e.g. a builder) → `AssetDatabase.Refresh` +
`RequestScriptCompilation` (state in `SessionState`, survives the domain reload) → compiler errors, or
`AndroidBuild.Build` → `result.txt` (`status=ok|fail`, `apk=`, errors). `status.txt` shows the step. Waits while in Play
mode. Toggle: **Tools ▸ Crowds ▸ Debug ▸ Agent Bridge Enabled**. Host side: `bash Tools/Android/editor_build.sh <request>`
(falls back to batch mode when the Editor is closed). The bridge needs one compile by the Editor itself after it is
first added (focus Unity once).

## Files

- `Assets/_Scripts/Bench/BenchConfig.cs` — config parse, `Pending` (static, survives scene loads), `Fail`.
- `Assets/_Scripts/Bench/BenchRunner.cs` — the run.
- `Assets/_Scripts/ECS/DevPerfOverrides.cs` — `Ensure`, `ApplyLines`, `RestoreBuild`, `BenchControlled`.
- `Assets/_Scripts/ECS/HitchMonitor.cs` — `EngineMarkers` is `internal` (+ `ClearSums`) for reuse.
- `Assets/_Scripts/Editor/AgentBuildBridge.cs`, `AndroidBuild.Build` is `internal`.
- `Tools/Android/bench.sh`, `Tools/Android/editor_build.sh`, `Tools/Android/bench/*.txt`.

## Limits / ideas

- One static view per stage (`at=` for others); no camera fly-through yet.
- Level scripts still run (stage timers, tutorial objectives); with no spawns a quota/cleared condition may advance a
  stage or even win the level during a long run — keep runs short or pick survival levels.
- Next: a low-end quality preset key (`quality=`), toggling individual renderer features by name.
