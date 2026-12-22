# Loading Screen (scene-transition curtain) — Reference

A full-screen "curtain" covers the gap between leaving the menu (or restarting) and the gameplay
level being **fully initialized and rendered by the camera**. Without it the player sees a black/
frozen frame while `EntryPoint` instantiates the level and bakes the NavMesh. The curtain also let
us make the boot **non-blocking**, so the indicator keeps animating instead of freezing.

## Flow

```
MainMenu.Play  /  FailWindow.Restart  /  WinWindow.Restart
   └─ LoadingScreen.Show()                  ← persistent curtain (DontDestroyOnLoad), opaque
   └─ SceneManager.LoadSceneAsync(...)       ← async so the curtain renders BEFORE the heavy load

gameplay scene loads → EntryPoint.Awake:
   LoadingScreen.Show()                      ← idempotent (already up from the caller / editor direct-play)
   InitializeAsync() runs step-by-step, yielding a frame between steps:
     1. LoadLevel()               Instantiate level prefab            → progress 0.2
     2. SetupSpawnData()          pools/player/UI/spawn points        → progress 0.5
     3. RebuildNavMeshAsync()     async NavMesh bake (non-blocking)   → progress 0.8
     4. RegisterSystems()         _initialized = true (systems run)   → progress 1.0
     5. yield frame + WaitForEndOfFrame        ← camera renders the real level
   LoadingScreen.HideAndDestroy()            ← fade out (0.25 s) then Destroy
```

`Update` runs `_systems.Run()` **only after `_initialized`** — the world doesn't tick until the level
is built.

## Preloader (first scene of the build, T-008)

`Assets/Scenes/Preloader.unity` = scene 0: a camera in `NeonPalette.Background` and `Boot/Preloader.cs`, no references to game assets, so
the curtain is up right after Unity's splash (same colour, `AndroidBuild.ApplySplash`) and not after the heavy `MainMenu` has loaded.
Built by **Tools ▸ Crowds ▸ Content ▸ Build Preloader** (`PreloaderBuilder`: scene, `Resources/Boot`, scene order, splash colour).

- **Normal launch**: curtain → one drawn frame → `LoadSceneAsync(MainMenu)` with progress. `MainMenuController.LiftCurtainAsync` lifts the
  curtain once at least 3 frames were drawn and the last one took < 0.1 s (backdrop uploaded), 3 s at most.
- **First launch** (`IntroLevel.Seen` unset, no `bench.txt`): straight into the intro, the menu is not loaded. The level comes from
  `Resources/Boot/Intro` (`BootAssetRef`, that level only). `GameSession.SelectedLibrary` is then empty; `IntroSystem` loads the campaign
  library (`Resources/Boot/Campaign`, every level behind it) on the player's death and its white veil waits for it (`BootAssets`).
  `AndroidBuild` refreshes both references from `CampaignLevelLibrary` before each build.
- `MainMenuController` keeps its own first-launch check for Play mode started from `MainMenu`.
- **`[Boot]` log** (`BootLog`): "preloader on screen" and "menu ready" / "level ready", seconds since engine start and, on Android, since
  process start.
