using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Danger circles on the floor (<see cref="BlastMarker"/>) where enemy grenades are about to blow up: from the throw to
	/// the blast, plus the short fuse of the elite grenadier's death blast. Only where the difficulty allows it
	/// (<see cref="DifficultyRules.EnemyLandingMarkers"/>). The player's own grenade in flight always has its circle.
	/// Only draws; registered after TargetMarkerSystem. See Docs/GrenadeFeature.md.
	/// </summary>
	public sealed class GrenadeWarningSystem : IEcsRunSystem
	{
		private static readonly Color DangerColor = new(1f, 0.42f, 0.08f, 1f);

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			bool showEnemy = DifficultyRules.EnemyLandingMarkers;

			var projectiles = world.GetPool<GrenadeProjectileComponent>();
			foreach (int entity in world.Filter<GrenadeProjectileComponent>().End())
			{
				ref var grenade = ref projectiles.Get(entity);
				bool enemy = grenade.ShrapnelTeam == BulletTeam.Enemy;
				if (enemy && (!showEnemy || grenade.PlayerDamageScale <= 0f))
					continue;
				float time = grenade.FlightTime + grenade.FuseDelay;
				float progress = time > 0f ? grenade.Elapsed / time : 1f;
				if (enemy)
					BlastMarker.Draw(grenade.Target, grenade.Radius, progress, DangerColor);
				else
					GrenadeAimVisualizer.DrawOwn(grenade.Target, grenade.Radius, progress);
			}
			if (!showEnemy)
				return;

			// Waiting for the fuse: the circle is already full.
			var explosions = world.GetPool<RequestExplosionComponent>();
			foreach (int entity in world.Filter<RequestExplosionComponent>().End())
			{
				ref var blast = ref explosions.Get(entity);
				if (blast.Delay > 0f && blast.ShrapnelTeam == BulletTeam.Enemy && blast.PlayerDamageScale > 0f)
					BlastMarker.Draw(blast.Position, blast.Radius, 1f, DangerColor);
			}
		}
	}
}
