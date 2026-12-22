using UnityEngine;
using Screen = UnityEngine.Device.Screen; // the Device Simulator's screen in the Editor, the real one in a build

/// <summary>
/// Keeps a HUD element out of the display cutout (Android draws under it: androidRenderOutsideSafeArea). Every edge of the
/// rect that is anchored to a screen side moves inward by the cutout on that side; centred edges stay. For elements at the
/// screen sides only, the parent must cover the whole canvas. The shift is relative, so others may move the element too
/// (HudTopLeft.PushDown), and it follows the phone being turned round (the cutout changes sides). No cutout (PC) = nothing happens.
/// See Docs/MobileSticksFeature.md.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class SafeAreaInset : MonoBehaviour
{
	private RectTransform _rect;
	private Canvas _canvas;
	private Vector2 _min, _max; // what has been added to offsetMin / offsetMax

	public static void Attach(Component target)
	{
		if (target != null && !target.TryGetComponent<SafeAreaInset>(out _))
			target.gameObject.AddComponent<SafeAreaInset>();
	}

	private void Awake() => _rect = (RectTransform)transform;

	// LateUpdate: a new canvas gets its scale from the CanvasScaler only after the first frame.
	private void LateUpdate()
	{
		if (_canvas == null)
		{
			var canvas = GetComponentInParent<Canvas>();
			if (canvas == null)
				return;
			_canvas = canvas.rootCanvas;
		}
		float scale = _canvas.scaleFactor;
		if (scale <= 0f)
			return;

		var safe = Screen.safeArea;
		var low = safe.min / scale;                                                  // left, bottom
		var high = (new Vector2(Screen.width, Screen.height) - safe.max) / scale; // right, top
		Vector2 min = Shift(_rect.anchorMin, low, high), max = Shift(_rect.anchorMax, low, high);
		if (min == _min && max == _max)
			return;
		_rect.offsetMin += min - _min;
		_rect.offsetMax += max - _max;
		(_min, _max) = (min, max);
	}

	private static Vector2 Shift(Vector2 anchor, Vector2 low, Vector2 high) =>
		new(Shift(anchor.x, low.x, high.x), Shift(anchor.y, low.y, high.y));

	private static float Shift(float anchor, float low, float high) =>
		anchor < 0.5f ? Mathf.Max(0f, low) : anchor > 0.5f ? -Mathf.Max(0f, high) : 0f;
}
