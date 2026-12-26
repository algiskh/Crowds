using Game.Settings;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	public class InputSystem : IEcsInitSystem, IEcsRunSystem
	{
		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			ref var playerInput = ref world.GetAsSingleton<PlayerInputComponent>();
			ref var inputActions = ref world.GetAsSingleton<InputActionsComponent>();

			inputActions.ActionMap = inputActions.Value.FindActionMap("Player");
			inputActions.MoveAction = inputActions.ActionMap.FindAction("Move", throwIfNotFound: true);
			inputActions.FireAction = inputActions.ActionMap.FindAction("Attack", throwIfNotFound: true);
			inputActions.MeleeAction = inputActions.ActionMap.FindAction("Melee", throwIfNotFound: true);
			inputActions.ReloadAction = inputActions.ActionMap.FindAction("Reload", throwIfNotFound: true);
			// Throw may be missing if the .inputactions hasn't been reimported — don't crash the game.
			inputActions.ThrowAction = inputActions.ActionMap.FindAction("Throw", throwIfNotFound: false);
			// Interact (Hold interaction in the asset) — weapon pickup. Optional, same as Throw.
			inputActions.InteractAction = inputActions.ActionMap.FindAction("Interact", throwIfNotFound: false);
			inputActions.PauseAction = inputActions.ActionMap.FindAction("Pause", throwIfNotFound: false);
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			ref var input = ref world.GetAsSingleton<PlayerInputComponent>();

			#region Check pause / input lock
			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			ref var inputLock = ref world.GetAsSingleton<InputLockComponent>();
			if (pauseState.IsPaused || inputLock.Locked)
			{
				input.Move = Vector3.zero;
				input.IsFiring = false;
				input.IsMeleeing = false;
				input.InteractPressed = false;
				return;
			}
			#endregion

			input.PreviousMove = input.Move;

			ref var inputActions = ref world.GetAsSingleton<InputActionsComponent>();
			ref var cam = ref world.GetAsSingleton<CameraComponent>().Value;

			Vector2 moveInput = Vector2.zero;
			if (inputActions.MoveAction != null)
				moveInput = inputActions.MoveAction.ReadValue<Vector2>();
			// On-screen move stick (MobileControls): the stronger of the two wins, so a real pad still works.
			if (MobileInput.Enabled && MobileInput.Move.sqrMagnitude > moveInput.sqrMagnitude)
				moveInput = MobileInput.Move;

			bool isFiring = false;
			if (inputActions.FireAction != null)
			{
				// With the sticks on screen, the asset's <Touchscreen>/primaryTouch/tap (and <Mouse>/leftButton) bindings would fire on every
				// touch of a stick — touches fire only through the aim stick.
				bool touchTap = MobileInput.Enabled && inputActions.FireAction.activeControl?.device is UnityEngine.InputSystem.Pointer; // touch tap / mouse click (editor test)
				isFiring = !touchTap && inputActions.FireAction.ReadValue<float>() > 0.5f;
			}
			bool isAutoFire = false;
			if (MobileInput.Fire)
				isFiring = true;
			// Auto-fire at the auto-aim target (AutoAimSystem, last frame's); not while a grenade is being aimed.
			else if (MobileInput.Enabled && GameSettings.AutoFire && GameSettings.AutoAim && !MobileInput.ThrowHeld &&
			         world.TryGetAsSingleton<AutoAimComponent>(out var autoAim) && autoAim.CanFire)
			{
				isAutoFire = !isFiring;
				isFiring = true;
			}

			// Touch buttons (MobileControls) count as presses too; consumed every frame so a stale press never lingers.
			bool mobileReload = MobileInput.ConsumeReload();
			bool mobileMelee = MobileInput.ConsumeMelee();
			if (((inputActions.ReloadAction != null && inputActions.ReloadAction.triggered) || mobileReload) && !world.IsUnarmed())
			{
				ref var requestReload = ref world.CreateSimpleEntity<RequestReloadComponent>();
			}

			bool isMeleeing = false;
			if ((inputActions.MeleeAction != null && inputActions.MeleeAction.triggered) || mobileMelee)
			{
				if (input.MeleeCooldown > 0)
				{
					isMeleeing = false;
				}
				else
				{
					isMeleeing = true;
				}
			}

			if (input.MeleeCooldown > 0)
			{
				input.MeleeCooldown -= Time.deltaTime;
				if (input.MeleeCooldown < 0)
					input.MeleeCooldown = 0;
			}


			Vector3 moveDir = Vector3.zero;

			if (cam != null)
			{
				Vector3 camForward = cam.transform.forward;
				camForward.y = 0f;
				camForward.Normalize();

				Vector3 camRight = cam.transform.right;
				camRight.y = 0f;
				camRight.Normalize();

				moveDir = camForward * moveInput.y + camRight * moveInput.x;
				if (moveDir.sqrMagnitude > 1f)
					moveDir.Normalize();
			}
			else
			{
				moveDir = new Vector3(moveInput.x, 0f, moveInput.y);
			}

			// No gun yet (intro level): only walking.
			bool unarmed = world.IsUnarmed();
			// A load in the hands: any attack of the player's own (not auto-fire) drops it, the gun is back next frame.
			if (world.IsCarrying() && (isFiring && !isAutoFire || isMeleeing || MobileInput.Enabled && MobileInput.ThrowHeld ||
			                           inputActions.ThrowAction != null && inputActions.ThrowAction.ReadValue<float>() > 0.5f))
				world.CreateSimpleEntity<RequestDropLoadComponent>();
			input.Move = moveDir;
			input.IsFiring = isFiring && !unarmed;
			input.IsAutoFire = isAutoFire;
			input.IsMeleeing = isMeleeing && !unarmed;
			input.InteractPressed = inputActions.InteractAction != null && inputActions.InteractAction.triggered;
		}
	}
}
