using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// The player carries a <see cref="CarryLoad"/> (the wheel of "Пит-стоп"); elsewhere does nothing.
	///  • It lies where it is found; from the take stage on walking over it picks it up. The first time that ends the stage "take it".
	///  • In the hands: slower, no gun (<c>world.IsUnarmed()</c> is true while <c>world.IsCarrying()</c>). The player's own fire, melee or
	///    grenade press (RequestDropLoadComponent, InputSystem; not auto-fire) drops it and the gun is back at once.
	///  • After a drop it isn't grabbed again underfoot: the player steps away from it, or nobody is near and nobody shoots for a moment.
	///  • In the deliver stage it is handed over at the goal: the key ends the stage. Zombies of the ambushes come out by the metres carried,
	///    counted from the moment the load is inside the ambush area and the deliver stage has come (its guards are dead).
	/// The pose of the hands and the load in them: PlayerAnimator.SetCarried. Registered after UnarmedSystem.
	/// </summary>
	public sealed class CarrySystem : IEcsInitSystem, IEcsRunSystem
	{
		private enum State { Hidden, Ground, Carried, Done }

		private const float DropTime = 0.35f, DropAhead = 0.75f;
		private const float RearmTime = 0.8f, RearmRange = 8f, RearmGunRange = 35f; // nobody this near and no shots for this long → may be picked up again
		private const float RearmStep = 0.6f; // or this far out of the pickup radius

		private CarryLoad _load;
		private State _state;
		private DifficultyLevel? _stage;
		private float _timer, _calm;
		private bool _armed, _restored;
		private bool _waiting, _takenOnce, _droppedOnce;
		private bool _entered, _hunted; // the load has been in the ambush area / the zombies are coming
		private Vector3 _huntFrom;
		private int _ambush;
		private Vector3 _place, _fallFrom;
		private Quaternion _fallTurn;
		private float _yaw;

		public void Init(IEcsSystems systems)
		{
			_load = Object.FindFirstObjectByType<CarryLoad>();
			if (_load == null)
				return;
			_restored = CheckpointSession.Restoring != null;
			systems.GetWorld().CreateSimpleEntity<CarryComponent>();
			_yaw = _load.Place.eulerAngles.y;
			_load.Model.gameObject.SetActive(false);
			Marks(false, false);
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (_load == null)
				return;
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			if (player == null)
				return;

			if (world.GetAsSingleton<DifficultyComponent>().Stage is { } stage && stage.DifficultyLevel != _stage)
			{
				_stage = stage.DifficultyLevel;
				ApplyStage(world, player);
			}

			bool drop = world.Filter<RequestDropLoadComponent>().End().GetEntitiesCount() > 0;
			world.DeleteAllWith<RequestDropLoadComponent>();
			float dt = Time.deltaTime;
			_timer += dt;
			switch (_state)
			{
				case State.Ground:
					Fall();
					if (MayCarry && !Fallen(world, player) && MayTake(world, player, dt))
						Take(world, player);
					break;
				case State.Carried:
					if (drop || Fallen(world, player))
					{
						Drop(world, player);
						break;
					}
					UnarmedSystem.Walk(world, player, FullSpeed(world) * _load.Speed);
					if (_stage == _load.DeliverStage && Flat(player.transform.position - _load.Goal.position) <= _load.GoalRadius)
					{
						world.GetAsSingleton<MissionComponent>().CollectedKeys.Add(_load.DeliveredKey);
						Release(world, player);
						Hide(State.Done);
					}
					break;
			}
			if (_state is State.Ground or State.Carried)
				Ambushes(world, _state == State.Carried ? player.transform.position : _place);
			ref var carry = ref world.GetAsSingleton<CarryComponent>();
			carry.Waiting = _waiting;
			carry.Position = _place;
		}

		private void ApplyStage(EcsWorld world, Player player)
		{
			var stage = _stage.Value;
			if (stage < _load.AppearStage)
				return;
			if (stage > _load.DeliverStage)
			{
				if (_state == State.Carried)
					Release(world, player);
				if (_state != State.Done)
					Hide(State.Done);
				return;
			}
			if (_state == State.Hidden)
			{
				_load.Model.gameObject.SetActive(true);
				bool late = _restored && stage == _load.DeliverStage; // behind the gate already
				_takenOnce = late;
				var place = late ? _load.CheckpointPlace : _load.Place;
				_yaw = place.eulerAngles.y;
				Lay(place.position, instant: true);
			}
			if (MayCarry && _state == State.Ground && !_waiting)
			{
				_armed = true;
				Marks(true, false);
			}
			if (_state == State.Carried)
				Marks(false, stage == _load.DeliverStage);
		}

		private bool MayCarry => _stage >= _load.TakeStage && _stage <= _load.DeliverStage;

		// ------------------------------------------------------------------ on the ground

		private void Lay(Vector3 place, bool instant)
		{
			_state = State.Ground;
			_place = place;
			_fallFrom = _load.Model.position;
			_fallTurn = _load.Model.rotation;
			_timer = instant ? 10f : 0f;
			Fall();
		}

		private void Fall()
		{
			float k = Mathf.Clamp01(_timer / DropTime);
			float fall = k * k;
			Vector3 lying = _place + Vector3.up * (_load.HalfWidth + 0.01f);
			// One small bounce at the end.
			float t = _timer - DropTime;
			float hop = t is > 0f and < 0.18f ? Mathf.Sin(t / 0.18f * Mathf.PI) * 0.06f : 0f;
			Vector3 at = Vector3.Lerp(_fallFrom, lying, k);
			at.y = Mathf.Lerp(_fallFrom.y, lying.y, fall) + hop;
			_load.Model.SetPositionAndRotation(at, Quaternion.Slerp(_fallTurn, Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Euler(0f, 0f, 90f), fall));
			_load.GroundMark.transform.position = _place;
		}

		private bool MayTake(EcsWorld world, Player player, float dt)
		{
			float distance = Flat(player.transform.position - _place);
			var input = world.GetAsSingleton<PlayerInputComponent>();
			bool shooting = input.IsFiring && !input.IsAutoFire;
			if (!_armed)
			{
				_calm = input.IsFiring || MobNear(world, player.transform.position) ? 0f : _calm + dt;
				_armed = distance > _load.PickupRadius + RearmStep || _calm >= RearmTime;
			}
			return _armed && !shooting && _timer > DropTime && distance <= _load.PickupRadius;
		}

		// Liquidators shoot from afar: their fight isn't over while any of them is about.
		private static bool MobNear(EcsWorld world, Vector3 at)
		{
			var mobs = world.GetPool<MobComponent>();
			var liquidators = world.GetPool<LiquidatorComponent>();
			foreach (int e in world.Filter<MobComponent>().Inc<HealthComponent>().End())
				if (mobs.Get(e).Value != null && Flat(mobs.Get(e).Value.transform.position - at) < (liquidators.Has(e) ? RearmGunRange : RearmRange))
					return true;
			return false;
		}

		// ------------------------------------------------------------------ in the hands

		private void Take(EcsWorld world, Player player)
		{
			_state = State.Carried;
			world.GetAsSingleton<CarryComponent>().Carrying = true;
			// A grenade being aimed is put away.
			ref var grenade = ref world.GetAsSingleton<GrenadeStateComponent>();
			grenade.IsCharging = false;
			grenade.ChargeTime = 0f;
			if (world.TryGetAsSingleton<GrenadeAimVisualizerComponent>(out var aim) && aim.Value != null)
				aim.Value.Hide();
			if (player.BodyAnimator != null)
				player.BodyAnimator.SetCarried(_load.Model, _load.Radius, _load.HalfWidth);
			Marks(false, _stage == _load.DeliverStage);
			world.GetAsSingleton<MissionComponent>().CollectedKeys.Add(_load.TakenKey);
			if (!_takenOnce)
				Say(world, _load.TakenMessage);
			_takenOnce = true;
		}

		private void Drop(EcsWorld world, Player player)
		{
			Release(world, player);
			// Not into a wall and not through a fence.
			Vector3 at = player.transform.position, place = at + player.transform.forward * DropAhead;
			if (player.TryGetComponent(out NavMeshAgent agent) && NavMesh.SamplePosition(at, out var from, 1.5f, agent.areaMask))
				place = NavMesh.Raycast(from.position, place, out var wall, agent.areaMask) ? from.position : wall.position;
			place.y = at.y;
			_yaw = player.transform.eulerAngles.y;
			_armed = false;
			_calm = 0f;
			Lay(place, instant: false);
			Marks(true, false);
			if (!_droppedOnce)
				Say(world, _load.DroppedMessage);
			_droppedOnce = true;
		}

		private void Release(EcsWorld world, Player player)
		{
			world.GetAsSingleton<CarryComponent>().Carrying = false;
			world.GetPool<MoveComponent>().Get(player.Entity).Speed = FullSpeed(world);
			if (player.BodyAnimator != null)
				player.BodyAnimator.SetCarried(null, 0f, 0f);
		}

		private void Ambushes(EcsWorld world, Vector3 load)
		{
			_entered |= _load.AmbushArea.Contains(new Vector2(load.x, load.z));
			if (!_entered || _stage != _load.DeliverStage)
				return;
			if (!_hunted)
			{
				_hunted = true;
				_huntFrom = load;
			}
			var list = _load.Ambushes;
			while (_ambush < list.Length && Flat(load - _huntFrom) >= list[_ambush].Metres)
			{
				var pool = world.GetPool<MobSpawnRequestComponent>();
				foreach (var point in list[_ambush].Points)
				{
					ref var request = ref pool.Add(world.NewEntity());
					request.Config = list[_ambush].Mob;
					request.SpawnPoint = point;
				}
				_ambush++;
			}
		}

		private static void Say(EcsWorld world, string message)
		{
			if (!string.IsNullOrEmpty(message))
				world.CreateSimpleEntity<RequestUILogComponent>().Message = message;
		}

		// ------------------------------------------------------------------ helpers

		private void Hide(State state)
		{
			_state = state;
			_load.Model.gameObject.SetActive(false);
			Marks(false, false);
		}

		private void Marks(bool ground, bool goal)
		{
			_load.GroundMark.SetActive(ground);
			_load.GoalMark.SetActive(goal);
			_waiting = ground;
		}

		private static bool Fallen(EcsWorld world, Player player)
		{
			var health = world.GetPool<HealthComponent>();
			return health.Has(player.Entity) && health.Get(player.Entity).CurrentHealth <= 0f ||
			       world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
		}

		private static float FullSpeed(EcsWorld world) => world.GetAsSingleton<MainHolderComponent>().Value.PlayerConfig.Speed;

		private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
	}

	public static class CarryExtensions
	{
		/// <summary>The player has a load in the hands (CarrySystem): walks slower, the gun is away until the load is dropped.</summary>
		public static bool IsCarrying(this EcsWorld world) => world.TryGetAsSingleton<CarryComponent>(out var carry) && carry.Carrying;
	}
}
