using System;
using Leopotam.EcsLite;
using UnityEngine;

[CreateAssetMenu(fileName = "BreakablesClearedConditionWrapper", menuName = "Scriptable Objects/Smart Conditions/Breakables Cleared Condition")]
public class BreakablesClearedConditionWrapper : SmartConditionWrapper<BreakablesClearedCondition>
{
}

/// <summary>
/// Fulfilled when no matching breakable remains alive. Empty <c>_configId</c> = watch ALL breakables;
/// otherwise only those whose <see cref="BreakableConfig.Id"/> matches.
///
/// A latch (<c>_sawAny</c>) prevents reporting "cleared" before any matching breakable has ever
/// existed — so a stage that spawns its breakables on start (via LevelEventSystem) can't advance in
/// the one-frame window before those breakables register their ECS state.
/// A matching breakable placed in the level that was already destroyed before the stage started also opens the
/// latch (e.g. the Curfew tick nest shot through a gate earlier, a tutorial crate broken ahead of its lesson):
/// otherwise such a stage could never end.
/// </summary>
[Serializable]
public sealed class BreakablesClearedCondition : SmartCondition<BreakablesClearedCondition>
{
	[SerializeField, Tooltip("Breakable config id to watch. Empty = any breakable.")]
	private string _configId;

	[NonSerialized] private bool _sawAny;
	[NonSerialized] private bool _recheck; // look for destroyed level breakables once more on the first tick

	/// <summary>Watched BreakableConfig.Id; empty = any breakable.</summary>
	public string ConfigId => _configId;

	public override void Initialize(EcsWorld world)
	{
		base.Initialize(world);
		_sawAny = !string.IsNullOrEmpty(_configId) && AnyBrokenInLevel(_configId);
		_recheck = !_sawAny && !string.IsNullOrEmpty(_configId);
	}

	private static bool AnyBrokenInLevel(string id)
	{
		foreach (var b in UnityEngine.Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
			if (b != null && !b.Pooled && b.IsBroken && b.Config != null && b.Config.Id == id)
				return true;
		return false;
	}

	public override void Iterate()
	{
		var pool = _world.GetPool<BreakableComponent>();
		var filter = _world.Filter<BreakableComponent>().End();

		bool anyAlive = false;
		foreach (var entity in filter)
		{
			if (string.IsNullOrEmpty(_configId))
			{
				anyAlive = true;
				break;
			}

			var breakable = pool.Get(entity);
			if (breakable.Config != null && breakable.Config.Id == _configId)
			{
				anyAlive = true;
				break;
			}
		}

		if (anyAlive)
			_sawAny = true;
		else if (_recheck && AnyBrokenInLevel(_configId))
			_sawAny = true; // destroyed between Initialize and now (e.g. a checkpoint restore on the first frame)
		_recheck = false;

		// Only "cleared" once we've actually seen a target breakable and now none remain.
		IsFulfilled = _sawAny && !anyAlive;
	}

	public override BreakablesClearedCondition CloneTyped()
	{
		return new BreakablesClearedCondition { _configId = _configId };
	}
}
