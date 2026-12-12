# Checkpoints (respawn for a rewarded ad)

On campaign levels every **stage start after the first one** (a new platform, a wave, a breather, a "go to the gate"
stage) is a checkpoint. If the player dies after one, the fail window offers **ПРОДОЛЖИТЬ С ПЛАТФОРМЫ**; the pause menu
offers the same respawn while alive as **Заново с платформы**. After the rewarded video the level reloads at
the start of that stage, with the progress from the moment the stage began.

**The first respawn of the day is free**: no video, and both buttons drop the **ADS** tag
(`AdsBadge`: the same red plate on the lower right corner of every button that plays a rewarded video). The day turns over at 04:00 local
(`CheckpointSession.FreeRespawnToday`, PlayerPrefs `checkpoint.freeRespawn.day.v1` = the date of the last free one);
the free respawn is spent only when it actually reloads.
**ЗАНОВО** (free) restarts from the very beginning, as before. Dying on the first stage shows no button.

| Kept (as at the checkpoint stage start) | Not kept |
|---|---|
| gun in hands + its magazine, ammo reserve per caliber | active bonuses (speed, shield, rage…) |
| grenades (count + type) | current health: it is **100 %** of max HP |
| perks (values, stacks, picks), max HP incl. perk growth | loot lying on the ground, an unpicked perk card |
| kills, run time (level stats on a win) | broken crates: scene breakables are whole again, except the ones a stage waits for (`BreakablesClearedCondition` ids, e.g. the tick nest) that were already destroyed — they stay destroyed (`BrokenObjectives`) |
| gates open at that moment (opened instantly), collected keys, keys lying on the floor | mobs (the stage starts fresh) |
| level events (`LevelEventTrigger`) of earlier stages that fired: their crates spawn again, whole | |

The respawn spot is where the player stood when the stage began (for a platform: just after entering it), snapped to
the nearest navmesh within 4 m (a whole crate may stand there again). Respawns are unlimited, one ad each (after the
day's free one).

**Help when stuck:** `CheckpointSnapshot.Deaths` counts the deaths on one checkpoint (respawns from the fail window; the
pause menu's respawn isn't a death). From the third one (`CheckpointSystem.HelpFromDeath`) every respawn drops a medkit
(50 HP) and three magazines for the gun in hands 2 m to the sides of the player, with a log line. Health is full after a
respawn, so the medkit lies there for later. A new stage = a new checkpoint = the count starts over.

## Where

| | |
|---|---|
| `Progress/CheckpointSession.cs` | `CheckpointSnapshot` (the saved state) + static `CheckpointSession`: `Current` (latest checkpoint of the run), `RequestRestore()` (ad button), `BeginRun(level)` (boot: turns the request into `Restoring`, otherwise drops the old checkpoint: restart / menu / other level), `PathOf(transform)` (hierarchy path id of gates/keys/triggers between loads), `AdPlacement = "checkpoint_respawn"`. `Respawn(source, onDone)`: the free daily respawn or the rewarded ad → analytics `checkpoint_respawn` (`level`, `stage`, `respawns`, `free`, `source` = `fail_window`/`pause_menu`) + `RequestRestore`; `ReloadLevel()` (timeScale 1, loading curtain, `LoadSceneAsync`). |
| `ECS/CheckpointSystem.cs` | After `MissionSystem` (the stage's gates are already open when saved). On a stage change saves a snapshot (not on the first stage, `finish`, during the fail sequence or with a dead player). On the first frame of a respawned run restores it (in `Run`, not `Init`: `PerkSystem.Init` creates the perk state later). `IsCheckpointRun`: not survival, `SectorMode.Sliding`, `LevelConfig.AllowCheckpoints`. |
| `ECS/DifficultySystem.cs` `Init` | starts at `CheckpointSession.Restoring.Stage` (`LevelConfig.GetStage`) instead of the first stage. |
| `ECS/EntryPoint.cs` | `BeginRun` right after `LoadLevel`; `PlacePlayerAtLevelStart` uses the snapshot position/facing; navmesh snap before the agent warp. |
| `UI/FailWindow.cs` | the window is inactive in the scene until the first defeat, so `Show` activates it (Awake: panel lookup) before adding the button. Runtime Primary button above Restart (Restart becomes Secondary, panel + glow grow by 90 px, gamepad focus on it) when `CheckpointSession.Available`. `CheckpointSession.Respawn` → `ReloadLevel`; no reward → "РЕКЛАМА НЕДОСТУПНА", the button stays. |
| `UI/PauseMenu.cs` + `ECS/PauseMenuSystem.cs` | **Заново с платформы** on the pause card when `CheckpointSession.Available` (`Docs/PauseMenuFeature.md`). |
| `Mission/LevelGate.OpenInstant` | silent fully-open state for restored gates. |
| `LevelEventObserverComponent.Key` | trigger path + entry index; `LevelEventSystem.Fire` is `internal` for the re-fire. |
| `LevelConfig._allowCheckpoints` | box "Checkpoints", default on. |

Without an ad network: in the Editor / development builds the `StubRewardedAdsProvider` grants the reward at once; a
release build gets `NoRewardedAdsProvider` (never rewards), and both buttons are shown only while
`CheckpointSession.CanRespawn` (a checkpoint + today's free respawn or `RewardedAds.HasNetwork`), so a store build
without an SDK offers only the free daily respawn (see `Ads/RewardedAds.cs`).

## Notes

- A scene reload, not an in-place rewind: every system starts clean, only the snapshot is applied on top.
- Gates that were open at the save are opened instantly; gates that close behind the player (`CloseWhenPlayerInZone`)
  close again as usual once they walk on.
- Stage-start things (`OnStage` gates, keys appearing on this stage, `StageLoot`, tutorial arrows, objective banner)
  come from the normal stage start in `MissionSystem`.
- The Hockey scoreboard / cheerleaders and similar per-run scenery start over.
- Adding run state that should survive a respawn: add a field to `CheckpointSnapshot`, fill it in
  `CheckpointSystem.Take`, apply it in `CheckpointSystem.Restore`.
