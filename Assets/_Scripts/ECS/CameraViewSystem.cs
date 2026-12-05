using Game.Settings;
using Leopotam.EcsLite;

namespace ECS
{
	/// <summary>
	/// Applies the camera options (distance, tilt — <see cref="GameSettings"/>) to the player camera
	/// (Docs/CameraSettingsFeature.md). Whenever <see cref="GameSettings.Version"/> changes — and once at the start —
	/// it recomputes the framing from the level's base framing (<see cref="CameraViewComponent"/>, <see cref="CameraView"/>):
	/// writes the camera follower's <see cref="FollowerOffset"/> and snaps the camera to it, rotation included. The
	/// snap works while the world is frozen (pause menu ▸ Камера): FollowSystem doesn't move the camera then, and the
	/// player has to see the new framing at once.
	/// The follow lag (<see cref="FollowTarget.MatchSpeedDistance"/>, <see cref="FollowTarget.Threshold"/>) scales with
	/// the distance the same way: a closer camera sees less ground, and a fixed 3 m lag let the player run almost to the
	/// screen edge at 75 %.
	/// Registered after the first CameraShakeSystem (clean, unshaken position) and before FollowSystem.
	/// </summary>
	public sealed class CameraViewSystem : IEcsRunSystem
	{
		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<CameraViewComponent>(out _))
				return;
			ref var view = ref world.GetAsSingleton<CameraViewComponent>();
			int version = GameSettings.Version;
			if (view.AppliedVersion == version || view.Camera == null || view.Target == null)
				return;
			view.AppliedVersion = version;

			CameraView.Compute(view.BaseOffset, view.BaseRotation, out var offset, out var rotation);
			if (view.Follower.Unpack(world, out int follower))
			{
				if (world.GetPool<FollowerOffset>().Has(follower))
					world.GetPool<FollowerOffset>().Get(follower).Value = offset;
				var followPool = world.GetPool<FollowTarget>();
				if (followPool.Has(follower))
				{
					float baseLength = view.BaseOffset.magnitude;
					float scale = baseLength > 0.01f ? offset.magnitude / baseLength : 1f;
					ref var follow = ref followPool.Get(follower);
					follow.MatchSpeedDistance = view.BaseLag * scale;
					follow.Threshold = view.BaseThreshold * scale;
				}
			}
			view.Camera.SetPositionAndRotation(view.Target.position + offset, rotation);
		}
	}
}
