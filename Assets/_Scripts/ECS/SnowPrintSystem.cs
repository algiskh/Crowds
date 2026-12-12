using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Footprints of the player, allies and mobs in deep snow. Works only on levels with a <see cref="SnowPrints"/> and
	/// only where the baked FootstepSurfaceMap says Snow. A print every stride of the way covered, left and right in
	/// turn; mobs far from the player leave none. See Docs/WinterLevelFeature.md.
	/// </summary>
	public sealed class SnowPrintSystem : IEcsRunSystem
	{
		private const float Radius = 26f; // around the player: about what the camera sees
		private const float Stride = 0.75f;
		private const float FootOffset = 0.15f;
		private const float Teleport = 2f;
		private const float TrailSway = 0.35f, TrailBend = 0.4f; // LayTrail: m, rad/m

		private struct Track
		{
			public Transform Who;
			public Vector3 Last;
			public float Travelled;
			public bool Left;
		}

		// By entity index; Who tells a reused index from the same walker.
		private Track[] _tracks = new Track[256];

		public void Run(IEcsSystems systems)
		{
			var prints = SnowPrints.Active;
			if (prints == null)
				return;
			var world = systems.GetWorld();
			if (world.IsWorldFrozen() || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var movePool = world.GetPool<MoveComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var center = player.Value.transform.position;

			Walk(prints, player.Value.Entity, player.Value.transform, center);
			foreach (var entity in world.Filter<AllyComponent>().Inc<MoveComponent>().End())
				Walk(prints, entity, movePool.Get(entity).Transform, center);
			foreach (var entity in world.Filter<MobComponent>().Inc<MoveComponent>().End())
				if (!(mobPool.Get(entity).Config is MoldBlobConfig)) // blobs roll
					Walk(prints, entity, movePool.Get(entity).Transform, center);
		}

		private void Walk(SnowPrints prints, int entity, Transform who, Vector3 center)
		{
			if (who == null)
				return;
			if (entity >= _tracks.Length)
				System.Array.Resize(ref _tracks, Mathf.Max(entity + 1, _tracks.Length * 2));
			ref var track = ref _tracks[entity];
			var position = who.position;
			var moved = position - track.Last;
			moved.y = 0f;
			float step = moved.magnitude;
			if (track.Who != who || step > Teleport)
			{
				track.Who = who;
				track.Last = position;
				track.Travelled = Random.Range(0f, Stride);
				return;
			}
			track.Last = position;
			if (step < 0.0005f)
				return;
			track.Travelled += step;
			if (track.Travelled < Stride)
				return;
			track.Travelled %= Stride;
			if ((position - center).sqrMagnitude > Radius * Radius)
				return;
			track.Left = !track.Left;
			Print(prints, position, moved / step, track.Left, Time.time);
		}

		private static void Print(SnowPrints prints, Vector3 position, Vector3 direction, bool left, float birth)
		{
			if (FootstepSystem.SurfaceAt(position, FootstepSurface.None, out float groundY) != FootstepSurface.Snow)
				return;
			var forward = Quaternion.Euler(0f, Random.Range(-10f, 10f), 0f) * direction;
			var side = new Vector3(forward.z, 0f, -forward.x) * (left ? -FootOffset : FootOffset);
			prints.Add(new Vector3(position.x, groundY, position.z) + side, forward, birth);
		}

		/// <summary>
		/// Prints of somebody who has walked <paramref name="length"/> m along <paramref name="direction"/> (flat,
		/// normalised) at <paramref name="speed"/> and stops at <paramref name="end"/> at the moment
		/// <paramref name="arrival"/> (Time.time, may be in the future): the far ones are older and melt first.
		/// </summary>
		public static void LayTrail(Vector3 end, Vector3 direction, float length, float speed, float arrival)
		{
			var prints = SnowPrints.Active;
			if (prints == null)
				return;
			var right = new Vector3(direction.z, 0f, -direction.x);
			bool left = false;
			for (int i = Mathf.FloorToInt(length / Stride); i > 0; i--)
			{
				float back = i * Stride;
				// Nobody walks along a ruler; straight at the end.
				float sway = TrailSway * (1f - Mathf.Cos(back * TrailBend)), turn = TrailSway * TrailBend * Mathf.Sin(back * TrailBend);
				left = !left;
				Print(prints, end - direction * back + right * sway, (direction - right * turn).normalized, left, arrival - back / speed);
			}
			Print(prints, end, direction, true, arrival); // where he stands
			Print(prints, end, direction, false, arrival);
		}
	}
}
