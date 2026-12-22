using Unity.AI.Navigation;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	// Story part of the Key level ("Запертая дверь" = the sewage plant on the way to the trailer park): the glazed control room in
	// the corner of the first platform, Jody at its lock, her lines. See Docs/KeyLevelFeature.md.
	public static partial class KeyLevelBuilder
	{
		internal const string ZoneControl = "control", GateControl = "gctl";
		private const string Lines = "Assets/_Data/Dialogues/Key_";

		private const string PlayKey = "Crowds.PlayKeyLevel";

		/// <summary>The level at once, without the menu and its cutscene (that one: Cutscenes ▸ Play «Ночная смена»).</summary>
		[MenuItem("Tools/Crowds/Levels/Play Key Level")]
		public static void Play()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			SessionState.SetBool(PlayKey, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/SampleScene.unity");
			EditorApplication.EnterPlaymode();
		}

		[InitializeOnLoadMethod]
		private static void HookPlayMode() => EditorApplication.playModeStateChanged += state =>
		{
			if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(PlayKey, false))
				return;
			SessionState.EraseBool(PlayKey);
			EditorSceneManager.playModeStartScene = null;
		};

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void SelectOnPlay()
		{
			if (!SessionState.GetBool(PlayKey, false))
				return;
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(DefinitionPath);
			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath);
			GameSession.Select(GameMode.Campaign, level, library.Levels.ToList().IndexOf(level), library);
		}

		// The room: x 14…20.5, z 6…12, its door in the south wall.
		private const float RoomX = 20.5f, RoomZ = 6f, RoomDoorX = 17.4f, RoomDoorW = 2.2f;

		private static DialogueSpeaker JodySpeaker() =>
			WinterLevelBuilder.Speaker("Assets/_Data/Dialogues/Speaker_Jody.asset", "Джоди", new Color(1f, 0.4f, 0.46f), false);

		private static DialogueConfig Talk(string name, params (bool jody, string text)[] lines)
		{
			DialogueSpeaker ray = WinterLevelBuilder.Hero(), jody = JodySpeaker();
			return WinterLevelBuilder.Dialogue($"{Lines}{name}.asset", System.Array.ConvertAll(lines, l => (l.jody ? jody : ray, l.text)));
		}

		private static DialogueConfig ArrivalLines() => Talk("Arrival",
			(false, "Очистные. Пахнет как моя первая квартира. Почему дробовик не взяла?"),
			(true, "Я с оружием только фоткаться люблю. А так меня отдачей сносит, как птичку."),
			(false, "Ясно. Куда теперь?"),
			(true, "Парк по ту сторону. Надо открыть гермоворота, а пульт от них в диспетчерской."),
			(false, "Откуда ты всё это знаешь?"),
			(true, "Потом. Тут заперто. Вскрою, если мне не будут мешать."),
			(false, "Да кто тут может мешать?"),
			(true, "Обернись."));

		private static DialogueConfig BriefingLines() => Talk("Briefing",
			(true, "Пульт живой! Но ворота держатся, только пока кто-то стоит здесь и жмёт на кнопку."),
			(false, "Значит, ты жмёшь, а я иду. Жди тут и никому не открывай."),
			(true, "Даже тебе?"),
			(false, "Мне можно. Так откуда такие познания в канализации?"),
			(true, "Мы вообще-то там клип с моей группой снимали."),
			(false, "Так вот почему вас называют говнарями."),
			(true, "Я тебя покусаю так, что ты превратишься не в зомби, а в одного из тех слизняков, которые там ползали."),
			(false, "Каких ещё слизняков?"),
			(true, "Открываю первые. Передавай привет."));

		private static DialogueConfig SlugLines() => Talk("Slugs",
			(false, "Джоди! Я нашёл твоих слизняков!"),
			(true, "Не обижай их, они у нас в массовке снимались!"));

		private static DialogueConfig KeyLines() => Talk("Key",
			(true, "Раз-раз. Громкая связь работает! Вторые ворота на ключе. Он где-то рядом с тобой."));

		private static DialogueConfig BossLines() => Talk("Boss",
			(false, "Не зря просят не смывать всякий шлак в унитаз."));

		private static DialogueConfig ExitLines() => Talk("Exit",
			(true, "Последние открыла! Я уже у выхода, прошла служебным ходом."),
			(false, "Там был служебный ход?!"));

		// Walls waist-high with glass above, a desk with screens and the gate button, the door with Jody at its lock.
		private static void ControlRoom(Transform root, Transform gates, Transform mission, Transform props, GameObject gate)
		{
			var glass = GlassMaterial();
			var walls = Child(root, "ControlRoom");
			void Wall(float x0, float x1, float z0, float z1)
			{
				Vector3 size = new(x1 - x0, 1f, z1 - z0), at = new((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f);
				Primitive(PrimitiveType.Cube, "Base", walls, _wall, new Vector3(at.x, FloorY + 0.5f, at.z), Quaternion.identity, size);
				Primitive(PrimitiveType.Cube, "Sill", walls, _wallCap, new Vector3(at.x, FloorY + 1.03f, at.z), Quaternion.identity, new Vector3(size.x + 0.06f, 0.06f, size.z + 0.06f));
				Primitive(PrimitiveType.Cube, "Rail", walls, _wallCap, new Vector3(at.x, FloorY + WallHeight - 0.05f, at.z), Quaternion.identity, new Vector3(size.x, 0.1f, size.z));
				bool alongX = size.x > size.z;
				Vector3 pane = alongX ? new Vector3(size.x, WallHeight - 1.1f, 0.04f) : new Vector3(0.04f, WallHeight - 1.1f, size.z);
				var shine = Primitive(PrimitiveType.Cube, "Glass", walls, glass, new Vector3(at.x, FloorY + 1.6f, at.z), Quaternion.identity, pane);
				shine.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				for (int i = 0; i <= 1; i++)
					Primitive(PrimitiveType.Cube, "Post", walls, _wallCap,
						new Vector3(alongX ? Mathf.Lerp(x0 + 0.06f, x1 - 0.06f, i) : at.x, FloorY + 1.6f, alongX ? at.z : Mathf.Lerp(z0 + 0.06f, z1 - 0.06f, i)), Quaternion.identity,
						new Vector3(0.12f, WallHeight - 1.1f, 0.12f));
				var blocker = Child(walls, "BulletStop"); // full height: the glass is bulletproof
				blocker.position = new Vector3(at.x, FloorY + WallHeight * 0.5f, at.z);
				blocker.localScale = new Vector3(size.x, WallHeight, size.z);
				SparkOnHit(blocker.gameObject.AddComponent<BulletBlocker>());
			}
			const float t = 0.15f, d0 = RoomDoorX - RoomDoorW * 0.5f, d1 = RoomDoorX + RoomDoorW * 0.5f;
			Wall(14.4f, d0, RoomZ - t, RoomZ + t);
			Wall(d1, RoomX + t, RoomZ - t, RoomZ + t);
			Wall(RoomX - t, RoomX + t, RoomZ + t, 11.6f);

			Gate(gate, gates, "Gate_Control", new Vector3(RoomDoorX, FloorY, RoomZ), 0f, GateControl, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level3, null, "Джоди вскрыла диспетчерскую", ZoneP2, null);
			gates.Find("Gate_Control").localScale = new Vector3(RoomDoorW / GateWidth, 1f, 0.6f);

			// The desk along the dividing wall: screens, lamps, the button.
			const float deskZ = 7.85f, deskL = 3.2f;
			Material steel = Mat("Level_ControlSteel", new Color(0.28f, 0.33f, 0.36f), 0.4f, 0.4f), dark = Mat("Level_ControlDark", new Color(0.05f, 0.06f, 0.07f), 0.1f, 0.5f),
				screen = Mat("Level_ControlScreen", new Color(0.05f, 0.2f, 0.18f), 0f, 0.6f, new Color(0.15f, 0.95f, 0.75f) * 1.3f),
				amber = Mat("Level_ControlAmber", new Color(0.4f, 0.25f, 0.05f), 0f, 0.5f, new Color(1f, 0.6f, 0.1f) * 1.8f),
				red = Mat("Level_ControlButton", new Color(0.6f, 0.04f, 0.03f), 0f, 0.5f, new Color(1f, 0.08f, 0.05f) * 1.6f);
			var temp = new GameObject("ControlTemp").transform;
			void Box(Material m, float x, float y, float z, float sx, float sy, float sz, float roll = 0f) =>
				Primitive(PrimitiveType.Cube, "Box", temp, m, new Vector3(x, FloorY + y, z), Quaternion.Euler(0f, 0f, roll), new Vector3(sx, sy, sz));
			Box(steel, 14.95f, 0.45f, deskZ, 0.9f, 0.9f, deskL);
			Box(dark, 15.05f, 0.95f, deskZ, 0.85f, 0.06f, deskL, -12f);
			for (int i = 0; i < 3; i++)
			{
				float z = deskZ + (i - 1) * 1.05f;
				Box(dark, 14.65f, 1.45f, z, 0.12f, 0.66f, 0.96f, 12f);
				Box(screen, 14.73f, 1.45f, z, 0.02f, 0.54f, 0.84f, 12f);
				for (int k = 0; k < 4; k++)
					Box(k == i ? red : amber, 15.2f, 0.97f, z - 0.3f + k * 0.2f, 0.07f, 0.05f, 0.07f, -12f);
			}
			Primitive(PrimitiveType.Cylinder, "Button", temp, red, new Vector3(15.28f, FloorY + 1f, deskZ), Quaternion.identity, new Vector3(0.22f, 0.12f, 0.22f));
			Box(steel, 19.8f, 0.95f, 11f, 0.9f, 1.9f, 0.7f); // lockers
			Box(steel, 18.8f, 0.95f, 11f, 0.9f, 1.9f, 0.7f);
			Box(dark, 19.8f, 1.5f, 10.64f, 0.5f, 0.05f, 0.02f);
			Box(dark, 18.8f, 1.5f, 10.64f, 0.5f, 0.05f, 0.02f);
			VenueKit.Combine(temp.gameObject, props, "Level_02_Key_Control", castShadows: true);
			// The lock she works at, on the wall beside the door.
			Primitive(PrimitiveType.Cube, "LockPanel", walls, dark, new Vector3(d1 + 0.35f, FloorY + 1.25f, RoomZ - 0.2f), Quaternion.identity, new Vector3(0.34f, 0.44f, 0.1f));
			Primitive(PrimitiveType.Cube, "LockLamp", walls, amber, new Vector3(d1 + 0.35f, FloorY + 1.38f, RoomZ - 0.26f), Quaternion.identity, new Vector3(0.2f, 0.08f, 0.02f));

			Zone(mission, ZoneControl, new Vector3(17.3f, FloorY, 8.8f), new Vector3(5.8f, 2f, 5f));
			var wait = Child(mission, "Jody_Wait");
			wait.SetPositionAndRotation(new Vector3(16.1f, FloorY, deskZ), Quaternion.Euler(0f, -90f, 0f));
			var exit = Child(mission, "Jody_Exit");
			exit.SetPositionAndRotation(new Vector3(-18.4f, FloorY, 43.2f), Quaternion.Euler(0f, 165f, 0f));

			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JodyEscortBuilder.PrefabPath);
			if (prefab == null)
				prefab = JodyEscortBuilder.Build();
			var jody = (GameObject)PrefabUtility.InstantiatePrefab(prefab, mission);
			jody.name = "Jody";
			jody.transform.SetPositionAndRotation(new Vector3(d1 + 0.2f, FloorY, RoomZ - 0.95f), Quaternion.identity);
			jody.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var so = new SerializedObject(jody.GetComponent<EscortNpc>());
			so.FindProperty("_enterStage").intValue = (int)DifficultyLevel.level3;
			so.FindProperty("_exitStage").intValue = (int)DifficultyLevel.level11;
			so.FindProperty("_waitSpot").objectReferenceValue = wait;
			so.FindProperty("_exitSpot").objectReferenceValue = exit;
			so.FindProperty("_roomZone").stringValue = ZoneControl;
			so.FindProperty("_briefing").objectReferenceValue = BriefingLines();
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static Material GlassMaterial()
		{
			const string path = MaterialFolder + "/Level_ControlGlass.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m != null)
				return m;
			m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Level_ControlGlass", renderQueue = 3000 };
			m.SetColor("_BaseColor", new Color(0.55f, 0.9f, 0.9f, 0.14f));
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
			m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
			m.SetFloat("_ZWrite", 0f);
			m.SetOverrideTag("RenderType", "Transparent");
			m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			AssetDatabase.CreateAsset(m, path);
			return m;
		}
	}
}
