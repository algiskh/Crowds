using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Neon UI ▸ Refit Backdrop Helmets: re-fits the helmets of the skinned walkers in the main-menu
	/// backdrop (MenuBackdrop) to their current Head bone. The walkers are prefab instances, so a mob model swap (new
	/// rig) silently breaks the scene-side helmet's parent bone reference — the helmet then hangs at the wrong place
	/// (the 5k Toxic swap: hard hats between the legs). Removes every Headwear under a walker and attaches its
	/// MobConfig.Headwear again (walker name = "&lt;MobId&gt;_&lt;n&gt;", NeonUiBuilder.PlaceSkinnedWalkers). Run after
	/// swapping a helmeted mob's model; the full rebuild (3. Build Main Menu) does the same.
	/// </summary>
	public static class MenuBackdropHelmetFixer
	{
		private const string ScenePath = "Assets/Scenes/MainMenu.unity";
		private const string MobHolderPath = "Assets/_Data/MobConfigHolder.asset";

		[MenuItem("Tools/Crowds/Neon UI/Refit Backdrop Helmets", priority = 30)]
		public static void Refit()
		{
			var holder = AssetDatabase.LoadAssetAtPath<MobConfigHolder>(MobHolderPath);
			if (holder == null)
			{
				Debug.LogError($"[BackdropHelmets] {MobHolderPath} not found.");
				return;
			}

			var scene = SceneManager.GetSceneByPath(ScenePath);
			bool wasOpen = scene.IsValid() && scene.isLoaded;
			if (!wasOpen)
				scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

			// A helmet whose parent bone vanished with the old model may have fallen out to the scene root.
			int orphans = 0;
			foreach (var root in scene.GetRootGameObjects())
				if (root.GetComponent<Headwear>() != null)
				{
					Object.DestroyImmediate(root);
					orphans++;
				}

			int fitted = 0;
			foreach (var root in scene.GetRootGameObjects())
			foreach (var backdrop in root.GetComponentsInChildren<MenuBackdrop>(true))
			foreach (Transform walker in backdrop.transform)
			{
				int cut = walker.name.LastIndexOf('_');
				if (cut <= 0 || !int.TryParse(walker.name.Substring(cut + 1), out _))
					continue;
				var config = holder.GetConfigById(walker.name.Substring(0, cut));
				if (config == null || config.Headwear == null)
					continue;
				foreach (var old in walker.GetComponentsInChildren<Headwear>(true))
					Object.DestroyImmediate(old.gameObject);
				var helmet = Headwear.AttachTo(walker, config.Headwear);
				if (helmet == null)
					continue;
				fitted++;
				float height = (helmet.transform.position.y - walker.position.y) / Mathf.Max(1e-4f, walker.lossyScale.y);
				Debug.Log($"[BackdropHelmets] {walker.name}: on '{helmet.transform.parent.name}', {height:0.00} m above the feet.");
			}

			if (fitted > 0 || orphans > 0)
			{
				EditorSceneManager.MarkSceneDirty(scene);
				EditorSceneManager.SaveScene(scene);
			}
			if (!wasOpen)
				EditorSceneManager.CloseScene(scene, removeScene: true);
			Debug.Log($"[BackdropHelmets] {fitted} helmet(s) refitted, {orphans} orphan(s) removed in {ScenePath}.");
		}
	}
}
