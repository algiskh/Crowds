using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The player without a gun (<see cref="UnarmedComponent"/>, LevelConfig.StartUnarmed): walking pace, the body looks where it
	/// goes, no weapon panel in the HUD. Ends with the first weapon picked up (CollisionSystem deletes the component). Firing,
	/// melee, grenades, reload and aiming ask <c>world.IsUnarmed()</c>; the empty hands are PlayerAnimationSystem's. The winter
	/// intro has its own switch (IntroComponent.Unarmed) and shares <see cref="Walk"/>.
	/// </summary>
	public sealed class UnarmedSystem : IEcsRunSystem
	{
		private const float WalkSpeed = 1.8f;  // m/s, the pace of the unarmed walk clip
		private const float TurnSpeed = 420f;  // degrees per second

		private bool _unarmed;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			bool unarmed = world.TryGetAsSingleton<UnarmedComponent>(out _);
			if (!unarmed && !_unarmed)
				return;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			if (unarmed != _unarmed)
			{
				_unarmed = unarmed;
				world.GetAsSingleton<WeaponUIViewComponent>().Value.gameObject.SetActive(!unarmed);
				if (!unarmed)
					world.GetPool<MoveComponent>().Get(player.Entity).Speed =
						world.GetAsSingleton<MainHolderComponent>().Value.PlayerConfig.Speed;
			}
			if (unarmed && !world.GetAsSingleton<PauseStateComponent>().IsPaused)
				Walk(world, player, WalkSpeed);
		}

		/// <summary>Walking speed; the body turns to where it goes (LookAtCursorSystem stands aside). Every frame.</summary>
		internal static void Walk(EcsWorld world, Player player, float speed)
		{
			world.GetPool<MoveComponent>().Get(player.Entity).Speed = speed;
			Vector3 move = world.GetAsSingleton<PlayerInputComponent>().Move;
			if (move.sqrMagnitude > 0.01f)
				Turn(player.transform, move);
		}

		internal static void Turn(Transform t, Vector3 direction)
		{
			direction.y = 0f;
			if (direction.sqrMagnitude > 0.0001f)
				t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(direction), TurnSpeed * Time.deltaTime);
		}
	}

	public static class UnarmedExtensions
	{
		/// <summary>The player has no gun yet or both hands are busy (world.IsCarrying): no fire, melee, grenades or aiming; the hands are empty.</summary>
		public static bool IsUnarmed(this EcsWorld world) =>
			world.TryGetAsSingleton<UnarmedComponent>(out _) || world.IsCarrying() ||
			world.TryGetAsSingleton<IntroComponent>(out var intro) && intro.Unarmed;
	}
}
