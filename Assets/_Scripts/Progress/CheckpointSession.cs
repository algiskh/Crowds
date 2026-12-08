using System.Collections.Generic;
using System.Text;
using UnityEngine;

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

	private static bool _restoreRequested;

	/// <summary>Latest checkpoint of the run in progress; null = none yet (still on the first stage).</summary>
	public static CheckpointSnapshot Current { get; private set; }
	/// <summary>Set during the boot of a respawned run until CheckpointSystem has applied it.</summary>
	public static CheckpointSnapshot Restoring { get; private set; }
	/// <summary>Respawns in a row on this level (analytics).</summary>
	public static int Respawns { get; private set; }

	public static bool Available => Current != null;

	public static void Save(CheckpointSnapshot snapshot) => Current = snapshot;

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
