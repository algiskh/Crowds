# Analytics (service-agnostic shell)

No analytics service is connected yet. The game reports to one static facade, `Analytics`
(`Assets/_Scripts/Analytics/`). Service adapters (`IAnalyticsBackend`) plug into it, and it keeps a local summary in
PlayerPrefs, so the numbers exist even with no service.

## What is collected

| Question | Where to read it |
| --- | --- |
| How many times the game was launched | `app_launch.launch_index`, user property `launches`, `AnalyticsLocalStats.Launches` |
| Sessions and the longest one | `session_start` / `session_end.duration_s`, user property `longest_session_s`, `LongestSessionSeconds`, `TotalPlaySeconds` |
| How far the campaign got | `campaign_progress` (first win of a level further than before), user property `campaign_furthest` (levels completed), `FurthestCampaignIndex/Level` |
| How often each level was started | `level_start` (`level_id`, `mode`, `attempt` = n-th start of that level), `LevelAnalytics.Starts` |
| How runs end | `level_end.result`: `win` / `death` / `quit` (pause menu) / `abandoned` (app closed or killed mid-run) |
| Survival stats | `level_end` with `mode=survival`: `duration_s` (game time), `kills`, `stage` (furthest `DifficultyLevel`), `weapon`, `new_record`; per level locally: starts, deaths, total / best time, best kills, best stage |

A **session** is foreground time. Going to the background for ≥ 30 s (`Analytics.NewSessionAfterBackgroundSeconds`)
ends it, and coming back starts a new one. A shorter interruption (a notification, a call) continues it. Android
often kills a backgrounded app without `OnApplicationQuit`, so on every pause the facade writes snapshots of the
session and of the active run (`analytics.pending_session`, `analytics.pending_run`). The next launch reports them
as `session_end` / `level_end result=abandoned` with `recovered=true`.

Run time is game time (`RunStatsComponent.Time`: the pause and the fail sequence don't count). `level_start.load_s`
is the loading-curtain time.

## Events

| Event | Parameters |
| --- | --- |
| `app_launch` | `launch_index`, `first_launch`, `days_since_first`, `platform`, `version` |
| `session_start` | `session_index` |
| `session_end` | `session_index`, `duration_s`, `levels_played`, `recovered` |
| `level_start` | `level_id`, `mode` (campaign/survival), `level_index` (position in its menu library, −1 = scene started directly), `attempt`, `load_s` |
| `level_end` | `level_id`, `mode`, `level_index`, `result`, `duration_s`, `kills`, `stage`, `weapon`, `attempt`, `new_record`, `recovered`, `killer` (death: the last hit), `damage_by` (top 5 sources of lost health: `Fast:80,explosion:45`; mob id (also for its grenades and melee strikes), `own_grenade`, `bullet`, `explosion` (barrels), `poison`, `melee`, `boss`; `DamageSystem` → `PlayerDamageStatsComponent`) |
| `campaign_progress` | `level_id`, `level_index`, `levels_completed` |
| `campaign_bonus` | `level`: the death that gave the campaign bonus of the day (`Docs/DailyBonusFeature.md`) |

User properties: `launches`, `campaign_furthest`, `longest_session_s`. The install id is an anonymous GUID in
PlayerPrefs (`analytics.install_id`). Names follow the strictest common limits (snake_case, ≤ 40 chars,
≤ 25 parameters per event), so they map 1:1 to Firebase / GameAnalytics / AppMetrica.

## Code

- `Analytics` boots itself before the first scene (`RuntimeInitializeOnLoadMethod`). It handles launches, sessions
  and recovery, and creates the hidden `AnalyticsLifecycle` object for `OnApplicationPause`/`OnApplicationQuit`.
- Hooks:
  - `EntryPoint.InitializeAsync` sends `LevelStarted` after the curtain lifts. `GameSession.SelectedLevelIndex` is set
    by `MainMenuController.Play`.
  - `CheckEndSystem` sends `UpdateRun` every frame (time, kills, current stage; no allocations) and
    `ReportRunEnd(Win/Death)`. Win/Death is sent after `RecordSurvival`, so `new_record` is known.
  - `PauseMenuSystem` sends `ReportRunEnd(Quit)`.
- `LevelEnded` runs once per run. A new `LevelStarted` closes a still-open run as `abandoned`.
- Local summary: `AnalyticsLocalStats` (`analytics.v1` JSON). It has per-level-and-mode `LevelAnalytics`.
  **Tools ▸ Crowds ▸ Debug ▸ Analytics ▸ Log Local Stats** prints it, and **Reset Local Stats** clears it (outside Play Mode).
- In the Editor and development builds, `ConsoleAnalyticsBackend` logs every event as `[Analytics] <event> k=v …`.

## Connecting a service

1. Write an adapter: `class FirebaseAnalyticsBackend : IAnalyticsBackend`. Map `Track` to the SDK's log-event call,
   `SetUserProperty` to its user property, and `Flush` to its dispatch (if it has one). Convert the parameter types
   (string / int / long / float / bool) as needed.
2. Register it after the SDK is initialised: `Analytics.AddBackend(new FirebaseAnalyticsBackend())`. You can do it
   from your own `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` or from the SDK's ready callback. The first 32
   events since boot (launch, session start, recovered ones) are replayed to a late backend, so the launch isn't
   lost.
3. Custom events: `Analytics.Track("name", new Dictionary<string, object> { … })`.

Ask the user (GDPR / Google Play Data safety) before sending to a real service if it collects device ids. The
shell itself sends nothing anywhere.
