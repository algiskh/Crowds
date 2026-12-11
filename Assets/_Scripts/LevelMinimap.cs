using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Baked pixel minimap of a finite level, on the level root next to <see cref="LevelRoot"/>. The texture (one texel per
/// <see cref="MetresPerTexel"/>, point-filtered) holds the floor the player can reach plus a one-texel neon outline of
/// walls and obstacles; everything else is transparent. Made by Tools ▸ Crowds ▸ Level Tools ▸ Bake Minimaps (MinimapBaker) from a
/// navmesh built out of the prefab; read at runtime by ECS.MinimapSystem → MinimapView. Levels without this component
/// (Infinite Scroll) show no minimap. See Docs/MinimapFeature.md.
/// </summary>
public sealed class LevelMinimap : MonoBehaviour
{
	[SerializeField, Required, BoxGroup("Map"), PreviewField(96, ObjectFieldAlignment.Left)]
	private Texture2D _map;

	[SerializeField, BoxGroup("Map"), Tooltip("Level-root local XZ of the corner of texel (0, 0).")]
	private Vector2 _origin;

	[SerializeField, BoxGroup("Map"), MinValue(0.1f)]
	private float _metresPerTexel = 1f;

	public Texture2D Map => _map;
	public float MetresPerTexel => _metresPerTexel;

	public void Setup(Texture2D map, Vector2 origin, float metresPerTexel)
	{
		_map = map;
		_origin = origin;
		_metresPerTexel = metresPerTexel;
	}

	/// <summary>World point → map texel coordinates (fractional; texel (i, j) spans [i, i+1) × [j, j+1)).</summary>
	public Vector2 WorldToTexel(Vector3 world)
	{
		var local = transform.InverseTransformPoint(world);
		return new Vector2((local.x - _origin.x) / _metresPerTexel, (local.z - _origin.y) / _metresPerTexel);
	}

	/// <summary>World direction → yaw in the map's frame (degrees clockwise from the texture's +Y = root-local +Z).</summary>
	public float WorldYaw(Vector3 direction)
	{
		var local = transform.InverseTransformDirection(direction);
		return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
	}
}
