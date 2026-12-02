using UnityEditor;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Editor-wide "show the touch controls on desktop" switch (Docs/MobileSticksFeature.md), kept in EditorPrefs so it
	/// doesn't depend on a saved scene (the game is usually started from MainMenu, which loads SampleScene from disk —
	/// an unsaved EntryPoint checkbox never reaches it). Toggles live, also during Play.
	/// </summary>
	[InitializeOnLoad]
	internal static class MobileControlsMenu
	{
		private const string MenuPath = "Tools/Crowds/Mobile/Force Mobile Controls";
		private const string PrefKey = "Crowds.ForceMobileControls";

		static MobileControlsMenu()
		{
			MobileInput.ForcedInEditor = EditorPrefs.GetBool(PrefKey, false);
		}

		[MenuItem(MenuPath, priority = 300)]
		private static void Toggle()
		{
			bool value = !EditorPrefs.GetBool(PrefKey, false);
			EditorPrefs.SetBool(PrefKey, value);
			MobileInput.ForcedInEditor = value;
		}

		[MenuItem(MenuPath, true)]
		private static bool ToggleValidate()
		{
			Menu.SetChecked(MenuPath, EditorPrefs.GetBool(PrefKey, false));
			return true;
		}
	}
}
