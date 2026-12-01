using System.Collections;
using MPUIKIT;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Turns an existing rounded <see cref="MPImage"/> panel (FailWindow/WinWindow prefabs) into frosted glass like the
/// pause menu, without editing the prefab: the panel becomes a stencil mask (shape only), and three children are added
/// — blurred snapshot, dark tint (both first, behind the panel's content) and a stroke frame with the panel's outline
/// (last, not masked, so its antialiased edge isn't cut). All of them ignore the panel's layout group.
/// <see cref="Open"/> hides the window canvas until the end of the frame, captures the screen, then shows it.
/// Live mode (<c>Attach(panel, live: true)</c>, the main menu): no snapshot — every frame the glass shows
/// <see cref="FrostGlassFeed.Blurred"/>, the continuously blurred 3D backdrop, at the panel's current screen rect.
/// </summary>
public sealed class FrostGlassPanel : MonoBehaviour
{
	private MPImage _panel;
	private RawImage _glass;
	private RenderTexture _blurred;
	private Coroutine _routine;
	private bool _live;

	/// <summary>Adds the glass to <paramref name="panel"/> (once). Returns null if there's no panel.</summary>
	/// <param name="live">Follow <see cref="FrostGlassFeed"/> every frame instead of a one-off snapshot.</param>
	public static FrostGlassPanel Attach(MPImage panel, bool live = false)
	{
		if (panel == null)
			return null;
		var existing = panel.GetComponent<FrostGlassPanel>();
		if (existing != null)
		{
			existing._live |= live;
			return existing;
		}
		var glassPanel = panel.gameObject.AddComponent<FrostGlassPanel>();
		glassPanel._live = live;
		glassPanel.Build(panel);
		return glassPanel;
	}

	private void LateUpdate()
	{
		if (!_live)
			return;
		var feed = FrostGlassFeed.Current;
		var blurred = feed != null ? feed.Blurred : null;
		if (_glass.texture != blurred)
			_glass.texture = blurred;
		_glass.enabled = blurred != null;
		if (blurred != null)
			_glass.uvRect = FrostGlass.ScreenUv(_panel.rectTransform, forceCanvasUpdate: false);
	}

	/// <summary>Shows <paramref name="canvas"/> with a fresh snapshot behind the glass (next end of frame).</summary>
	public void Open(Canvas canvas)
	{
		if (_routine != null)
			StopCoroutine(_routine);
		if (!isActiveAndEnabled)
			return; // the window shows without the blur (tint only) rather than not at all
		canvas.enabled = false; // keep the window itself out of the snapshot
		_routine = StartCoroutine(OpenRoutine(canvas));
	}

	private IEnumerator OpenRoutine(Canvas canvas)
	{
		yield return new WaitForEndOfFrame();
		FrostGlass.Release(ref _blurred);
		_blurred = FrostGlass.CaptureBlurred(name + "Blur");
		_glass.texture = _blurred;
		_glass.enabled = _blurred != null;
		if (canvas != null)
			canvas.enabled = true;
		if (_blurred != null)
			_glass.uvRect = FrostGlass.ScreenUv(_panel.rectTransform);
		_routine = null;
	}

	private void OnDisable()
	{
		if (_glass != null)
			_glass.texture = null;
		FrostGlass.Release(ref _blurred);
	}

	/// <summary>The panel's MPImage (its shape masks the glass).</summary>
	public MPImage Panel => _panel;

	private void Build(MPImage panel)
	{
		_panel = panel;
		var rectangle = panel.Rectangle;
		Color outlineColor = panel.OutlineColor;
		float outlineWidth = panel.OutlineWidth;

		// The panel draws nothing itself any more: its shape is the mask for the glass and the content.
		panel.OutlineWidth = 0f;
		if (!panel.TryGetComponent<Mask>(out var mask))
			mask = panel.gameObject.AddComponent<Mask>();
		mask.showMaskGraphic = false;

		var tint = CreateChild<Image>("FrostTint", 0);
		tint.color = FrostGlass.DefaultTint;
		tint.raycastTarget = false;

		_glass = CreateChild<RawImage>("FrostGlass", 0); // index 0 → below the tint
		_glass.raycastTarget = false;
		_glass.enabled = false;

		if (outlineWidth > 0f)
		{
			var frame = CreateChild<MPImage>("FrostFrame", -1);
			frame.DrawShape = DrawShape.Rectangle;
			var frameShape = frame.Rectangle;
			frameShape.CornerRadius = rectangle.CornerRadius;
			frame.Rectangle = frameShape;
			frame.StrokeWidth = outlineWidth;
			frame.OutlineWidth = 0f;
			frame.color = outlineColor;
			frame.raycastTarget = false;
			frame.maskable = false;
		}
	}

	private T CreateChild<T>(string childName, int siblingIndex) where T : Graphic
	{
		var go = new GameObject(childName, typeof(RectTransform));
		go.transform.SetParent(_panel.transform, false);
		if (siblingIndex >= 0)
			go.transform.SetSiblingIndex(siblingIndex);
		go.AddComponent<LayoutElement>().ignoreLayout = true;
		var rect = (RectTransform)go.transform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = rect.offsetMax = Vector2.zero;
		return go.AddComponent<T>();
	}
}
