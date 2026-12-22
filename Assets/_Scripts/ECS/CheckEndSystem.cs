using Leopotam.EcsLite;
using System.Linq;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Reaction to game end (EndGameComponent). Victory — stop and show the win window right away.
	/// Defeat — start the cinematic fail sequence (FailSequenceSystem): control lock → red
	/// veil → menu+pause, 0.5s per phase. Campaign wins and survival runs (best result) go to LevelProgress.
	/// </summary>
	public class CheckEndSystem : IEcsRunSystem
	{
		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			ref var playerComponent = ref world.GetAsSingleton<PlayerComponent>();
			var endGamePool = world.GetPool<EndGameComponent>();
			var endGameFilter = world.Filter<EndGameComponent>()
				.End();

			// Defeat takes priority over victory: if both outcomes arrive this frame or the defeat sequence
			// is already running (it lasts ~1s until the window), we ignore the victory — otherwise both windows would open.
			ref var failSequence = ref world.GetAsSingleton<FailSequenceComponent>();
			bool isFailing = failSequence.Phase != FailSequencePhase.Inactive;
			// A level already won can't be lost any more (the escort may still die behind the win window).
			bool won = !isFailing && world.TryGetAsSingleton<DifficultyComponent>(out var progress) && progress.Won;

			// Run time for the level stats (game time: the pause and the fail sequence don't count).
			if (!isFailing && world.TryGetAsSingleton<RunStatsComponent>(out _))
			{
				ref var runStats = ref world.GetAsSingleton<RunStatsComponent>();
				runStats.Time += world.GameDeltaTime();
				// Live run state for analytics (time, kills, furthest stage) — survives an app kill via its snapshot.
				Analytics.UpdateRun(runStats.Time,
					world.TryGetAsSingleton<FragCountComponent>(out var liveFrags) ? liveFrags.Value : 0,
					world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) && difficulty.Stage != null
						? (DifficultyLevel?)difficulty.Stage.DifficultyLevel
						: null);
			}
			foreach (var entity in endGameFilter)
			{
				if (!won && !endGamePool.Get(entity).isWin)
				{
					isFailing = true;
					break;
				}
			}

			foreach (var entity in endGameFilter)
			{
				var endGameComponent = endGamePool.Get(entity);

				if (endGameComponent.isWin)
				{
					if (isFailing)
					{
						world.DelEntity(entity);
						continue;
					}

					RecordCampaignWin(world);
					RecordSurvival(world);
					ReportRunEnd(world, LevelEndResult.Win);

					ref var requestPause = ref world.CreateSimpleEntity<RequestPauseComponent>();
					requestPause.Source = SignalSource.EndGame;

					ref var requestOpenWindow = ref world.CreateSimpleEntity<RequestOpenWindowComponent>();
					requestOpenWindow.WindowType = WindowType.WinWindow;

					GameOverActions.StopAllMoves(world, playerComponent);
				}
				else if (!won)
				{
					// Defeat — start the cinematic fail sequence (if not already running).
					ref var seq = ref world.GetAsSingleton<FailSequenceComponent>();
					if (seq.Phase == FailSequencePhase.Inactive)
					{
						seq.Phase = FailSequencePhase.BlockControls;
						seq.Timer = FailSequenceSystem.PhaseDuration;

						ref var inputLock = ref world.GetAsSingleton<InputLockComponent>();
						inputLock.Locked = true;

						GameOverActions.HideMobHealthBars(world);
						RecordSurvival(world);
						ReportRunEnd(world, LevelEndResult.Death);
					}
				}

				world.DelEntity(entity);
			}
		}

		/// <summary>Run over → Analytics (after RecordSurvival, so a new survival record is flagged). Once per run.</summary>
		internal static void ReportRunEnd(EcsWorld world, LevelEndResult result)
		{
			string weapon = world.TryGetAsSingleton<WeaponComponent>(out var gun) && gun.GunConfig != null
				? gun.GunConfig.Id
				: null;
			bool record = world.TryGetAsSingleton<RunStatsComponent>(out var run) && run.NewSurvivalRecord;
			string killer = null, damageBy = null;
			if (world.TryGetAsSingleton<PlayerDamageStatsComponent>(out var damage) && damage.ByCause != null)
			{
				if (result == LevelEndResult.Death)
					killer = damage.LastCause;
				damageBy = string.Join(",", damage.ByCause.OrderByDescending(p => p.Value).Take(5)
					.Select(p => $"{p.Key}:{Mathf.RoundToInt(p.Value)}"));
			}
			Analytics.LevelEnded(result, weapon, record, killer: killer, damageBy: damageBy);
		}

		// Campaign win → LevelProgress (menu: colour icon + kills / time / last weapon). Once per run. The intro, which can't
		// be won, calls it at its end (IntroSystem).
		internal static void RecordCampaignWin(EcsWorld world)
		{
			var level = GameSession.SelectedLevel;
			if (level == null || GameSession.SelectedMode != GameMode.Campaign || Crowds.Bench.BenchRunner.Active) // a bench run is not a win
				return;
			if (!world.TryGetAsSingleton<RunStatsComponent>(out var run) || run.Recorded)
				return;
			world.GetAsSingleton<RunStatsComponent>().Recorded = true;

			int kills = world.TryGetAsSingleton<FragCountComponent>(out var frags) ? frags.Value : 0;
			string weapon = world.TryGetAsSingleton<WeaponComponent>(out var gun) && gun.GunConfig != null
				? gun.GunConfig.Id
				: null;
			LevelProgress.RecordWin(level.Id, kills, run.Time, weapon);
		}

		// Survival run over (death, quit from the pause menu, or the finish stage of a finite survival level) → best result in PlayerPrefs
		// (LevelProgress.RecordSurvival: longer time wins, kills break a tie). Once per run.
		internal static void RecordSurvival(EcsWorld world)
		{
			var level = GameSession.SelectedLevel;
			if (level == null || GameSession.SelectedMode != GameMode.Survival || Crowds.Bench.BenchRunner.Active)
				return;
			if (!world.TryGetAsSingleton<RunStatsComponent>(out var run) || run.SurvivalRecorded)
				return;

			int kills = world.TryGetAsSingleton<FragCountComponent>(out var frags) ? frags.Value : 0;
			string weapon = world.TryGetAsSingleton<WeaponComponent>(out var gun) && gun.GunConfig != null
				? gun.GunConfig.Id
				: null;
			ref var stats = ref world.GetAsSingleton<RunStatsComponent>();
			stats.SurvivalRecorded = true;
			stats.NewSurvivalRecord = LevelProgress.RecordSurvival(level.Id, kills, run.Time, weapon);
		}
	}
}
