using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Cutscene 1 "The call" — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Звонок» →
	/// Assets/Scenes/Cutscene_Call.unity. Two sets: the trailer park at night (CallCutsceneBuilder.Park.cs) and, 300 m away,
	/// the room in Ray's trailer (CallCutsceneBuilder.Room.cs); the phone, Bob and the departure: CallCutsceneBuilder.Night.cs. The room looks along +Z at the television; Ray sits at its
	/// origin. Safe to re-run, but it makes the scene anew: hand-made changes in it are lost. Pictures and sounds:
	/// ArtSource/make_cutscene_media.py. Docs/CutsceneFeature.md.
	/// </summary>
	public static partial class CallCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_Call.unity";
		private const string Log = "[CallCutscene]";
		private const string Textures = "Assets/Textures/Cutscene/", Sounds = "Assets/_Sounds/Cutscene/", Materials = "Assets/_Materials/Cutscene";
		private const string MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_Call.asset", ProfilePath = "Assets/Settings/CutsceneProfile.asset",
			PipelinePath = "Assets/Settings/Cutscene_RPAsset.asset";

		private static SoftMesh _soft;
		private static Transform _room;

		[MenuItem("Tools/Crowds/Cutscenes/Build «Звонок»")]
		public static void Build()
		{
			if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			CutsceneCharacters.Build();
			EnsureFolder(Materials);
			ImportMedia();
			_soft = SoftMesh.Begin(MeshPath);
			_actors.Clear();
			_movers.Clear();
			_lines.Clear();
			_noises.Clear();
			var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

			var outside = new GameObject("Outside").transform;
			var window = BuildPark(outside);
			_room = new GameObject("Room").transform;
			_room.position = new Vector3(300f, 0f, 0f);
			BuildWalls();
			BuildFurniture();
			BuildClutter();
			BuildCall(BuildRay());
			Script();
			var tv = BuildTv(window.windows, window.light);
			BuildPlayer(outside, tv);

			OrderSurfaces.FitMeshes(scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(scene, ScenePath);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built: {ScenePath}");
		}

		// ================================================================== media, materials

		private static void ImportMedia()
		{
			foreach (var file in Directory.GetFiles(Textures, "*.jpg"))
			{
				var importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
				var wrap = Path.GetFileName(file).StartsWith("tv_") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
				if (importer.wrapMode == wrap && importer.maxTextureSize == 1024)
					continue;
				importer.wrapMode = wrap;
				importer.maxTextureSize = 1024;
				importer.npotScale = TextureImporterNPOTScale.None;
				importer.SaveAndReimport();
			}
		}

		private static Texture2D Picture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + name + ".jpg");
		private static AudioClip Sound(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + name + ".ogg");

		private static Material Lit(string name, Color color, float smoothness, float metallic = 0f, string texture = null, float perMetre = 1f, float perMetreY = 0f)
		{
			var m = Own(name, "Universal Render Pipeline/Lit");
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Smoothness", smoothness);
			m.SetFloat("_Metallic", metallic);
			m.SetTexture("_BaseMap", texture == null ? null : Picture(texture));
			m.SetTextureScale("_BaseMap", new Vector2(perMetre, perMetreY > 0f ? perMetreY : perMetre));
			m.SetFloat("_EnvironmentReflections", 0f);
			m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			EditorUtility.SetDirty(m);
			return OrderSurfaces.Dress(m);
		}

		private static Material Led(string name, Color color)
		{
			var m = Own(name, "Universal Render Pipeline/Unlit");
			m.shader = Shader.Find("Universal Render Pipeline/Unlit");
			m.SetColor("_BaseColor", color);
			EditorUtility.SetDirty(m);
			return m;
		}

		internal static Material Own(string name, string shader)
		{
			string path = $"{Materials}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find(shader));
				AssetDatabase.CreateAsset(m, path);
			}
			return m;
		}

		// ================================================================== helpers

		private static Vector3 P(float x, float y, float z) => new(x, y, z);

		private static GameObject Soft(string name, Transform parent, Material m, Vector3 position, Vector3 size, float radius, Vector3 euler = default) =>
			Put(name, parent, m, _soft.RoundedBox(size, radius), position, euler);

		private static GameObject Put(string name, Transform parent, Material m, Mesh mesh, Vector3 position, Vector3 euler = default)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(euler));
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = m;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			return go;
		}

		private static void Rod(string name, Transform parent, Material m, Vector3 a, Vector3 b, float thickness) =>
			Primitive(PrimitiveType.Cylinder, name, parent, m, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a),
				new Vector3(thickness, (b - a).magnitude, thickness));

		private static GameObject Disc(string name, Transform parent, Material m, Vector3 position, float diameter, float height) =>
			Primitive(PrimitiveType.Cylinder, name, parent, m, position, Quaternion.identity, new Vector3(diameter, height, diameter));

		private static GameObject Plate(string name, Transform parent, Material m, Vector3 position, Vector3 euler, float w, float h)
		{
			var go = Primitive(PrimitiveType.Quad, name, parent, m, position, Quaternion.Euler(euler), new Vector3(w, h, 1f));
			go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			return go;
		}

		internal static Light Lamp(string name, Transform parent, LightType type, Vector3 position, Color color, float intensity, float range, bool shadows = false)
		{
			var light = new GameObject(name).AddComponent<Light>();
			light.transform.SetParent(parent, false);
			light.transform.localPosition = position;
			light.type = type;
			light.color = color;
			light.intensity = intensity;
			light.range = range;
			light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
			if (shadows)
			{
				light.shadowNearPlane = 0.1f;
				light.shadowBias = 0.25f;
				light.shadowNormalBias = 0.25f;
				var data = new SerializedObject(light.gameObject.AddComponent<UniversalAdditionalLightData>());
				data.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
				data.FindProperty("m_UsePipelineSettings").boolValue = false; // own bias: small things on a table cast shadows too
				data.ApplyModifiedPropertiesWithoutUndo();
			}
			return light;
		}

		internal static void Fill<T>(SerializedProperty array, IReadOnlyList<T> items) where T : Object
		{
			array.arraySize = items.Count;
			for (int i = 0; i < items.Count; i++)
				array.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
		}

		// ================================================================== camera, director

		private static void BuildPlayer(Transform outside, CutsceneTv tv)
		{
			var moon = new GameObject("Moon").AddComponent<Light>();
			moon.type = LightType.Directional;
			moon.transform.rotation = Quaternion.Euler(34f, -62f, 0f);
			moon.color = new Color(0.5f, 0.58f, 0.95f);
			moon.intensity = 0.4f;
			moon.shadows = LightShadows.Soft;

			RenderSettings.skybox = Own("Park_NightSky", "Crowds/Night Sky");
			RenderSettings.sun = moon;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = new Color(0.075f, 0.07f, 0.15f);
			RenderSettings.fogDensity = 0.014f;

			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = 300f;
			camera.backgroundColor = Color.black;
			var data = camera.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = true;
			data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

			var volume = new GameObject("CutsceneVolume").AddComponent<Volume>();
			volume.isGlobal = true;
			volume.priority = 20f;
			volume.sharedProfile = Profile();

			var marks = new GameObject("Camera marks").transform;
			Transform Mark(string name, Vector3 position, Vector3 target)
			{
				var t = new GameObject(name).transform;
				t.SetParent(marks, false);
				t.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
				return t;
			}
			var tvFocus = Mark("Focus_Tv", _room.TransformPoint(P(0f, ScreenY, ScreenZ)), Vector3.zero);
			var parkFocus = Mark("Focus_Park", P(1.2f, 1.2f, -1.5f), Vector3.zero);
			var rayFocus = Mark("Focus_Ray", _room.TransformPoint(P(0f, 1f, RayZ)), Vector3.zero);

			var player = new GameObject("Cutscene").AddComponent<CutscenePlayer>();
			var so = new SerializedObject(player);
			var shots = so.FindProperty("_shots");
			shots.arraySize = 0;
			void Shot(string name, float duration, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Transform focus,
				bool street = false, float sway = 0.25f, GameObject hidden = null)
			{
				Vector3 W(Vector3 p) => street ? p : _room.TransformPoint(p);
				int i = shots.arraySize++;
				var s = shots.GetArrayElementAtIndex(i);
				s.FindPropertyRelative("Name").stringValue = name;
				s.FindPropertyRelative("Duration").floatValue = duration;
				s.FindPropertyRelative("From").objectReferenceValue = Mark($"{i + 1} {name} from", W(at0), W(look0));
				s.FindPropertyRelative("To").objectReferenceValue = Mark($"{i + 1} {name} to", W(at1), W(look1));
				s.FindPropertyRelative("FovFrom").floatValue = fov0;
				s.FindPropertyRelative("FovTo").floatValue = fov1;
				s.FindPropertyRelative("Focus").objectReferenceValue = focus;
				s.FindPropertyRelative("Outside").boolValue = street;
				s.FindPropertyRelative("Sway").floatValue = sway;
				s.FindPropertyRelative("Hidden").objectReferenceValue = hidden;
			}
			var screen = P(0f, ScreenY, ScreenZ);
			Shot("Static", 3.4f, P(0f, ScreenY, 1.25f), screen, P(0f, ScreenY, 1.19f), screen, 31f, 31f, tvFocus, false, 0.05f);
			Shot("Park", 4.4f, P(12.5f, 1.5f, -9.5f), P(-1f, 1.9f, 1.6f), P(9.4f, 1.25f, -7.2f), P(-0.8f, 1.5f, 0.6f), 44f, 40f, parkFocus, true, 0.3f);
			// Ray only from behind or from the side, small in the frame: the models of the game aren't made for close-ups.
			Shot("Room", 4.4f, P(-0.8f, 1.66f, -3.1f), P(0.3f, 0.95f, 1.2f), P(-0.55f, 1.54f, -2.2f), P(0.2f, 0.95f, 1.5f), 52f, 48f, tvFocus);
			// Moves to the television and turns after Ray a little, and down: he leans back toward the right edge.
			Shot("Side", 5f, P(-3.2f, 1.18f, 0.98f), P(0f, 0.9f, 1.04f), P(-2.6f, 1.12f, 1.22f), P(0f, 0.83f, 1.14f), 33f, 32f, rayFocus, false, 0.2f, _leftSide.gameObject);
			Shot("SignOff", 2.8f, P(0f, ScreenY, 0.84f), screen, P(0f, ScreenY, 0.94f), screen, 40f, 40f, tvFocus, false, 0.08f);
			Shot("End", T.Phone - T.End, P(-1.1f, 1.4f, -1.45f), P(0.12f, 0.8f, 0.9f), P(-1.2f, 1.53f, -1.8f), P(0.12f, 0.82f, 0.9f), 46f, 48f, rayFocus);

			// The phone on the table, then Ray with it on the sofa.
			Transform Focus(string name, Vector3 at) => Mark("Focus_" + name, at, Vector3.zero);
			var phoneFocus = Focus("Phone", _room.TransformPoint(P(TableX + 0.09f, 0.48f, TableZ - 0.03f)));
			Shot("Phone", T.Call - T.Phone, P(-0.9f, 0.86f, -0.3f), P(-0.7f, 0.48f, -0.01f), P(-0.87f, 0.82f, -0.25f), P(-0.69f, 0.48f, 0f), 32f, 30f, phoneFocus, false, 0.12f);
			Shot("Call", T.CallSide - T.Call, P(1.0f, 1.5f, -1.35f), P(-0.05f, 0.85f, 0.8f), P(0.9f, 1.45f, -1.15f), P(-0.05f, 0.85f, 0.8f), 46f, 45f, rayFocus);
			Shot("CallSide", T.CallBack - T.CallSide, P(-3.3f, 1.15f, 0.5f), P(0f, 0.88f, 0.4f), P(-2.95f, 1.12f, 0.45f), P(0f, 0.9f, 0.36f), 36f, 34f, rayFocus, false, 0.2f, _leftSide.gameObject);
			Shot("CallBack", T.Bob - T.CallBack, P(-0.75f, 1.4f, -1.75f), P(0.1f, 0.88f, 1.2f), P(-0.6f, 1.32f, -1.35f), P(0.06f, 0.9f, 1.2f), 45f, 42f, rayFocus);

			// Bob's lawn: everybody, then Bob, Ray, Bob again (from the thighs up at the closest), the pickup.
			// The camera stays on one side of the line between them: Bob looks to the right, Ray to the left.
			Vector3 bob = BobAt, stands = RayAt;
			Transform bobFocus = Focus("Bob", bob + Vector3.up), rayOutside = _rayFocus;
			Shot("Bob", T.Lawn - T.Bob, P(-1.9f, 1.2f, 3.5f), P(-0.9f, 0.5f, 13.4f), P(-1.8f, 1.15f, 4f), P(-1f, 0.5f, 13.4f), 41f, 39f, bobFocus, true);
			Shot("Lawn", T.OneAm - T.Lawn, bob + P(0.5f, 1.55f, -3.9f), bob + P(0f, 1.2f, 0f), bob + P(0.45f, 1.52f, -3.6f), bob + P(0f, 1.22f, 0f), 33f, 32f, bobFocus, true);
			Shot("OneAm", T.Threat - T.OneAm, stands + P(-3.9f, 1.5f, 0.6f), stands + P(0f, 1.05f, 0.1f), stands + P(-3.6f, 1.48f, 0.55f), stands + P(0f, 1.07f, 0.1f), 33f, 32f, rayOutside, true);
			Shot("Threat", T.Crunch - T.Threat, bob + P(-1.2f, 1.5f, -3.5f), bob + P(0f, 1.25f, 0f), bob + P(-1.1f, 1.48f, -3.15f), bob + P(0f, 1.27f, 0f), 33f, 32f, bobFocus, true);
			Shot("Crunch", T.Leave - T.Crunch, P(3.1f, 0.05f, 11.4f), P(-0.2f, 0.2f, 15.4f), P(3.4f, 0.1f, 11.1f), P(0.2f, 0.15f, 15.2f), 42f, 42f, Focus("Sign", SignAt + Vector3.up * 0.6f), true, 0.15f);
			Shot("Leave", T.Tick - T.Leave, P(0.9f, 1.1f, 8.2f), P(-0.6f, 1f, 18f), P(0.9f, 1.25f, 7.6f), P(-1.4f, 1.3f, 18f), 42f, 42f, Focus("Leave", P(-0.5f, 1f, 16f)), true);
			// Stands still: whoever sees the tick, sees it.
			Vector3 eye = WallAt + WallOut * 9.6f - WallAlong * 0.6f + Vector3.up * 1.35f, look = WallAt - WallAlong * 0.35f + Vector3.up * 1.2f;
			Shot("Tick", T.Finish - T.Tick, eye, look, eye, look, 23f, 23f, Focus("Tick", WallAt + Vector3.up), true, 0.06f);

			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), _actors);
			Fill(so.FindProperty("_movers"), _movers);
			so.FindProperty("_tv").objectReferenceValue = tv;
			so.FindProperty("_exhaust").objectReferenceValue = _exhaust;
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_outside").objectReferenceValue = outside.gameObject;
			so.FindProperty("_inside").objectReferenceValue = _room.gameObject;
			so.FindProperty("_moon").objectReferenceValue = moon;
			so.FindProperty("_switchSound").objectReferenceValue = Sound("tv_glitch");
			so.FindProperty("_staticSound").objectReferenceValue = Sound("tv_static");
			so.FindProperty("_nightSound").objectReferenceValue = Sound("night_crickets");
			// Black between the departure and Bob at his trailer: the time that passes.
			var dark = so.FindProperty("_blackouts");
			dark.arraySize = 1;
			dark.GetArrayElementAtIndex(0).vector2Value = new Vector2(T.Tick, T.Tick + T.Dark);
			so.ApplyModifiedPropertiesWithoutUndo();
			player.Lines = _lines.ToArray();
			player.Noises = _noises.ToArray();
			Debug.Assert(Mathf.Abs(player.Duration - T.Finish) < 0.01f, $"{Log} The shots last {player.Duration} s, the script {T.Finish} s.");
		}

		// The PC settings + shadows from lamps: the light of the television needs them, the game doesn't.
		internal static RenderPipelineAsset Pipeline()
		{
			if (AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath) == null)
				AssetDatabase.CopyAsset("Assets/Settings/PC_RPAsset.asset", PipelinePath);
			var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
			var so = new SerializedObject(asset);
			so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = true;
			so.FindProperty("m_AdditionalLightsShadowmapResolution").intValue = 4096;
			so.FindProperty("m_AdditionalLightsPerObjectLimit").intValue = 8;
			so.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.High;
			so.ApplyModifiedPropertiesWithoutUndo();
			return asset;
		}

		internal static VolumeProfile Profile()
		{
			var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
			if (profile == null)
			{
				profile = ScriptableObject.CreateInstance<VolumeProfile>();
				AssetDatabase.CreateAsset(profile, ProfilePath);
			}
			T Get<T>() where T : VolumeComponent
			{
				if (profile.TryGet<T>(out var c))
					return c;
				c = profile.Add<T>();
				c.name = typeof(T).Name;
				AssetDatabase.AddObjectToAsset(c, profile); // a sub-asset, or it is lost on save
				return c;
			}
			var bloom = Get<Bloom>();
			bloom.threshold.Override(0.9f);
			bloom.intensity.Override(0.75f);
			bloom.scatter.Override(0.68f);
			var vignette = Get<Vignette>();
			vignette.intensity.Override(0.34f);
			vignette.smoothness.Override(0.45f);
			Get<Tonemapping>().mode.Override(TonemappingMode.Neutral);
			var grain = Get<FilmGrain>();
			grain.type.Override(FilmGrainLookup.Medium1);
			grain.intensity.Override(0.28f);
			var focus = Get<DepthOfField>();
			focus.mode.Override(DepthOfFieldMode.Bokeh);
			focus.focusDistance.Override(2f);
			focus.focalLength.Override(38f);
			focus.aperture.Override(3.2f);
			foreach (var c in profile.components)
				EditorUtility.SetDirty(c);
			EditorUtility.SetDirty(profile);
			AssetDatabase.SaveAssets();
			return profile;
		}
	}
}
