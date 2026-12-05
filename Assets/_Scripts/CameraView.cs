using Game.Settings;
using UnityEngine;

/// <summary>
/// Player camera framing from the settings (Docs/CameraSettingsFeature.md). The level's scene camera gives the base
/// framing — offset from the player and rotation; the player's options change it on top:
/// <list type="bullet">
/// <item><b>Tilt</b> orbits the camera around the player about the camera's horizontal right axis: + = steeper,
/// closer to straight down. Offset and rotation turn together, so the player stays at the same place on screen.
/// The final pitch is kept within <see cref="MinPitch"/>..<see cref="MaxPitch"/>.</item>
/// <item><b>Distance</b> scales the offset: the camera slides along the line to the player, which again keeps the
/// player in place on screen.</item>
/// </list>
/// The yaw never changes: the levels are dressed for their one viewing direction (camera-side houses, the void
/// mask, off-screen spawns). Used by ECS.CameraViewSystem (gameplay) and CameraPreview (main-menu settings).
/// </summary>
public static class CameraView
{
	public const float MinPitch = 28f;
	public const float MaxPitch = 80f;

	/// <summary>SampleScene's framing (camera minus player): the reference for the main-menu preview.</summary>
	public static readonly Vector3 DefaultOffset = new(10.13f, 11.01f, 1.45f);
	public static readonly Quaternion DefaultRotation = new(0.24724115f, -0.69967866f, 0.2851644f, 0.6066325f);
	public const float DefaultFieldOfView = 60f;

	/// <summary>Framing with the current <see cref="GameSettings"/> camera options.</summary>
	public static void Compute(Vector3 baseOffset, Quaternion baseRotation, out Vector3 offset, out Quaternion rotation) =>
		Compute(baseOffset, baseRotation, GameSettings.CameraTiltDegrees, GameSettings.CameraDistanceFactor,
			out offset, out rotation);

	public static void Compute(Vector3 baseOffset, Quaternion baseRotation, float tiltDegrees, float distanceFactor,
		out Vector3 offset, out Quaternion rotation)
	{
		Vector3 forward = baseRotation * Vector3.forward;
		Vector3 right = baseRotation * Vector3.right;
		right.y = 0f;
		if (right.sqrMagnitude < 1e-6f)
			right = Vector3.right;
		right.Normalize();

		// Pitch below the horizon; the tilt is clamped so the result stays in a sane range.
		float basePitch = Mathf.Asin(Mathf.Clamp(-forward.y, -1f, 1f)) * Mathf.Rad2Deg;
		float pitch = Mathf.Clamp(basePitch + tiltDegrees, Mathf.Min(MinPitch, basePitch), Mathf.Max(MaxPitch, basePitch));
		var tilt = Quaternion.AngleAxis(pitch - basePitch, right); // + about the right axis pitches down

		offset = tilt * baseOffset * Mathf.Max(0.1f, distanceFactor);
		rotation = tilt * baseRotation;
	}
}
