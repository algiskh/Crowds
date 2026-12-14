using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The intro's veil of the fog's colour (ECS.IntroSystem): the fly-in comes out of it, the ending goes into it. Then the choice —
/// campaign (its next level right away) or survival (the menu's survival list). Runtime UI, neon style.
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
		go.AddComponent<GraphicRaycaster>();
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

	public void ShowChoice()
	{
		if (EventSystem.current == null)
			new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
		var center = new Vector2(0.5f, 0.5f);
		var title = NeonUi.Label("Title", transform, "ЭТО БЫЛО ТОЛЬКО НАЧАЛО", NeonFont.Display, 46f, NeonPalette.Text);
		NeonUi.Place(title.rectTransform, center, center, new Vector2(0f, 190f), new Vector2(1400f, 80f));
		var campaign = AddButton("КАМПАНИЯ", NeonButton.Variant.Primary, 40f, () => Leave(MainMenuController.StartAction.PlayCampaign));
		AddButton("ВЫЖИВАНИЕ", NeonButton.Variant.Secondary, -80f, () => Leave(MainMenuController.StartAction.Survival));
		Cursor.visible = true;
		EventSystem.current.SetSelectedGameObject(campaign.gameObject);
	}

	private NeonButton AddButton(string text, NeonButton.Variant variant, float y, UnityEngine.Events.UnityAction onClick)
	{
		var size = new Vector2(520f, 96f);
		var button = NeonUi.Button(transform, text, text, variant, size, onClick);
		var center = new Vector2(0.5f, 0.5f);
		NeonUi.Place((RectTransform)button.transform, center, center, new Vector2(0f, y), size);
		return button;
	}

	private static void Leave(MainMenuController.StartAction action)
	{
		MainMenuController.OnStart = action;
		Time.timeScale = 1f;
		if (action == MainMenuController.StartAction.PlayCampaign)
			LoadingScreen.Show(); // the menu only passes by behind it
		SceneManager.LoadScene(ECS.PauseMenuSystem.MainMenuScene);
	}
}
