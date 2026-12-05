# Level progress (campaign stats in the menu)

In the campaign level list, completed levels show their icon **in colour** and a stats column on the right: **kills, time, last weapon** of the last winning run. Levels that aren't completed show a **greyscale** icon and only the title. Survival lists always show colour icons and, once a level has been played, its **best run** (see Survival below).

## Data

`Assets/_Scripts/Progress/LevelProgress.cs`:

| | |
|---|---|
| `LevelStats` | `LevelId`, `Completed`, `Kills`, `TimeSeconds`, `WeaponId` (`GunConfig.Id`), `Completions`, `UpdatedAtUtc` (Unix s, decides which copy wins in a merge) |
| `ILevelStatsStore` / `PlayerPrefsLevelStatsStore` | Local storage. One JSON string per level, key `progress.level.v1.<LevelId>` |
| `ILevelStatsRemote` | **Remote hook, not implemented.** `FetchAsync(levelIds)` and `PushAsync(stats)` (UniTask) |
| `LevelProgress` | Static facade: `Get`, `IsCompleted`, `RecordWin`, `SyncAsync`, `SetStore`, `SetRemote`, `FormatTime` |

`LevelId` = `LevelDefinition.Id`, which is the asset name (`Level_Key`, `Level_Hockey`, …). Renaming a definition asset loses its stats.

## Flow

- **Run time.** `RunStatsComponent` is a singleton created in `EntryPoint`. `CheckEndSystem` adds `GameDeltaTime` to it every frame, except during the fail sequence. Pause and frozen-world time don't count.
- **Win.** In `CheckEndSystem`, on a campaign win, `RecordCampaignWin` runs once per run (`RunStatsComponent.Recorded`): `LevelProgress.RecordWin(level.Id, FragCountComponent.Value, run time, current WeaponComponent.GunConfig.Id)`. It saves locally right away and pushes to the remote if one is set. A run started directly in the scene (`_fallbackLevel`, no `GameSession` level) isn't recorded.
- **Menu.** `MainMenuController.BuildLevelList` calls `LevelSelectButton.Setup(level, Play, showProgress: campaign)`, then `SyncProgressAsync`. With a remote, it pulls, keeps the newer copy of each level, and calls `Refresh()` on the buttons. Without one, it returns at once.

## Button (`LevelSelectButton`)

- **Icon.** A completed level uses the original sprite with tint `_completedTint` (white). Otherwise the sprite is a greyscale copy, built once per sprite and cached for the app's lifetime (GPU blit, read back, luminance), with tint `_lockedTint`. This replaces the red tint the prefab had.
- **Stats.** `_stats` is a `UniText` on the right edge, `_statsWidth` px wide (150), font `_statsFontSize` (20), left-aligned, three lines (`Убийств / Время / Оружие`). If it isn't assigned in the prefab, it's cloned from the title at runtime. While stats are shown, the title gives up that width.

## Plugging in a backend

Implement `ILevelStatsRemote` and call `LevelProgress.SetRemote(new MyRemote())` once at boot, before the menu opens (e.g. from a bootstrap or the menu's `Awake`). Merge rule: the newer `UpdatedAtUtc` wins. Wins are pushed fire-and-forget, and failures are only logged. There's no retry queue yet.

## Survival (best result)

- **Storage.** A second `PlayerPrefsLevelStatsStore` with the prefix `progress.survival.v1.<LevelId>` (`LevelProgress.SurvivalStore`, which `SetSurvivalStore` can replace). It uses the same `LevelStats` JSON:
  - `Completed` = a record exists;
  - `TimeSeconds` / `Kills` / `WeaponId` = the best run;
  - `Completions` = how many runs finished.

  Records are local only: they are never pushed to `ILevelStatsRemote`.
- **Best.** A longer survival time wins, and kills break a tie (`LevelProgress.IsBetterSurvival`). `RecordSurvival(levelId, kills, time, weapon)` returns true for a new record.
- **When.** `CheckEndSystem.RecordSurvival` runs once per run (`RunStatsComponent.SurvivalRecorded`). It fires in survival mode in three cases:
  - on death, when the fail sequence starts;
  - on a win, for finite survival levels such as Swarms;
  - from `PauseMenuSystem` when the player quits to the main menu mid-run.

  The time is the same game time (`RunStatsComponent.Time`) as in the campaign.
- **UI.**
  - `LevelSelectButton.Setup(level, onClick, showProgress, survival)`: in survival, the icon is always in colour, and the stats column shows `Рекорд / Убийств / Оружие`.
  - The fail window adds `Продержались m:ss — новый рекорд!` or `… · рекорд m:ss` under the kill count (`UISystem.SurvivalSummary` → `FailWindow.Show(score, details)`).

## Next level from the win window

`GameSession` remembers the menu library the level came from (`SelectedLibrary`, set by `MainMenuController.Play`).
On a campaign win with a level after this one (`GameSession.NextCampaignLevel`), `WinWindow.Show` adds a Primary
**СЛЕДУЮЩИЙ УРОВЕНЬ** button above Restart at runtime (Restart becomes Secondary, the panel and its glow grow by 90 px,
gamepad focus goes to it). Pressing it calls `GameSession.AdvanceCampaign()` and reloads the gameplay scene under the
loading curtain. Last campaign level, survival or a level started without the menu (no library): no button.
