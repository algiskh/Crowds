using UnityEngine;

/// <summary>
/// Visualizer of the expected grenade-throw landing point.
/// Analogous to the weapon AimVisualizer, but shows the landing/explosion spot.
/// Driven from GrenadeThrowSystem: Show while charging, Hide after the throw.
/// </summary>
public class GrenadeAimVisualizer : MonoBehaviour
{
	[SerializeField] private GameObject _root; // the old projector marker in the scene, kept off

	/// <summary>Colour of everything about the player's own grenade (enemy ones are orange).</summary>
	public static readonly Color OwnColor = new(0.25f, 0.95f, 1f, 1f);

	/// <summary>Draws the circle for this frame. A mesh, not the scene's projector: Low quality has no decal pass, so
	/// the projector was invisible on phones.</summary>
	public void Show(Vector3 worldPosition, float radius) => DrawOwn(worldPosition, radius, 0f);

	/// <summary>The player's grenade circle marks the landing spot: half the blast radius, the full one hid too much of
	/// the floor.</summary>
	public static void DrawOwn(Vector3 position, float blastRadius, float progress) =>
		BlastMarker.Draw(position, blastRadius * OwnScale, progress, OwnColor);

	private const float OwnScale = 0.5f;

	public void Hide()
	{
		if (_root != null && _root.activeSelf)
			_root.SetActive(false);
	}
}
