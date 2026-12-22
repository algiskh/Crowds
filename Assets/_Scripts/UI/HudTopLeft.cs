using UnityEngine;

/// <summary>
/// Container of the top-left HUD column in SampleScene (health strip, kills, UI log, difficulty timer, bonus row),
/// laid out by Tools ▸ Crowds ▸ Neon UI ▸ 5. HUD Layout. The pixel minimap (MinimapView) sits above it on levels
/// that have one and pushes the whole column down by its height. See Docs/MinimapFeature.md.
/// </summary>
public sealed class HudTopLeft : MonoBehaviour
{
	private float _pushed;

	private void Awake() => SafeAreaInset.Attach(this);

	/// <summary>Moves the column down so its top sits <paramref name="pixels"/> lower (absolute, not cumulative).</summary>
	public void PushDown(float pixels)
	{
		if (Mathf.Approximately(pixels, _pushed) || transform is not RectTransform rect)
			return;
		rect.anchoredPosition += new Vector2(0f, _pushed - pixels);
		_pushed = pixels;
	}
}
