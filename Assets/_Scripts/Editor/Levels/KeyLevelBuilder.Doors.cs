using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	// Doors that never open (the way in, the way out, the service door beside the control room) and the security cameras Jody
	// watches through. See Docs/KeyLevelFeature.md.
	public static partial class KeyLevelBuilder
	{
		private const string DoorSigns = "Assets/Textures/Door_Signs.png"; // ArtSource/make_sign_textures.py: EXIT / ENTRANCE (not used)
		private const string CctvPath = PropFolder + "/CctvCamera.prefab";
		private const int DoorRusty = 1, DoorGreen = 3; // cells of Town_Doors
		private const float SealedDoorWidth = 2.7f;
		private const int NoSign = -1;

		private static Material DoorsAtlas()
		{
			var m = Mat("Town_DoorsAtlas", Color.white, 0.3f, 0.3f); // the same material as on Main Street
			LevelTextures.Apply(m, LevelTextures.TownDoors, new Color(0.9f, 0.9f, 0.9f));
			return m;
		}

		private static void Doors(Transform root, Transform props)
		{
			var temp = new GameObject("DoorsTemp").transform;
			SealedDoor(temp, new Vector3(42f, FloorY, 0f), Vector3.left, NoSign);
			SealedDoor(temp, new Vector3(-17f, FloorY, 48f), Vector3.back, 1);
			// The way Jody takes to the exit: in the north wall (right on the screen), between the control room and the first pipe.
			ServiceDoor(temp, new Vector3(23f, FloorY, 12f - WallThickness * 0.5f), Vector3.back);
			VenueKit.Combine(temp.gameObject, props, "Level_02_Key_Doors", castShadows: true);
		}

		/// <summary>
		/// A shut double steel door in an outer wall: leaves on both faces (the camera sees the outer one of the near walls), a frame
		/// taller than the wall with hazard stripes on top, a lit sign and a striped threshold. <paramref name="sign"/>: 1 = EXIT, <see cref="NoSign"/> = none.
		/// </summary>
		private static void SealedDoor(Transform parent, Vector3 wall, Vector3 inward, int sign)
		{
			var atlas = DoorsAtlas();
			const float half = SealedDoorWidth * 0.5f, post = 0.35f, deep = WallThickness + 0.3f, top = WallHeight + 0.1f;
			var along = Vector3.Cross(inward, Vector3.up);
			var turn = Quaternion.LookRotation(inward);
			void Box(Material m, float x, float y, float z, float w, float h, float d) =>
				Primitive(PrimitiveType.Cube, "Box", parent, m, wall + along * x + Vector3.up * y + inward * z, turn, new Vector3(w, h, d));

			foreach (float s in new[] { -1f, 1f })
				Box(_gate, s * (half + post * 0.5f), top * 0.5f, 0f, post, top, deep);
			Box(_gate, 0f, top + 0.14f, 0f, SealedDoorWidth + post * 2f, 0.28f, deep);
			const int stripes = 9;
			float step = (SealedDoorWidth + post * 2f) / stripes;
			for (int i = 0; i < stripes; i++)
			{
				var m = i % 2 == 0 ? _hazard : _hazardDark;
				float x = (i - (stripes - 1) * 0.5f) * step;
				Box(m, x, top + 0.29f, 0f, step, 0.02f, deep);
				Box(m, x, 0.012f, WallThickness * 0.5f + 0.5f, step, 0.012f, 0.45f);
			}
			foreach (var face in new[] { inward, -inward })
			{
				var right = Vector3.Cross(face, Vector3.up);
				foreach (float s in new[] { -1f, 1f })
				{
					TownLevelBuilder.AtlasQuad(parent, atlas, wall, right, face, s * half * 0.5f, top * 0.5f, WallThickness * 0.5f + 0.04f,
						half - 0.03f, top, DoorRusty, TownLevelBuilder.DoorAspects.Length);
					Primitive(PrimitiveType.Cube, "Bar", parent, _hatchRim, wall + right * (s * half * 0.5f) + Vector3.up * 1.05f + face * (WallThickness * 0.5f + 0.09f),
						Quaternion.LookRotation(face), new Vector3(half * 0.8f, 0.1f, 0.08f));
				}
			}

			if (sign == NoSign)
				return;
			// The sign on top, toward the camera (it looks along -X -Z on every level).
			var lit = SignMaterial();
			var outward = Vector3.Dot(inward, new Vector3(1f, 0f, 1f)) < 0f ? -inward : inward;
			var signTurn = Quaternion.LookRotation(outward) * Quaternion.Euler(-30f, 0f, 0f);
			Vector3 at = wall + Vector3.up * (top + 0.72f), normal = signTurn * Vector3.forward, up = signTurn * Vector3.up;
			Primitive(PrimitiveType.Cube, "SignBox", parent, _hazardDark, at, signTurn, new Vector3(2.1f, 0.8f, 0.12f));
			foreach (float s in new[] { -0.8f, 0.8f })
				Primitive(PrimitiveType.Cube, "SignLeg", parent, _hazardDark, wall + along * s + Vector3.up * (top + 0.4f), turn, new Vector3(0.08f, 0.4f, 0.08f));
			SignQuad(parent, lit, at + normal * 0.07f, Vector3.Cross(normal, up), up, 2f, 0.7f, sign);
		}

		private static void SignQuad(Transform parent, Material material, Vector3 centre, Vector3 right, Vector3 up, float w, float h, int row)
		{
			right = right.normalized;
			Vector3 a = right * (w * 0.5f), b = up * (h * 0.5f), n = Vector3.Cross(up, right);
			var mesh = new Mesh
			{
				name = "Sign",
				vertices = new[] { centre - a - b, centre + a - b, centre + a + b, centre - a + b },
				uv = new[] { new Vector2(0f, row * 0.5f), new Vector2(1f, row * 0.5f), new Vector2(1f, row * 0.5f + 0.5f), new Vector2(0f, row * 0.5f + 0.5f) },
				normals = new[] { n, n, n, n },
				triangles = new[] { 0, 2, 1, 0, 3, 2 },
			};
			mesh.RecalculateTangents();
			var go = Child(parent, "Sign").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = material;
		}

		// Unlit: glows by itself and isn't darkened by the void around the level.
		private static Material SignMaterial()
		{
			const string path = MaterialFolder + "/Level_DoorSigns.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Level_DoorSigns" };
				AssetDatabase.CreateAsset(m, path);
			}
			m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(DoorSigns));
			m.SetColor("_BaseColor", Color.white * 1.25f);
			EditorUtility.SetDirty(m);
			return m;
		}

		// The green steel door of Main Street on a wall face, in a frame, with a lamp above.
		private static void ServiceDoor(Transform parent, Vector3 face, Vector3 normal)
		{
			const float h = 2f;
			float w = h * TownLevelBuilder.DoorAspects[DoorGreen];
			var right = Vector3.Cross(normal, Vector3.up);
			var turn = Quaternion.LookRotation(normal);
			TownLevelBuilder.AtlasQuad(parent, DoorsAtlas(), face, right, normal, 0f, h * 0.5f, 0.05f, w, h, DoorGreen, TownLevelBuilder.DoorAspects.Length);
			foreach (float s in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Frame", parent, _hatchRim, face + right * (s * (w * 0.5f + 0.04f)) + Vector3.up * (h * 0.5f), turn, new Vector3(0.08f, h, 0.16f));
			Primitive(PrimitiveType.Cube, "Frame", parent, _hatchRim, face + Vector3.up * (h + 0.04f), turn, new Vector3(w + 0.16f, 0.08f, 0.16f));
			Primitive(PrimitiveType.Cube, "Lamp", parent, _exitMark, face + Vector3.up * (h + 0.17f) + normal * 0.08f, turn, new Vector3(0.36f, 0.14f, 0.16f));
		}

		// ------------------------------------------------------------------ security cameras

		private static GameObject BuildCctvPrefab() => SavePrefab(CctvPath, root =>
		{
			root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			Material shell = Mat("Level_CctvShell", new Color(0.82f, 0.83f, 0.8f), 0.1f, 0.45f), dark = Mat("Level_ControlDark", new Color(0.05f, 0.06f, 0.07f), 0.1f, 0.5f);
			// The root is on the wall face, +Z = away from the wall: a plate, an arm, the head hanging at its end.
			var stand = Child(root.transform, "Stand");
			Primitive(PrimitiveType.Cube, "Plate", stand, dark, new Vector3(0f, 0f, 0.02f), Quaternion.identity, new Vector3(0.18f, 0.18f, 0.04f));
			Primitive(PrimitiveType.Cube, "Arm", stand, shell, new Vector3(0f, 0f, 0.18f), Quaternion.identity, new Vector3(0.05f, 0.05f, 0.32f));
			Primitive(PrimitiveType.Cube, "Joint", stand, shell, new Vector3(0f, -0.05f, 0.32f), Quaternion.identity, new Vector3(0.06f, 0.12f, 0.06f));
			PartsMerger.Merge(stand, VenueKit.MeshFolder + "/CctvCamera_Stand.asset", null, ownChild: false);

			var head = Child(root.transform, "Head");
			head.localPosition = new Vector3(0f, -0.16f, 0.32f);
			head.localRotation = Quaternion.Euler(25f, 0f, 0f);
			var body = Child(head, "Body");
			Primitive(PrimitiveType.Cube, "Housing", body, shell, new Vector3(0f, 0f, 0.04f), Quaternion.identity, new Vector3(0.15f, 0.13f, 0.36f));
			Primitive(PrimitiveType.Cube, "Hood", body, dark, new Vector3(0f, 0.075f, 0.07f), Quaternion.identity, new Vector3(0.18f, 0.02f, 0.43f));
			Primitive(PrimitiveType.Cylinder, "Lens", body, dark, new Vector3(0f, 0f, 0.24f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.1f, 0.05f, 0.1f));
			PartsMerger.Merge(body, VenueKit.MeshFolder + "/CctvCamera_Head.asset", null, ownChild: false);
			// On top of the hood: seen from the game camera.
			var lamp = Primitive(PrimitiveType.Cube, "Lamp", head, _lampRed, new Vector3(0f, 0.1f, -0.08f), Quaternion.identity, new Vector3(0.06f, 0.04f, 0.06f));
			lamp.SetActive(false);

			var so = new SerializedObject(root.AddComponent<CctvCamera>());
			so.FindProperty("_head").objectReferenceValue = head;
			so.FindProperty("_lamp").objectReferenceValue = lamp;
			so.FindProperty("_wakeStage").intValue = (int)DifficultyLevel.level4; // Jody is at the desk
			so.ApplyModifiedPropertiesWithoutUndo();
		});

		// On the wall faces the game camera sees (it looks along -X, a little -Z): both sides of every gate, and one by each outer door.
		private static void Cameras(Transform root)
		{
			var prefab = BuildCctvPrefab();
			var parent = Child(root, "Cctv");
			const float side = GateWidth * 0.5f + 0.75f, face = WallThickness * 0.5f, height = 1.85f;
			foreach (var (x, z, yaw) in new[]
			         {
				         (14f + face, -side, 90f), (14f + face, side, 90f),                // P1 | P2, from P1
				         (-17f - side, 12f - face, 180f), (-17f + side, 12f + face, 0f),   // P2 | P3, one on each side
				         (-17f - side, 38f - face, 180f), (-17f + side, 38f - face, 180f), // P3 | corridor, from P3
				         (39.5f, 12f - face, 180f), (-20f + face, 46f, 90f),               // near the way in, by the way out
			         })
			{
				var camera = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
				camera.transform.SetPositionAndRotation(new Vector3(x, FloorY + height, z), Quaternion.Euler(0f, yaw, 0f));
			}
		}
	}
}
