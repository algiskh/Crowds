using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The intro's veil of the fog's colour (ECS.IntroSystem): the fly-in comes out of it, the ending goes into it and
/// stays until the cutscene after it takes over with the same colour. Runtime UI.
/// </summary>
public sealed class IntroEndScreen : MonoBehaviour
{
	/// <summary>The intro ends in a screen of this colour, the next cutscene (K1) starts from it.</summary>
	public static readonly Color Snow = new(0.72f, 0.78f, 0.87f);

	private const int SortingOrder = 950; // above the HUD, below the loading curtain

	private Image _veil;

	public static IntroEndScreen Create()
	{
		var go = new GameObject("IntroEndScreen");
		var canvas = go.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = SortingOrder;
		NeonUi.Scaler(go);
		var screen = go.AddComponent<IntroEndScreen>();
		var veil = new GameObject("Veil", typeof(RectTransform));
		veil.transform.SetParent(go.transform, false);
		screen._veil = veil.AddComponent<Image>();
		screen._veil.color = Color.clear;
		screen._veil.raycastTarget = false;
		NeonUi.Stretch(screen._veil.rectTransform, 0f);
		return screen;
	}

	public void SetVeil(Color color, float alpha)
	{
		_veil.enabled = alpha > 0f; // an invisible full-screen quad isn't free on phones
		_veil.color = NeonPalette.WithAlpha(color, alpha);
	}
}
