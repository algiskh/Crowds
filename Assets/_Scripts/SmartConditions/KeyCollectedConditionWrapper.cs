using System;
using ECS;
using Leopotam.EcsLite;
using UnityEngine;

// Stage end-condition for scripted (mission) levels — DifficultyStage.EndConditions. See Docs/LiquidatorLevelFeature.md.

[CreateAssetMenu(fileName = "KeyCollectedCondition", menuName = "Scriptable Objects/Smart Conditions/Key Collected Condition")]
public class KeyCollectedConditionWrapper : SmartConditionWrapper<KeyCollectedCondition>
{
}

/// <summary>Fulfilled once the player has picked up the LevelKeyPickup with <c>_keyId</c> (a key, a wheel).</summary>
[Serializable]
public sealed class KeyCollectedCondition : SmartCondition<KeyCollectedCondition>
{
	[SerializeField] private string _keyId = "key";

	public override void Iterate()
	{
		if (!IsFulfilled)
			IsFulfilled = _world.TryGetAsSingleton<MissionComponent>(out var mission) && mission.CollectedKeys != null && mission.CollectedKeys.Contains(_keyId);
	}

	public override KeyCollectedCondition CloneTyped() => new() { _keyId = _keyId };
}
