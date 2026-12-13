using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.Rendering;

namespace ECS
{
	/// <summary>
	/// Vehicles smashed by a charging boss (<see cref="Wreck"/>, called by BossChargeSystem): a big explosion, the body bursts
	/// into its pieces (<see cref="VehicleDebris"/>: wheels, chunks of the body), they fly off along the charge, bounce, lie
	/// for a moment and shrink away. The vehicle is gone until the level reloads. Cargo in the bed is broken first, so its
	/// loot falls out. Pieces are plain transforms moved here: no rigidbodies, no colliders, no shadows.
	/// Registered after BossChargeSystem. See Docs/BossFeature.md ▸ Charge.
	/// </summary>
	public sealed class VehicleWreckSystem : IEcsRunSystem
	{
		private const string BurstEffect = "vehicle_explosion";
		private const float Gravity = 16f, Bounce = 0.35f, Friction = 0.55f;
		private const float LifeMin = 1.9f, LifeMax = 2.7f, VanishTime = 0.45f;
		private const float SwitchOff = 0.2f; // s: BreakableSystem is done with the cargo by then

		/// <summary>Takes the vehicle out of the level; its pieces fly off along <paramref name="direction"/>.</summary>
		public static void Wreck(EcsWorld world, WreckableVehicle vehicle, Vector3 direction)
		{
			var body = vehicle.GetComponentInChildren<MeshRenderer>();
			vehicle.Release();
			var breakables = world.GetPool<BreakableComponent>();
			var healths = world.GetPool<HealthComponent>();
			foreach (var entity in world.Filter<BreakableComponent>().Inc<HealthComponent>().End())
			{
				var view = breakables.Get(entity).Value;
				if (view != null && view.transform.IsChildOf(vehicle.transform))
					healths.Get(entity).CurrentHealth = 0f; // BreakableSystem drops its loot this frame
			}
			BreakableSystem.RequestNearbyRepath(world, vehicle.Center);

			ref var effect = ref world.CreateSimpleEntity<RequestEffectComponent>();
			effect.EffectId = BurstEffect;
			effect.Position = vehicle.Center + Vector3.up * 0.6f;

			ref var wreck = ref world.CreateSimpleEntity<WreckedVehicleComponent>();
			wreck.Value = vehicle;
			wreck.FloorY = vehicle.transform.position.y;
			if (vehicle.Debris != null && body != null)
				Scatter(ref wreck, vehicle, body.sharedMaterial, direction);
		}

		private static void Scatter(ref WreckedVehicleComponent wreck, WreckableVehicle vehicle, Material material, Vector3 direction)
		{
			var debris = vehicle.Debris;
			var from = vehicle.transform;
			wreck.Root = new GameObject("VehicleDebris").transform;
			wreck.Pieces = new VehicleDebrisPiece[debris.Count];
			for (int i = 0; i < debris.Count; i++)
			{
				var mesh = debris.Piece(i);
				var go = new GameObject("Piece");
				go.transform.SetParent(wreck.Root, false);
				go.transform.SetPositionAndRotation(from.TransformPoint(debris.Center(i)), from.rotation);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				var renderer = go.AddComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = ShadowCastingMode.Off;
				renderer.lightProbeUsage = LightProbeUsage.Off;
				renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

				Vector3 outward = go.transform.position - vehicle.Center;
				outward.y = 0f;
				outward = Vector3.ClampMagnitude(outward, 1.6f);
				var size = mesh.bounds.extents;
				wreck.Pieces[i] = new VehicleDebrisPiece
				{
					Transform = go.transform,
					Velocity = direction * Random.Range(1.5f, 7f) + outward * Random.Range(1.5f, 3.5f) + Vector3.up * Random.Range(4f, 9.5f),
					Axis = Random.onUnitSphere,
					Spin = Random.Range(220f, 620f),
					Radius = Mathf.Max(0.04f, Mathf.Min(size.x, Mathf.Min(size.y, size.z))),
					Life = Random.Range(LifeMin, LifeMax),
				};
			}
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var filter = world.Filter<WreckedVehicleComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;
			if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				return;
			float dt = world.GameDeltaTime();
			var pool = world.GetPool<WreckedVehicleComponent>();
			foreach (var entity in filter)
			{
				ref var wreck = ref pool.Get(entity);
				wreck.Time += dt;
				if (wreck.Value != null && wreck.Time >= SwitchOff)
				{
					wreck.Value.gameObject.SetActive(false);
					wreck.Value = null;
				}
				if (wreck.Root != null && wreck.Time < LifeMax)
				{
					for (int i = 0; i < wreck.Pieces.Length; i++)
						Move(ref wreck.Pieces[i], wreck.FloorY, wreck.Time, dt);
					continue;
				}
				if (wreck.Value != null)
					continue;
				if (wreck.Root != null)
					Object.Destroy(wreck.Root.gameObject);
				world.DelEntity(entity);
			}
		}

		private static void Move(ref VehicleDebrisPiece piece, float floorY, float time, float dt)
		{
			var t = piece.Transform;
			if (time >= piece.Life)
			{
				if (t.gameObject.activeSelf)
					t.gameObject.SetActive(false);
				return;
			}
			piece.Velocity.y -= Gravity * dt;
			Vector3 position = t.position + piece.Velocity * dt;
			float floor = floorY + piece.Radius;
			if (position.y < floor)
			{
				position.y = floor;
				piece.Velocity = new Vector3(piece.Velocity.x * Friction, -piece.Velocity.y * Bounce, piece.Velocity.z * Friction);
				piece.Spin *= 0.45f;
				if (piece.Velocity.y < 0.8f)
				{
					piece.Velocity = Vector3.zero;
					piece.Spin = 0f;
				}
			}
			t.SetPositionAndRotation(position, Quaternion.AngleAxis(piece.Spin * dt, piece.Axis) * t.rotation);
			float left = piece.Life - time;
			if (left < VanishTime)
				t.localScale = Vector3.one * (left / VanishTime);
		}
	}
}
