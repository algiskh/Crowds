using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// The companion the player covers (<see cref="EscortNpc"/>, one per level):
	///  • Working  — at the lock; mobs go for the nearest of her and the player (<see cref="ZombieTargetComponent.Always"/>)
	///    and hit her by contact, standing at her (EscortAttackSystem). Each new stage she catches her breath: full health. Her death fails the level.
	///  • Entering — from EnterStage: walks to WaitSpot, nobody's target any more.
	///  • Talking  — the player is in the room as well: the briefing.
	///  • Waiting  — safe until the end; at ExitStage she stands at ExitSpot.
	/// A "placed" one (EscortNpc.Placed, Jody at the wheel of "Пит-стоп") stays where WheelStorySystem puts her: Working from GuardStage
	/// until EnterStage, Waiting otherwise.
	/// EscortBriefedCondition ends the stage. A checkpoint respawn after EnterStage finds her already waiting.
	/// Registered after AllySystem, before DamageSystem. See Docs/KeyLevelFeature.md.
	/// </summary>
	public sealed class EscortSystem : IEcsInitSystem, IEcsRunSystem
	{
		internal const float ContactSlack = 0.2f;
		private const float TurnSpeed = 360f, ArriveDistance = 0.35f;

		private bool _frozen;
		private DifficultyStage _stage;

		public void Init(IEcsSystems systems)
		{
			var view = Object.FindFirstObjectByType<EscortNpc>();
			if (view == null)
				return;
			var world = systems.GetWorld();
			int entity = world.NewEntity();
			ref var escort = ref world.GetPool<EscortComponent>().Add(entity);
			escort.View = view;
			escort.State = view.Placed ? EscortState.Waiting : EscortState.Working;
			escort.Facing = view.transform.rotation;
			if (view.Indicator != null)
				view.Indicator.Setup(view.MaxHealth);
			if (view.Placed)
				return;

			int mobOnly = NavMesh.GetAreaFromName("MobOnly");
			if (mobOnly >= 0)
				view.Agent.areaMask &= ~(1 << mobOnly);
			view.Agent.updateRotation = false;
			Place(view, view.transform.position);
			view.Play(EscortNpc.WorkState, 0f);
			Expose(world, entity, view);
		}

		// Mobs go for her and can hurt her.
		private static void Expose(EcsWorld world, int entity, EscortNpc view)
		{
			ref var health = ref world.GetPool<HealthComponent>().Add(entity);
			health.MaxHealth = health.CurrentHealth = view.MaxHealth;
			health.TargetType = TargetType.Player; // melee strikes hit her like the player
			ref var move = ref world.GetPool<MoveComponent>().Add(entity);
			move.Transform = view.transform;
			ref var target = ref world.GetPool<ZombieTargetComponent>().Add(entity);
			target.Value = view.transform;
			target.Always = true;
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<EscortComponent>(out _))
				return;
			int entity = -1;
			foreach (int e in world.Filter<EscortComponent>().End())
				entity = e;
			ref var escort = ref world.GetPool<EscortComponent>().Get(entity);
			var view = escort.View;

			bool paused = world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused;
			if (paused != _frozen)
			{
				_frozen = paused;
				view.SetPaused(paused);
				if (!view.Placed && view.Agent.isOnNavMesh)
				{
					view.Agent.isStopped = paused;
					if (paused)
						view.Agent.velocity = Vector3.zero;
				}
			}
			bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			if (paused || escort.State == EscortState.Dead)
				return;

			ref var difficulty = ref world.GetAsSingleton<DifficultyComponent>();
			if (difficulty.Stage != null && difficulty.Stage != _stage)
				OnStage(world, entity, ref escort, difficulty.Stage.DifficultyLevel, _stage == null);
			_stage = difficulty.Stage;

			float dt = Time.deltaTime;
			switch (escort.State)
			{
				case EscortState.Working:
					ref var health = ref world.GetPool<HealthComponent>().Get(entity);
					if (view.Indicator != null)
						view.Indicator.Set(!failing, health.CurrentHealth);
					if (health.CurrentHealth <= 0f)
					{
						if (!failing)
							Die(world, entity, ref escort);
						return;
					}
					if (!failing)
						Contacts(world, entity, ref escort, dt);
					break;

				case EscortState.Entering:
					var spot = view.WaitSpot;
					bool arrived = Flat(view.transform.position - spot.position).magnitude <= ArriveDistance;
					if (!arrived && view.Agent.isOnNavMesh)
					{
						// Asked again until the door has let the navmesh through.
						if (!view.Agent.pathPending && (!view.Agent.hasPath || view.Agent.pathStatus != NavMeshPathStatus.PathComplete))
							view.Agent.SetDestination(spot.position);
						float speed = view.Agent.velocity.magnitude;
						view.Play(speed > 0.2f ? EscortNpc.WalkState : EscortNpc.IdleState);
						view.SetWalkRate(Mathf.Max(0.8f, speed));
						if (speed > 0.2f)
							escort.Facing = Quaternion.LookRotation(Flat(view.Agent.velocity));
						break;
					}
					if (view.Agent.hasPath)
						view.Agent.ResetPath();
					view.Play(EscortNpc.IdleState);
					escort.Facing = spot.rotation;
					if (!failing && PlayerInRoom(world, view, out Vector3 player))
					{
						escort.Facing = Quaternion.LookRotation(Flat(player - view.transform.position));
						escort.State = EscortState.Talking;
						world.StartDialogue(view.Briefing);
					}
					break;

				case EscortState.Talking:
					if (!world.IsDialogueActive())
					{
						escort.State = EscortState.Waiting;
						escort.Facing = view.WaitSpot.rotation;
					}
					break;
			}
			if (!view.Placed)
				view.transform.rotation = Quaternion.RotateTowards(view.transform.rotation, escort.Facing, TurnSpeed * dt);
		}

		private static void OnStage(EcsWorld world, int entity, ref EscortComponent escort, DifficultyLevel level, bool first)
		{
			var view = escort.View;
			if (view.Placed)
			{
				bool guarded = level >= view.GuardStage && level < view.EnterStage;
				if (escort.State == EscortState.Working)
					Safe(world, entity, view);
				if (guarded)
					Expose(world, entity, view);
				escort.State = guarded ? EscortState.Working : EscortState.Waiting;
				return;
			}
			if (level < view.EnterStage)
			{
				ref var health = ref world.GetPool<HealthComponent>().Get(entity);
				if (health.CurrentHealth > 0f)
					health.CurrentHealth = view.MaxHealth;
				return;
			}
			if (escort.State == EscortState.Working)
			{
				Safe(world, entity, view);
				escort.State = EscortState.Entering;
				view.Agent.speed = view.WalkSpeed;
				if (first && level > view.EnterStage) // respawned at a later checkpoint
				{
					Place(view, view.WaitSpot.position);
					view.Play(EscortNpc.IdleState, 0f);
					escort.Facing = view.transform.rotation = view.WaitSpot.rotation;
					escort.State = EscortState.Waiting;
				}
			}
			if (level >= view.ExitStage && view.ExitSpot != null && level != DifficultyLevel.finish)
			{
				Place(view, view.ExitSpot.position);
				view.Play(EscortNpc.IdleState, 0f);
				escort.Facing = view.transform.rotation = view.ExitSpot.rotation;
				escort.State = EscortState.Waiting;
			}
		}

		private static void Place(EscortNpc view, Vector3 position)
		{
			view.Agent.enabled = false;
			view.transform.position = NavMesh.SamplePosition(position, out var hit, 2f, view.Agent.areaMask) ? hit.position : position;
			view.Agent.enabled = true;
		}

		private static bool PlayerInRoom(EcsWorld world, EscortNpc view, out Vector3 position)
		{
			position = default;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null ||
			    !world.TryGetAsSingleton<MissionComponent>(out var mission))
				return false;
			position = player.Value.transform.position;
			return MissionSystem.IsInZone(mission, view.RoomZone, position);
		}

		// Nobody's target and nothing to hit any more.
		private static void Safe(EcsWorld world, int entity, EscortNpc view)
		{
			if (view.Indicator != null)
				view.Indicator.Set(false, 0f);
			world.GetPool<ZombieTargetComponent>().Del(entity);
			world.GetPool<MoveComponent>().Del(entity);
			world.GetPool<HealthComponent>().Del(entity);
		}

		private static void Die(EcsWorld world, int entity, ref EscortComponent escort)
		{
			Safe(world, entity, escort.View);
			escort.State = EscortState.Dead;
			if (!escort.View.Placed)
				escort.View.Agent.enabled = false;
			escort.View.Play(EscortNpc.DeathState, 0.15f);
			Blood(world, escort.View.transform.position, -escort.View.transform.forward);
			world.CreateSimpleEntity<EndGameComponent>().isWin = false;
		}

		// The numbers and the cooldown mobs use against the player (CollisionSystem), as for the soldiers (AllySystem).
		private static void Contacts(EcsWorld world, int entity, ref EscortComponent escort, float dt)
		{
			escort.Invulnerability -= dt;
			var mobs = world.GetPool<MobComponent>();
			var melee = world.GetPool<MeleeAttackerComponent>();
			var ranged = world.GetPool<RangedAttackerComponent>();
			Vector3 position = escort.View.transform.position;
			foreach (int e in world.Filter<MobComponent>().End())
			{
				ref var mob = ref mobs.Get(e);
				if (mob.Value == null || mob.Config == null || mob.Cooldown > 0f || !mob.Value.gameObject.activeInHierarchy || melee.Has(e) || ranged.Has(e))
					continue;
				Vector3 away = Flat(position - mob.Value.transform.position);
				if (away.magnitude > mob.Config.HitRadius + ContactSlack)
					continue;
				mob.Cooldown = mob.Config.HitCooldown;
				if (escort.Invulnerability > 0f)
					continue;
				escort.Invulnerability = escort.View.HitInvulnerability;
				ref var request = ref world.CreateSimpleEntity<RequestDamageComponent>();
				request.Target = world.PackEntity(entity);
				request.Damage = mob.Config.Damage;
				Blood(world, position, away);
			}
		}

		private static void Blood(EcsWorld world, Vector3 position, Vector3 direction)
		{
			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = "blood";
			fx.Position = position + Vector3.up * 1.2f;
			ref var decal = ref world.CreateSimpleEntity<RequestDecalComponent>();
			decal.Position = position;
			decal.Id = "Blood";
			decal.Direction = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
			decal.Scale = 1f;
		}

		private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
	}
}
