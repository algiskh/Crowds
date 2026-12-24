using System;
using ECS;
using Leopotam.EcsLite;
using UnityEngine;

// Stage end-condition for scripted (mission) levels — DifficultyStage.EndConditions. See Docs/RollCallLevelFeature.md.

[CreateAssetMenu(fileName = "SceneOverCondition", menuName = "Scriptable Objects/Smart Conditions/Scene Over Condition")]
public class SceneOverConditionWrapper : SmartConditionWrapper<SceneOverCondition>
{
}

/// <summary>Fulfilled once the LevelScenes scene of the stage <c>_stage</c> has been played (or skipped after a respawn).</summary>
[Serializable]
public sealed class SceneOverCondition : SmartCondition<SceneOverCondition>
{
	[SerializeField] private DifficultyLevel _stage;

	public override void Iterate() =>
		IsFulfilled = _world.TryGetAsSingleton<LevelScenesComponent>(out var scenes) && scenes.Done != null && scenes.Done.Contains(_stage);

	public override SceneOverCondition CloneTyped() => new() { _stage = _stage };
}
