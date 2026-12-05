using UnityEngine;

/// <summary>
/// Touch controls → gameplay (Docs/MobileSticksFeature.md). The on-screen sticks (<see cref="MobileStick"/>, built by
/// <see cref="MobileControls"/>) write here from UI pointer events; ECS reads it every frame:
/// InputSystem (Move, Fire), AimVisualizerSystem (stick aim → virtual cursor), AutoAimSystem (manual override).
/// Plain static state rather than a fake Input System gamepad: a virtual Gamepad device would switch the UI into
/// gamepad navigation and make AimVisualizerSystem steer the cursor by speed instead of by direction.
/// </summary>
public static class MobileInput
{
	/// <summary>The sticks are on screen and own movement/aim/fire (MobileControlsSystem).</summary>
	public static bool Enabled { get; set; }

	/// <summary>Debug: show the controls on desktop too — EntryPoint ▸ Debug ▸ Force Mobile Controls (read live).</summary>
	public static bool Forced { get; set; }

	/// <summary>Editor-wide debug toggle, independent of any scene: Tools ▸ Crowds ▸ Mobile ▸ Force Mobile Controls.</summary>
	public static bool ForcedInEditor { get; set; }

	/// <summary>Left stick, screen-space (x right, y up), magnitude 0..1 after the dead zone.</summary>
	public static Vector2 Move { get; set; }

	/// <summary>Right stick, screen-space, magnitude 0..1 after the dead zone (zero = not deflected).</summary>
	public static Vector2 Aim { get; set; }

	/// <summary>A finger is on the right stick (deflected or not).</summary>
	public static bool AimHeld { get; set; }

	/// <summary>The grenade button is held (hold to charge, release to throw — like the Throw action).</summary>
	public static bool ThrowHeld { get; set; }

	private static int s_reloadPresses;
	private static int s_meleePresses;
	private static int s_pausePresses;

	public static void PressReload() => s_reloadPresses++;
	public static void PressMelee() => s_meleePresses++;
	public static void PressPause() => s_pausePresses++;

	/// <summary>A pause button press since the last call (ECS.PauseMenuSystem, once per frame).</summary>
	public static bool ConsumePause()
	{
		bool pressed = s_pausePresses > 0;
		s_pausePresses = 0;
		return pressed && Enabled;
	}

	/// <summary>A reload button press since the last call (InputSystem, once per frame).</summary>
	public static bool ConsumeReload()
	{
		bool pressed = s_reloadPresses > 0;
		s_reloadPresses = 0;
		return pressed && Enabled;
	}

	/// <summary>A melee button press since the last call (InputSystem, once per frame).</summary>
	public static bool ConsumeMelee()
	{
		bool pressed = s_meleePresses > 0;
		s_meleePresses = 0;
		return pressed && Enabled;
	}

	/// <summary>Holding the aim stick fires (MobileControlsSettings.FireOnAimHold).</summary>
	public static bool FireOnAimHold { get; set; } = true;

	public static bool Fire => Enabled && FireOnAimHold && AimHeld;

	/// <summary>The aim stick is deflected past its dead zone: aim by direction.</summary>
	public static bool Aiming => Enabled && Aim.sqrMagnitude > 0.0001f;

	/// <summary>Touch controls are wanted on this device (phones/tablets, the Device Simulator, or forced).</summary>
	public static bool Wanted => Application.isMobilePlatform || Forced || ForcedInEditor;

	public static void Reset()
	{
		Move = Vector2.zero;
		Aim = Vector2.zero;
		AimHeld = false;
		ThrowHeld = false;
		s_reloadPresses = 0;
		s_meleePresses = 0;
		s_pausePresses = 0;
	}
}
