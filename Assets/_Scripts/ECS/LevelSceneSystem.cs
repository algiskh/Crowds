using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Plays the scenes of <see cref="LevelScenes"/> with the game's own camera; without that component does nothing. A scene starts with
	/// its stage: camera to the focus → lines → shots → lines → back to the player → lines. Meanwhile <see cref="StorySceneComponent"/>
	/// is there: input locked, HUD, crosshair, banner and minimap hidden, liquidators stand still. Any "next" key hurries the camera.
	/// Scenes of earlier stages (checkpoint respawn) and all of them in the benchmark are only shown as over: the victims lie.
	/// Registered after FollowSystem and DialogueSystem: it overrides the camera. See Docs/RollCallLevelFeature.md.
	/// </summary>
	public sealed class LevelSceneSystem : IEcsInitSystem, IEcsRunSystem
	{
		private enum Phase { None, Curtain, There, Lines, Shots, After, Back, Last, Unlock }

		private const float PanTime = 1.5f, ShotsTime = 2.3f;
		private const float UnlockDelay = 0.25f; // the last press isn't a shot; DialogueSystem lets the input go after 0.2 s
		private const float ShotInterval = 0.12f, FallDelay = 0.12f, FlashTime = 0.05f;
		private const int BurstShots = 3;
		private const float FaceRange = 14f, TurnSpeed = 260f;

		private static readonly int Fall = Animator.StringToHash("fall");

		private LevelScenes _level;
		private LevelScenes.Scene _scene;
		private Phase _phase;
		private float _timer, _near;
		private Vector3 _focus, _from;
		private int _shots;
		private bool _said, _fallen, _firstStage = true, _restored;
		private DifficultyLevel? _stage;
		private CanvasGroup _hud;

		public void Init(IEcsSystems systems)
		{
			_level = Object.FindFirstObjectByType<LevelScenes>();
			if (_level == null)
				return;
			_restored = CheckpointSession.Restoring != null; // cleared before the first Run gets here
			var world = systems.GetWorld();
			world.CreateSimpleEntity<LevelScenesComponent>().Done = new HashSet<DifficultyLevel>();
			if (_level.Flash != null)
				_level.Flash.SetActive(false);
			foreach (var scene in _level.Scenes)
			{
				foreach (var who in scene.Victims)
					who.gameObject.SetActive(false);
				foreach (var who in scene.Shooters)
					who.gameObject.SetActive(false);
				foreach (var trace in scene.Traces)
					trace.SetActive(false);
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
			if (_level == null)
				return;
			var world = systems.GetWorld();
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			if (world.GetAsSingleton<DifficultyComponent>().Stage is { } stage && stage.DifficultyLevel != _stage)
			{
				_stage = stage.DifficultyLevel;
				OnStage(world, stage.DifficultyLevel);
			}

			float dt = Time.deltaTime;
			if (_hud != null)
				_hud.alpha = Mathf.MoveTowards(_hud.alpha, _scene != null ? 0f : 1f, dt * (_phase == Phase.Curtain ? 100f : 3f));
			if (_scene == null)
				return;

			world.GetAsSingleton<InputLockComponent>().Locked = true;
			var player = world.GetAsSingleton<PlayerComponent>().Value.transform;
			_timer += dt;
			switch (_phase)
			{
				case Phase.Curtain:
					if (LoadingScreen.Instance != null)
						break;
					_from = CameraFocus(world);
					Enter(_scene.Focus != null ? Phase.There : Phase.Lines);
					break;
				case Phase.There:
					if (Pan(_scene.Focus.position))
						Enter(Phase.Lines);
					break;
				case Phase.Lines:
					if (Said(world, _scene.Lines))
						Enter(_scene.Victims.Length > 0 ? Phase.Shots : Phase.After);
					break;
				case Phase.Shots:
					Shoot(world);
					if (_timer >= ShotsTime)
						Enter(Phase.After);
					break;
				case Phase.After:
					if (Said(world, _scene.AfterShots))
					{
						_from = _focus;
						Enter(_scene.Focus != null ? Phase.Back : Phase.Last);
					}
					break;
				case Phase.Back:
					if (Pan(player.position))
						Enter(Phase.Last);
					break;
				case Phase.Last:
					if (Said(world, _scene.Back))
						Enter(Phase.Unlock);
					break;
				case Phase.Unlock:
					if (_timer >= UnlockDelay)
						End(world);
					break;
			}
			if (_scene == null)
				return;

			Pose(player.position, dt);
			if (_scene.FaceFocus && _scene.Focus != null)
				Turn(player, _scene.Focus.position, FaceRange, dt);
			if (_scene.Focus != null && _phase is >= Phase.There and <= Phase.Back)
				MoveCamera(world, dt);
		}

		// ------------------------------------------------------------------ stages

		private void OnStage(EcsWorld world, DifficultyLevel stage)
		{
			bool skip = Crowds.Bench.BenchConfig.Pending != null || _firstStage && _restored;
			_firstStage = false;
			foreach (var scene in _level.Scenes)
			{
				if (scene.Stage > stage)
					continue;
				if (scene.Stage == stage && !skip)
				{
					Begin(world, scene);
					continue;
				}
				// Over. Those who shot fight now (LiquidatorPost).
				foreach (var who in scene.Shooters)
					who.gameObject.SetActive(false);
				if (!world.GetAsSingleton<LevelScenesComponent>().Done.Add(scene.Stage))
					continue;
				foreach (var who in scene.Victims)
				{
					who.gameObject.SetActive(true);
					who.Play(Fall, 0, 1f);
				}
				foreach (var trace in scene.Traces)
					trace.SetActive(true);
			}
		}

		private void Begin(EcsWorld world, LevelScenes.Scene scene)
		{
			_scene = scene;
			_shots = 0;
			_fallen = false;
			_near = 0f;
			world.CreateSimpleEntity<StorySceneComponent>();
			foreach (var who in scene.Victims)
				who.gameObject.SetActive(true);
			foreach (var who in scene.Shooters)
			{
				who.gameObject.SetActive(true);
				who.Setup(_level.Gun);
			}
			Enter(Phase.Curtain);
		}

		private void End(EcsWorld world)
		{
			world.DeleteAllWith<StorySceneComponent>();
			world.GetAsSingleton<InputLockComponent>().Locked = false;
			world.GetAsSingleton<LevelScenesComponent>().Done.Add(_scene.Stage);
			_scene = null;
			_phase = Phase.None;
		}

		private void Enter(Phase phase)
		{
			_phase = phase;
			_timer = 0f;
			_said = false;
		}

		// Starts the lines, true when they are over. No lines = over at once.
		private bool Said(EcsWorld world, DialogueConfig lines)
		{
			if (lines == null)
				return true;
			if (!_said)
			{
				_said = true;
				world.StartDialogue(lines);
				return false;
			}
			return !world.IsDialogueActive();
		}

		// ------------------------------------------------------------------ people

		private void Shoot(EcsWorld world)
		{
			bool lit = false;
			for (int i = 0; i < Mathf.Min(_scene.Shooters.Length, _scene.Victims.Length); i++)
				for (int k = 0; k < BurstShots && _timer >= k * ShotInterval; k++)
				{
					var who = _scene.Shooters[i];
					if (_timer < k * ShotInterval + FlashTime)
					{
						lit = true;
						var gun = who.Body.CurrentGunModel;
						if (_level.Flash != null)
							_level.Flash.transform.position = gun != null && gun.Muzzle != null ? gun.Muzzle.position
								: who.transform.position + who.transform.forward + Vector3.up * 1.4f;
					}
					int bit = 1 << (i * BurstShots + k);
					if ((_shots & bit) != 0)
						continue;
					_shots |= bit;
					who.Body.TriggerFire();
					if (_level.Noise != null && _level.ShotClip != null)
						_level.Noise.PlayOneShot(_level.ShotClip, 0.7f);
				}
			if (_level.Flash != null)
				_level.Flash.SetActive(lit);
			if (_fallen || _timer < FallDelay)
				return;
			_fallen = true;
			foreach (var who in _scene.Victims)
			{
				who.CrossFadeInFixedTime(Fall, 0.08f);
				ref var blood = ref world.CreateSimpleEntity<RequestEffectComponent>();
				blood.EffectId = "blood";
				blood.Position = who.transform.position + Vector3.up * 1.2f;
			}
			foreach (var trace in _scene.Traces)
				trace.SetActive(true);
		}

		// They hold their guns at the victim, then notice the player.
		private void Pose(Vector3 player, float dt)
		{
			foreach (var who in _scene.Shooters)
			{
				if (_phase >= Phase.After)
					Turn(who.transform, player, float.MaxValue, dt);
				who.SetPose(Vector3.zero, false, false, false, _level.Gun);
			}
		}

		private static void Turn(Transform who, Vector3 to, float range, float dt)
		{
			to -= who.position;
			to.y = 0f;
			if (to.sqrMagnitude > 0.25f && to.magnitude < range)
				who.rotation = Quaternion.RotateTowards(who.rotation, Quaternion.LookRotation(to), TurnSpeed * dt);
		}

		// ------------------------------------------------------------------ camera

		private static Vector3 CameraFocus(EcsWorld world)
		{
			var view = world.GetAsSingleton<CameraViewComponent>();
			CameraView.Compute(view.BaseOffset, view.BaseRotation, out var offset, out _);
			return view.Camera.position - offset;
		}

		private bool Pan(Vector3 to)
		{
			if (Hurry())
				_timer = PanTime;
			float t = Mathf.Clamp01(_timer / PanTime);
			_focus = Vector3.Lerp(_from, to, t * t * t * (t * (t * 6f - 15f) + 10f));
			return t >= 1f;
		}

		private void MoveCamera(EcsWorld world, float dt)
		{
			_near = Mathf.MoveTowards(_near, _phase < Phase.Back ? 1f : 0f, dt / PanTime);
			var view = world.GetAsSingleton<CameraViewComponent>();
			CameraView.Compute(view.BaseOffset, view.BaseRotation, out var offset, out var rotation);
			view.Camera.SetPositionAndRotation(_focus + offset * Mathf.Lerp(1f, _scene.Zoom, Mathf.SmoothStep(0f, 1f, _near)), rotation);
		}

		private static bool Hurry()
		{
			var keys = UnityEngine.InputSystem.Keyboard.current;
			var pad = UnityEngine.InputSystem.Gamepad.current;
			var pointer = UnityEngine.InputSystem.Pointer.current;
			return keys != null && (keys.spaceKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame) ||
			       pad != null && pad.buttonSouth.wasPressedThisFrame || pointer != null && pointer.press.wasPressedThisFrame;
		}
	}
}
