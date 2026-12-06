using System;
using ECS;
using Leopotam.EcsLite;
using UnityEngine;

[CreateAssetMenu(fileName = "NoGrenadesCondition", menuName = "Scriptable Objects/Smart Conditions/No Grenades Condition")]
public class NoGrenadesConditionWrapper : SmartConditionWrapper<NoGrenadesCondition>
{
}

/// <summary>
/// "The player has no grenades and none lie around, but a grenade-only obstacle still stands" — drives a grenade
/// fallback (AdditionalLootSpawnSystem), so a lesson that needs explosions can't softlock when every grenade missed.
/// Latched on: only after the player has had a grenade (held or lying on the map) at least once, so the obstacle
/// doesn't hand out grenades before its lesson. See Docs/TutorialLevelFeature.md (Tutorial 2).
/// </summary>
[Serializable]
public sealed class NoGrenadesCondition : SmartCondition<NoGrenadesCondition>
{
	[SerializeField, Tooltip("Only while a breakable with this config id is alive. Empty = always.")]
	private string _whileBreakableId = string.Empty;

	[NonSerialized] private bool _sawGrenade;

	public override void Initialize(EcsWorld world)
	{
		base.Initialize(world);
		_sawGrenade = false;
	}

	public override void Iterate()
	{
		int held = _world.TryGetAsSingleton(out GrenadeStateComponent grenades) ? grenades.Count : 0;

		bool lying = false;
		var lootPool = _world.GetPool<LootComponent>();
		foreach (var entity in _world.Filter<LootComponent>().End())
			if (lootPool.Get(entity).LootType == LootType.Grenade)
			{
				lying = true;
				break;
			}

		if (held > 0 || lying)
			_sawGrenade = true;

		IsFulfilled = _sawGrenade && held == 0 && !lying && ObstacleStands();
	}

	private bool ObstacleStands()
	{
		if (string.IsNullOrEmpty(_whileBreakableId))
			return true;
		var pool = _world.GetPool<BreakableComponent>();
		foreach (var entity in _world.Filter<BreakableComponent>().End())
		{
			var breakable = pool.Get(entity);
			if (breakable.Config != null && breakable.Config.Id == _whileBreakableId)
				return true;
		}
		return false;
	}

	public override NoGrenadesCondition CloneTyped() => new() { _whileBreakableId = _whileBreakableId };
}
