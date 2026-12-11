using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The story intro on a level with an <see cref="IntroLevel"/> (the winter level); elsewhere does nothing.
	///  • FlyIn    — the camera comes down to the player, controls locked.
	///  • Approach — the unarmed player walks up to the soldiers (arrows, objective: the level's first stage).
	///  • Talk     — cutscene: the dialogue's place. Not written yet: a pause with the camera closer.
	///  • Lookout  — one soldier looks around.
	///  • Fight    — gun in hand, infinite reserve, the soldiers join (AllySystem.Join → the next stage, the horde). The
	///    blizzard grows; later the player freezes, so the fight always ends in death.
	///  • Ending   — death: instead of the usual fail sequence (FailSequenceSystem stands aside) the camera leaves into the
	///    snow and <see cref="IntroEndScreen"/> offers the campaign or survival.
	/// Registered after FollowSystem: in the cutscene phases it overrides the camera. See Docs/WinterLevelFeature.md.
	/// </summary>
	public sealed class IntroSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const float CloseUp = 0.6f;        // camera distance in the cutscene, share of the game camera's
		private const float CloseUpTime = 1.2f;
		private const float TurnSpeed = 420f;
		private const float HudFade = 2f;          // alpha per second
		private const float ColdTick = 0.5f;
		private static readonly Color Snow = new(0.72f, 0.78f, 0.87f);

		private IntroLevel _level;
		private CanvasGroup _hud;
		private IntroEndScreen _end;
		private float _closeUp, _coldTimer, _storm, _lookout;
		private int _gusts;
		private bool _endShown, _leaving, _cameraTaken;
		private Vector3 _deathCameraPos;
		private Quaternion _deathCameraRot;

		public void Init(IEcsSystems systems)
		{
			_level = Object.FindFirstObjectByType<IntroLevel>();
			if (_level == null)
				return;
			IntroLevel.Seen = true;
			var world = systems.GetWorld();
			world.CreateSimpleEntity<IntroComponent>().Unarmed = true;

			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			weapon.GunConfig = _level.Gun;
			weapon.CurrentMagazineCount = _level.Gun.MagazineCapacity;
			KeepAmmo(world);

			var canvas = world.GetAsSingleton<WeaponUIViewComponent>().Value.GetComponentInParent<Canvas>();
			if (canvas != null)
			{
				var root = canvas.rootCanvas.gameObject;
				if (!root.TryGetComponent(out _hud))
					_hud = root.AddComponent<CanvasGroup>();
				_hud.alpha = 0f;
			}
			_end = IntroEndScreen.Create();
			_end.SetVeil(FogColor, 1f); // the fly-in comes out of the haze
		}

		private Color FogColor => _level.Blizzard != null ? _level.Blizzard.FogColor : Snow;

		public void Run(IEcsSystems systems)
		{
			if (_level == null)
				return;
			var world = systems.GetWorld();
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			ref var intro = ref world.GetAsSingleton<IntroComponent>();
			float dt = Time.deltaTime;

			bool dead = world.GetAsSingleton<FailSequenceComponent>().Phase != FailSequencePhase.Inactive;
			if (dead && intro.Phase != IntroPhase.Ending)
				Enter(ref intro, IntroPhase.Ending);
			// The fly-in waits for the loading curtain.
			if (intro.Phase != IntroPhase.FlyIn || LoadingScreen.Instance == null)
				intro.Timer += dt;

			switch (intro.Phase)
			{
				case IntroPhase.FlyIn:
					Lock(world, true);
					_end.SetVeil(FogColor, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.5f, intro.Timer / _level.FlyInTime)));
					if (intro.Timer >= _level.FlyInTime)
					{
						Lock(world, false);
						Enter(ref intro, IntroPhase.Approach);
					}
					break;
				case IntroPhase.Approach:
					if (NearSoldier(world, player.transform.position))
					{
						Lock(world, true);
						DismissArrows(world);
						Enter(ref intro, IntroPhase.Talk);
					}
					break;
				case IntroPhase.Talk:
					FaceSoldiers(world, player.transform);
					if (intro.Timer >= _level.DialogueTime)
					{
						Enter(ref intro, IntroPhase.Lookout);
						if (_level.StormAudio != null)
							_level.StormAudio.PlayTurn();
					}
					break;
				case IntroPhase.Lookout:
					FaceSoldiers(world, player.transform);
					if (intro.Timer >= _level.LookoutTime)
					{
						StartFight(world, ref intro);
						Enter(ref intro, IntroPhase.Fight);
					}
					break;
				case IntroPhase.Fight:
					KeepAmmo(world);
					Freeze(world, player, intro.Timer, dt);
					_storm = intro.Timer / _level.StormTime;
					if (_gusts < _level.GustTimes.Length && intro.Timer >= _level.GustTimes[_gusts])
					{
						_gusts++;
						Gust();
					}
					break;
				case IntroPhase.Ending:
					Ending(ref intro);
					break;
			}

			if (intro.Unarmed)
				Walk(world, player);
			_lookout = Mathf.MoveTowards(_lookout, intro.Phase == IntroPhase.Lookout ? 1f : 0f, dt * 3f);
			if (_level.Lookout != null)
				_level.Lookout.SetIdleVariant(_lookout);
			if (_level.Blizzard != null)
				_level.Blizzard.Set(_storm, dt, intro.Phase == IntroPhase.FlyIn
					? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.85f, intro.Timer / _level.FlyInTime))
					: 0f);
			if (_level.StormAudio != null)
				_level.StormAudio.SetStorm(_storm);
			if (_hud != null)
				_hud.alpha = Mathf.MoveTowards(_hud.alpha, intro.Phase == IntroPhase.Fight ? 1f : 0f, HudFade * dt);
			MoveCamera(world, player.transform, intro, dt);
		}

		private static void Enter(ref IntroComponent intro, IntroPhase phase)
		{
			intro.Phase = phase;
			intro.Timer = 0f;
		}

		private static void Lock(EcsWorld world, bool locked) => world.GetAsSingleton<InputLockComponent>().Locked = locked;

		// ------------------------------------------------------------------ approach, cutscene

		// No gun: the walking speed, and the body looks where it goes (LookAtCursorSystem stands aside).
		private void Walk(EcsWorld world, Player player)
		{
			world.GetPool<MoveComponent>().Get(player.Entity).Speed = _level.WalkSpeed;
			Vector3 move = world.GetAsSingleton<PlayerInputComponent>().Move;
			if (move.sqrMagnitude > 0.01f)
				Turn(player.transform, move);
		}

		private static void Turn(Transform t, Vector3 direction)
		{
			direction.y = 0f;
			if (direction.sqrMagnitude > 0.0001f)
				t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(direction), TurnSpeed * Time.deltaTime);
		}

		private bool NearSoldier(EcsWorld world, Vector3 position)
		{
			var pool = world.GetPool<AllyComponent>();
			float radius = _level.TalkRadius * _level.TalkRadius;
			foreach (var entity in world.Filter<AllyComponent>().End())
			{
				Vector3 d = pool.Get(entity).View.transform.position - position;
				d.y = 0f;
				if (d.sqrMagnitude <= radius)
					return true;
			}
			return false;
		}

		// The player and the soldiers face each other; the lookout turns to the field when it's his moment.
		private void FaceSoldiers(EcsWorld world, Transform player)
		{
			var pool = world.GetPool<AllyComponent>();
			Vector3 sum = Vector3.zero;
			foreach (var entity in world.Filter<AllyComponent>().End())
			{
				ref var ally = ref pool.Get(entity);
				Vector3 to = player.position - ally.View.transform.position;
				to.y = 0f;
				sum -= to;
				if (world.GetAsSingleton<IntroComponent>().Phase == IntroPhase.Talk && to.sqrMagnitude > 0.01f)
					ally.HomeRotation = Quaternion.LookRotation(to); // AllySystem turns a waiting soldier there
			}
			Turn(player, sum);
		}

		private static void DismissArrows(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<MissionComponent>(out var mission) || mission.Arrows == null)
				return;
			foreach (var arrow in mission.Arrows)
				if (arrow != null)
					arrow.Dismiss();
		}

		// ------------------------------------------------------------------ fight

		private void StartFight(EcsWorld world, ref IntroComponent intro)
		{
			intro.Unarmed = false;
			Lock(world, false);
			AllySystem.Join(world, _level.Squad);
			world.CreateSimpleEntity<UpdateWeaponViewRequestComponent>();
		}

		private void KeepAmmo(EcsWorld world) =>
			world.GetAsSingleton<AmmoInventoryComponent>().Ammo[_level.Gun.Caliber] = AmmoInventoryComponent.Infinite;

		private void Freeze(EcsWorld world, Player player, float time, float dt)
		{
			float frozen = Mathf.Clamp01((time - _level.FreezeStart) / _level.FreezeTime);
			float speed = world.GetAsSingleton<MainHolderComponent>().Value.PlayerConfig.Speed;
			world.GetPool<MoveComponent>().Get(player.Entity).Speed = speed * Mathf.Lerp(1f, _level.FrozenSpeed, frozen);
			if (frozen < 1f)
				return;
			_coldTimer -= dt;
			if (_coldTimer > 0f)
				return;
			_coldTimer = ColdTick;
			ref var request = ref world.CreateSimpleEntity<RequestDamageComponent>();
			request.Target = world.PackEntity(player.Entity);
			request.Damage = _level.FrozenDamage * ColdTick;
			request.IsPeriodic = true;
		}

		// ------------------------------------------------------------------ ending

		private void Gust()
		{
			if (_level.StormAudio != null)
				_level.StormAudio.PlayGust();
		}

		private void Ending(ref IntroComponent intro)
		{
			if (!_leaving && intro.Timer >= _level.FlyOutDelay)
			{
				_leaving = true; // the camera goes up
				Gust();
			}
			float t = Mathf.Clamp01((intro.Timer - _level.FlyOutDelay) / _level.FlyOutTime);
			_storm = Mathf.Max(_storm, t);
			_end.SetVeil(Color.Lerp(FogColor, Snow, t), Mathf.SmoothStep(0f, 1f, (t - 0.45f) / 0.5f));
			if (t >= 1f && !_endShown)
			{
				_endShown = true;
				_end.ShowChoice();
			}
		}

		// ------------------------------------------------------------------ camera

		private void MoveCamera(EcsWorld world, Transform player, in IntroComponent intro, float dt)
		{
			var view = world.GetAsSingleton<CameraViewComponent>();
			CameraView.Compute(view.BaseOffset, view.BaseRotation, out var offset, out var rotation);
			bool talking = intro.Phase is IntroPhase.Talk or IntroPhase.Lookout;
			_closeUp = Mathf.MoveTowards(_closeUp, talking ? 1f : 0f, dt / CloseUpTime);

			Vector3 flat = rotation * Vector3.forward;
			flat.y = 0f;
			flat.Normalize();
			Vector3 from = player.position + offset;
			float up;
			if (intro.Phase == IntroPhase.FlyIn)
			{
				float t = Mathf.Clamp01(intro.Timer / _level.FlyInTime);
				up = 1f - t * t * t * (t * (t * 6f - 15f) + 10f);
				// From straight above the player to the game framing.
				var down = Quaternion.LookRotation(Vector3.down, flat);
				Vector3 above = player.position + Vector3.up * (offset.y + _level.FlyInHeight);
				view.Camera.SetPositionAndRotation(Vector3.Lerp(from, above, up), Quaternion.Slerp(rotation, down, Mathf.Sqrt(up)));
			}
			else if (intro.Phase == IntroPhase.Ending)
			{
				float t = Mathf.Clamp01((intro.Timer - _level.FlyOutDelay) / _level.FlyOutTime);
				up = t * t; // ease in
				if (!_cameraTaken)
				{
					_cameraTaken = true; // where the game camera lagged behind the player: no jump
					_deathCameraPos = view.Camera.position;
					_deathCameraRot = view.Camera.rotation;
				}
				// Closer to the fallen player, then away until straight above; the player stays in the frame all the way.
				float near = Mathf.SmoothStep(0f, 1f, intro.Timer / _level.PushInTime);
				Vector3 body = player.position;
				Vector3 close = Vector3.Lerp(from, body, _level.PushIn), above = body + Vector3.up * (offset.y + _level.FlyOutHeight);
				Vector3 position = Vector3.Lerp(Vector3.Lerp(_deathCameraPos, close, near), above, up);
				var framing = Quaternion.Inverse(Quaternion.LookRotation(body - close, flat)) * rotation;
				var look = Quaternion.LookRotation(body - position, flat) * Quaternion.Slerp(framing, Quaternion.identity, up);
				view.Camera.SetPositionAndRotation(position, Quaternion.Slerp(_deathCameraRot, look, near));
			}
			else
			{
				if (_closeUp <= 0f)
					return; // the game camera
				Vector3 target = Vector3.Lerp(view.Target.position, SquadCenter(world, player.position), 0.5f) + offset * CloseUp;
				view.Camera.SetPositionAndRotation(
					Vector3.Lerp(view.Camera.position, target, Mathf.SmoothStep(0f, 1f, _closeUp) * Mathf.Min(1f, 4f * dt)), rotation);
			}
		}

		private static Vector3 SquadCenter(EcsWorld world, Vector3 fallback)
		{
			var pool = world.GetPool<AllyComponent>();
			var sum = Vector3.zero;
			int count = 0;
			foreach (var entity in world.Filter<AllyComponent>().End())
			{
				sum += pool.Get(entity).View.transform.position;
				count++;
			}
			return count > 0 ? sum / count : fallback;
		}
	}

	public static class IntroExtensions
	{
		/// <summary>The player has no gun yet (intro level): no fire, melee, grenades or aiming; the hands are empty.</summary>
		public static bool IsUnarmed(this EcsWorld world) =>
			world.TryGetAsSingleton<IntroComponent>(out var intro) && intro.Unarmed;
	}
}
