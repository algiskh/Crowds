using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Hides what lies outside a closed level's playable area: while enabled it feeds a baked top-down mask to the
/// Crowds/Lit See-Through shader (CrowdsLevelSurface.hlsl), which fades every level surface outside the platforms
/// (outer faces of walls, cut wall ends, floor skirts) to <see cref="_color"/>; a big unlit plane in the same colour
/// under the level (built with the mask) fills the empty background. Baked by Tools ▸ Crowds ▸ Level Tools ▸ Apply Level Surfaces
/// (LevelSurfaces). Cost: 3 global sets on enable, one texture sample per lit level pixel.
/// </summary>
public class LevelVoidMask : MonoBehaviour
{
	private static readonly int MaskId = Shader.PropertyToID("_CrowdsVoidMask");
	private static readonly int RectId = Shader.PropertyToID("_CrowdsVoidRect");
	private static readonly int ColorId = Shader.PropertyToID("_CrowdsVoidColor");

	[SerializeField, Required, BoxGroup("Mask"), Tooltip("R8 top-down mask: 1 = playable (+ wall margin), 0 = void.")]
	private Texture2D _mask;

	[SerializeField, BoxGroup("Mask"), Tooltip("World XZ area the mask covers (x, z, width, depth).")]
	private Rect _area;

	[SerializeField, BoxGroup("Look")]
	private Color _color = new(0.02f, 0.02f, 0.025f, 1f);

	[SerializeField, Range(0f, 1f), BoxGroup("Look")]
	private float _strength = 1f;

	public Color Color => _color;

	public void Setup(Texture2D mask, Rect area, Color color)
	{
		_mask = mask;
		_area = area;
		_color = color;
	}

	private void OnEnable()
	{
		if (_mask == null || _area.width <= 0f || _area.height <= 0f)
			return;
		Shader.SetGlobalTexture(MaskId, _mask);
		Shader.SetGlobalVector(RectId, new Vector4(_area.xMin, _area.yMin, 1f / _area.width, 1f / _area.height));
		var c = _color.linear; // shader works in linear space; the unlit void plane's colour converts the same way
		Shader.SetGlobalVector(ColorId, new Vector4(c.r, c.g, c.b, _strength));
	}

	private void OnDisable() => Shader.SetGlobalVector(ColorId, Vector4.zero);
}
