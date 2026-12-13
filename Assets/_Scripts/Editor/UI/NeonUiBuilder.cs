using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LightSide;
using MPUIKIT;
using Scene.Animation;
using Scene.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// "Diner neon" UI (Docs/NeonUiFeature.md, mockups in Docs/Mockups/MainMenu, style B). Menu: Tools ▸ Crowds ▸ Neon UI.
	/// <list type="number">
	/// <item>Import Fonts — UniText fonts + stacks from Assets/Fonts/Neon (Unbounded, Golos Text; OFL) and Resources/NeonTheme.</item>
	/// <item>Restyle Prefabs — win/fail windows, level-select button, settings row.</item>
	/// <item>Build Main Menu — MainMenu scene: neon layout (logo, glass nav, best-run ticket), live frosted glass
	/// (FrostGlassFeed), the endless 3D backdrop (MenuBackdrop) with night lighting.</item>
	/// <item>Restyle HUD — gameplay Canvas of SampleScene (panels, fonts, bar colours).</item>
	/// </list>
	/// Every step is re-runnable: generated objects are rebuilt, assets updated in place.
	/// </summary>
	internal static class NeonUiBuilder
	{
		private const string Menu = "Tools/Crowds/Neon UI/";
		private const string Log = "[NeonUI]";
		private const string FontDir = "Assets/Fonts/Neon";
		private const string ThemePath = "Assets/Resources/NeonTheme.asset";
		private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
		private const string GameplayScenePath = "Assets/Scenes/SampleScene.unity";
		private const string FailWindowPath = "Assets/_Prefabs/UI/FailWindow.prefab";
		private const string WinWindowPath = "Assets/_Prefabs/UI/WinWindow.prefab";
		private const string LevelButtonPath = "Assets/_Prefabs/UI/MainMenu/LevelSelectButton.prefab";
		private const string ControlRowPath = "Assets/_Prefabs/UI/Settings/ControlItemSlot.prefab";
		private const string Level01Path = "Assets/_Prefabs/Levels/Level_01.prefab";
		private const string StreetLampPath = "Assets/_Prefabs/Suburb/Prop_StreetLamp.prefab";
		private const string HazmatTruckPath = "Assets/_Prefabs/Vehicles/Truck_Hazmat.prefab";
		private const string HazmatBagsPath = "Assets/_Prefabs/Suburb/Prop_HazmatBags.prefab";
		internal const string VolumeProfilePath = "Assets/Settings/MenuBackdropProfile.asset";

		// Night street look.
		private static readonly Color FogColor = NeonPalette.Hex(0x1A1430);
		private static readonly Color LampCyan = new(0.45f, 0.95f, 0.9f);
		private static readonly Color LampPink = new(1f, 0.42f, 0.68f);
		private static readonly Color Violet = NeonPalette.Hex(0xB48CFF);

		// ================================================================== menu items

		[MenuItem(Menu + "Apply All", priority = 0)]
		public static void ApplyAll()
		{
			ImportFonts();
			RestylePrefabs();
			BuildMainMenu();
			RestyleHud();
		}

		/// <summary>Batch entry: <c>-executeMethod Crowds.EditorTools.NeonUiBuilder.BatchApplyAll</c>.</summary>
		public static void BatchApplyAll()
		{
			try
			{
				ApplyAll();
				EditorApplication.Exit(0);
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				EditorApplication.Exit(1);
			}
		}

		// ================================================================== 1. fonts

		[MenuItem(Menu + "1. Import Fonts", priority = 20)]
		public static void ImportFonts()
		{
			var manropeBold = Stack("Manrope-Bold", UniTextSettings.DefaultFontStack);
			var golosBold = Stack("GolosText-Bold", manropeBold); // Manrope only for the signs Golos Text doesn't have
			var golosExtra = Stack("GolosText-ExtraBold", golosBold);
			var golosMedium = Stack("GolosText-Medium", golosBold);
			var unboundedExtra = Stack("Unbounded-ExtraBold", golosExtra);
			var unboundedMedium = Stack("Unbounded-Medium", golosBold);
			var appearance = Appearance();

			Directory.CreateDirectory(Path.GetDirectoryName(ThemePath)!);
			var theme = AssetDatabase.LoadAssetAtPath<NeonTheme>(ThemePath);
			if (theme == null)
			{
				theme = ScriptableObject.CreateInstance<NeonTheme>();
				AssetDatabase.CreateAsset(theme, ThemePath);
			}
			theme.EditorAssign(unboundedExtra, unboundedMedium, golosBold, golosExtra, golosMedium,
				appearance);
			EditorUtility.SetDirty(theme);
			AssetDatabase.SaveAssets();
			ReplaceDefaultAppearance(appearance);
			Debug.Log($"{Log} Fonts imported, theme at {ThemePath}.");
		}

		// The package default draws every letter together with its black shadow, so the shadow of a letter covers the edge
		// of the previous one and the letters look merged. Two passes instead: the shadow of the whole text, then the faces.
		private static UniTextAppearance Appearance()
		{
			var shadow = TextMaterial("NeonText_Shadow", "UniTextMaterial_OutlineOnly");
			shadow.DisableKeyword("OUTLINE_ON");
			shadow.EnableKeyword("UNDERLAY_ON");
			shadow.SetFloat("_FaceDilate", 0f);
			shadow.SetFloat("_UnderlayDilate", 0.7f);
			shadow.SetFloat("_UnderlayOffsetX", 0f);
			shadow.SetFloat("_UnderlayOffsetY", -0.18f);
			EditorUtility.SetDirty(shadow);
			var face = TextMaterial("NeonText_Face", "UniTextMaterial_FaceOnly");

			const string path = FontDir + "/NeonTextAppearance.asset";
			var appearance = AssetDatabase.LoadAssetAtPath<UniTextAppearance>(path);
			if (appearance == null)
			{
				appearance = ScriptableObject.CreateInstance<UniTextAppearance>();
				AssetDatabase.CreateAsset(appearance, path);
			}
			var so = new SerializedObject(appearance);
			var items = so.FindProperty("defaultMaterials.items");
			items.arraySize = 2;
			items.GetArrayElementAtIndex(0).objectReferenceValue = shadow;
			items.GetArrayElementAtIndex(1).objectReferenceValue = face;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(appearance);
			return appearance;
		}

		private static Material TextMaterial(string name, string source)
		{
			string path = $"{FontDir}/{name}.mat";
			var material = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (material != null)
				return material;
			material = new Material(AssetDatabase.LoadAssetAtPath<Material>($"Packages/media.lightside.unitext/Defaults/{source}.mat"));
			AssetDatabase.CreateAsset(material, path);
			return material;
		}

		// Labels saved in the UI prefabs and the two scenes keep their own appearance reference.
		private static void ReplaceDefaultAppearance(UniTextAppearance appearance)
		{
			var settings = new SerializedObject(Resources.Load<UniTextSettings>("UniTextSettings"));
			settings.FindProperty("defaultAppearance").objectReferenceValue = appearance;
			settings.ApplyModifiedPropertiesWithoutUndo();
			AssetDatabase.SaveAssets();

			foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/UI" }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);
				if (AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<UniText>(true).Length > 0)
					EditPrefab(path, root => Replace(root, appearance));
			}
			foreach (var path in new[] { MainMenuScenePath, "Assets/Scenes/SampleScene.unity" })
			{
				var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
				bool wasLoaded = scene.isLoaded;
				if (wasLoaded && scene.isDirty)
				{
					Debug.LogWarning($"{Log} {path} has unsaved changes: save it and run Import Fonts again.");
					continue;
				}
				if (!wasLoaded)
					scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
				int count = 0;
				foreach (var root in scene.GetRootGameObjects())
					count += Replace(root, appearance);
				if (count > 0)
				{
					EditorSceneManager.MarkSceneDirty(scene);
					EditorSceneManager.SaveScene(scene);
				}
				if (!wasLoaded)
					EditorSceneManager.CloseScene(scene, true);
			}
		}

		private static int Replace(GameObject root, UniTextAppearance appearance)
		{
			int count = 0;
			foreach (var label in root.GetComponentsInChildren<UniText>(true))
			{
				var so = new SerializedObject(label);
				var property = so.FindProperty("appearance");
				if (property.objectReferenceValue == appearance)
					continue;
				property.objectReferenceValue = appearance;
				so.ApplyModifiedPropertiesWithoutUndo();
				count++;
			}
			return count;
		}

		private static UniTextFontStack Stack(string fontName, UniTextFontStack fallback)
		{
			string ttf = $"{FontDir}/{fontName}.ttf";
			string fontPath = $"{FontDir}/{fontName}.asset";
			string stackPath = $"{FontDir}/{fontName} FontStack.asset";

			var font = AssetDatabase.LoadAssetAtPath<UniTextFont>(fontPath);
			if (font == null)
			{
				var bytes = File.ReadAllBytes(ttf);
				font = UniTextFont.CreateFontAsset(bytes);
				if (font == null)
					throw new InvalidOperationException($"{Log} UniText couldn't read {ttf}.");
				font.sourceFont = AssetDatabase.LoadAssetAtPath<Font>(ttf);
				AssetDatabase.CreateAsset(font, fontPath);
			}

			var stack = AssetDatabase.LoadAssetAtPath<UniTextFontStack>(stackPath);
			if (stack == null)
			{
				stack = ScriptableObject.CreateInstance<UniTextFontStack>();
				AssetDatabase.CreateAsset(stack, stackPath);
			}
			stack.fonts.items.Clear();
			stack.fonts.items.Add(font);
			stack.fallbackStack = fallback != stack ? fallback : null;
			EditorUtility.SetDirty(stack);
			return stack;
		}

		// ================================================================== 2. prefabs

		[MenuItem(Menu + "2. Restyle Prefabs", priority = 21)]
		public static void RestylePrefabs()
		{
			EditPrefab(FailWindowPath, root => RestyleWindow(root, fail: true));
			EditPrefab(WinWindowPath, root => RestyleWindow(root, fail: false));
			EditPrefab(LevelButtonPath, RestyleLevelButton);
			EditPrefab(ControlRowPath, RestyleControlRow);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Prefabs restyled.");
		}

		private static void EditPrefab(string path, Action<GameObject> edit)
		{
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				edit(root);
				PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {path}");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		// Win/fail: violet glass card (FrostGlassPanel at runtime reads the 2 px outline as its frame), neon halo,
		// display title, kills line, primary Restart + secondary/pink "To menu".
		private static void RestyleWindow(GameObject root, bool fail)
		{
			NeonUi.Scaler(root);
			var bg = root.transform.Find("BG")?.GetComponent<Image>();
			if (bg != null)
				bg.color = NeonPalette.WithAlpha(NeonPalette.Shade, fail ? 0.35f : 0.5f);

			var panelTransform = root.transform.Find("Panel");
			var panel = panelTransform != null ? panelTransform.GetComponent<MPImage>() : null;
			if (panel == null)
			{
				Debug.LogError($"{Log} {root.name}: no Panel.");
				return;
			}
			var panelRect = panel.rectTransform;
			const float radius = 43f;
			NeonUi.StylePanel(panel, radius, 1f);
			panel.color = Color.white; // becomes the glass mask at runtime
			NeonUi.Place(panelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(580f, 470f));
			var oldGlow = root.transform.Find(panel.name + "_Glow");
			if (oldGlow != null)
				Object.DestroyImmediate(oldGlow.gameObject);
			NeonUi.GlowBehind(panelRect, fail ? NeonPalette.Pink : NeonPalette.Cyan, 0.3f, radius, 16f);

			var layout = panel.GetComponent<VerticalLayoutGroup>();
			if (layout == null)
				layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
			layout.padding = new RectOffset(38, 38, 38, 38);
			layout.spacing = 16f;
			layout.childAlignment = TextAnchor.MiddleCenter;
			layout.childControlWidth = true;
			layout.childControlHeight = true;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;

			var title = panelTransform.Find("FailedTitle")?.GetComponent<UniText>();
			if (title != null)
			{
				NeonUi.StyleLabel(title, NeonFont.Display, 46f, fail ? NeonPalette.PinkLight : NeonPalette.CyanLight);
				title.Text = fail ? "ВЫ ПОГИБЛИ" : "ПОБЕДА";
				Height(title.gameObject, 72f);
			}
			var score = panelTransform.Find("TotalScore")?.GetComponent<UniText>();
			if (score != null)
			{
				NeonUi.StyleLabel(score, NeonFont.Numbers, 24f, NeonPalette.Text);
				score.Text = "Убийств: 0";
				Height(score.gameObject, 112f);
			}

			StyleWindowButton(panelTransform.Find("RestartButton"), NeonButton.Variant.Primary, "ЗАНОВО", 74f);
			StyleWindowButton(panelTransform.Find("ExitButton"), fail ? NeonButton.Variant.Danger : NeonButton.Variant.Secondary,
				"Главное меню", 67f);
		}

		private static void StyleWindowButton(Transform transform, NeonButton.Variant variant, string text, float height)
		{
			var button = transform != null ? transform.GetComponent<Button>() : null;
			if (button == null)
				return;
			var neon = NeonUi.Convert(button, variant, variant == NeonButton.Variant.Primary ? NeonFont.Display : NeonFont.Text,
				variant == NeonButton.Variant.Primary ? 21f : 20f);
			if (neon.Label != null)
			{
				neon.Label.Text = text;
				NeonUi.Stretch(neon.Label.rectTransform, 0f);
			}
			Height(button.gameObject, height);
		}

		private static void RestyleLevelButton(GameObject root)
		{
			var button = root.GetComponent<Button>();
			var neon = NeonUi.Convert(button, NeonButton.Variant.Secondary, NeonFont.Text, 25f, pill: false, radius: 28f);
			var so = new SerializedObject(root.GetComponent<LevelSelectButton>());
			so.FindProperty("_statsWidth").floatValue = 175f;
			so.FindProperty("_statsFontSize").floatValue = 17f;
			so.ApplyModifiedPropertiesWithoutUndo();
			var icon = root.transform.Find("Image")?.GetComponent<MPImage>();
			if (icon != null)
			{
				NeonUi.SetRadius(icon, 20f);
				icon.OutlineWidth = 0f;
			}
			if (neon.Label != null)
				neon.Label.color = NeonPalette.Text;
		}

		private static void RestyleControlRow(GameObject root)
		{
			StyleControlRow(root, header: false);
		}

		private static void StyleControlRow(GameObject root, bool header)
		{
			var image = root.GetComponent<MPImage>();
			if (image != null)
			{
				NeonUi.StylePanel(image, 18f, 1f);
				image.color = header ? Color.clear : NeonPalette.Surface;
				image.OutlineWidth = header ? 0f : NeonUi.StrokeWidth;
			}
			var button = root.GetComponent<Button>();
			if (button != null)
			{
				button.transition = Selectable.Transition.ColorTint;
				var colors = button.colors;
				colors.normalColor = new Color(0.86f, 0.86f, 0.9f, 1f);
				colors.highlightedColor = Color.white;
				colors.selectedColor = Color.white;
				colors.pressedColor = new Color(0.7f, 0.7f, 0.78f, 1f);
				colors.disabledColor = new Color(0.6f, 0.6f, 0.65f, 0.6f);
				colors.fadeDuration = 0.08f;
				button.colors = colors;
			}
			var row = root.GetComponent<Game.Settings.ControlBindingRow>();
			if (row != null)
			{
				var so = new SerializedObject(row);
				var listening = so.FindProperty("_listeningColor");
				if (listening != null)
					listening.colorValue = NeonPalette.PinkDeepHover;
				var text = so.FindProperty("_listeningText");
				if (text != null && text.stringValue == "Press a key...")
					text.stringValue = "Нажмите клавишу...";
				so.ApplyModifiedPropertiesWithoutUndo();
			}
			foreach (var label in root.GetComponentsInChildren<UniText>(true))
			{
				bool name = label.name.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0 && label.name.StartsWith("Control");
				if (header)
					NeonUi.StyleLabel(label, NeonFont.TextStrong, 0f, NeonPalette.Muted, label.HorizontalAlignment);
				else if (name)
					NeonUi.StyleLabel(label, NeonFont.Text, 0f, NeonPalette.Text, label.HorizontalAlignment);
				else
					NeonUi.StyleLabel(label, NeonFont.TextStrong, 0f,
						label.name.Contains("GP") || label.name.Contains("Gamepad") ? NeonPalette.Muted : NeonPalette.CyanLight,
						label.HorizontalAlignment);
			}
		}

		// ================================================================== backdrop wall ticks

		private const string TickPrefabPath = "Assets/_Prefabs/Mobs/Tick.prefab";
		private const string WallTicksName = "WallTicks";
		private const int WallTickCount = 6;

		/// <summary>
		/// One house in view of the menu camera at start (Segment_1, the nearest that fits the frame) gets
		/// <see cref="WallTickCount"/> ticks clinging to its walls and roof at different heights (belly to the surface
		/// like a perched tick, TickSystem), each turned its own way. Points come from rays cast from the camera at a
		/// temporary MeshCollider of the house, one height band per tick, so every tick sits on a face the camera sees.
		/// The ticks ride with the house's segment; their Animators go to MenuBackdrop._idlers (idle, random phase).
		/// Returns the WallTicks group (null if nothing was placed).
		/// </summary>
		private static Transform PlaceWallTicks(List<Transform> segments, Camera camera, MenuBackdrop backdrop)
		{
			var tick = AssetDatabase.LoadAssetAtPath<GameObject>(TickPrefabPath);
			if (tick == null || camera == null || segments.Count < 2 || segments[1] == null)
			{
				Debug.LogWarning($"{Log} {TickPrefabPath} missing (Build Tick) or no camera/segments — no wall ticks.");
				return null;
			}

			// The house: nearest to the camera among those whose bounds centre sits well inside the frame.
			MeshRenderer house = null;
			float best = float.MaxValue;
			foreach (var renderer in segments[1].GetComponentsInChildren<MeshRenderer>(true))
			{
				if (!renderer.name.StartsWith("House_"))
					continue;
				var b = renderer.bounds;
				var view = camera.WorldToViewportPoint(b.center);
				float distance = Vector3.Distance(camera.transform.position, b.center);
				Debug.Log($"{Log} wall ticks: candidate {renderer.name} view {view.x:0.00},{view.y:0.00} at {distance:0} m");
				// Centre in the frame (the street-side facade shows even when the back runs off the edge; the street
				// scrolls away from the camera, so the house drifts toward the middle), not under the camera.
				if (view.z < 12f || view.x < 0.05f || view.x > 0.95f || view.y < 0.15f || view.y > 0.9f || distance >= best)
					continue;
				best = distance;
				house = renderer;
			}
			if (house == null)
			{
				Debug.LogWarning($"{Log} No House_* of Segment_1 in the menu camera frame — no wall ticks.");
				return null;
			}

			// Pivot → body: how far the tick's legs reach below its pivot (belly to the wall = legs on it).
			float lift;
			{
				var probe = (GameObject)PrefabUtility.InstantiatePrefab(tick);
				probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				var renderers = probe.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToList();
				float minY = renderers.Count > 0 ? renderers.Min(r => r.bounds.min.y) : 0f;
				lift = Mathf.Clamp(-minY, 0f, 0.5f) + 0.02f;
				Object.DestroyImmediate(probe);
			}

			var collider = house.gameObject.AddComponent<MeshCollider>();
			collider.sharedMesh = house.GetComponent<MeshFilter>().sharedMesh;
			// Under the segment's Props (rides with the house; the house may be mirrored, the ticks must not be).
			var group = new GameObject(WallTicksName).transform;
			group.SetParent(Props(segments[1]), false);
			var random = new System.Random(4242);
			float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
			var animators = new List<Object>();
			var placed = new List<Vector3>();
			try
			{
				var hb = house.bounds;
				float floor = hb.min.y;
				// Height bands above the house's ground: low on the wall up to the roof.
				var bands = new List<Vector2> { new(0.5f, 1.2f), new(1.2f, 2f), new(2f, 2.8f), new(2.8f, 3.6f), new(3.6f, 4.6f), new(4.6f, 7f) };
				var eye = camera.transform.position;
				foreach (var band in bands)
				{
					for (int attempt = 0; attempt < 120; attempt++)
					{
						var target = new Vector3(R(hb.min.x, hb.max.x), floor + R(band.x, band.y), R(hb.min.z, hb.max.z));
						var ray = new Ray(eye, (target - eye).normalized);
						if (!collider.Raycast(ray, out var hit, 200f))
							continue;
						float height = hit.point.y - floor;
						if (height < band.x - 0.2f || height > band.y + 0.4f || Vector3.Dot(hit.normal, -ray.direction) < 0.3f)
							continue;
						if (placed.Any(p => Vector3.Distance(p, hit.point) < 1.4f))
							continue;
						var seen = camera.WorldToViewportPoint(hit.point);
						if (seen.x < 0.03f || seen.x > 0.97f || seen.y < 0.05f || seen.y > 0.95f)
							continue; // in the opening frame
						// The whole body on the same face: no tick hanging over a corner or a roof edge.
						var tangent = Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
						var bitangent = Vector3.Cross(hit.normal, tangent);
						var footprint = hit;
						bool onFace = new[] { tangent, -tangent, bitangent, -bitangent }.All(d =>
						{
							var corner = footprint.point + d * 0.5f;
							var probe = new Ray(corner + footprint.normal * 0.5f, -footprint.normal);
							return collider.Raycast(probe, out var h, 0.6f) && Vector3.Dot(h.normal, footprint.normal) > 0.95f &&
							       Mathf.Abs(h.distance - 0.5f) < 0.06f;
						});
						if (!onFace)
							continue;
						// Head any way along the surface, mostly up or sideways on the walls (a tick climbs).
						var along = Vector3.ProjectOnPlane(Vector3.up, hit.normal);
						if (along.sqrMagnitude < 1e-3f)
							along = Vector3.ProjectOnPlane(Vector3.forward, hit.normal);
						var rotation = Quaternion.AngleAxis(R(-110f, 110f), hit.normal) * Quaternion.LookRotation(along.normalized, hit.normal);
						var instance = (GameObject)PrefabUtility.InstantiatePrefab(tick, group);
						instance.name = $"Tick_Wall_{placed.Count}";
						instance.transform.SetPositionAndRotation(hit.point + hit.normal * lift, rotation);
						instance.transform.localScale *= R(0.85f, 1.1f);
						var animator = instance.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
						if (animator != null)
							animators.Add(animator);
						placed.Add(hit.point);
						break;
					}
				}
			}
			finally
			{
				Object.DestroyImmediate(collider);
			}

			var so = new SerializedObject(backdrop);
			Append(so.FindProperty("_idlers"), animators);
			so.ApplyModifiedPropertiesWithoutUndo();
			Debug.Log($"{Log} Backdrop: {placed.Count} ticks on {house.name} ({segments[1].name}), heights " +
			          string.Join(", ", placed.Select(p => (p.y - house.bounds.min.y).ToString("0.0"))) + " m.");
			return group;
		}

		// ================================================================== 3. main menu

		[MenuItem(Menu + "3. Build Main Menu (UI + 3D backdrop)", priority = 22)]
		public static void BuildMainMenu()
		{
			if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			var scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
			var canvas = FindRoot(scene, "Canvas")?.GetComponent<Canvas>();
			var controller = Object.FindAnyObjectByType<MainMenuController>();
			if (canvas == null || controller == null)
			{
				Debug.LogError($"{Log} MainMenu: Canvas / MainMenuController not found.");
				return;
			}

			NeonUi.Scaler(canvas.gameObject);
			var glassPanels = new List<MPImage>();
			BuildMainPage(canvas.transform.Find("MainPage"), controller, glassPanels);
			RestyleLevelListPage(canvas.transform.Find("LevelListPage"), glassPanels);
			RestyleSettingsPage(canvas.transform.Find("SettingsPage"), controller, glassPanels);
			ApplyFontsEverywhere(canvas.transform);

			var so = new SerializedObject(controller);
			var panels = so.FindProperty("_liveGlassPanels");
			panels.arraySize = glassPanels.Count;
			for (int i = 0; i < glassPanels.Count; i++)
				panels.GetArrayElementAtIndex(i).objectReferenceValue = glassPanels[i];
			so.FindProperty("_campaignTitle").stringValue = "КАМПАНИЯ";
			so.FindProperty("_survivalTitle").stringValue = "ВЫЖИВАНИЕ";
			so.ApplyModifiedPropertiesWithoutUndo();

			var camera = SetupCamera(scene);
			SetupLighting(scene);
			BuildBackdrop(scene, camera);

			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			Debug.Log($"{Log} Main menu built.");
		}

		private static void BuildMainPage(Transform page, MainMenuController controller, List<MPImage> glassPanels)
		{
			if (page == null)
				return;
			var rect = (RectTransform)page;
			NeonUi.Stretch(rect, 0f);
			ClearBackground(page);
			for (int i = page.childCount - 1; i >= 0; i--)
				Object.DestroyImmediate(page.GetChild(i).gameObject);

			// Logo: pink neon frame (halo behind + soft inner glow) with CROWDS, cyan tagline under it.
			var top = new Vector2(0.5f, 1f);
			var frame = NeonUi.Shape("LogoFrame", page, NeonPalette.WithAlpha(NeonPalette.Background, 0.72f), 48f, 3f, NeonPalette.Pink);
			frame.raycastTarget = false;
			NeonUi.Place(frame.rectTransform, top, top, new Vector2(0f, -124f), new Vector2(780f, 156f));
			NeonUi.GlowBehind(frame.rectTransform, NeonPalette.Pink, 0.55f, 48f, 26f).name = "LogoGlow";
			var inner = NeonUi.Shape("LogoInnerGlow", frame.transform, NeonPalette.WithAlpha(NeonPalette.Pink, 0.35f), 45f);
			inner.StrokeWidth = 16f;
			inner.FalloffDistance = 16f;
			inner.raycastTarget = false;
			NeonUi.Stretch(inner.rectTransform, 3f);
			var logo = NeonUi.Label("Logo", frame.transform, "CROWDS", NeonFont.Display, 112f, NeonPalette.PinkPale);
			NeonUi.Stretch(logo.rectTransform, 0f);
			logo.rectTransform.offsetMin = new Vector2(0f, 8f);
			var tagline = NeonUi.Label("Tagline", page, Spaced("ОТКРЫТО КРУГЛОСУТОЧНО"), NeonFont.Numbers, 19f, NeonPalette.Cyan);
			NeonUi.Place(tagline.rectTransform, top, top, new Vector2(0f, -300f), new Vector2(900f, 34f));

			// Nav: live glass card, primary Play, 2×2 grid.
			var navPos = new Vector2(0f, -378f);
			var navSize = new Vector2(552f, 302f);
			var nav = NeonUi.Shape("NavPanel", page, Color.white, 43f, NeonUi.StrokeWidth, NeonPalette.Stroke);
			NeonUi.Place(nav.rectTransform, top, top, navPos, navSize);
			glassPanels.Add(nav);
			var contentGo = new GameObject("Nav", typeof(RectTransform));
			contentGo.transform.SetParent(page, false);
			var content = NeonUi.Place((RectTransform)contentGo.transform, top, top, navPos, navSize);
			var layout = contentGo.AddComponent<VerticalLayoutGroup>();
			layout.padding = new RectOffset(29, 29, 29, 29);
			layout.spacing = 14f;
			layout.childAlignment = TextAnchor.UpperCenter;
			layout.childControlWidth = true;
			layout.childControlHeight = true;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;

			var play = NeonUi.Button(content, "PlayButton", "ИГРАТЬ", NeonButton.Variant.Primary, new Vector2(494f, 82f), null,
				NeonFont.Display, 24f);
			var gridGo = new GameObject("Grid", typeof(RectTransform));
			gridGo.transform.SetParent(content, false);
			Height(gridGo, 148f);
			var grid = gridGo.AddComponent<GridLayoutGroup>();
			grid.cellSize = new Vector2(240f, 67f);
			grid.spacing = new Vector2(14f, 14f);
			grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
			grid.constraintCount = 2;
			grid.childAlignment = TextAnchor.UpperCenter;
			var size = new Vector2(240f, 67f);
			var campaign = NeonUi.Button(gridGo.transform, "CampaignButton", "Кампания", NeonButton.Variant.Secondary, size, null, NeonFont.Text, 20f);
			var survival = NeonUi.Button(gridGo.transform, "SurvivalButton", "Выживание", NeonButton.Variant.Accent, size, null, NeonFont.Text, 20f);
			var settings = NeonUi.Button(gridGo.transform, "SettingsButton", "Настройки", NeonButton.Variant.Secondary, size, null, NeonFont.Text, 20f);
			var exit = NeonUi.Button(gridGo.transform, "ExitButton", "Выход", NeonButton.Variant.Ghost, size, null, NeonFont.Text, 20f);

			// Best survival run ticket (bottom right) + build version (bottom left).
			var ticket = NeonUi.Shape("BestRunTicket", page, NeonPalette.WithAlpha(NeonPalette.Panel, 0.9f), 24f,
				NeonUi.StrokeWidth, NeonPalette.StrokeLight);
			ticket.raycastTarget = false;
			NeonUi.Place(ticket.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-67f, 58f), new Vector2(500f, 96f));
			var caption = NeonUi.Label("Caption", ticket.transform, "ЛУЧШИЙ ЗАБЕГ", NeonFont.TextStrong, 15f, NeonPalette.Muted,
				HorizontalAlignment.Left);
			NeonUi.Place(caption.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(29f, -14f), new Vector2(450f, 24f));
			var value = NeonUi.Label("Value", ticket.transform, "—", NeonFont.Numbers, 28f, NeonPalette.Text, HorizontalAlignment.Left);
			NeonUi.Place(value.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(29f, 12f), new Vector2(450f, 44f));
			var version = NeonUi.Label("Version", page, "v0.0.0", NeonFont.TextRegular, 17f, NeonPalette.Muted, HorizontalAlignment.Left);
			NeonUi.Place(version.rectTransform, Vector2.zero, Vector2.zero, new Vector2(67f, 62f), new Vector2(300f, 26f));

			// Language picker (top right): ghost pill with the current code, LanguageMenu drops the list under it.
			var language = NeonUi.Button(page, "LanguageButton", "RU", NeonButton.Variant.Ghost, new Vector2(116f, 56f), null,
				NeonFont.TextStrong, 19f);
			NeonUi.Place((RectTransform)language.transform, Vector2.one, Vector2.one, new Vector2(-67f, -58f), new Vector2(116f, 56f));
			var languageMenu = language.gameObject.AddComponent<LanguageMenu>();
			var languageSo = new SerializedObject(languageMenu);
			languageSo.FindProperty("_toggle").objectReferenceValue = language;
			languageSo.ApplyModifiedPropertiesWithoutUndo();

			var so = new SerializedObject(controller);
			so.FindProperty("_playButton").objectReferenceValue = play.Button;
			so.FindProperty("_campaignButton").objectReferenceValue = campaign.Button;
			so.FindProperty("_survivalButton").objectReferenceValue = survival.Button;
			so.FindProperty("_settingsButton").objectReferenceValue = settings.Button;
			so.FindProperty("_exitButton").objectReferenceValue = exit.Button;
			so.FindProperty("_bestRunTicket").objectReferenceValue = ticket.gameObject;
			so.FindProperty("_bestRunCaption").objectReferenceValue = caption;
			so.FindProperty("_bestRunValue").objectReferenceValue = value;
			so.FindProperty("_versionText").objectReferenceValue = version;
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static void RestyleLevelListPage(Transform page, List<MPImage> glassPanels)
		{
			if (page == null)
				return;
			ClearBackground(page);
			var title = page.Find("Title")?.GetComponent<UniText>();
			if (title != null)
			{
				NeonUi.StyleLabel(title, NeonFont.Display, 46f, NeonPalette.CyanLight);
				title.rectTransform.sizeDelta = new Vector2(800f, 90f);
			}
			StyleBackButton(page.Find("BackButton"));
			var scroll = page.Find("Scroll View") as RectTransform;
			if (scroll != null)
			{
				var panel = PanelBehind(page, scroll, "ListPanel", 26f);
				glassPanels.Add(panel);
				RestyleScroll(scroll);
			}
		}

		// Settings page (Docs/SettingsMenuFeature.md): tab bar Gameplay / Graphics / Controls above one shared glass
		// panel; Controls = the existing ControlsView (ControlsSettingsMenu), Gameplay = the auto-aim toggle row,
		// Graphics = a placeholder. SettingsMenu (on the page) switches the views. Re-runnable.
		private static void RestyleSettingsPage(Transform page, MainMenuController controller, List<MPImage> glassPanels)
		{
			if (page == null)
				return;
			ClearBackground(page);
			StyleBackButton(page.Find("BackButton"));
			var view = page.Find("ControlsView");
			if (view == null)
				return;
			foreach (var stale in new[] { "Tabs", "GameplayView", "GraphicsView" })
			{
				var old = page.Find(stale);
				if (old != null)
					Object.DestroyImmediate(old.gameObject);
			}
			var oldViewPanel = view.Find("SettingsPanel");
			if (oldViewPanel != null)
				Object.DestroyImmediate(oldViewPanel.gameObject);

			var header = view.Find("ControlsTitle");
			if (header != null)
				StyleControlRow(header.gameObject, header: true);
			var scroll = view.Find("Scroll View") as RectTransform;
			if (scroll == null)
				return;

			// One glass card for every tab (on the page, behind all views), sized around the controls list.
			var panel = PanelBehind(page, scroll, "SettingsPanel", 26f, header as RectTransform);
			panel.transform.SetAsFirstSibling();
			glassPanels.Add(panel);
			RestyleScroll(scroll);
			var panelRect = panel.rectTransform;
			Vector2 panelCenter = panelRect.anchoredPosition;
			Vector2 panelSize = panelRect.sizeDelta;
			var back = page.Find("BackButton") as RectTransform;
			float bottomRowY = back != null ? back.anchoredPosition.y : panelCenter.y - panelSize.y * 0.5f - 60f;

			// Reset (controls only) moves from above the list to the bottom row, right of Back.
			var reset = view.Find("ResetButton")?.GetComponent<Button>();
			if (reset != null)
			{
				var neon = NeonUi.Convert(reset, NeonButton.Variant.Secondary, NeonFont.Text, 22f);
				if (neon.Label != null)
					neon.Label.Text = "Сбросить";
				var resetRect = (RectTransform)reset.transform;
				var viewRect = (RectTransform)view;
				resetRect.sizeDelta = new Vector2(240f, 67f);
				resetRect.anchoredPosition = new Vector2(panelCenter.x + panelSize.x * 0.5f - 120f,
					bottomRowY - viewRect.anchoredPosition.y);
			}

			// Tab bar over the panel.
			var tabsGo = new GameObject("Tabs", typeof(RectTransform));
			tabsGo.transform.SetParent(page, false);
			NeonUi.Place((RectTransform)tabsGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
				new Vector2(panelCenter.x, panelCenter.y + panelSize.y * 0.5f + 14f + 33.5f), new Vector2(panelSize.x, 67f));
			var tabsLayout = tabsGo.AddComponent<HorizontalLayoutGroup>();
			tabsLayout.spacing = 14f;
			tabsLayout.childAlignment = TextAnchor.MiddleCenter;
			tabsLayout.childControlWidth = false;
			tabsLayout.childControlHeight = false;
			tabsLayout.childForceExpandWidth = false;
			tabsLayout.childForceExpandHeight = false;
			var tabSize = new Vector2(240f, 67f);
			var gameplayTab = NeonUi.Button(tabsGo.transform, "GameplayTab", "Геймплей", NeonButton.Variant.Secondary, tabSize, null, NeonFont.Text, 20f);
			var graphicsTab = NeonUi.Button(tabsGo.transform, "GraphicsTab", "Графика", NeonButton.Variant.Secondary, tabSize, null, NeonFont.Text, 20f);
			var controlsTab = NeonUi.Button(tabsGo.transform, "ControlsTab", "Управление", NeonButton.Variant.Secondary, tabSize, null, NeonFont.Text, 20f);
			gameplayTab.SetVariant(NeonButton.Variant.Primary); // the default tab; SettingsMenu sets it at runtime

			// Gameplay view: auto-aim row + hint.
			var gameplay = SettingsView(page, "GameplayView", panelCenter, panelSize);
			var section = NeonUi.Label("AimSection", gameplay, Spaced("ПРИЦЕЛИВАНИЕ"), NeonFont.TextStrong, 16f,
				NeonPalette.Muted, HorizontalAlignment.Left);
			Height(section.gameObject, 30f);
			var autoAimRow = ToggleRow(gameplay, "AutoAimRow", "Автоприцел");
			var hint = NeonUi.Label("AutoAimHint", gameplay,
				"Оружие само наводится на ближайшего видимого врага. Движение мыши или стика прицела на секунду " +
				"возвращает ручное наведение. На телефонах включён по умолчанию.",
				NeonFont.TextRegular, 17f, NeonPalette.Muted, HorizontalAlignment.Left);
			hint.VerticalAlignment = VerticalAlignment.Top;
			Height(hint.gameObject, 64f);

			// Graphics view: nothing yet.
			var graphics = SettingsView(page, "GraphicsView", panelCenter, panelSize);
			graphics.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
			var empty = NeonUi.Label("Empty", graphics, "Настроек графики пока нет", NeonFont.Text, 22f, NeonPalette.Muted);
			Height(empty.gameObject, 40f);

			// Order: panel, views (gameplay, graphics, then the rest), tabs, back.
			gameplay.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
			graphics.SetSiblingIndex(gameplay.GetSiblingIndex() + 1);
			gameplay.gameObject.SetActive(true);
			graphics.gameObject.SetActive(false);
			view.gameObject.SetActive(false);

			var menu = page.GetComponent<Game.Settings.SettingsMenu>();
			if (menu == null)
				menu = page.gameObject.AddComponent<Game.Settings.SettingsMenu>();
			var so = new SerializedObject(menu);
			var tabs = so.FindProperty("_tabs");
			var entries = new (NeonButton button, GameObject view, Selectable first)[]
			{
				(gameplayTab, gameplay.gameObject, autoAimRow.Button),
				(graphicsTab, graphics.gameObject, null),
				(controlsTab, view.gameObject, null),
			};
			tabs.arraySize = entries.Length;
			for (int i = 0; i < entries.Length; i++)
			{
				var element = tabs.GetArrayElementAtIndex(i);
				element.FindPropertyRelative("Button").objectReferenceValue = entries[i].button;
				element.FindPropertyRelative("View").objectReferenceValue = entries[i].view;
				element.FindPropertyRelative("FirstSelectable").objectReferenceValue = entries[i].first;
			}
			so.FindProperty("_defaultTab").intValue = 0;
			so.FindProperty("_autoAimRow").objectReferenceValue = autoAimRow;
			so.ApplyModifiedPropertiesWithoutUndo();

			if (controller != null)
			{
				var controllerSo = new SerializedObject(controller);
				controllerSo.FindProperty("_settingsMenu").objectReferenceValue = menu;
				controllerSo.ApplyModifiedPropertiesWithoutUndo();
			}
		}

		// A tab's content area: the panel rect minus padding, children stacked top-down.
		private static Transform SettingsView(Transform page, string name, Vector2 center, Vector2 size)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(page, false);
			NeonUi.Place((RectTransform)go.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), center, size);
			var layout = go.AddComponent<VerticalLayoutGroup>();
			layout.padding = new RectOffset(48, 48, 40, 40);
			layout.spacing = 14f;
			layout.childAlignment = TextAnchor.UpperCenter;
			layout.childControlWidth = true;
			layout.childControlHeight = true;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;
			return go.transform;
		}

		// On/off option row: rounded neon button, name on the left, ВКЛ/ВЫКЛ on the right (SettingsToggleRow).
		private static Game.Settings.SettingsToggleRow ToggleRow(Transform parent, string name, string text)
		{
			var neon = NeonUi.Button(parent, name, text, NeonButton.Variant.Secondary, new Vector2(700f, 76f), null,
				NeonFont.Text, 22f);
			neon = NeonUi.Convert(neon.Button, NeonButton.Variant.Secondary, NeonFont.Text, 22f, pill: false, radius: 20f);
			if (neon.Label != null)
			{
				neon.Label.HorizontalAlignment = HorizontalAlignment.Left;
				neon.Label.rectTransform.offsetMin = new Vector2(32f, 0f);
				neon.Label.rectTransform.offsetMax = new Vector2(-200f, 0f);
			}
			var value = NeonUi.Label("Value", neon.transform, "ВЫКЛ", NeonFont.TextStrong, 20f, NeonPalette.Muted,
				HorizontalAlignment.Right);
			NeonUi.Place(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-32f, 0f),
				new Vector2(180f, 40f));

			var row = neon.gameObject.AddComponent<Game.Settings.SettingsToggleRow>();
			var so = new SerializedObject(row);
			so.FindProperty("_button").objectReferenceValue = neon.Button;
			so.FindProperty("_valueLabel").objectReferenceValue = value;
			so.FindProperty("_onColor").colorValue = NeonPalette.CyanLight;
			so.FindProperty("_offColor").colorValue = NeonPalette.Muted;
			so.ApplyModifiedPropertiesWithoutUndo();
			return row;
		}

		private static void StyleBackButton(Transform transform)
		{
			var button = transform != null ? transform.GetComponent<Button>() : null;
			if (button == null)
				return;
			var neon = NeonUi.Convert(button, NeonButton.Variant.Ghost, NeonFont.Text, 22f);
			if (neon.Label != null)
				neon.Label.Text = "Назад";
			((RectTransform)transform).sizeDelta = new Vector2(240f, 67f);
		}

		// Glass card behind <target> (and the optional extra rect), padded — a previous sibling of target.
		private static MPImage PanelBehind(Transform parent, RectTransform target, string name, float pad,
			RectTransform extra = null)
		{
			var old = parent.Find(name);
			if (old != null)
				Object.DestroyImmediate(old.gameObject);
			var min = new Vector2(float.MaxValue, float.MaxValue);
			var max = new Vector2(float.MinValue, float.MinValue);
			foreach (var r in new[] { target, extra })
			{
				if (r == null)
					continue;
				var corners = new Vector3[4];
				r.GetWorldCorners(corners);
				foreach (var c in corners)
				{
					Vector2 local = parent.InverseTransformPoint(c);
					min = Vector2.Min(min, local);
					max = Vector2.Max(max, local);
				}
			}
			var panel = NeonUi.Shape(name, parent, Color.white, 36f, NeonUi.StrokeWidth, NeonPalette.Stroke);
			panel.raycastTarget = false;
			var rect = panel.rectTransform;
			var parentRect = (RectTransform)parent;
			// Anchor at the parent's pivot so local coordinates map 1:1 to anchoredPosition.
			rect.anchorMin = rect.anchorMax = parentRect.pivot;
			rect.pivot = new Vector2(0.5f, 0.5f);
			rect.anchoredPosition = (min + max) * 0.5f;
			rect.sizeDelta = max - min + Vector2.one * (pad * 2f);
			int index = target.GetSiblingIndex();
			if (extra != null && extra.parent == target.parent)
				index = Mathf.Min(index, extra.GetSiblingIndex());
			rect.SetSiblingIndex(index); // behind both
			return panel;
		}

		private static void RestyleScroll(RectTransform scroll)
		{
			var background = scroll.GetComponent<Image>();
			if (background != null)
				background.color = new Color(0f, 0f, 0f, 0f); // still catches drags
			foreach (var bar in scroll.GetComponentsInChildren<Scrollbar>(true))
			{
				var track = bar.GetComponent<Image>();
				if (track != null)
					track.color = NeonPalette.WithAlpha(NeonPalette.Shade, 0.55f);
				if (bar.handleRect != null && bar.handleRect.TryGetComponent<Image>(out var handle))
					handle.color = NeonPalette.StrokeLight;
				var colors = bar.colors;
				colors.normalColor = Color.white;
				colors.highlightedColor = NeonPalette.CyanLight;
				colors.selectedColor = NeonPalette.CyanLight;
				colors.pressedColor = NeonPalette.Cyan;
				bar.colors = colors;
			}
		}

		private static void ClearBackground(Transform page)
		{
			var graphic = page.GetComponent<Graphic>();
			if (graphic == null)
				return;
			graphic.color = new Color(0f, 0f, 0f, 0f);
			graphic.raycastTarget = false;
			if (graphic is MPImage mp)
				mp.OutlineWidth = 0f;
		}

		// Leftover labels (anything not styled above) get the body font.
		private static void ApplyFontsEverywhere(Transform root)
		{
			var theme = NeonTheme.Current;
			if (theme == null)
				return;
			var neonStacks = new HashSet<UniTextFontStack>(Enum.GetValues(typeof(NeonFont)).Cast<NeonFont>().Select(theme.Get));
			foreach (var label in root.GetComponentsInChildren<UniText>(true))
			{
				if (label.FontStack != null && neonStacks.Contains(label.FontStack))
					continue;
				NeonTheme.Apply(label, NeonFont.Text);
				if (label.color == Color.white || label.color == Color.black)
					label.color = NeonPalette.Text;
			}
		}

		private static Camera SetupCamera(UnityEngine.SceneManagement.Scene scene)
		{
			var camera = FindRoot(scene, "Main Camera")?.GetComponent<Camera>();
			if (camera == null)
			{
				Debug.LogError($"{Log} MainMenu: no Main Camera.");
				return null;
			}
			camera.transform.SetPositionAndRotation(new Vector3(-4.5f, 8.2f, 13f), Quaternion.Euler(21f, 186f, 0f));
			camera.fieldOfView = 52f;
			camera.nearClipPlane = 0.3f;
			camera.farClipPlane = 260f;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = FogColor;
			camera.allowHDR = true;
			var data = camera.GetComponent<UniversalAdditionalCameraData>();
			if (data == null)
				data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
			data.renderPostProcessing = true;
			data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
			if (camera.GetComponent<FrostGlassFeed>() == null)
				camera.gameObject.AddComponent<FrostGlassFeed>();
			return camera;
		}

		private static void SetupLighting(UnityEngine.SceneManagement.Scene scene)
		{
			// Moonlight from the camera side, so the approaching faces catch it.
			var sun = FindRoot(scene, "Directional Light")?.GetComponent<Light>();
			if (sun != null)
			{
				sun.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
				sun.color = new Color(0.58f, 0.52f, 0.95f);
				sun.intensity = 0.55f;
				sun.shadows = LightShadows.Soft;
				sun.shadowStrength = 0.75f;
			}

			RenderSettings.skybox = null;
			RenderSettings.ambientMode = AmbientMode.Trilight;
			RenderSettings.ambientSkyColor = new Color(0.27f, 0.21f, 0.43f);
			RenderSettings.ambientEquatorColor = new Color(0.17f, 0.13f, 0.27f);
			RenderSettings.ambientGroundColor = new Color(0.07f, 0.06f, 0.11f);
			RenderSettings.ambientIntensity = 1f;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogDensity = 0.0125f;
			RenderSettings.fogColor = FogColor;

			// Post: bloom for the neon/lamps, vignette.
			var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
			if (profile == null)
			{
				profile = ScriptableObject.CreateInstance<VolumeProfile>();
				AssetDatabase.CreateAsset(profile, VolumeProfilePath);
			}
			if (!profile.TryGet<Bloom>(out var bloom))
				bloom = AddToProfile<Bloom>(profile);
			bloom.threshold.Override(0.85f);
			bloom.intensity.Override(1.1f);
			bloom.scatter.Override(0.72f);
			if (!profile.TryGet<Vignette>(out var vignette))
				vignette = AddToProfile<Vignette>(profile);
			vignette.intensity.Override(0.32f);
			vignette.color.Override(NeonPalette.Shade);
			if (!profile.TryGet<Tonemapping>(out var tonemap))
				tonemap = AddToProfile<Tonemapping>(profile);
			tonemap.mode.Override(TonemappingMode.Neutral);
			EditorUtility.SetDirty(profile);
			foreach (var component in profile.components)
				EditorUtility.SetDirty(component);
			AssetDatabase.SaveAssets();

			var volumeGo = FindRoot(scene, "MenuVolume") ?? new GameObject("MenuVolume");
			var volume = volumeGo.GetComponent<Volume>();
			if (volume == null)
				volume = volumeGo.AddComponent<Volume>();
			volume.isGlobal = true;
			volume.priority = 10f;
			volume.sharedProfile = profile;
		}

		// Volume components must be sub-assets of the profile, or they're lost on save.
		private static T AddToProfile<T>(VolumeProfile profile) where T : VolumeComponent
		{
			var component = profile.Add<T>(true);
			component.name = typeof(T).Name;
			component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
			AssetDatabase.AddObjectToAsset(component, profile);
			return component;
		}

		// ================================================================== 3b. backdrop

		// 6 segments with the nearest centred 25..75 m behind the camera: the leap-frogged segment lands well behind the
		// view (5 left a moment with no street under the bottom of the frame), the far end stays 200..250 m out.
		private const int SegmentCount = 6;
		private const float SegmentLength = 50f;

		private static void BuildBackdrop(UnityEngine.SceneManagement.Scene scene, Camera camera)
		{
			var old = FindRoot(scene, "MenuBackdrop");
			if (old != null)
				Object.DestroyImmediate(old);
			var root = new GameObject("MenuBackdrop");
			var backdrop = root.AddComponent<MenuBackdrop>();
			var random = new System.Random(20261201);

			var level = PrefabUtility.LoadPrefabContents(Level01Path);
			var segments = new List<Transform>();
			float groundY = -0.5f;
			try
			{
				var sectors = level.GetComponentsInChildren<FloorSector>(true).Select(s => s.transform)
					.OrderBy(s => s.position.z).ToList();
				if (sectors.Count == 0)
					throw new InvalidOperationException($"{Log} No FloorSector in {Level01Path}.");
				groundY = sectors[0].position.y - 0.5f;
				for (int i = 0; i < SegmentCount; i++)
				{
					var sector = sectors[i % sectors.Count];
					var segment = new GameObject($"Segment_{i}").transform;
					segment.SetParent(root.transform, false);
					segment.localPosition = new Vector3(sector.position.x, sector.position.y, (1 - i) * SegmentLength);
					foreach (var groupName in new[] { "Suburb", "Vehicles" })
					{
						var group = sector.Find(groupName);
						if (group != null)
							CopyTree(group, segment);
					}
					RemoveRoadVehicles(segment);
					segments.Add(segment);
				}
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(level);
			}

			float baseX = segments[0].localPosition.x;
			foreach (var segment in segments)
			{
				PlaceLamps(segment);
				PlaceWarmupProps(segment, random, backdrop);
			}
			PlaceLawnExtras(segments, random, backdrop);
			PlaceWallTicks(segments, camera, backdrop);
			var walkerSpeeds = new List<float>();
			var walkers = PlaceSkinnedWalkers(root.transform, walkerSpeeds);
			StripGameplay(root);

			var so = new SerializedObject(backdrop);
			var segs = so.FindProperty("_segments");
			segs.arraySize = segments.Count;
			for (int i = 0; i < segments.Count; i++)
				segs.GetArrayElementAtIndex(i).objectReferenceValue = segments[i];
			so.FindProperty("_segmentLength").floatValue = SegmentLength;
			so.FindProperty("_recycleZ").floatValue = -(SegmentCount - 1.5f) * SegmentLength;
			so.FindProperty("_scrollSpeed").floatValue = 1.2f;
			so.FindProperty("_groundY").floatValue = groundY;
			// Lanes over the road and both sidewalks only: the lawns hold the breakables, posers and the hazmat site.
			so.FindProperty("_laneX").vector2Value = new Vector2(baseX - 15f, baseX + 7f);
			so.FindProperty("_crowdZ").vector2Value = new Vector2(-135f, 7f);
			so.FindProperty("_camera").objectReferenceValue = camera;
			var skinned = so.FindProperty("_skinnedWalkers");
			skinned.arraySize = walkers.Count;
			for (int i = 0; i < walkers.Count; i++)
				skinned.GetArrayElementAtIndex(i).objectReferenceValue = walkers[i];
			var skinnedSpeeds = so.FindProperty("_skinnedSpeeds");
			skinnedSpeeds.arraySize = walkerSpeeds.Count;
			for (int i = 0; i < walkerSpeeds.Count; i++)
				skinnedSpeeds.GetArrayElementAtIndex(i).floatValue = walkerSpeeds[i];
			FillCrowdKinds(so.FindProperty("_kinds"));
			so.ApplyModifiedPropertiesWithoutUndo();
			Debug.Log($"{Log} Backdrop: {segments.Count} segments, {walkers.Count} skinned walkers.");
		}

		// Vans and kerbside cars stand on the road (x > −11 in sector space) and block the menu's view down the street:
		// keep only the cars parked on the driveways.
		private const float RoadEdgeX = -15f;

		private static void RemoveRoadVehicles(Transform segment)
		{
			var vehicles = segment.Find("Vehicles");
			if (vehicles == null)
				return;
			for (int i = vehicles.childCount - 1; i >= 0; i--)
			{
				var vehicle = vehicles.GetChild(i);
				if (vehicles.localPosition.x + vehicle.localPosition.x > RoadEdgeX)
					Object.DestroyImmediate(vehicle.gameObject);
			}
		}

		// Copies a dressing group, keeping prefab links (prefab instance → new instance of the same source).
		private static void CopyTree(Transform source, Transform parent)
		{
			if (PrefabUtility.IsOutermostPrefabInstanceRoot(source.gameObject))
			{
				var asset = PrefabUtility.GetCorrespondingObjectFromSource(source.gameObject);
				if (asset != null)
				{
					var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
					instance.name = source.name;
					instance.transform.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
					instance.transform.localScale = source.localScale;
					instance.SetActive(source.gameObject.activeSelf);
					return;
				}
			}
			if (source.GetComponents<Component>().Length > 1)
			{
				// Plain object with its own components (baked mesh etc.): copy as is.
				var copy = Object.Instantiate(source.gameObject, parent);
				copy.name = source.name;
				copy.transform.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
				copy.transform.localScale = source.localScale;
				return;
			}
			var group = new GameObject(source.name).transform;
			group.SetParent(parent, false);
			group.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
			group.localScale = source.localScale;
			for (int i = 0; i < source.childCount; i++)
				CopyTree(source.GetChild(i), group);
		}

		// Street lamps on both sidewalks, staggered every 25 m: cyan on the far side, pink on the camera side.
		// Segment = a Level_01 FloorSector or a copy of its dressing (same local layout); also used by the night
		// Infinite Scroll builder. Returns the "Lamps" group (null when the lamp prefab is missing).
		internal static Transform PlaceLamps(Transform segment)
		{
			var lamp = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampPath);
			if (lamp == null)
			{
				Debug.LogWarning($"{Log} {StreetLampPath} missing (Build Suburb Levels) — no lamps.");
				return null;
			}
			var group = new GameObject("Lamps").transform;
			group.SetParent(segment, false);
			void Put(float x, float z, float yaw, Color color)
			{
				var instance = (GameObject)PrefabUtility.InstantiatePrefab(lamp, group);
				instance.transform.SetLocalPositionAndRotation(new Vector3(x, -0.5f, z), Quaternion.Euler(0f, yaw, 0f));
				var lightGo = new GameObject("Light");
				lightGo.transform.SetParent(instance.transform, false);
				lightGo.transform.localPosition = new Vector3(0f, SuburbLevelsBuilder.LampHeadY - 0.3f, SuburbLevelsBuilder.LampHeadZ);
				var light = lightGo.AddComponent<Light>();
				light.type = LightType.Point;
				light.range = 15f;
				light.intensity = 4.5f;
				light.color = color;
				light.shadows = LightShadows.None;
			}
			// On the grass strips between the sidewalks and the road, arm over the road, staggered every 25 m per side,
			// slid along the strip off the ranch driveways (the only thing crossing the strips).
			var driveways = RanchDriveways(segment);
			float Clear(float z)
			{
				foreach (float d in new[] { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 8f, -8f })
					if (driveways.All(g => Mathf.Abs(z + d - g) > DrivewayHalfWidth + 0.6f))
						return z + d;
				return z;
			}
			Put(WestStripX, Clear(-12.5f), 90f, LampCyan);
			Put(WestStripX, Clear(12.5f), 90f, LampCyan);
			Put(EastStripX, Clear(0f), -90f, LampPink);
			Put(EastStripX, Clear(-24.5f), -90f, LampPink);
			return group;
		}

		// Street layout (SuburbBuilder, sector space): sidewalks −14…−12.5 / 4.5…6, road −11…3, grass strips between.
		private const float WestStripX = -11.75f, EastStripX = 3.75f;
		private const float RanchGarageX = -6.9f;    // House_Ranch local X of the garage door (SuburbBuilder.BuildRanch)
		private const float DrivewayHalfWidth = 1.6f;

		// Segment-local Z of every ranch driveway (houses on both sides; the east row is mirrored, same local offset).
		private static List<float> RanchDriveways(Transform segment)
		{
			var result = new List<float>();
			foreach (var t in segment.GetComponentsInChildren<Transform>(true))
				if (t.name.StartsWith("House_Ranch"))
					result.Add(segment.InverseTransformPoint(t.TransformPoint(new Vector3(RanchGarageX, 0f, 0f))).z);
			return result;
		}

		// Prefabs levels load anyway, placed as street dressing so they're loaded and their shaders warmed up here:
		// breakables on the lawns, dropped guns and loot on the street, blood stains on the road.
		private static void PlaceWarmupProps(Transform segment, System.Random random, MenuBackdrop backdrop)
		{
			var props = new GameObject("Props").transform;
			props.SetParent(segment, false);
			var blocked = new List<Rect>();
			var vehicles = segment.Find("Vehicles");
			if (vehicles != null)
				foreach (var renderer in vehicles.GetComponentsInChildren<Renderer>())
				{
					var b = renderer.bounds;
					var min = b.min - segment.position;
					blocked.Add(new Rect(min.x - 1f, min.z - 1f, b.size.x + 2f, b.size.z + 2f));
				}

			bool TryPoint(Vector2 xRange, out Vector3 point)
			{
				for (int attempt = 0; attempt < 20; attempt++)
				{
					float x = Mathf.Lerp(xRange.x, xRange.y, (float)random.NextDouble());
					float z = Mathf.Lerp(-23f, 23f, (float)random.NextDouble());
					if (blocked.Any(r => r.Contains(new Vector2(x, z))))
						continue;
					blocked.Add(new Rect(x - 1.5f, z - 1.5f, 3f, 3f));
					point = new Vector3(x, -0.5f, z);
					return true;
				}
				point = default;
				return false;
			}
			Vector2 westLawn = new(-24f, -15.5f), eastLawn = new(7.5f, 22f), road = new(-10f, 2f), walks = new(-14f, 6f);

			var breakables = Assets<BreakableConfig>().Where(c => c.Prefab != null &&
				c.Prefab.name.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) < 0).ToList();
			for (int i = 0; i < 3 && breakables.Count > 0; i++)
				if (TryPoint(i % 2 == 0 ? westLawn : eastLawn, out var p))
					Spawn(breakables[random.Next(breakables.Count)].Prefab.gameObject, props, p, random.Next(360));

			var guns = Assets<GunConfig>().Where(g => g.Model != null).Select(g => g.Model.gameObject).Distinct().ToList();
			for (int i = 0; i < 2 && guns.Count > 0; i++)
				if (TryPoint(walks, out var p))
				{
					var gun = Spawn(guns[random.Next(guns.Count)], props, p + Vector3.up * 0.06f, random.Next(360));
					gun.transform.localRotation *= Quaternion.Euler(0f, 0f, 90f); // lying on its side
				}

			var main = Assets<MainHolder>().FirstOrDefault();
			var ammo = Assets<AmmoConfig>().Where(a => a.LootIcon != null).ToList();
			var lootItems = new List<(Loot, LootType)>();
			if (main != null && main.LootPrefab != null && ammo.Count > 0)
				for (int i = 0; i < 2; i++)
					if (TryPoint(road, out var p))
					{
						var loot = Spawn(main.LootPrefab.gameObject, props, p, 0f).GetComponent<Loot>();
						var image = new SerializedObject(loot).FindProperty("_image").objectReferenceValue as Image;
						if (image != null)
						{
							image.sprite = ammo[random.Next(ammo.Count)].LootIcon;
							PrefabUtility.RecordPrefabInstancePropertyModifications(image);
						}
						lootItems.Add((loot, LootType.Ammo));
					}

			var decals = new List<Decal>();
			var decalHolder = main != null ? main.DecalsConfigHolder : null;
			// Blood on the asphalt: a dozen stains per segment, some in small clusters (a drag trail / a fight spot).
			if (decalHolder != null && decalHolder.Prefab != null)
				for (int i = 0; i < BloodPerSegment; i++)
				{
					bool cluster = i > 0 && random.NextDouble() < 0.4;
					var last = decals.Count > 0 ? decals[decals.Count - 1].transform.localPosition : Vector3.zero;
					float x = cluster ? Mathf.Clamp(last.x + Mathf.Lerp(-1.6f, 1.6f, (float)random.NextDouble()), road.x, road.y)
						: Mathf.Lerp(road.x, road.y, (float)random.NextDouble());
					float z = cluster ? Mathf.Clamp(last.z + Mathf.Lerp(-2.2f, 2.2f, (float)random.NextDouble()), -24.5f, 24.5f)
						: Mathf.Lerp(-24.5f, 24.5f, (float)random.NextDouble());
					var decal = Spawn(decalHolder.Prefab.gameObject, props, new Vector3(x, -0.5f + DecalLift, z), 0f).GetComponent<Decal>();
					if (decal != null)
						decals.Add(decal);
				}

			var so = new SerializedObject(backdrop);
			AppendLoot(so.FindProperty("_loot"), lootItems);
			Append(so.FindProperty("_decals"), decals.Cast<Object>());
			so.FindProperty("_decalsHolder").objectReferenceValue = decalHolder;
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// Lawn set dressing in a few segments: Fatmen standing around (idle or victory, picked at start; random facing), a hazmat truck parked on
		// the west lawn and toxic waste bags by the houses (the Backyards biohazard kit; its stench zone is stripped).
		private static void PlaceLawnExtras(List<Transform> segments, System.Random random, MenuBackdrop backdrop)
		{
			Vector2 westLawn = new(-23.5f, -16f), eastLawn = new(8f, 21.5f), westHouses = new(-23.5f, -21.5f), eastHouses = new(19.5f, 21.5f);
			var posers = new List<Object>();
			var fatman = Assets<MobConfig>().FirstOrDefault(c => c.Id == "Fatman" && c.Prefab != null);
			if (fatman != null)
				foreach (var (index, lawn) in new[] { (1, eastLawn), (3, westLawn), (4, eastLawn) })
				{
					if (index >= segments.Count || !FreeSpot(segments[index], lawn, new Vector2(2.4f, 2.4f), random, out var p))
						continue;
					var mob = Spawn(fatman.Prefab.gameObject, Props(segments[index]), p, random.Next(360));
					mob.name = "Fatman_Victory";
					// The prefab root holds an empty Animator too: register the model's (MenuBackdrop re-checks anyway).
					var animator = mob.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
					if (animator != null)
						posers.Add(animator);
				}

			var truck = AssetDatabase.LoadAssetAtPath<GameObject>(HazmatTruckPath);
			var bags = AssetDatabase.LoadAssetAtPath<GameObject>(HazmatBagsPath);
			if (truck == null || bags == null)
				Debug.LogWarning($"{Log} {HazmatTruckPath} / {HazmatBagsPath} missing (Build Suburb Levels) — no hazmat site.");
			if (truck != null && segments.Count > 2 && FreeSpot(segments[2], new Vector2(-20f, -19.5f), new Vector2(3.4f, 8.5f), random, out var truckAt))
				Spawn(truck, Props(segments[2]), truckAt, random.Next(2) * 180f).name = "Truck_Hazmat";
			if (bags != null)
				foreach (var (index, side) in new[] { (2, westHouses), (2, westHouses), (0, eastHouses), (4, westHouses) })
					if (index < segments.Count && FreeSpot(segments[index], side, new Vector2(2.6f, 2.6f), random, out var p))
						Spawn(bags, Props(segments[index]), p, random.Next(360)).name = "HazmatBags";

			var so = new SerializedObject(backdrop);
			Append(so.FindProperty("_posers"), posers);
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static Transform Props(Transform segment)
		{
			var props = segment.Find("Props");
			if (props == null)
			{
				props = new GameObject("Props").transform;
				props.SetParent(segment, false);
			}
			return props;
		}

		// A free point (segment-local, on the ground) in an X band, clear of everything already standing in the segment.
		private static bool FreeSpot(Transform segment, Vector2 xRange, Vector2 size, System.Random random, out Vector3 point)
		{
			var taken = new List<Rect>();
			foreach (var groupName in new[] { "Vehicles", "Props" })
			{
				var group = segment.Find(groupName);
				if (group == null)
					continue;
				foreach (var renderer in group.GetComponentsInChildren<Renderer>())
				{
					var b = renderer.bounds;
					if (b.size.y < 0.3f)
						continue;
					var min = b.min - segment.position;
					taken.Add(new Rect(min.x, min.z, b.size.x, b.size.z));
				}
			}
			for (int attempt = 0; attempt < 40; attempt++)
			{
				float x = Mathf.Lerp(xRange.x, xRange.y, (float)random.NextDouble());
				float z = Mathf.Lerp(-22f, 22f, (float)random.NextDouble());
				var rect = new Rect(x - size.x * 0.5f, z - size.y * 0.5f, size.x, size.y);
				if (taken.Any(r => r.Overlaps(rect)))
					continue;
				point = new Vector3(x, -0.5f, z);
				return true;
			}
			point = default;
			return false;
		}

		private const int BloodPerSegment = 12;

		// Decal projectors (URP DecalProjector, prefab tilted to look down) project from their origin DOWN through their
		// box (depth 2 m × scale). At floor level (−0.5) the box started under the road/sidewalk layers (3–9 cm above the
		// floor) and missed them — lifted like gameplay decals, which spawn at the mob/bullet height.
		private const float DecalLift = 0.5f;

		private static GameObject Spawn(GameObject prefab, Transform parent, Vector3 localPosition, float yaw)
		{
			var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			instance.transform.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(0f, yaw, 0f) * instance.transform.localRotation);
			return instance;
		}

		// Mobs without a VAT library walk in the crowd as real skinned instances (Animator, helmet, gun).
		private static List<Transform> PlaceSkinnedWalkers(Transform root, List<float> speeds)
		{
			var result = new List<Transform>();
			// Only mobs without a VAT library (the rest run in the VAT crowd, FillCrowdKinds).
			var counts = new Dictionary<string, int>
			{
				{ "GunnerMob", 2 }, { "ToxicHelmet", 3 }, { "Grenadier", 1 }, { "FastToxic", 2 }, { "Toxic", 2 },
			};
			foreach (var config in Assets<MobConfig>())
			{
				if (config.Prefab == null || config.CrowdLibrary != null || !counts.TryGetValue(config.Id, out int count))
					continue;
				for (int i = 0; i < count; i++)
				{
					var instance = (GameObject)PrefabUtility.InstantiatePrefab(config.Prefab.gameObject, root);
					instance.name = $"{config.Id}_{i}";
					instance.transform.localPosition = new Vector3(0f, -0.5f, -60f - i * 5f);
					if (config is RangedMobConfig ranged && ranged.WeaponOverride != null)
					{
						var current = instance.GetComponentInChildren<WeaponModel>(true);
						if (current != null)
						{
							var gun = (GameObject)PrefabUtility.InstantiatePrefab(ranged.WeaponOverride.gameObject, current.transform.parent);
							gun.transform.SetLocalPositionAndRotation(current.transform.localPosition, current.transform.localRotation);
							gun.transform.localScale = current.transform.localScale;
							current.gameObject.SetActive(false);
						}
					}
					// The left-hand IK read the gun from Mob (stripped below): point it at the active gun directly.
					var ik = instance.GetComponentInChildren<WeaponHandIK>(true);
					var held = instance.GetComponentsInChildren<WeaponModel>(false).FirstOrDefault();
					if (ik != null)
					{
						var ikSo = new SerializedObject(ik);
						ikSo.FindProperty("_weapon").objectReferenceValue = held;
						ikSo.ApplyModifiedPropertiesWithoutUndo();
					}
					if (config.Headwear != null)
						Headwear.AttachTo(instance.transform, config.Headwear);
					// Menu only: no toxic fog around the toxic zombies (their prefabs carry a particle cloud).
					foreach (var particles in instance.GetComponentsInChildren<ParticleSystem>(true))
						particles.gameObject.SetActive(false);
					result.Add(instance.transform);
					speeds.Add(config.Speed);
				}
			}
			// Walkers stay direct children of the backdrop root: MenuBackdrop moves them in its local space.
			return result;
		}

		private static void FillCrowdKinds(SerializedProperty kinds)
		{
			var weights = new Dictionary<string, float>
			{
				{ "Slow", 6f }, { "SlowStrong", 1.2f }, { "Fast", 1.4f }, { "Fatman", 1f }, { "FatmanStrong", 0.6f }, { "CheerZombie", 0.5f },
				// 5k-tri VAT models (helmet baked into ToxicHelmet's library); were skinned walkers before.
				{ "Toxic", 0.8f }, { "FastToxic", 0.6f }, { "ToxicHelmet", 0.6f }, { "Grenadier", 0.4f },
			};
			var list = new List<MobConfig>();
			foreach (var config in Assets<MobConfig>())
				if (config.CrowdLibrary != null && weights.ContainsKey(config.Id))
					list.Add(config);
			kinds.arraySize = list.Count;
			for (int i = 0; i < list.Count; i++)
			{
				var config = list[i];
				var kind = kinds.GetArrayElementAtIndex(i);
				kind.FindPropertyRelative("Library").objectReferenceValue = config.CrowdLibrary;
				kind.FindPropertyRelative("Tint").colorValue = config.Tint;
				// Gameplay sets the mob root to MobConfig.Scale (MobSpawnSystem): same size here.
				kind.FindPropertyRelative("Scale").vector3Value = Vector3.one * config.Scale;
				kind.FindPropertyRelative("Weight").floatValue = weights[config.Id];
				// Like gameplay: every mob runs its run clip at its config speed (a little spread so the crowd isn't in step).
				kind.FindPropertyRelative("Run").boolValue = true;
				kind.FindPropertyRelative("Width").floatValue = config.Id.StartsWith("Fatman") ? 1.9f : 1.25f;
				kind.FindPropertyRelative("Speed").vector2Value = new Vector2(config.Speed * 0.9f, config.Speed * 1.05f);
			}
		}

		// The backdrop is scenery: no colliders, navmesh bits or gameplay scripts — only what draws.
		private static readonly HashSet<string> KeepScripts = new()
		{
			nameof(MenuBackdrop), nameof(Loot), nameof(LootAura), nameof(Decal), nameof(WeaponModel), "MobWeapon",
			"WeaponHandIK", nameof(Headwear),
		};

		private static void StripGameplay(GameObject root)
		{
			// Health bars above mobs: hide the whole object.
			foreach (var bar in root.GetComponentsInChildren<MeshHealthBar>(true))
				bar.gameObject.SetActive(false);

			int removed = 0;
			for (int pass = 0; pass < 3; pass++)
			{
				foreach (var component in root.GetComponentsInChildren<Component>(true).Reverse())
				{
					if (component == null || component is Transform)
						continue;
					bool strip = component is Collider || component is Rigidbody ||
					             component is UnityEngine.AI.NavMeshAgent || component is UnityEngine.AI.NavMeshObstacle ||
					             (component is MonoBehaviour mb && !(mb is Graphic) && !(mb is UIBehaviour) &&
					              !KeepScripts.Contains(mb.GetType().Name) && !IsRenderingComponent(mb));
					if (!strip)
						continue;
					if (!CanRemove(component))
						continue;
					Object.DestroyImmediate(component, true);
					removed++;
				}
			}
			Debug.Log($"{Log} Backdrop: {removed} gameplay components stripped.");
		}

		private static bool IsRenderingComponent(MonoBehaviour mb)
		{
			string ns = mb.GetType().Namespace ?? string.Empty;
			return ns.StartsWith("UnityEngine.Rendering") || ns.StartsWith("Coffee") || mb is UniversalAdditionalLightData;
		}

		// A component another one [RequireComponent]s can't go first.
		private static bool CanRemove(Component component)
		{
			var type = component.GetType();
			foreach (var other in component.GetComponents<Component>())
			{
				if (other == null || other == component)
					continue;
				foreach (RequireComponent require in Attribute.GetCustomAttributes(other.GetType(), typeof(RequireComponent), true))
					if (Requires(require.m_Type0, type) || Requires(require.m_Type1, type) || Requires(require.m_Type2, type))
						return false;
			}
			return true;
		}

		private static bool Requires(Type required, Type type) => required != null && required.IsAssignableFrom(type);

		// ================================================================== 4. HUD

		[MenuItem(Menu + "4. Restyle HUD (SampleScene)", priority = 23)]
		public static void RestyleHud()
		{
			if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			var scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
			var canvas = FindRoot(scene, "Canvas");
			if (canvas == null)
			{
				Debug.LogError($"{Log} SampleScene: no Canvas.");
				return;
			}
			int panels = 0, labels = 0;
			foreach (var name in new[] { "WeaponPanel", "GrenadePanel", "HealthPanel", "DifficultyTimerView" })
			{
				var panel = FindDeep(canvas.transform, name)?.GetComponent<MPImage>();
				if (panel == null)
					continue;
				float height = panel.rectTransform.rect.height;
				NeonUi.StylePanel(panel, Mathf.Min(height * 0.5f, 30f), 0.85f);
				panels++;
				foreach (var label in panel.GetComponentsInChildren<UniText>(true))
				{
					StyleHudLabel(label);
					labels++;
				}
			}
			// Weapon/grenade icons are white sprites tinted black (made for the old light panels): light them up.
			int icons = 0;
			foreach (var name in new[] { "WeaponPanel", "GrenadePanel" })
			{
				var panel = canvas.transform.Find(name);
				if (panel == null)
					continue;
				foreach (var image in panel.GetComponentsInChildren<Image>(true))
				{
					if (image is MPImage || image.sprite == null || image.GetComponentInParent<NeonButton>(true) != null)
						continue;
					Color.RGBToHSV(image.color, out _, out _, out float value);
					if (value > 0.35f)
						continue;
					image.color = NeonPalette.WithAlpha(NeonPalette.Text, image.color.a);
					EditorUtility.SetDirty(image);
					icons++;
				}
			}
			var kills = FindDeep(canvas.transform, "KillsPanel")?.GetComponent<MPImage>();
			if (kills != null)
				NeonUi.StylePanel(kills, Mathf.Min(kills.rectTransform.rect.height * 0.5f, 22f), 0.85f);

			// Bonus/health bars: dark track, neon fill (HP pink, shield cyan, speed violet, rage amber).
			foreach (var bar in canvas.GetComponentsInChildren<ValueBar>(true))
			{
				if (bar.GetComponentInParent<HudTopLeft>(true) != null)
					continue; // laid out and coloured by 5. HUD Layout (HudLayoutBuilder)
				var track = bar.GetComponent<Image>();
				if (track != null)
					track.color = NeonPalette.WithAlpha(NeonPalette.Shade, 0.85f);
				Color fill = bar.name.StartsWith("Heart") ? NeonPalette.Pink
					: bar.name.StartsWith("Shield") ? NeonPalette.Cyan
					: bar.name.StartsWith("Speed") ? Violet
					: NeonPalette.Ammo;
				var gradient = new Gradient();
				gradient.SetKeys(
					new[] { new GradientColorKey(Color.Lerp(fill, NeonPalette.Background, 0.35f), 0f), new GradientColorKey(fill, 0.5f), new GradientColorKey(fill, 1f) },
					new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
				var so = new SerializedObject(bar);
				so.FindProperty("_gradient").gradientValue = gradient;
				so.ApplyModifiedPropertiesWithoutUndo();
			}

			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			Debug.Log($"{Log} HUD restyled: {panels} panels, {labels} labels, {icons} icons.");
		}

		private static void StyleHudLabel(UniText label)
		{
			string n = label.name;
			if (n.Contains("Ammo") || n.Contains("Timer"))
			{
				NeonUi.StyleLabel(label, NeonFont.Numbers, 0f, n.Contains("Ammo") ? NeonPalette.Ammo : NeonPalette.Text, label.HorizontalAlignment);
				// Unbounded is wide: one line, shrink to fit the panel instead of wrapping.
				label.WordWrap = false;
				label.MaxFontSize = Mathf.Max(label.FontSize, label.MaxFontSize > 0f ? Mathf.Min(label.MaxFontSize, 40f) : 40f);
				label.MinFontSize = 12f;
				label.AutoSize = true;
			}
			else if (n.Contains("Level") || n.Contains("WeaponName"))
				NeonUi.StyleLabel(label, NeonFont.TextStrong, 0f, NeonPalette.Muted, label.HorizontalAlignment);
			else
				NeonUi.StyleLabel(label, NeonFont.Text, 0f, NeonPalette.Text, label.HorizontalAlignment);
		}

		// ================================================================== helpers

		/// <summary>Depth-first search by name (HUD panels may sit inside the HudTopLeft column).</summary>
		private static Transform FindDeep(Transform root, string name)
		{
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
				if (t.name == name)
					return t;
			return null;
		}

		private static GameObject FindRoot(UnityEngine.SceneManagement.Scene scene, string name) =>
			scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);

		private static void Height(GameObject go, float height)
		{
			if (!go.TryGetComponent<LayoutElement>(out var element))
				element = go.AddComponent<LayoutElement>();
			element.minHeight = element.preferredHeight = height;
			element.flexibleHeight = 0f;
		}

		// Letter-spaced caps (UniText has no tracking): thin gaps between letters, wider between words.
		private static string Spaced(string text) =>
			string.Join("   ", text.Split(' ').Select(word => string.Join(" ", word.ToCharArray())));

		private static IEnumerable<T> Assets<T>() where T : Object =>
			AssetDatabase.FindAssets("t:" + typeof(T).Name)
				.Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
				.Where(asset => asset != null);

		private static void Append(SerializedProperty array, IEnumerable<Object> items)
		{
			foreach (var item in items)
			{
				array.arraySize++;
				array.GetArrayElementAtIndex(array.arraySize - 1).objectReferenceValue = item;
			}
		}

		private static void AppendLoot(SerializedProperty array, List<(Loot loot, LootType type)> items)
		{
			foreach (var (loot, type) in items)
			{
				array.arraySize++;
				var element = array.GetArrayElementAtIndex(array.arraySize - 1);
				element.FindPropertyRelative("Loot").objectReferenceValue = loot;
				element.FindPropertyRelative("Type").enumValueIndex = (int)type;
			}
		}
	}
}
