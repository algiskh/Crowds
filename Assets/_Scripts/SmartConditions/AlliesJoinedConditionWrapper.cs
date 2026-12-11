using System;
using Leopotam.EcsLite;
using UnityEngine;

[CreateAssetMenu(fileName = "AlliesJoinedCondition", menuName = "Scriptable Objects/Smart Conditions/Allies Joined Condition")]
public class AlliesJoinedConditionWrapper : SmartConditionWrapper<AlliesJoinedCondition>
{
}

/// <summary>Fulfilled once no allied soldier is still waiting for the player (Docs/AllySoldierFeature.md). Latched.</summary>
[Serializable]
public sealed class AlliesJoinedCondition : SmartCondition<AlliesJoinedCondition>
{
	// Also guarantees the prototype has a serialized field (a field-less one may deserialize as null = fulfilled).
	[SerializeField, Min(0), Tooltip("Fulfilled when at most this many allies are still waiting.")]
	private int _maxWaiting;

	public override void Iterate()
	{
		if (IsFulfilled)
			return;
		var pool = _world.GetPool<AllyComponent>();
		int waiting = 0;
		foreach (var entity in _world.Filter<AllyComponent>().End())
			if (pool.Get(entity).State == AllyState.Waiting)
				waiting++;
		IsFulfilled = waiting <= _maxWaiting;
	}

	public override AlliesJoinedCondition CloneTyped() => new() { _maxWaiting = _maxWaiting };
}
