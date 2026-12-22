# Analytics (service-agnostic shell)

The game reports to one static facade, `Analytics` (`Assets/_Scripts/Analytics/`). Service adapters (`IAnalyticsBackend`)
plug into it, and it keeps a local summary in PlayerPrefs, so the numbers exist even with no service. Adapters for
AppMetrica and AppsFlyer are written but stay off until their SDK, define and key are added (see [Services](#services);
plan: `Docs/tasks/T-020.md`).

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
| `perk_offer` | `offer`: perk ids of the cards shown, comma-separated (`PerkSystem`, `Docs/PerkFeature.md`) |
| `perk_reroll` | `offer`: the new cards after a reroll paid with a rewarded video |
| `perk_pick` | `perk` (the id taken), `offer` (the cards it was taken from) |
| `ad_rewarded_show` | `placement`: `perk_reroll` / `checkpoint_respawn` (`demo` in the `-adsTest` APK) (`RewardedAds.Show`) |
| `ad_rewarded_result` | `placement`, `rewarded` (true only when the reward was earned) |
| `ad_revenue` | `placement`, `format` (`rewarded`), `value` (currency units), `currency`, `precision`, `network`, `ad_unit`: one paid impression, from the network's revenue callback (`RewardedAds.ReportRevenue`); AppMetrica / AppsFlyer get it through their ad revenue API instead |
| `checkpoint_respawn` | `level` (`LevelDefinition` asset name), `stage`, `respawns` (n-th respawn of the run), `free` (the free one of the day), `source` (`fail_window` / `pause_menu`), `deaths` on this checkpoint (`CheckpointSession`, `Docs/CheckpointFeature.md`) |

User properties: `launches`, `campaign_furthest`, `longest_session_s`, `store` (`googleplay` / `rustore` / `none`). The install id is an anonymous GUID in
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

## Services

Two adapters are in the code, both off by default: **AppMetrica** (whole event stream) for the first release in both
stores, **AppsFlyer** (attribution, key events only) for Google Play once paid acquisition starts. Neither SDK is in
the project yet: without the SDK, its define and a key the game runs exactly as before, and nothing is logged as an error.

| Piece | What it does |
| --- | --- |
| `AnalyticsServices` | Called at the end of `Analytics` boot. On a device (not the Editor) it loads `Resources/AnalyticsSettings`, resolves the plan for this store (`StoreBuild` from the `STORE_*` define) and adds the backends once consent allows; consent changes later pause / resume them. Development builds log `[Analytics] services (store): …` once. |
| `AnalyticsSettings` | ScriptableObject `Assets/Resources/AnalyticsSettings.asset` (**Tools ▸ Crowds ▸ Debug ▸ Analytics ▸ Settings Asset** creates / selects it): keys and per-store switches. No asset or an empty key = that service off. |
| `AppMetricaBackend` | `AppMetrica.Activate(new AppMetricaConfig(key))` (install id as profile id, 30 s session timeout like the facade, no location), `ReportEvent(name, json)` (params as a JSON object, `AnalyticsJson`), user properties as custom string profile attributes, `ReportAdRevenue`, `SendEventsBuffer` on pause / quit, `SetDataSendingEnabled` on consent changes. |
| `AppsFlyerBackend` | Only `campaign_progress` → `af_level_achieved` (`af_level`, `level_id`), `ad_rewarded_result` with `rewarded=true` → `af_ad_view`, and ad revenue (`logAdRevenue`). The install is counted by the SDK itself on start. Install id as customer user id. Events before the (async) start are queued. Never in the RuStore build. |
| `AnalyticsConsent` | The gate: `Set(true/false)`, `Reset()`, `State` (PlayerPrefs), `Changed`. |
| `IAdRevenueBackend` / `AdRevenueEvent` | Optional backend interface for an ad revenue API; others get `ad_revenue` as a plain event. |

### Defines (Player Settings ▸ Scripting Define Symbols, Android), set by hand after importing the SDK

- `CROWDS_APPMETRICA` — AppMetrica Unity plugin (`io.appmetrica.analytics`, namespace `Io.AppMetrica`) is imported.
- `CROWDS_APPSFLYER` — AppsFlyer Unity plugin 7.x (`AppsFlyerSDK`: `init` / `start` / `logEvent`, async `Awaitable`).
  Add `CROWDS_APPSFLYER_V6` too for a 6.x plugin (`initSDK` / `startSDK` / `sendEvent`). The code ignores AppsFlyer
  under `STORE_RUSTORE` even with the define.

All SDK calls sit inside `#if` on these defines, so the project compiles with or without the SDKs.

### Per store

| Build | AppMetrica | AppsFlyer | Consent before start (default) |
| --- | --- | --- | --- |
| Development (Build Android, `build-dev`, Editor: none) | development key, if set | only with *AppsFlyer Development Builds* | no |
| RuStore (`STORE_RUSTORE`, release APK) | release key | never (stripped, AppsFlyer doesn't serve Russia) | no (privacy policy) |
| Google Play (`STORE_GOOGLEPLAY`, AAB / test APK) | release key (test APK: development key) | when *AppsFlyer Google Play* is on | **yes**: waits for the UMP form (T-018) |

Each line of the table is a switch in `AnalyticsSettings`. The Android build logs the resolved plan
(`[AndroidBuild] Analytics (store, release): …`) and warns when a key is set but the SDK define is missing.

Keeping SDKs out of store builds (`AndroidStoreBuild`, next to the Yandex stripping):

- AppsFlyer, RuStore build: every `PluginImporter` under `Assets/AppsFlyer/` or named `*appsflyer*` / `af-android-sdk*` gets an
  include delegate that skips it; the `crowds-no-appsflyer` Gradle marker guards its dependencies in `mainTemplate.gradle`
  (commented template there — fill in the versions from the plugin's dependencies file). If the plugin has an `.asmdef`, add
  `"defineConstraints": ["!STORE_RUSTORE"]` to it, like `YandexMobileAds.asmdef`.
- AppMetrica is allowed everywhere. Its native library `io.appmetrica.analytics:analytics` was only in the Yandex block
  (Yandex Ads needs it); now it is also added when the project has `CROWDS_APPMETRICA` (`crowds-appmetrica` marker), so the
  Google Play build gets it too. Match its version to the plugin's.
- The project doesn't use EDM4U (External Dependency Manager): Gradle dependencies are written by hand. If a plugin import
  brings EDM4U, it may resolve `YandexMobileadsDependencies.xml` into `**DEPS**` and put Yandex back into the Google Play
  build — turn its auto-resolution off or remove what it adds, then check the Google Play APK for Yandex classes.

### Consent

`AnalyticsConsent` holds the player's answer (`Unknown` / `Granted` / `Denied`, PlayerPrefs `analytics.consent`). Where
`AnalyticsSettings` says consent is required (by default Google Play only) the SDKs start after `AnalyticsConsent.Set(true)`;
an explicit `Set(false)` stops them in every store (AppMetrica `SetDataSendingEnabled(false)`, AppsFlyer `stop(true)`).
There is no UI: the UMP form from T-018 calls `Set(true)` when the player agreed or consent isn't required for them
(outside the EEA/UK), `Set(false)` on refusal. With consent required, AppsFlyer also reads the UMP TCF string
(`enableTCFDataCollection`). Until that form exists, the Google Play build sends nothing (or untick *Consent Required Google Play*).
**Tools ▸ Crowds ▸ Debug ▸ Analytics ▸ Reset Consent** clears the answer on this machine.

### Ad revenue

`RewardedAds.ReportRevenue(value, currency, precision, network, adUnitId)` (or `ReportRevenueMicros` for AdMob's
`AdValue.Value`) — call it from the ad provider's paid-impression callback (AdMob `OnAdPaid`, T-018). It uses the
placement being / last shown and goes to `Analytics.ReportAdRevenue`: AppMetrica `ReportAdRevenue`, AppsFlyer
`logAdRevenue`, other backends an `ad_revenue` event. Not for Yandex Ads while AppMetrica runs: the Yandex SDK reports its
revenue to AppMetrica itself (double counting).

### How to enable AppMetrica

1. Create the app in AppMetrica (one app for both stores is fine — the `store` user property splits them; a separate
   test app for development builds keeps the data clean).
2. Import the AppMetrica Unity plugin; add its Android dependency versions to `mainTemplate.gradle` (see above).
3. Add `CROWDS_APPMETRICA` to the Android scripting defines.
4. **Settings Asset** → fill *App Metrica Api Key* (release) and *App Metrica Development Api Key*.
5. Build a development APK: logcat shows `[Analytics] services (none): AppMetrica on…` and the events appear in the
   AppMetrica dashboard (a few minutes' delay).
6. Data safety / privacy policy: AppMetrica collects device ids (advertising id), app activity, crash logs.

AppsFlyer: the same with `CROWDS_APPSFLYER`, *Apps Flyer Dev Key*, *Apps Flyer Google Play* on, and the Gradle block
uncommented.