- `LoadingScreen.Show()` during the fade-out brings the curtain back (a level started while the menu's curtain was leaving).

## Why the boot had to become async

The old boot did everything in one synchronous `EntryPoint.Awake` (`LoadLevel` → `SetupSpawnData`
→ `RegisterSystems`). While `Awake` blocks the main thread **nothing renders**, so any curtain would
just freeze on its last frame and jump. Two fixes make the curtain actually animate through the load:

1. **`Awake` no longer blocks** — it creates the world, shows the curtain, and kicks off
   `InitializeAsync().Forget()` (UniTask). Heavy steps are spread across frames with `UniTask.Yield`.
2. **The NavMesh bake is async** — the biggest single-frame hitch. `NavMeshManager.Configure(sectors,
   bake:false)` now only assigns sectors; `RebuildNavMeshAsync()` does the initial bake via
   `NavMeshSurface.UpdateNavMesh(navMeshData)` (returns an `AsyncOperation`, awaited with UniTask).

Runtime sector rebuilds during gameplay (`CheckSectorSystem`) still use the synchronous
`RebuildNavMesh()` — they're incremental and cheap.

The curtain animates on `Time.unscaledDeltaTime`, so it keeps spinning even at `Time.timeScale == 0`
(e.g. restart from the paused fail/win window).

## Files

| File | Role |
|------|------|
| `UI/LoadingScreen.cs` | The curtain. Runtime-built (no prefab), `DontDestroyOnLoad`, canvas `sortingOrder 30000` (above everything), `CanvasGroup.blocksRaycasts` on. Static API `Show()` / `SetProgress(0..1)` / `HideAndDestroy()`. Visuals: **spinner** (a turning gear under a still skull), **UniText** "LOADING" with running dots, and a **progress bar**. |
| `ECS/EntryPoint.cs` | `Awake` → `LoadingScreen.Show()` + `InitializeAsync().Forget()`. `Update` gated on `_initialized`. `InitializeAsync` walks the steps, reports progress, and hides the curtain after `WaitForEndOfFrame`. |
| `NavMeshManager.cs` | `Configure(sectors, bake = true)` — pass `bake:false` to skip the sync bake. `RebuildNavMeshAsync()` returns the bake `AsyncOperation`. |
| `UI/MainMenuController.cs` | `Play` → `LoadingScreen.Show()` + `LoadSceneAsync`. |
| `UI/FailWindow.cs`, `WinWindow.cs` | `Restart` → `LoadingScreen.Show()` + `LoadSceneAsync`. |

## UniText at runtime (init-order caveat)

A `UniText` added by code does **not** auto-assign its font (that auto-fill is editor-only), so
`LoadingScreen` pulls `UniTextSettings.DefaultFontStack` / `DefaultAppearance` from the project's
`UniTextSettings.asset` (under `Assets/UniText/Resources/`). Both must stay assigned there or the
label renders nothing.

The `Appearance` **setter** touches the internal `fontProvider`, which is `null` until the
component's first rebuild — yet the renderer needs `Appearance` non-null on frame one
(`UniTextFontProvider.GetMaterials` dereferences it). The setter writes its backing field *before*
that null deref, so `LoadingScreen` assigns `Appearance` inside a `catch (NullReferenceException)`:
the field lands, the provider picks it up when it's built next frame, and the expected NRE is
swallowed. See the comment in `LoadingScreen.Build()`.

*Alternative if that internal dependency ever breaks:* make `LoadingScreen` a prefab under a
`Resources/` folder (wire the `UniText` + spinner in the editor) and have `Show()` do
`Resources.Load` + `Instantiate` instead of building the UI in code.

## Requirements

- **Both scenes in Build Settings** — `SampleScene` (loaded by name from the menu) and the reload
  targets (`FailWindow` by build index, `WinWindow` by name). A missing scene makes `LoadSceneAsync`
  throw.
- `UniTextSettings.asset` must keep a **default font stack + appearance** assigned (see above).

## Spinner sprites

Two layers of one size and centre in `Assets/Resources/UI/`, made from the badge `LoadingSpinner.png` by
`ArtSource/make_loading_spinner.py`: `LoadingSpinner_Gear` turns, `LoadingSpinner_Skull` stands still on it (a sibling object, not a
child). Without the gear sprite the curtain falls back to the builtin *Knob* circle with a rotating gap. The whole badge is still the
source of the app icons (`ArtSource/make_app_icon.py`).

## Tuning (`UI/LoadingScreen.cs`)

- `GearResourcePath` / `SkullResourcePath` — Resources paths of the two layers.
- `SpinnerDegreesPerSecond` (90) — gear speed, `SpinnerSize` (120).
- `SortingOrder` (30000) — keep above any in-game canvas.
- `FadeOutDuration` (0.25 s) — reveal fade.
- Progress milestones (0.2 / 0.5 / 0.8 / 1.0) are set in `EntryPoint.InitializeAsync`.

## Notes

- `LoadingScreen.Show()` is idempotent and the object survives scene loads, so the menu and the new
  scene's `EntryPoint` can both call it without double-spawning; whoever finishes init calls
  `HideAndDestroy()`.
- The level `Instantiate` and `PrewarmMobPool` are still single-frame operations (the spinner may
  briefly pause on them), but the screen stays covered. If they become a visible stall, chunk mob
  prewarm/spawning across frames next — the async NavMesh bake already removed the largest hitch.
- No automated tests — verify in Play mode: menu → level, and a fail/win → restart. Confirm the
  spinner spins, the UniText label renders, and the curtain fades only after the level is visible.

## Warm-up step (`PoolPrewarmer`, added 15.11.2026)

`InitializeAsync` now runs a warm-up step between the navmesh bake and system registration:

1. It binds the player's agent to the fresh navmesh (`NavMeshAgent.Warp`).
2. It awaits `PoolPrewarmer.RunAsync` (`ECS/PoolPrewarmer.cs`). This fills the pools with:
   - effects: N per `EffectsHolder` id;
   - decals: N per `DecalsConfigHolder` id;
   - bullets: N per projectile prefab, into `BulletPoolComponent.ByPrefab` (moved out of `BulletSystem`);
   - loot pickups.

One instance of each kind is shown silently next to the player for 3 rendered frames under the curtain (`SceneEffect.BeginWarmUp`/`EndWarmUp` turn audio off). This compiles shaders and pipeline states during loading instead of on the first explosion, decal or bullet.

The counts and an optional recorded `ShaderVariantCollection` live in the `MainHolder` "Warm-up" box. To record a collection: play the level, then Project Settings ▸ Graphics ▸ Shader Loading ▸ Save to asset.

Progress milestones are now 0.2 / 0.5 / 0.7 / 0.8 / 1.0.

## Shader compilation wait (editor only, added 22.11.2026)

In the editor, shaders compile asynchronously. Until a variant is ready, Unity draws it as a cyan placeholder. The
whole Infinite Scroll level showed up cyan for about a second after `Crowds/Lit See-Through` arrived.

`InitializeAsync` step 3c (`EntryPoint.WaitForShaderCompilation`) now runs right after the pool warm-up and before
`RegisterSystems`, so nothing plays behind the curtain:

- it yields 3 frames, so the camera rendering behind the curtain requests every visible variant;
- it then waits while `ShaderUtil.anythingCompiling` is true (60 s cap);
- it renders one more frame before the boot goes on.

In builds this step is a no-op, because the variants are prebuilt.
