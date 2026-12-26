using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using System;
using Unity.Burst.Intrinsics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ECS
{
	public sealed class AimVisualizerSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const float GAMEPAD_CURSOR_SPEED = 3500f;
		private const float STICK_DEAD_ZONE_SQR = 0.01f;

		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		// On-screen aim stick (MobileInput): last world aim direction, re-projected every frame so the crosshair stays
		// in front of the player (not pinned to a screen spot) after the thumb lets go.
		private Vector3 _stickDirection;
		private bool _hasStickDirection;

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			// --- Looker init ---
			var lookerPool = world.GetPool<LookerAtCamera>();
			var aimVisualizerPool = world.GetPool<AimVisualizerComponent>();

			var filter = world.Filter<AimVisualizerComponent>().End();
			foreach (var entity in filter)
			{
				var aim = aimVisualizerPool.Get(entity);

				if (aim.Value.TryToGetLooker(out var looker))
				{
					var newEntity = world.NewEntity();
					ref var newLooker = ref lookerPool.Add(newEntity);
					newLooker = looker;
				}
			}


			// --- Virtual cursor init ---
			ref var cursor = ref world.CreateSimpleEntity<VirtualAimCursorComponent>();
			cursor.ScreenPosition = new Vector2(
				Screen.width * 0.5f,
				Screen.height * 0.5f
			);
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			ref var aimVisualizer = ref world.GetAsSingleton<AimVisualizerComponent>();

			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			// Player dead: the fail window may open over a still-running world (friendly NPCs alive → no pause),
			// so death alone must also give the cursor back and hide the crosshair.
			bool playerDown = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			bool unarmed = world.IsUnarmed() && !world.IsCarrying(); // intro level: nothing to aim yet; with a load the next shot is still aimed
			bool talking = world.IsDialogueActive() || world.IsStoryScene();
			if (pauseState.IsPaused || playerDown || unarmed || talking)
			{
				// Don't draw the crosshair over the pause/fail menus; SetAim shows it again on resume.
				aimVisualizer.Value.SetCrosshairVisible(false);
				Cursor.visible = !unarmed || pauseState.IsPaused || playerDown || talking;
				return;
			}

			// In gameplay the crosshair replaces the system cursor.
			Cursor.visible = false;

			ref var aimInput = ref world.GetAsSingleton<AimInputComponent>();
			ref var cursor = ref world.GetAsSingleton<VirtualAimCursorComponent>();

			// Auto-aim (AutoAimSystem, registered just before) already placed the cursor this frame.
			if (world.TryGetAsSingleton<AutoAimComponent>(out var autoAim) && autoAim.Engaged)
			{
				// Remember where the mouse is, so it doesn't yank the cursor back the moment auto-aim lets go.
				if (Mouse.current != null)
					cursor.PrevPosition = Mouse.current.position.ReadValue();
				// Touch: the target has its own marker (TargetMarkerSystem), a crosshair next to it only confuses.
				if (MobileInput.Enabled && autoAim.HasTarget)
					aimVisualizer.Value.SetCrosshairVisible(false);
				else
					aimVisualizer.Value.SetAim(cursor.ScreenPosition);
				return;
			}

			// Touch: the right stick aims by direction (twin-stick); mouse and gamepad input is ignored.
			if (MobileInput.Enabled)
			{
				if (TryStickAim(world, out var screen))
					cursor.ScreenPosition = screen;
				aimVisualizer.Value.SetAim(cursor.ScreenPosition);
				return;
			}
			_hasStickDirection = false;

			bool isGamepad = CheckGamePad(ref aimInput);

			if (isGamepad)
			{
				if (aimInput.Value != Vector2.zero && aimInput.Value.sqrMagnitude >= STICK_DEAD_ZONE_SQR)
				{
					cursor.ScreenPosition +=
						GAMEPAD_CURSOR_SPEED * Time.deltaTime * aimInput.Value;

					cursor.ScreenPosition.x =
						Mathf.Clamp(cursor.ScreenPosition.x, 0f, Screen.width);

					cursor.ScreenPosition.y =
						Mathf.Clamp(cursor.ScreenPosition.y, 0f, Screen.height);
				}

				aimVisualizer.Value.SetAim(cursor.ScreenPosition);
			}
			else if (Mouse.current != null) // touch-only devices (Android) have no mouse
			{
				Vector2 mousePos = Mouse.current.position.ReadValue();

				if (mousePos != cursor.PrevPosition)
				{
					cursor.ScreenPosition = mousePos;
					cursor.PrevPosition = mousePos;
				}
				aimVisualizer.Value.SetAim(cursor.ScreenPosition);
			}
			else
			{
				aimVisualizer.Value.SetAim(cursor.ScreenPosition);
			}
		}


		private bool TryStickAim(EcsWorld world, out Vector2 screen)
		{
			screen = default;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null ||
			    !world.TryGetAsSingleton<CameraComponent>(out var cam) || cam.Value == null)
				return false;

			var playerTransform = player.Value.transform;
			if (MobileInput.Aiming)
			{
				Vector2 stick = MobileInput.Aim;
				Vector3 forward = cam.Value.transform.forward;
				Vector3 right = cam.Value.transform.right;
				forward.y = 0f;
				right.y = 0f;
				Vector3 direction = forward.normalized * stick.y + right.normalized * stick.x;
				if (direction.sqrMagnitude > 0.0001f)
				{
					_stickDirection = direction.normalized;
					_hasStickDirection = true;
				}
			}
			else if (!_hasStickDirection)
			{
				return false; // nothing aimed yet: keep the cursor where it is
			}

			var settings = _playerConfig.Value != null ? _playerConfig.Value.MobileControls : null;
			float distance = settings != null ? settings.AimDistance : 5f;
			Vector3 point = playerTransform.position + _stickDirection * distance;
			Vector3 projected = cam.Value.WorldToScreenPoint(point);
			if (projected.z <= 0f)
				return false;
			screen = new Vector2(projected.x, projected.y);
			return true;
		}

		private bool CheckGamePad(ref AimInputComponent aimInput)
		{
			var device = aimInput.AimAction.action.activeControl?.device;

			if (device is Gamepad)
			{
				aimInput.Value = aimInput.AimAction.action.ReadValue<Vector2>();
				return true;
			}

			return false;
		}
	}
}
