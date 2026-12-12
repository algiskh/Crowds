using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Run progress at the start of a difficulty stage (a platform / wave after the first one), taken by
/// <see cref="ECS.CheckpointSystem"/>. Restored after a rewarded-ad respawn: the level reloads, the player stands
/// where they stood when the stage began, with the gun, ammo, grenades, perks, kills and run time of that moment and
/// full health; active bonuses, loot on the ground and broken crates are not kept. See Docs/CheckpointFeature.md.
/// </summary>
public sealed class CheckpointSnapshot
{
	public LevelConfig Level;
	public DifficultyLevel Stage;
	/// <summary>Deaths since this checkpoint: from CheckpointSystem.HelpFromDeath on, the respawn comes with supplies.</summary>
	public int Deaths;

	// Player
	public Vector3 Position;
	public float Yaw;
	public float MaxHealth;

	// Inventory
	public GunConfig Gun;
	public int Magazine;
	public Dictionary<Caliber, int> Ammo;
	public int Grenades;
	public GrenadeConfig GrenadeConfig;

	// Perks (null Values = the run has no perk state)
	public float[] PerkValues;
	public Dictionary<string, int> PerkStacks;
	public int PerkPicks;
	public GunConfig FavoriteGun;

	// Stats
	public int Frags;
	public float RunTime;

	// Scripted level state (paths in the level hierarchy, see CheckpointSession.PathOf)
	public List<string> OpenGates;        // gates open at the snapshot moment → opened instantly on restore
	public HashSet<string> OpenedGateIds; // MissionComponent.OpenedGates (GateOpenedCondition)
	public HashSet<string> CollectedKeys; // key ids
	public List<string> AvailableKeys;    // keys lying on the floor (appeared, not picked up)
	public List<string> FiredEvents;      // LevelEventObserverComponent.Key of the entries that already fired
	public List<string> BrokenObjectives; // level breakables a stage waits for (BreakablesCleared ids) already destroyed
}

/// <summary>
/// Static carrier of the run's latest checkpoint across the scene reload. <see cref="Current"/> is overwritten at
/// every checkpoint stage start; the fail window's ad button calls <see cref="RequestRestore"/> and reloads the
/// scene; <see cref="BeginRun"/> (EntryPoint boot) turns the request into <see cref="Restoring"/>, otherwise any
/// old checkpoint is dropped (restart, menu, another level).
/// </summary>
public static class CheckpointSession
{
	public const string AdPlacement = "checkpoint_respawn";
	/// <summary><see cref="Respawn"/> source: after a death (the pause menu's respawn doesn't count as one).</summary>
	public const string DeathSource = "fail_window";
	/// <summary>The first respawn of the day is free (no ad); the day turns over at this local hour.</summary>
	public const int FreeDayRolloverHour = 4;
	private const string FreeDayKey = "checkpoint.freeRespawn.day.v1";

	private static bool _restoreRequested;

	/// <summary>Latest checkpoint of the run in progress; null = none yet (still on the first stage).</summary>
	public static CheckpointSnapshot Current { get; private set; }
	/// <summary>Set during the boot of a respawned run until CheckpointSystem has applied it.</summary>
	public static CheckpointSnapshot Restoring { get; private set; }
	/// <summary>Respawns in a row on this level (analytics).</summary>
	public static int Respawns { get; private set; }

	public static bool Available => Current != null;

	/// <summary>The respawn buttons are offered: a checkpoint exists and it can be paid for — today's free respawn or
	/// an ad network (a release build without one shows no "for an ad" button that could never work).</summary>
	public static bool CanRespawn => Current != null && (FreeRespawnToday || RewardedAds.HasNetwork);

	public static void Save(CheckpointSnapshot snapshot) => Current = snapshot;

	/// <summary>Today's free respawn is still unused: the buttons drop the "for an ad" wording.</summary>
	public static bool FreeRespawnToday => PlayerPrefs.GetString(FreeDayKey, string.Empty) != Today();

	private static string Today() =>
		DateTime.Now.AddHours(-FreeDayRolloverHour).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

	/// <summary>
	/// Respawn at <see cref="Current"/>: free once a day, otherwise after a rewarded video. On success the restore is
	/// requested (the caller reloads the level, <see cref="ReloadLevel"/>) and <paramref name="onDone"/>(true) runs;
	/// no reward / no checkpoint → false. <paramref name="source"/> goes to analytics (fail_window / pause_menu).
	/// </summary>
	public static void Respawn(string source, Action<bool> onDone)
	{
		if (Current == null)
		{
			onDone?.Invoke(false);
			return;
		}
		if (FreeRespawnToday)
		{
			PlayerPrefs.SetString(FreeDayKey, Today());
			PlayerPrefs.Save();
			Grant(source, free: true);
			onDone?.Invoke(true);
			return;
		}
		RewardedAds.Show(AdPlacement, rewarded =>
		{
			if (rewarded && Current != null)
				Grant(source, free: false);
			onDone?.Invoke(rewarded && Current != null);
		});
	}

	private static void Grant(string source, bool free)
	{
		if (source == DeathSource)
			Current.Deaths++;
		Analytics.Track("checkpoint_respawn", new()
		{
			["level"] = Current.Level != null ? Current.Level.name : string.Empty,
			["stage"] = Current.Stage.ToString(),
			["respawns"] = Respawns + 1,
			["free"] = free,
			["source"] = source,
			["deaths"] = Current.Deaths,
		});
		RequestRestore();
	}

	/// <summary>Reloads the current level under the loading curtain (restart, or a respawn after <see cref="Respawn"/>).</summary>
	public static void ReloadLevel()
	{
		// Pause is a flag, not timeScale, but reset it anyway so the reloaded scene starts "alive".
		Time.timeScale = 1f;
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
	}

	/// <summary>The next level boot continues from <see cref="Current"/>.</summary>
	public static void RequestRestore() => _restoreRequested = Current != null;

	/// <summary>Called once per level boot, after the level is resolved.</summary>
	public static CheckpointSnapshot BeginRun(LevelConfig level)
	{
		Restoring = null;
		if (_restoreRequested && Current != null && Current.Level == level && level != null)
		{
			Restoring = Current;
			Respawns++;
		}
		else
		{
			Current = null;
			Respawns = 0;
		}
		_restoreRequested = false;
		return Restoring;
	}

	public static void FinishRestore() => Restoring = null;

	/// <summary>Stable id of a level object between loads of the same prefab: its hierarchy path + sibling index.</summary>
	public static string PathOf(Transform t)
	{
		if (t == null)
			return string.Empty;
		var sb = new StringBuilder();
		for (var x = t; x != null; x = x.parent)
			sb.Insert(0, "/" + x.name + "[" + x.GetSiblingIndex() + "]");
		return sb.ToString();
	}
}
