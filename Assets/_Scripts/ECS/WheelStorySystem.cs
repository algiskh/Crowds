using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The story of a level with a <see cref="WheelStory"/> ("Пит-стоп"); elsewhere does nothing.
	///  • The opening, with the game's own models and camera: the motorhome comes in and bursts a tyre on the spikes, the camera shows
	///    the barrier of the depot and a liquidator who peers through it and runs off to his people (meanwhile Ray and Jody get out unseen), then back to them. The player is hidden and locked
	///    (<see cref="StorySceneComponent"/>); any "next" key hurries the wordless parts. Skipped on a checkpoint respawn and in the benchmark.
	///  • By stage: Jody stands by the motorhome; once the player is out of sight it is on the jack without the wheel and she kneels at the hub;
	///    once they have talked the new wheel goes onto the hub and she tightens its nuts through the fights; the zombies go for her too
	///    (EscortNpc on her root, EscortSystem). Then she gets up.
	///  • The end: the player is inside, the motorhome drives off past the barrier; the stage's timer brings the win.
	/// Registered after FollowSystem and DialogueSystem: in the scenes it overrides the camera. See Docs/LiquidatorLevelFeature.md.
	/// </summary>
	public sealed class WheelStorySystem : IEcsInitSystem, IEcsRunSystem
	{
		private enum Phase { Load, Drive, Flat, ToGate, Gate, Alarm, Back, Plan, Unlock, Play, Leave }

		private const float PanTime = 1.5f, FlatPause = 0.7f, UnlockDelay = 0.25f;
		private const float GateZoom = 0.6f;    // the camera comes this much closer at the gate
		private const float WatchTime = 2f;    // s at the gate at least before the lookout runs
		private const float AlarmTime = 2.8f, AlarmFollow = 8f; // the camera watches him go, m it moves after him
		private const float NoticeTime = 0.5f, RunSpeed = 6.8f, RunTurn = 420f;
		private const float LeaveSpeedUp = 2.6f; // m/s²
		private const float Follow = 1.6f;      // s the camera goes with the leaving motorhome

		private static readonly int Idle = Animator.StringToHash("idle"), Work = Animator.StringToHash("work");
		private const float MountTime = 0.8f, TurnSpeed = 220f;

		private WheelStory _story;
		private Phase _phase;
		private float _timer, _flat, _lift, _spin, _leaveSpeed, _near;
		private Vector3 _parked, _focus, _cameraFrom;
		private Quaternion _bodyPose;
		private Vector3 _bodyPlace;
		private bool _restored, _burst, _hidden, _jacked, _paused;
		private bool _mounted, _dead;
		private float _mounting = -1f; // 0…1: the new wheel on its way to the hub
		private Vector3 _spareAt;
		private Quaternion _spareTurn, _facing;
		private DifficultyLevel? _stage;
		private CanvasGroup _hud;
		private readonly List<Renderer> _renderers = new();
		private bool _alarmed;
		private float _lookoutTime;

		public void Init(IEcsSystems systems)
		{
			_story = Object.FindFirstObjectByType<WheelStory>();
			if (_story == null)
				return;
			_restored = CheckpointSession.Restoring != null;
			_parked = _story.Van.position;
			_bodyPose = _story.VanBody.localRotation;
			_bodyPlace = _story.VanBody.localPosition;
			if (_story.Spare != null)
				(_spareAt, _spareTurn) = (_story.Spare.transform.position, _story.Spare.transform.rotation);
			_facing = _story.StandPlace.rotation;
			TakeWheelOff(false, false);
			if (_restored || Crowds.Bench.BenchConfig.Pending != null)
			{
				_phase = Phase.Play;
				ShowAfterScene(instant: true);
				return;
			}
			var world = systems.GetWorld();
			world.CreateSimpleEntity<StorySceneComponent>();
			PlaceVan(_story.DriveIn);
			_focus = _parked;
			_story.Jody.gameObject.SetActive(false);
			if (_story.Spare != null)
				_story.Spare.SetActive(false);

			if (_story.Lookout != null)
			{
				_story.Lookout.gameObject.SetActive(true);
				_story.Lookout.Setup(_story.LookoutGun);
				_story.Lookout.SetCalm(true);
			}

			var canvas = world.GetAsSingleton<WeaponUIViewComponent>().Value.GetComponentInParent<Canvas>();
			if (canvas != null)
			{
				var root = canvas.rootCanvas.gameObject;
				if (!root.TryGetComponent(out _hud))
					_hud = root.AddComponent<CanvasGroup>();
			}
		}

		public void Run(IEcsSystems systems)
		{
			if (_story == null)
				return;
			var world = systems.GetWorld();
			bool paused = world.GetAsSingleton<PauseStateComponent>().IsPaused;
			if (paused != _paused)
			{
				_paused = paused;
				Nuts();
				if (_story.Lookout != null && _story.Lookout.isActiveAndEnabled)
					_story.Lookout.SetPaused(paused);
			}
			if (paused)
				return;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			float dt = Time.deltaTime;

			if (world.GetAsSingleton<DifficultyComponent>().Stage is { } stage && stage.DifficultyLevel != _stage)
			{
				_stage = stage.DifficultyLevel;
				ApplyStage(world, stage.DifficultyLevel);
			}

			bool scene = _phase != Phase.Play;
			if (scene)
				world.GetAsSingleton<InputLockComponent>().Locked = true;
			if (_hidden)
				Hide(player, true); // the gun model may appear later
			if (_hud != null)
				_hud.alpha = Mathf.MoveTowards(_hud.alpha, scene ? 0f : 1f, dt * (_phase == Phase.Load ? 100f : 3f));

			if (_phase != Phase.Load)
				_timer += dt;
			switch (_phase)
			{
				case Phase.Load:
					Hide(player, true);
					if (LoadingScreen.Instance == null)
					{
						Enter(Phase.Drive);
						Play(_story.Engine);
					}
					break;
				case Phase.Drive:
					Drive(world, dt);
					break;
				case Phase.Flat:
					if (_timer >= FlatPause && Said(world, _story.FlatLines))
					{
						if (_story.Headlights != null)
							_story.Headlights.SetActive(false);
						Enter(Phase.ToGate);
						_cameraFrom = _focus;
					}
					break;
				case Phase.ToGate:
					if (Pan(_story.Focus.position))
						Enter(Phase.Gate);
					break;
				case Phase.Gate:
					if (Said(world, _story.GateLines) && (_timer >= WatchTime || _story.Lookout == null))
						Enter(Phase.Alarm);
					break;
				case Phase.Alarm:
					_alarmed = true;
					_focus = _story.Focus.position + Vector3.left * (AlarmFollow * Mathf.SmoothStep(0f, 1f, (_timer - NoticeTime) / (AlarmTime - NoticeTime)));
					if (_timer >= AlarmTime || _story.Lookout == null || _timer > 0.2f && Hurry())
					{
						Enter(Phase.Back);
						_cameraFrom = _focus;
						Hide(player, false);
						ShowAfterScene(instant: false);
					}
					break;
				case Phase.Back:
					if (Pan(player.transform.position))
						Enter(Phase.Plan);
					break;
				case Phase.Plan:
					_focus = player.transform.position;
					if (Said(world, _story.PlanLines))
						Enter(Phase.Unlock);
					break;
				case Phase.Unlock:
					if (_timer < UnlockDelay) // the last press isn't a shot
						break;
					world.DeleteAllWith<StorySceneComponent>();
					world.GetAsSingleton<InputLockComponent>().Locked = false;
					Enter(Phase.Play);
					break;
				case Phase.Play:
					// The new wheel goes on once they have talked.
					if (_stage == _story.RepairStage && !_mounted && _mounting < 0f && _timer > 1f && !world.GetAsSingleton<MissionComponent>().DialoguePending && !world.IsDialogueActive())
						_mounting = 0f;
					Mount(dt);
					var body = _story.Jody.transform.parent;
					body.rotation = Quaternion.RotateTowards(body.rotation, _facing, TurnSpeed * dt);
					if (!_dead && world.TryGetAsSingleton<EscortComponent>(out var escort) && escort.State == EscortState.Dead)
					{
						_dead = true;
						TakeWheelOff(_jacked, true);
					}
					break;
				case Phase.Leave:
					Leave(dt);
					break;
			}

			_flat = Mathf.MoveTowards(_flat, _burst ? 1f : 0f, dt * 3f);
			_lift = _jacked ? 1f : Mathf.MoveTowards(_lift, 0f, dt * 3f); // up at once, nobody sees it; down before the player's eyes
			PoseVan();
			if (_phase != Phase.Play)
				MoveCamera(world);
			Lookout(world, dt);
		}

		// Peers at the road over the barrier; noticed: straightens up, turns and runs, gone once out of the picture.
		private void Lookout(EcsWorld world, float dt)
		{
			var who = _story.Lookout;
			if (who == null || !who.gameObject.activeSelf || _phase == Phase.Load)
				return;
			_lookoutTime = _alarmed ? Mathf.Max(0f, _lookoutTime) + dt : _lookoutTime - dt; // < 0 while he watches
			var velocity = Vector3.zero;
			if (!_alarmed)
				who.Peer(1f, Mathf.Sin(_lookoutTime * 1.1f));
			else
			{
				who.Peer(Mathf.Clamp01(1f - _lookoutTime / (NoticeTime * 0.6f)), 0f);
				var to = _story.LookoutGoal.position - who.transform.position;
				to.y = 0f;
				var p = world.GetAsSingleton<CameraViewComponent>().Camera.GetComponent<Camera>().WorldToViewportPoint(who.transform.position + Vector3.up);
				if (to.magnitude < 0.3f || _lookoutTime > 1.5f && (p.z < 0f || p.x is < -0.05f or > 1.05f || p.y is < -0.05f or > 1.06f))
				{
					who.gameObject.SetActive(false);
					return;
				}
				if (_lookoutTime > NoticeTime)
				{
					var turn = Quaternion.LookRotation(to);
					who.transform.rotation = Quaternion.RotateTowards(who.transform.rotation, turn, RunTurn * dt);
					if (Quaternion.Angle(who.transform.rotation, turn) < 50f)
						velocity = who.transform.forward * RunSpeed;
					who.transform.position += velocity * dt;
				}
			}
			who.SetSprint(velocity != Vector3.zero);
			who.SetPose(velocity, false, false, false, _story.LookoutGun);
		}

		private void Enter(Phase phase)
		{
			_phase = phase;
			_timer = 0f;
			_said = false;
		}

		private bool _said;

		// Starts the lines, true when they are over.
		private bool Said(EcsWorld world, DialogueConfig lines)
		{
			if (!_said)
			{
				_said = true;
				world.StartDialogue(lines);
				return false;
			}
			return !world.IsDialogueActive();
		}

		private static bool Hurry()
		{
			var keys = UnityEngine.InputSystem.Keyboard.current;
			var pad = UnityEngine.InputSystem.Gamepad.current;
			var pointer = UnityEngine.InputSystem.Pointer.current;
			return keys != null && (keys.spaceKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame) ||
			       pad != null && pad.buttonSouth.wasPressedThisFrame || pointer != null && pointer.press.wasPressedThisFrame;
		}

		// ------------------------------------------------------------------ stages

		private void ApplyStage(EcsWorld world, DifficultyLevel stage)
		{
			if (stage >= _story.ReadyStage)
				_burst = false;
			if (_phase != Phase.Play)
				return;
			_timer = 0f;
			bool repairing = stage >= _story.RepairStage && stage < _story.ReadyStage;
			_mounted = stage > _story.RepairStage;
			_mounting = -1f;
			if (_story.Spare != null)
				_story.Spare.SetActive(repairing && !_mounted);
			bool worked = _jacked;
			TakeWheelOff(stage >= _story.JackStage && stage < _story.ReadyStage, stage >= _story.JackStage);
			if (stage == _story.LeaveStage)
			{
				_focus = _cameraFrom = world.GetAsSingleton<PlayerComponent>().Value.transform.position;
				world.CreateSimpleEntity<StorySceneComponent>();
				Hide(world.GetAsSingleton<PlayerComponent>().Value, true);
				_story.Jody.gameObject.SetActive(false);
				if (_story.Headlights != null)
					_story.Headlights.SetActive(true);
				Play(_story.Engine);
				Enter(Phase.Leave);
				return;
			}
			var jody = _story.Jody;
			_facing = (_jacked ? _story.WorkPlace : _story.StandPlace).rotation;
			if (worked == _jacked)
				return; // goes on with what she does
			if (!worked) // unseen
				jody.transform.parent.SetPositionAndRotation(_story.WorkPlace.position, _facing);
			jody.CrossFadeInFixedTime(_jacked ? Work : Idle, worked ? 0.45f : 0.2f); // done: gets up where she is and turns round
		}

		private void TakeWheelOff(bool off, bool burstWheel)
		{
			_jacked = off;
			if (_story.NearWheel != null)
				_story.NearWheel.SetActive(!off || _mounted);
			if (_story.Wrench != null)
				_story.Wrench.SetActive(off && !_dead);
			if (_story.Jack != null)
				_story.Jack.SetActive(off);
			if (_story.BurstWheel != null)
				_story.BurstWheel.SetActive(burstWheel);
			Nuts();
		}

		// The brought wheel moves from where it stands onto the hub.
		private void Mount(float dt)
		{
			if (_mounting < 0f || _story.Spare == null || _story.NearWheel == null)
				return;
			_mounting += dt / MountTime;
			float t = Mathf.SmoothStep(0f, 1f, _mounting);
			var hub = _story.Nuts != null ? _story.Nuts.transform.position : _spareAt;
			_story.Spare.transform.SetPositionAndRotation(Vector3.Lerp(_spareAt, hub, t), Quaternion.Slerp(_spareTurn, Quaternion.Euler(0f, 90f, 0f), t));
			if (_mounting < 1f)
				return;
			_mounting = -1f;
			_mounted = true;
			_story.Spare.SetActive(false);
			_story.Spare.transform.SetPositionAndRotation(_spareAt, _spareTurn);
			_story.NearWheel.SetActive(true);
		}

		// Ratchet loop while Jody works on the wheel.
		private void Nuts()
		{
			var nuts = _story.Nuts;
			if (nuts == null || nuts.clip == null)
				return;
			if (_jacked && !_paused && !_dead)
			{
				if (!nuts.isPlaying)
					nuts.Play();
			}
			else
				nuts.Pause();
		}

		// The opening is over (or not shown at all): the motorhome on its flat tyre, Jody outside.
		private void ShowAfterScene(bool instant)
		{
			_burst = true;
			PlaceVan(0f);
			_story.Jody.gameObject.SetActive(true);
			_story.Jody.transform.parent.SetPositionAndRotation(_story.StandPlace.position, _story.StandPlace.rotation);
			if (_story.Headlights != null)
				_story.Headlights.SetActive(false);
			if (!instant)
				return;
			_flat = 1f;
			if (_story.Spare != null)
				_story.Spare.SetActive(false);
		}

		private void Hide(Player player, bool hide)
		{
			_hidden = hide;
			player.GetComponentsInChildren(true, _renderers);
			foreach (var r in _renderers)
				r.forceRenderingOff = hide;
		}

		// ------------------------------------------------------------------ the motorhome

		// behind = metres still to go to its place.
		private void PlaceVan(float behind) => _story.Van.position = _parked - _story.Van.forward * behind;

		private void PoseVan()
		{
			float flat = _flat * (1f - _lift);
			_story.VanBody.SetLocalPositionAndRotation(_bodyPlace + Vector3.up * (_story.JackLift * _lift - 0.06f * flat),
				_bodyPose * Quaternion.Euler(_story.FlatPose * flat + _story.JackPose * _lift));
			foreach (var axle in _story.Axles)
				axle.localRotation = Quaternion.Euler(_spin, 0f, 0f);
		}

		private void Roll(float metres) => _spin = Mathf.Repeat(_spin + metres / _story.WheelRadius * Mathf.Rad2Deg, 360f);

		// Steady up to the spikes, then brakes to a stop.
		private void Drive(EcsWorld world, float dt)
		{
			float steady = (_story.DriveIn - _story.BurstAt) / _story.Speed, braking = 2f * _story.BurstAt / _story.Speed;
			if (Hurry())
				_timer = steady + braking;
			float left = _timer < steady
				? _story.DriveIn - _story.Speed * _timer
				: _story.BurstAt * Mathf.Pow(1f - Mathf.Clamp01((_timer - steady) / braking), 2f);
			Roll((_parked - _story.Van.forward * left - _story.Van.position).magnitude);
			PlaceVan(left);
			if (!_burst && _timer >= steady)
			{
				_burst = true;
				Sound(_story.BurstClip, 0.8f);
				CameraShakeSystem.Shake(world, 0.35f, 0.16f);
			}
			if (_story.Engine != null && _timer >= steady)
				_story.Engine.volume = Mathf.MoveTowards(_story.Engine.volume, 0.12f, dt * 0.4f);
			if (_timer >= steady + braking)
				Enter(Phase.Flat);
		}

		private void Leave(float dt)
		{
			_leaveSpeed += LeaveSpeedUp * dt;
			float step = _leaveSpeed * dt;
			Roll(step);
			_story.Van.position += _story.Van.forward * step;
			float t = Mathf.SmoothStep(0f, 1f, _timer / Follow);
			var ahead = _parked + _story.Van.forward * Mathf.Min((_story.Van.position - _parked).magnitude, 7f);
			_focus = Vector3.Lerp(_cameraFrom, ahead, t);
		}

		// ------------------------------------------------------------------ camera, sound

		private bool Pan(Vector3 to)
		{
			if (Hurry())
				_timer = PanTime;
			float t = Mathf.Clamp01(_timer / PanTime);
			_focus = Vector3.Lerp(_cameraFrom, to, t * t * t * (t * (t * 6f - 15f) + 10f));
			return t >= 1f;
		}

		private void MoveCamera(EcsWorld world)
		{
			_near = Mathf.MoveTowards(_near, _phase is >= Phase.ToGate and <= Phase.Alarm ? 1f : 0f, Time.deltaTime / PanTime);
			var view = world.GetAsSingleton<CameraViewComponent>();
			CameraView.Compute(view.BaseOffset, view.BaseRotation, out var offset, out var rotation);
			view.Camera.SetPositionAndRotation(_focus + offset * Mathf.Lerp(1f, GateZoom, Mathf.SmoothStep(0f, 1f, _near)), rotation);
		}

		private static void Play(AudioSource source)
		{
			if (source == null)
				return;
			source.volume = 0.5f;
			source.Play();
		}

		private void Sound(AudioClip clip, float volume)
		{
			if (_story.Noise != null && clip != null)
				_story.Noise.PlayOneShot(clip, volume);
		}
	}

	public static class StorySceneExtensions
	{
		/// <summary>A scene is played inside the level (WheelStorySystem): no crosshair, map or banner, enemies stand still.</summary>
		public static bool IsStoryScene(this EcsWorld world) => world.TryGetAsSingleton<StorySceneComponent>(out _);
	}
}
