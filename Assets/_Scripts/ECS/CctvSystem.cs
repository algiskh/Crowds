using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>Security cameras (<see cref="CctvCamera"/>) look after the player from their stage on. Visual only.</summary>
	public sealed class CctvSystem : IEcsRunSystem
	{
		public void Run(IEcsSystems systems)
		{
			if (CctvCamera.Active.Count == 0)
				return;
			var world = systems.GetWorld();
			float dt = world.GameDeltaTime();
			if (dt <= 0f || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var stage = world.GetAsSingleton<DifficultyComponent>().Stage;
			Vector3 chest = player.Value.transform.position + Vector3.up * 1.2f;
			foreach (var camera in CctvCamera.Active)
				camera.Tick(stage != null && stage.DifficultyLevel >= camera.WakeStage, chest, dt);
		}
	}
}
