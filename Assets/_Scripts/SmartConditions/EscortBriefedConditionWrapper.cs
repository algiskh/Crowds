using System;
using Leopotam.EcsLite;
using UnityEngine;

[CreateAssetMenu(fileName = "EscortBriefedCondition", menuName = "Scriptable Objects/Smart Conditions/Escort Briefed Condition")]
public class EscortBriefedConditionWrapper : SmartConditionWrapper<EscortBriefedCondition>
{
}

/// <summary>Fulfilled once the companion (EscortNpc) is in her room and has said her piece. Latched. No companion = fulfilled.</summary>
[Serializable]
public sealed class EscortBriefedCondition : SmartCondition<EscortBriefedCondition>
{
	// Also guarantees the prototype has a serialized field (a field-less one may deserialize as null = fulfilled).
	[SerializeField] private EscortState _from = EscortState.Waiting;

	public override void Iterate()
	{
		if (IsFulfilled)
			return;
		var pool = _world.GetPool<EscortComponent>();
		bool waiting = true;
		foreach (int entity in _world.Filter<EscortComponent>().End())
			waiting &= pool.Get(entity).State == _from;
		IsFulfilled = waiting;
	}

	public override EscortBriefedCondition CloneTyped() => new() { _from = _from };
}
