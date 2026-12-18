using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The night road in front of the tunnel (x 0 … 37): the tail of the jam with Ray's pickup, the sheriff's car across the way
	/// with the pistol beside it, the portal, and the way in that caves in behind the player (TunnelCollapse).
	/// </summary>
	public static partial class TunnelLevelBuilder
	{
		private const float StreetEnd = 37f, StreetFloorEnd = 50f;   // walkable / drawn
		private const float StreetZ0 = -30f, StreetZ1 = 26f;         // the floor with the verges
		private const float Rail = 7.9f;                             // guardrails
		private const float Opening = 6.9f, PortalH = 5.6f, OpeningH = 4.5f;
		private const float PickupX = 27f, PickupZ = 2.6f;
		private const float CaveInX = -4.4f;                         // the middle of the rubble; the player is past -8.5 when it falls
		private const float PistolX = 6.7f, PistolZ = 0.35f;
		private const string SignsTexture = "Assets/Textures/Tunnel_Signs.png";
		private const string CollapseSound = "Assets/_Sounds/Level/tunnel_collapse.ogg";
		internal const string DialogueFolder = "Assets/_Data/Dialogues";

		private static Material _portal, _grass, _gravel, _steel, _signs, _pine, _roof, _headlight, _tailLight, _beam;
		private static MeshRenderer _roofRenderer;

		private static void CreateStreetMaterials()
		{
			_portal = Textured("Tunnel_Portal", LevelTextures.Concrete, new Color(0.46f, 0.46f, 0.45f), 0.12f, 3f);
			_grass = Textured("Tunnel_Grass", LevelTextures.Grass, new Color(0.16f, 0.24f, 0.12f), 0.05f, 4f);
			_gravel = Textured("Tunnel_Gravel", LevelTextures.Asphalt, new Color(0.36f, 0.34f, 0.31f), 0.05f, 1.5f);
			_steel = Mat("Tunnel_Guardrail", new Color(0.62f, 0.64f, 0.66f), 0.5f, 0.45f);
			_signs = Mat("Tunnel_Signs", Color.white, 0f, 0.3f, new Color(0.3f, 0.3f, 0.3f)); // catches the light like a road sign
			LevelTextures.Apply(_signs, SignsTexture, Color.white);
			_signs.SetTexture("_EmissionMap", LevelTextures.Load(SignsTexture));
			_pine = Plain("Tunnel_Pine", "Universal Render Pipeline/Lit", new Color(0.055f, 0.095f, 0.06f)); // not cut by the void mask
			_pine.SetFloat("_Smoothness", 0.05f);
			_roof = Plain("Tunnel_RoofDark", "Universal Render Pipeline/Unlit", LevelSurfaces.VoidColor);
			_roof.SetFloat("_Surface", 1f);
			_roof.SetFloat("_Blend", 0f);
			BaseShaderGUI.SetupMaterialBlendMode(_roof);
			_headlight = Plain("Tunnel_HeadlightOn", "Universal Render Pipeline/Unlit", new Color(2.4f, 2.1f, 1.5f));
			_tailLight = Plain("Tunnel_TailLightOn", "Universal Render Pipeline/Unlit", new Color(2.6f, 0.12f, 0.06f));
			_beam = Plain("Tunnel_LightBeam", "Crowds/Light Beam", null);
			_beam.SetFloat("_Strength", 0.1f);
			foreach (var m in new[] { _signs, _pine, _roof, _headlight, _tailLight, _beam })
				EditorUtility.SetDirty(m);
		}

		private static Material Plain(string name, string shader, Color? color)
		{
			string path = $"{MaterialFolder}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find(shader)) { name = name };
				AssetDatabase.CreateAsset(m, path);
			}
			if (color.HasValue)
				m.SetColor("_BaseColor", color.Value);
			return m;
		}

		private static void BuildStreet(Level l)
		{
			var street = Child(l.Root.transform, "Street");
			var meshes = SoftMesh.Begin($"{MeshFolder}/{Name}_Street.asset");
			var random = new System.Random(21);
			float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

			// Ground: the asphalt of the floor, gravel shoulders, dark grass.
			var paint = new GroundPainter();
			foreach (float side in new[] { -1f, 1f })
			{
				float edge = side < 0f ? StreetZ0 : StreetZ1;
				paint.Rect(_gravel, 0.014f, 0.4f, StreetFloorEnd, Mathf.Min(side * 7.4f, side * 8.8f), Mathf.Max(side * 7.4f, side * 8.8f));
				paint.Rect(_grass, 0.026f, 0.4f, StreetFloorEnd, Mathf.Min(side * 8.6f, edge), Mathf.Max(side * 8.6f, edge));
				paint.Rect(_yellow, 0.026f, 0.6f, StreetFloorEnd, side * 5.9f - 0.07f, side * 5.9f + 0.07f);
				for (float x = StreetFloorEnd - 2f; x > 3f; x -= 5f)
					paint.Rect(_white, 0.026f, x - 2f, x, side * 2.2f - 0.07f, side * 2.2f + 0.07f);
			}
			paint.Rect(_white, 0.026f, 2.4f, 2.8f, -5.8f, 5.8f); // the stop line
			paint.Build(street, Name + "_StreetPaint");

			var blades = new List<Vector3>();
			for (int i = 0; i < 620; i++)
			{
				float side = R(0f, 1f) < 0.6f ? -1f : 1f;
				GrassTufts.Add(blades, new Vector2(R(0.8f, 44f), side * (8.7f + R(0f, 1f) * R(0f, 1f) * 12f)), random);
			}
			GrassTufts.Build(street, Name + "_StreetTufts", blades, Mat("Tunnel_Tuft", new Color(0.2f, 0.3f, 0.13f), 0f, 0.05f));

			Portal(l, street);
			Guardrails(street);
			Forest(street, meshes, random);
			Jam(street, meshes);
			TownSign(street);

			var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Suburb/Prop_StreetLamp.prefab");
			if (lampPrefab == null)
				Debug.LogWarning($"{Log} Prop_StreetLamp missing (Build Suburb Levels) — a dark street.");
			else
				foreach (float x in new[] { 9f, 29f })
				{
					var lamp = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, street);
					lamp.transform.position = V(x, -8.6f);
					PointLight(street, "LampLight", new Vector3(x, FloorY + SuburbLevelsBuilder.LampHeadY - 0.3f, -8.6f + SuburbLevelsBuilder.LampHeadZ),
						LampColor, 9f, 13f);
				}

			Collapse(l, random);
		}

		// Pines on both sides of the road and on the hill over the tunnel.
		private static void Forest(Transform street, SoftMesh meshes, System.Random random)
		{
			float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
			var forest = new GameObject("Forest");
			var pines = new[] { meshes.Pine(1), meshes.Pine(2), meshes.Pine(3) };
			var taken = new List<Vector2>();
			void Pine(float x, float z, float y, float height)
			{
				var p = new Vector2(x, z);
				foreach (var q in taken)
					if ((q - p).sqrMagnitude < 3.2f)
						return;
				taken.Add(p);
				var go = Child(forest.transform, "Pine");
				go.localPosition = new Vector3(x, FloorY + y, z);
				go.localRotation = Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f));
				go.localScale = new Vector3(1f, R(0.85f, 1f), 1f) * height;
				go.gameObject.AddComponent<MeshFilter>().sharedMesh = pines[random.Next(3)];
				go.gameObject.AddComponent<MeshRenderer>().sharedMaterial = _pine;
			}
			for (int i = 0; i < 260; i++)
			{
				bool left = R(0f, 1f) < 0.55f;
				Pine(R(1.5f, 47f), left ? -R(12.5f, 29f) : R(13f, 25f), 0f, R(4.5f, 8.5f));
			}
			for (int i = 0; i < 60; i++)
				Pine(-R(1.5f, 12f), (R(0f, 1f) < 0.5f ? -1f : 1f) * R(10f, 25f), PortalH - 1.2f, R(4f, 7f));
			Combine(forest, street, Name + "_Forest", false);
		}

		internal static Light PointLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
		{
			var light = Child(parent, name).gameObject.AddComponent<Light>();
			light.transform.position = position;
			light.type = LightType.Point;
			light.color = color;
			light.intensity = intensity;
			light.range = range;
			light.shadows = LightShadows.None;
			return light;
		}

		// The concrete face of the tunnel with its boards. The level is open-topped, so a dark cover lies over the tunnel and
		// fades away as the player walks in (OutdoorLight).
		private static void Portal(Level l, Transform street)
		{
			WallSeg(l.Walls, "PortalLeft", new Vector2(0f, StreetZ0), new Vector2(0f, -Opening), PortalH, _portal, _tilesCap);
			WallSeg(l.Walls, "PortalRight", new Vector2(0f, Opening), new Vector2(0f, StreetZ1), PortalH, _portal, _tilesCap);
			var temp = new GameObject("PortalTemp");
			var id = Quaternion.identity;
			float inner = Opening - WallThickness * 0.25f; // where WallSeg ends
			Primitive(PrimitiveType.Cube, "Lintel", temp.transform, _portal, new Vector3(0f, FloorY + (OpeningH + PortalH) * 0.5f, 0f), id,
				new Vector3(WallThickness + 0.12f, PortalH - OpeningH, inner * 2f + 0.3f));
			Primitive(PrimitiveType.Cube, "LintelCap", temp.transform, _tilesCap, new Vector3(0f, FloorY + PortalH + 0.05f, 0f), id,
				new Vector3(WallThickness + 0.2f, 0.1f, inner * 2f + 0.3f));
			const int stripes = 18;
			float w = inner * 2f / stripes;
			for (int i = 0; i < stripes; i++)
				Primitive(PrimitiveType.Cube, "Stripe", temp.transform, i % 2 == 0 ? _hazard : _hazardDark,
					new Vector3(0.48f, FloorY + OpeningH + 0.2f, -inner + w * (i + 0.5f)), id, new Vector3(0.06f, 0.36f, w));
			foreach (float side in new[] { -1f, 1f })
			{
				for (int i = 0; i < 8; i++)
					Primitive(PrimitiveType.Cube, "JambStripe", temp.transform, i % 2 == 0 ? _hazard : _hazardDark,
						new Vector3(0.43f, FloorY + 0.25f + i * 0.5f, side * (inner + 0.2f)), id, new Vector3(0.06f, 0.5f, 0.3f));
				Primitive(PrimitiveType.Cube, "Buttress", temp.transform, _portal, new Vector3(0.55f, FloorY + PortalH * 0.5f, side * 9.6f), id,
					new Vector3(0.5f, PortalH - 0.2f, 0.8f));
			}
			Board(temp.transform, new Vector3(0.58f, FloorY + OpeningH + 1.1f, -2.2f), Quaternion.Euler(0f, 90f, 0f), 5.4f, 1.35f, new Rect(0f, 0.25f, 1f, 0.25f));
			Board(temp.transform, new Vector3(0.56f, FloorY + OpeningH + 0.76f, 4.6f), Quaternion.Euler(0f, 90f, 0f), 2.4f, 0.6f, new Rect(0f, 0f, 1f, 0.25f));
			Combine(temp, street, Name + "_Portal", false);

			var roof = Primitive(PrimitiveType.Quad, "RoofDark", l.Mission, _roof, new Vector3(-30.3f, FloorY + FarWallH + 0.12f, 0f),
				Quaternion.Euler(90f, 0f, 0f), new Vector3(60f, HalfW * 2f + 0.9f, 1f));
			roof.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			_roofRenderer = roof.GetComponent<MeshRenderer>();
			_roofRenderer.shadowCastingMode = ShadowCastingMode.Off;
			_roofRenderer.receiveShadows = false;
		}

		/// <summary>A road sign: a thin box with its face (an atlas cell) toward +Z of the rotation.</summary>
		private static void Board(Transform parent, Vector3 centre, Quaternion rotation, float w, float h, Rect uv)
		{
			Primitive(PrimitiveType.Cube, "Board", parent, _housing, centre, rotation, new Vector3(w + 0.06f, h + 0.06f, 0.06f));
			var mesh = new Mesh { name = "Face", hideFlags = HideFlags.DontSave }; // only fed to Combine
			float x = w * 0.5f, y = h * 0.5f;
			// Seen from +Z the picture's left is at +X.
			mesh.vertices = new[] { new Vector3(x, -y, 0.04f), new Vector3(-x, -y, 0.04f), new Vector3(-x, y, 0.04f), new Vector3(x, y, 0.04f) };
			mesh.uv = new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax) };
			mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
			mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
			var go = Child(parent, "Face").gameObject;
			go.transform.SetLocalPositionAndRotation(centre, rotation);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = _signs;
		}

		private static void TownSign(Transform street)
		{
			var temp = new GameObject("SignTemp");
			temp.transform.SetPositionAndRotation(V(13.5f, -10.6f), Quaternion.Euler(0f, 78f, 0f));
			foreach (float side in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Post", temp.transform, _steel, new Vector3(side * 1.3f, 1.5f, -0.1f), Quaternion.identity, new Vector3(0.12f, 3f, 0.12f));
			Board(temp.transform, new Vector3(0f, 2.3f, 0f), Quaternion.identity, 3.6f, 1.8f, new Rect(0f, 0.5f, 1f, 0.5f));
			Combine(temp, street, Name + "_TownSign", true);
		}

		// W-beams on posts along the road, and an invisible line across it behind the player's pickup.
		private static void Guardrails(Transform street)
		{
			var temp = new GameObject("RailTemp");
			var id = Quaternion.identity;
			foreach (float side in new[] { -1f, 1f })
			{
				float z = side * Rail;
				foreach (float y in new[] { 0.5f, 0.68f })
					Primitive(PrimitiveType.Cube, "Beam", temp.transform, _steel, new Vector3(StreetFloorEnd * 0.5f + 0.2f, FloorY + y, z), id,
						new Vector3(StreetFloorEnd - 0.4f, 0.13f, 0.07f));
				for (float x = 1.2f; x < StreetFloorEnd; x += 2.6f)
					Primitive(PrimitiveType.Cube, "Post", temp.transform, _housing, new Vector3(x, FloorY + 0.36f, z + side * 0.1f), id, new Vector3(0.12f, 0.72f, 0.12f));
				var rail = Child(street, "RailBlock");
				rail.position = V(StreetFloorEnd * 0.5f, z);
				Solid(rail.gameObject, new Vector3(0f, 0.5f, 0f), new Vector3(StreetFloorEnd, 1f, 0.4f), false);
			}
			Combine(temp, street, Name + "_Guardrails", false);
			var end = Child(street, "EndBlock");
			end.position = V(StreetEnd, 0f);
			Solid(end.gameObject, new Vector3(0f, 1f, 0f), new Vector3(0.6f, 2f, Rail * 2f), true);
		}

		// Three lanes of cars nose to tail, the sheriff's across the first two, one gap past it: the pistol lies right there, so it
		// can't be missed. Fixed places (not in the "Cars" group: VehicleGapFixer must not touch them).
		private static void Jam(Transform street, SoftMesh meshes)
		{
			var jam = Child(street, "Jam");
			Car(jam, "Sheriff_Cruiser_Lights", 5.2f, -3.45f, 6f);
			Car(jam, "Sedan_Navy", 4.9f, 3.85f, 173f);
			// The corners at the guardrails: shut by heaps of things people threw out of their cars.
			var heaps = new GameObject("Heaps");
			int bag = 0;
			foreach (var (x, z) in new[] { (5f, -7.1f), (5.1f, 6.9f) })
			{
				foreach (var (dx, y, dz, yaw) in new[]
				         {
					         (0.1f, 0f, -0.62f, 12f), (-0.1f, 0f, -0.05f, 80f), (0.12f, 0f, 0.55f, 160f), (0f, 0.28f, -0.4f, 40f), (0.05f, 0.28f, 0.3f, 105f), (0f, 0.56f, -0.05f, 15f),
				         })
					Bag(heaps.transform, V(x + dx, z + dz) + Vector3.up * y, Quaternion.Euler(0f, yaw + bag * 7f, 0f), 1.15f, bag++);
				var block = Child(jam, "CornerBlock");
				block.position = V(x, z);
				Solid(block.gameObject, new Vector3(0f, 0.5f, 0f), new Vector3(0.8f, 1f, 1.9f), false);
			}
			Combine(heaps, jam, Name + "_Heaps", false);
			foreach (var (name, x, z, yaw) in new[]
			         {
				         ("Sedan_Red", 11.6f, -4.7f, 268f), ("Sedan_Silver", 12.8f, 0.5f, 275f), ("Truck_Mail", 12f, 5f, 269f),
				         ("Sedan_Silver", 18.6f, -4.5f, 273f), ("Sedan_Red", 19.6f, 0.6f, 267f), ("Sedan_Navy", 19.2f, 5f, 271f),
			         })
			{
				var car = Car(jam, name, x, z, yaw);
				Dress(car, x);
				if (name.StartsWith("Sedan"))
					foreach (float s in new[] { -1f, 1f }) // the tail lamps of VehicleBuilder's sedan
						Glow(car.transform, _tailLight, new Vector3(s * 0.545f, 0.815f, -1.99f), 0f, 0.24f, 0.12f);
			}

			// Ray's pickup, the last one: just stopped, the lights are on. The same lamps as in cutscene K1.
			var pickup = Car(jam, "Pickup_Ray", PickupX, PickupZ, 272f).transform;
			var cone = WinterLevelBuilder.BeamMesh();
			foreach (float s in new[] { -1f, 1f })
			{
				Glow(pickup, _headlight, new Vector3(s * 0.57f, 0.853f, 1.612f), 180f, 0.175f, 0.17f);
				MeshChild(pickup, "Beam", cone, _beam, new Vector3(s * 0.57f, 0.85f, 1.64f), Quaternion.Euler(3f, 0f, 0f));
			}
			MeshChild(pickup, "TailLights", meshes.Keep(VehicleBuilder.CompactTailGlow()), _tailLight, Vector3.zero, Quaternion.identity);
			var front = PointLight(pickup, "Headlights", default, new Color(1f, 0.88f, 0.66f), 55f, 22f);
			front.type = LightType.Spot;
			front.spotAngle = 62f;
			front.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.9f, 1.8f), Quaternion.Euler(7f, 0f, 0f));
			PointLight(pickup, "TailGlow", default, new Color(1f, 0.12f, 0.06f), 2.4f, 4f).transform.localPosition = new Vector3(0f, 0.7f, -3.5f);
		}

		internal static void Glow(Transform car, Material m, Vector3 at, float yaw, float w, float h)
		{
			var go = Primitive(PrimitiveType.Quad, "Lamp", car, m, at, Quaternion.Euler(0f, yaw, 0f), new Vector3(w, h, 1f));
			go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}

		internal static void MeshChild(Transform parent, string name, Mesh mesh, Material m, Vector3 at, Quaternion rotation)
		{
			var go = Child(parent, name).gameObject;
			go.transform.SetLocalPositionAndRotation(at, rotation);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = m;
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.receiveShadows = false;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}

		// Five heaps of broken concrete across the road just inside the portal, from the middle to the sides.
		private static void Collapse(Level l, System.Random random)
		{
			float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
			var root = Child(l.Mission, "CaveIn");
			root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var order = new[] { 2, 1, 3, 0, 4 };
			float band = (Face * 2f - 0.8f) / order.Length;
			var slabs = new Transform[order.Length];
			for (int k = 0; k < order.Length; k++)
			{
				var slab = slabs[k] = Child(root, $"Slab_{k + 1}");
				slab.position = V(CaveInX, -Face + 0.4f + band * (order[k] + 0.5f));
				var temp = new GameObject("SlabTemp");
				for (int i = 0; i < 15; i++)
				{
					float r = i / 14f, s = R(0.7f, 2.1f); // r: 0 = at the portal (piled up), 1 = the inner edge
					Primitive(PrimitiveType.Cube, "Chunk", temp.transform, _rubble,
						new Vector3(1.5f - r * 3f, s * 0.2f + (1f - r) * R(0.8f, 2.4f), R(-0.5f, 0.5f) * band),
						Quaternion.Euler(R(-32f, 32f), R(0f, 360f), R(-32f, 32f)), new Vector3(s, s * 0.45f, s * 0.8f));
				}
				var baked = Combine(temp, slab, $"{Name}_Slab_{k + 1}", false);
				baked.transform.localPosition = Vector3.zero;
			}
			var block = Child(root, "Block");
			block.position = V(CaveInX, 0f);
			Solid(block.gameObject, new Vector3(0f, 0.9f, 0f), new Vector3(4.2f, 1.8f, HalfW * 2f), true);
			var so = new SerializedObject(root.gameObject.AddComponent<TunnelCollapse>());
			so.FindProperty("_height").floatValue = 4f; // higher slabs would fall right past the camera
			so.FindProperty("_fallTime").floatValue = 0.42f;
			so.FindProperty("_stage").intValue = (int)DifficultyLevel.level2;
			so.FindProperty("_block").objectReferenceValue = block.gameObject;
			var list = so.FindProperty("_slabs");
			list.arraySize = slabs.Length;
			for (int i = 0; i < slabs.Length; i++)
				list.GetArrayElementAtIndex(i).objectReferenceValue = slabs[i];
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static void BuildCollapseEffects()
		{
			const string dust = "Assets/Epic Toon FX/Prefabs/Environment/Dust/DustDirtyPoof.prefab";
			const string stones = "Assets/Epic Toon FX/Prefabs/Combat/Giblets/GibletExplodeStone.prefab";
			SwarmsLevelBuilder.BuildEffect("TunnelCollapse", ECS.MissionSystem.CollapseEffectId, 3.2f, CollapseSound, 1f, (dust, 6f), (stones, 3f));
			SwarmsLevelBuilder.BuildEffect("TunnelDust", ECS.MissionSystem.CollapseDustId, 2f, null, 1f, (dust, 5f));
		}

		private static void StreetLight(Level l, NightLighting lighting)
		{
			var line = Child(l.Mission, "OutdoorLight");
			line.SetPositionAndRotation(V(-1f, 0f), Quaternion.Euler(0f, 90f, 0f));
			var outdoor = line.gameObject.AddComponent<OutdoorLight>();
			SetField(outdoor, "_lighting", lighting);
			SetField(outdoor, "_roof", _roofRenderer);
			SetField(outdoor, "_look", StreetNight);
			EditorUtility.SetDirty(outdoor);
		}

		/// <summary>The night outside the tunnel, the same on both its ends (the next level: HighwayLevelBuilder).</summary>
		internal static readonly NightLighting.Look StreetNight = new()
		{
			Sun = new Color(0.58f, 0.68f, 1f),
			SunIntensity = 0.75f,
			Sky = new Color(0.17f, 0.21f, 0.35f),
			Equator = new Color(0.13f, 0.15f, 0.25f),
			Ground = new Color(0.07f, 0.07f, 0.1f),
			Fog = new Color(0.028f, 0.036f, 0.065f),
			FogDensity = 0.013f,
		};
		internal static readonly Color LampColor = new(1f, 0.74f, 0.45f);

		// ================================================================== lines (created once, then edited in the Inspector)

		internal static DialogueConfig RayLines(string name, params string[] lines)
		{
			var ray = WinterLevelBuilder.Hero();
			var script = new (DialogueSpeaker, string)[lines.Length];
			for (int i = 0; i < lines.Length; i++)
				script[i] = (ray, lines[i]);
			return WinterLevelBuilder.Dialogue($"{DialogueFolder}/{name}.asset", script);
		}

		private static DialogueConfig ArrivalLines() => RayLines("Tunnel_Arrival",
			"Приехали. Пробка. В час ночи. В Мапплберри.",
			"Фары горят, ключи в замках — и ни души.",
			"Джоди на том конце тоннеля. Ладно, пешком быстрее.");

		private static DialogueConfig PistolLines() => RayLines("Tunnel_Pistol",
			"Шериф бросил машину. И пистолет. Шерифы так не делают.",
			"Одолжу. Верну лично в руки.");

		private static DialogueConfig CaveInLines() => RayLines("Tunnel_CaveIn",
			"Отлично. Назад дороги нет.",
			"Эй! Есть тут кто живой?..");

		private static DialogueConfig FirstZombiesLines() => RayLines("Tunnel_FirstZombies",
			"О, человек! Мужик, там въезд завалило, ты не в курсе…",
			"Так. Ближе не надо. У меня пистолет! Не мой, но заряженный.");

		private static DialogueConfig FirstBiteLines() => RayLines("Tunnel_FirstBite",
			"Укусил. Он меня укусил!");

		private static DialogueConfig FirstShotLines() => RayLines("Tunnel_FirstShot",
			"Мистер шериф, честно: он напал на меня первым!");
	}
}
