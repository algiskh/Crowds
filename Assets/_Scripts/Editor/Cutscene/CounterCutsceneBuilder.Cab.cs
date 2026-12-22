using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The cab and the saloon of Motorhome_Cream seen through the windshield, and what passes outside. The floor of the cab is y = 0, the
	// ground GroundY; it drives toward +Z, the driver sits at −X.
	public static partial class CounterCutsceneBuilder
	{
		private const float GroundY = -0.62f, TableY = 0.75f;
		private static readonly Vector3 RaySeat = new(-0.55f, 0.5f, 1.86f), JodySeat = new(0.55f, 0.5f, 1.86f), BenchSeat = new(0.52f, 0.47f, -0.36f);

		// The windshield: its lower and upper edge (y, z), the way up along it and outward.
		private static readonly Vector2 GlassLow = new(0.76f, 2.72f), GlassTop = new(1.56f, 2.2f);
		private static readonly Vector3 GlassUp = new Vector3(0f, GlassTop.x - GlassLow.x, GlassTop.y - GlassLow.y).normalized, GlassOut = new(0f, -GlassUp.z, GlassUp.y);
		private const float StrokeH = 0.055f;

		// The wipers, in the axes of the glass: both lie to the same side and go up together.
		private static readonly float[] WiperX = { -0.85f, 0.02f };
		private static readonly float WiperY = -Vector2.Distance(GlassLow, GlassTop) * 0.5f + 0.015f;
		private static readonly Vector2 WiperAngles = new(2f, 96f);
		private static readonly Vector2 WiperBlade = new(0.14f, 0.86f); // long ones: what they leave wet is only the corners
		private const float WiperSwing = 0.75f;

		private const float WheelR = 0.19f;
		private static readonly Vector3 WheelAt = new(-0.55f, 0.86f, 2.27f), WheelAxis = new Vector3(0f, 0.55f, -0.83f).normalized, WheelUp = new Vector3(0f, 0.83f, 0.55f).normalized;

		private static readonly Vector3 SignAt = new(4.3f, 2.5f, 30f);

		private static SoftMesh _soft;
		private static Transform _wheel, _glass, _table;
		private static Material _lipstick;

		private static T Asset<T>(string path) where T : Object
		{
			var asset = AssetDatabase.LoadAssetAtPath<T>(path);
			if (asset == null)
				Debug.LogError($"{Log} No {path}.");
			return asset;
		}

		private static Material Cut(string name) => Asset<Material>($"Assets/_Materials/Cutscene/{name}.mat");
		private static Material Plain(string name, float r, float g, float b) => RoofCutsceneBuilder.Plain("Counter_" + name, new Color(r, g, b));

		private static Material Glow(string name, Color color)
		{
			var m = Own("Counter_" + name, "Universal Render Pipeline/Unlit");
			m.SetColor("_BaseColor", color);
			EditorUtility.SetDirty(m);
			return m;
		}

		// A picture on the glass: white with alpha, tinted. Repeats each metre.
		private static Material Film(string name, string picture, Color color, bool add)
		{
			var m = Own("Counter_" + name, "Universal Render Pipeline/Particles/Unlit");
			m.SetTexture("_BaseMap", Asset<Texture2D>(picture));
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_Blend", add ? 2f : 0f);
			m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
			m.SetFloat("_DstBlend", (float)(add ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
			m.SetFloat("_ZWrite", 0f);
			m.SetFloat("_Cull", (float)CullMode.Off);
			m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			m.SetOverrideTag("RenderType", "Transparent");
			m.renderQueue = (int)RenderQueue.Transparent;
			EditorUtility.SetDirty(m);
			return m;
		}

		private static GameObject Solid(string name, Transform parent, Material m, Mesh mesh, Vector3 at, Vector3 euler = default, bool shadows = true)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(euler));
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = m;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
			return go;
		}

		private static GameObject Soft(string name, Transform parent, Material m, Vector3 at, Vector3 size, float radius = 0.015f, Vector3 euler = default, bool shadows = true) =>
			Solid(name, parent, m, _soft.RoundedBox(size, radius, 2), at, euler, shadows);

		private static CutsceneMover Move(Component thing, params CutsceneMover.Key[] keys)
		{
			var mover = thing.gameObject.AddComponent<CutsceneMover>();
			mover.Keys = keys;
			Movers.Add(mover);
			return mover;
		}

		private static void Show(GameObject go, float from, float to)
		{
			var mover = go.AddComponent<CutsceneMover>();
			mover.Shown = new Vector2(from, to);
			Movers.Add(mover);
		}

		// Goes by so far in so many seconds, over and over.
		private static void Loop(Component thing, Vector3 from, Vector3 way, float period, float start = 0f)
		{
			var keys = new System.Collections.Generic.List<CutsceneMover.Key>();
			for (float t = start - period; t < T.Finish + period; t += period)
			{
				keys.Add(K(t, from, cut: true, go: true));
				keys.Add(K(t + period * 0.9999f, from + way, go: true));
			}
			Move(thing, keys.ToArray());
		}

		// ------------------------------------------------------------------ strokes

		private static Vector3 Glass(float x, float y) => new(x, y, Mathf.LerpUnclamped(GlassLow.y, GlassTop.y, (y - GlassLow.x) / (GlassTop.x - GlassLow.x)));

		// From her side to his, in fives: four upright ones and one across them. index from 0; the middle of the stroke.
		private static Vector3 StrokeAt(int index)
		{
			int five = index / 5, i = index % 5;
			float x = 0.25f - five * 0.054f - (i < 4 ? i * 0.0095f : 0.0143f);
			return Glass(x, 1.28f + 0.004f * Mathf.Sin(index * 2.3f));
		}

		// A piece of a stroke, from and to = 0..1 from its top down. Uneven like a hand's.
		private static GameObject Stroke(Vector3 middle, float from, float to, int seed, bool across = false)
		{
			const int rows = 6;
			var mesh = new Mesh { name = $"Stroke_{seed}_{from:0.00}_{middle.x:0.000}" };
			var v = new Vector3[(rows + 1) * 2];
			var n = new Vector3[v.Length];
			var t = new int[rows * 6];
			for (int i = 0; i <= rows; i++)
			{
				float k = Mathf.Lerp(from, to, i / (float)rows), y = (0.5f - k) * StrokeH;
				float wide = 0.0021f * (1f + 0.35f * (Mathf.PerlinNoise(seed * 1.7f, k * 5f) - 0.5f)) * Mathf.Clamp01(0.55f + 8f * Mathf.Min(k, 1f - k));
				float x = across ? (k - 0.5f) * 0.044f : 0.0028f * (Mathf.PerlinNoise(k * 2f, seed * 2.9f) - 0.5f) + (k - 0.5f) * 0.006f * Mathf.Sin(seed * 4.1f);
				if (across)
					y *= 0.62f;
				v[i * 2] = new Vector3(x - wide, y - (across ? wide : 0f), 0f);
				v[i * 2 + 1] = new Vector3(x + wide, y + (across ? wide : 0f), 0f);
				n[i * 2] = n[i * 2 + 1] = Vector3.forward;
				if (i < rows)
					new[] { i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 1, i * 2 + 3, i * 2 + 2 }.CopyTo(t, i * 6);
			}
			mesh.vertices = v;
			mesh.normals = n;
			mesh.uv = new Vector2[v.Length];
			mesh.triangles = t;
			var go = Solid("Stroke", _glass, _lipstick, _soft.Keep(mesh), Vector3.zero, default, false);
			go.transform.position = middle - GlassOut * 0.003f;
			return go;
		}

		// ------------------------------------------------------------------ cab

		private static void Cab(Transform root)
		{
			Material paint = Plain("Paint", 0.8f, 0.75f, 0.64f), rubber = Plain("Rubber", 0.035f, 0.035f, 0.04f), dash = Plain("Dash", 0.17f, 0.14f, 0.125f), dashTop = Plain("DashTop", 0.1f, 0.085f, 0.08f),
				seat = Plain("Seat", 0.36f, 0.25f, 0.18f), seatSide = Plain("SeatSide", 0.27f, 0.18f, 0.13f), lining = Plain("Lining", 0.62f, 0.55f, 0.44f), chrome = Cut("Room_Metal");
			var m = Own("Counter_MarkerBody", "Universal Render Pipeline/Lit");
			m.SetColor("_BaseColor", new Color(0.75f, 0.07f, 0.1f));
			EditorUtility.SetDirty(m);
			_lipstick = Glow("Stroke" + _part, _part switch { 1 => new Color(1f, 0.05f, 0.1f), 2 => new Color(0.36f, 0.025f, 0.045f), 3 => new Color(0.62f, 0.04f, 0.08f), _ => new Color(0.5f, 0.035f, 0.065f) });
			_lipstick.SetFloat("_Cull", (float)CullMode.Off);

			// The frame of the windshield, the front of the bunk over it, the hood below.
			_glass = Child(root, "Glass");
			_glass.SetPositionAndRotation(Glass(0f, 1.15f), Quaternion.LookRotation(GlassOut, GlassUp));
			float tall = Vector2.Distance(GlassLow, GlassTop);
			foreach (float s in new[] { -1f, 1f })
			{
				Soft("Pillar", _glass, paint, new Vector3(1.03f * s, 0f, 0.01f), new Vector3(0.13f, tall + 0.1f, 0.09f), 0.03f);
				Soft("Seal", _glass, rubber, new Vector3(0.957f * s, 0f, 0.012f), new Vector3(0.028f, tall, 0.05f), 0.01f);
			}
			Soft("Seal", _glass, rubber, new Vector3(0f, tall * 0.5f, 0.012f), new Vector3(1.96f, 0.035f, 0.05f), 0.01f);
			Soft("Seal", _glass, rubber, new Vector3(0f, -tall * 0.5f, 0.012f), new Vector3(1.96f, 0.035f, 0.05f), 0.01f);
			Soft("Bunk", root, paint, new Vector3(0f, 1.98f, 2.03f), new Vector3(2.44f, 0.78f, 1.36f), 0.1f);
			Soft("Cowl", root, paint, new Vector3(0f, 0.66f, 2.84f), new Vector3(2.06f, 0.16f, 0.26f), 0.03f, new Vector3(6f, 0f, 0f));
			Soft("Hood", root, paint, new Vector3(0f, 0.56f, 3.2f), new Vector3(2f, 0.2f, 0.72f), 0.06f, new Vector3(14f, 0f, 0f));
			for (int i = 0; i < 2; i++) // wipers
			{
				var pivot = Child(_glass, "Wiper");
				pivot.localPosition = new Vector3(WiperX[i], WiperY, 0.04f);
				Soft("Arm", pivot, rubber, new Vector3(0.27f, 0f, 0f), new Vector3(0.54f, 0.014f, 0.012f), 0.004f, default, false);
				Soft("Blade", pivot, rubber, new Vector3((WiperBlade.x + WiperBlade.y) * 0.5f, 0.012f, -0.008f), new Vector3(WiperBlade.y - WiperBlade.x, 0.02f, 0.01f), 0.004f, default, false);
				if (_part != 3)
					pivot.localRotation = Quaternion.Euler(0f, 0f, WiperAngles.x);
				else
				{
					var keys = new System.Collections.Generic.List<CutsceneMover.Key>();
					for (int k = 0; k * WiperSwing < T.Finish + 1f; k++)
						keys.Add(K(k * WiperSwing, pivot.localPosition, new Vector3(0f, 0f, k % 2 == 0 ? WiperAngles.x : WiperAngles.y), stop: true));
					Move(pivot, keys.ToArray());
				}
			}

			// Dashboard, doors with open air above them.
			Soft("Dash", root, dash, new Vector3(0f, 0.5f, 2.52f), new Vector3(1.94f, 0.38f, 0.42f), 0.05f);
			Soft("Dash top", root, dashTop, new Vector3(0f, 0.7f, 2.55f), new Vector3(1.94f, 0.07f, 0.44f), 0.03f);
			Soft("Cluster", root, dashTop, new Vector3(WheelAt.x, 0.745f, 2.46f), new Vector3(0.42f, 0.1f, 0.2f), 0.04f);
			foreach (float s in new[] { -1f, 1f })
			{
				Soft("Door", root, dash, new Vector3(1f * s, 0.5f, 2.05f), new Vector3(0.07f, 0.95f, 1.35f), 0.03f);
				Soft("Door top", root, rubber, new Vector3(1f * s, 0.985f, 2.05f), new Vector3(0.08f, 0.03f, 1.35f), 0.01f);
				Soft("Post", root, lining, new Vector3(1f * s, 1.2f, 1.4f), new Vector3(0.09f, 0.8f, 0.12f), 0.03f);
			}
			// The wheel and its column.
			var column = Child(root, "Column");
			column.SetPositionAndRotation(WheelAt, Quaternion.LookRotation(WheelAxis, WheelUp));
			Primitive(PrimitiveType.Cylinder, "Shaft", column, rubber, new Vector3(0f, 0f, -0.17f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.07f, 0.3f, 0.07f));
			_wheel = Child(column, "Wheel");
			Solid("Rim", _wheel, rubber, Torus(WheelR, 0.0145f), Vector3.zero);
			Soft("Hub", _wheel, rubber, new Vector3(0f, -0.01f, -0.015f), new Vector3(0.15f, 0.1f, 0.04f), 0.018f);
			Soft("Spoke", _wheel, rubber, new Vector3(0f, -0.005f, -0.008f), new Vector3(WheelR * 1.96f, 0.032f, 0.016f), 0.007f);
			Soft("Spoke", _wheel, rubber, new Vector3(0f, -WheelR * 0.5f, -0.008f), new Vector3(0.034f, WheelR * 0.95f, 0.016f), 0.007f);
			if (_part < 4)
			{
				var keys = new System.Collections.Generic.List<CutsceneMover.Key>();
				for (int i = 0; i * 0.8f < T.Finish + 1f; i++)
					keys.Add(K(i * 0.8f, Vector3.zero, new Vector3(0f, 0f, (Mathf.PerlinNoise(i * 0.63f, _part * 7.1f) - 0.5f) * 13f)));
				Move(_wheel, keys.ToArray());
			}
			// The seats.
			foreach (float x in new[] { RaySeat.x, JodySeat.x })
			{
				Soft("Cushion", root, seat, new Vector3(x, 0.42f, 1.9f), new Vector3(0.54f, 0.17f, 0.56f), 0.06f);
				Soft("Base", root, rubber, new Vector3(x, 0.17f, 1.88f), new Vector3(0.4f, 0.34f, 0.44f), 0.02f);
				Soft("Back", root, seat, new Vector3(x, 0.79f, 1.6f), new Vector3(0.46f, 0.68f, 0.13f), 0.06f, new Vector3(-9f, 0f, 0f));
				foreach (float s in new[] { -1f, 1f })
					Soft("Side", root, seatSide, new Vector3(x + 0.225f * s, 0.77f, 1.625f), new Vector3(0.1f, 0.6f, 0.16f), 0.045f, new Vector3(-9f, 0f, 0f));
				Soft("Headrest", root, seat, new Vector3(x, 1.235f, 1.53f), new Vector3(0.27f, 0.17f, 0.1f), 0.045f, new Vector3(-9f, 0f, 0f));
			}
			// A paper tree that swings under the mirror, in the first two Bob's coffee mug on the dashboard.
			Soft("Mirror", root, rubber, new Vector3(0f, 1.46f, 2.16f), new Vector3(0.24f, 0.065f, 0.025f), 0.012f);
			var tree = Child(root, "Paper tree");
			tree.position = new Vector3(0.015f, 1.43f, 2.17f);
			Soft("String", tree, lining, new Vector3(0f, -0.03f, 0f), new Vector3(0.002f, 0.06f, 0.002f), 0.0005f, default, false);
			var green = Plain("PaperTree", 0.1f, 0.33f, 0.15f);
			for (int i = 0; i < 3; i++)
				Soft("Paper", tree, green, new Vector3(0f, -0.067f - i * 0.016f, 0f), new Vector3(0.022f + i * 0.013f, 0.017f, 0.003f), 0.0014f, default, false);
			if (_part < 4)
			{
				var keys = new System.Collections.Generic.List<CutsceneMover.Key>();
				for (int i = 0; i * 0.42f < T.Finish + 1f; i++)
					keys.Add(K(i * 0.42f, tree.localPosition, new Vector3((i % 2 * 2 - 1) * (2f + 5f * Mathf.PerlinNoise(i * 0.37f, 3f)), 0f, (Mathf.PerlinNoise(i * 0.5f, 9f) - 0.5f) * 14f)));
				Move(tree, keys.ToArray());
			}
			if (_part < 3) // later it is gone from there
			{
				var mug = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>("Assets/_Prefabs/Props/Diner/Mug.prefab"), root);
				mug.transform.SetPositionAndRotation(new Vector3(0.62f, DashY, 2.5f), Quaternion.Euler(0f, 150f, 0f));
			}

			for (int i = 0; i < Parts[_part - 1].strokes - (_part < 4 ? 1 : 0); i++)
				Stroke(StrokeAt(i), 0f, 1f, i, i % 5 == 4);
			if (_part == 4) // the hours of the night
				for (int i = 41; i < 46; i++)
					Show(Stroke(StrokeAt(i), 0f, 1f, i, i % 5 == 4), T.Dawn, T.Finish + 1f);
			Films();
			Saloon(Child(root, "Saloon"));
		}

		private static Mesh Torus(float radius, float thick)
		{
			const int around = 48, across = 10;
			var mesh = new Mesh { name = "Torus" };
			var v = new Vector3[around * across];
			var n = new Vector3[v.Length];
			var t = new int[v.Length * 6];
			for (int i = 0; i < around; i++)
				for (int j = 0; j < across; j++)
				{
					float a = i * Mathf.PI * 2f / around, b = j * Mathf.PI * 2f / across;
					var way = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
					int k = i * across + j, i1 = (i + 1) % around * across, j1 = (j + 1) % across;
					n[k] = way * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
					v[k] = way * radius + n[k] * thick;
					new[] { k, i1 + j, i1 + j1, k, i1 + j1, i * across + j1 }.CopyTo(t, k * 6);
				}
			mesh.vertices = v;
			mesh.normals = n;
			mesh.uv = new Vector2[v.Length];
			mesh.triangles = t;
			return _soft.Keep(mesh);
		}

		// A plate with the picture repeated dense times a metre: the particle shader has no tiling of its own.
		private static Mesh Tiled(float width, float height, float dense)
		{
			var mesh = new Mesh { name = $"Plate_{width}x{height}_{dense}" };
			Vector2 half = new(width * 0.5f, height * 0.5f), uv = new Vector2(width, height) * dense;
			mesh.vertices = new Vector3[] { new(-half.x, -half.y), new(half.x, -half.y), new(half.x, half.y), new(-half.x, half.y) };
			mesh.uv = new Vector2[] { Vector2.zero, new(uv.x, 0f), uv, new(0f, uv.y) };
			mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
			mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
			return _soft.Keep(mesh);
		}

		// What is on the glass and what is mirrored in it. Plates larger than the glass: the hood and the bunk hide the rest.
		private static void Films()
		{
			const string pictures = "Assets/Textures/Cutscene/";
			Transform Plate(string name, Material m, float width, float height, Vector3 at, float dense = 1f)
			{
				return Solid(name, _glass, m, Tiled(width, height, dense), at, default, false).transform;
			}
			switch (_part)
			{
				case 1:
					Loop(Plate("Mirrored sky", Film("MirroredSky", pictures + "glass_sky.png", new Color(0.65f, 0.8f, 1f, 0.055f), true), 2f, 4f, Vector3.zero), new Vector3(0f, -1f, 0.002f), new Vector3(0f, 2f, 0f), 2.2f);
					break;
				case 2:
				{
					// The street lamps run up the glass when they pass.
					foreach (float x in new[] { 0.52f, -0.7f })
					{
						var lamp = Primitive(PrimitiveType.Quad, "Mirrored lamp", _glass, Film("MirroredLamp", "Assets/Textures/Glow_Radial.png", new Color(1f, 0.6f, 0.25f, 0.2f), true), Vector3.zero, Quaternion.identity, new Vector3(0.13f, 0.5f, 1f));
						lamp.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
						Loop(lamp.transform, new Vector3(x * 0.75f, -0.75f, 0.002f), new Vector3(x * 0.5f, 1.6f, 0f), LampPeriod, x > 0f ? 0f : LampPeriod * 0.5f);
					}
					break;
				}
				case 3:
				{
					// The blades wipe it: the shader knows where they are at every moment.
					var water = Own("Counter_WipedGlass", "Crowds/Wiped Glass");
					water.SetTexture("_RunsMap", Asset<Texture2D>(pictures + "glass_runs.png"));
					water.SetVector("_Pivots", new Vector4(WiperX[0], WiperY, WiperX[1], WiperY));
					water.SetVector("_Blade", WiperBlade);
					water.SetVector("_Angles", WiperAngles);
					water.SetFloat("_Swing", WiperSwing);
					EditorUtility.SetDirty(water);
					Plate("Water", water, 2f, 2f, new Vector3(0f, 0f, 0.004f));
					Plate("Mirrored clouds", Film("MirroredClouds", pictures + "glass_sky.png", new Color(0.7f, 0.8f, 0.9f, 0.035f), true), 2f, 2f, new Vector3(0f, 0f, 0.001f));
					break;
				}
			}
		}

		// ------------------------------------------------------------------ the room behind them

		private static void Saloon(Transform r)
		{
			Material wood = Cut("Room_Panelling"), cupboard = Cut("Room_Cabinet"), floor = Cut("Room_Floor"), sofa = Cut("Room_Sofa"), curtain = Cut("Room_Curtain"), metal = Cut("Room_Metal"), dark = Cut("Room_Dark"),
				top = Cut("Diner_TableTop"), vinyl = Cut("Diner_Vinyl"), wall = Plain("Wall", 0.66f, 0.58f, 0.45f), ceiling = Plain("Ceiling", 0.72f, 0.67f, 0.57f), blanket = Plain("Blanket", 0.46f, 0.16f, 0.13f),
				pillow = Plain("Pillow", 0.75f, 0.7f, 0.6f);
			Color day = _part switch { 1 => new Color(1.1f, 1.25f, 1.4f), 2 => new Color(0.02f, 0.026f, 0.055f), 3 => new Color(0.5f, 0.57f, 0.63f), _ => new Color(0.02f, 0.026f, 0.055f) };
			Material pane = Glow("Pane" + _part, day);
			Soft("Floor", r, floor, new Vector3(0f, -0.05f, -0.3f), new Vector3(2.44f, 0.1f, 6.4f));
			Soft("Ceiling", r, ceiling, new Vector3(0f, 2.15f, -1.1f), new Vector3(2.44f, 0.1f, 4.9f));
			foreach (float s in new[] { -1f, 1f })
			{
				Soft("Wall", r, wall, new Vector3(1.22f * s, 1.1f, -1.05f), new Vector3(0.08f, 2.2f, 4.9f));
				Soft("Wainscot", r, wood, new Vector3(1.175f * s, 0.45f, -1.05f), new Vector3(0.03f, 0.9f, 4.8f));
				for (int i = 0; i < 5; i++) // cupboards under the ceiling
				{
					float z = -3f + i * 0.86f;
					Soft("Cupboard", r, wood, new Vector3(1.02f * s, 1.89f, z), new Vector3(0.36f, 0.4f, 0.85f), 0.02f);
					Soft("Cupboard door", r, cupboard, new Vector3(0.835f * s, 1.89f, z), new Vector3(0.02f, 0.33f, 0.77f), 0.008f);
					Soft("Handle", r, metal, new Vector3(0.82f * s, 1.77f, z), new Vector3(0.02f, 0.02f, 0.14f), 0.008f);
				}
				// A window between curtains.
				float at = s < 0f ? -1.5f : -0.5f;
				var glass = Soft("Pane", r, pane, new Vector3(1.175f * s, 1.32f, at), new Vector3(0.02f, 0.5f, 1.1f), 0.005f, default, false);
				if (_part == 4)
				{
					Show(glass, 0f, T.Dawn);
					Show(Soft("Pane", r, Glow("PaneDawn", new Color(0.95f, 0.66f, 0.56f)), glass.transform.localPosition, new Vector3(0.02f, 0.5f, 1.1f), 0.005f, default, false), T.Dawn, T.Finish + 1f);
				}
				foreach (float side in new[] { -1f, 1f })
					for (int i = 0; i < 4; i++)
						Soft("Curtain", r, curtain, new Vector3((1.15f - i % 2 * 0.015f) * s, 1.3f, at + side * (0.56f - i * 0.055f)), new Vector3(0.035f, 0.62f, 0.06f), 0.016f);
			}
			// The back wall and its window: the road runs away there.
			Soft("Back", r, wall, new Vector3(0f, 0.6f, -3.5f), new Vector3(2.44f, 1.2f, 0.08f));
			Soft("Back", r, wall, new Vector3(0f, 1.97f, -3.5f), new Vector3(2.44f, 0.44f, 0.08f));
			foreach (float s in new[] { -1f, 1f })
			{
				Soft("Back", r, wall, new Vector3(0.98f * s, 1.45f, -3.5f), new Vector3(0.5f, 0.6f, 0.08f));
				for (int i = 0; i < 4; i++)
					Soft("Curtain", r, curtain, new Vector3((0.76f - i * 0.055f) * s, 1.46f, -3.43f + i % 2 * 0.015f), new Vector3(0.06f, 0.66f, 0.035f), 0.016f);
			}
			// The driver's side: kitchen, then the sofa with an unmade bed.
			Soft("Kitchen", r, wood, new Vector3(-0.9f, 0.42f, 0.55f), new Vector3(0.56f, 0.84f, 1.2f), 0.02f);
			for (int i = 0; i < 2; i++)
				Soft("Kitchen door", r, cupboard, new Vector3(-0.61f, 0.42f, 0.26f + i * 0.58f), new Vector3(0.02f, 0.68f, 0.52f), 0.008f);
			Soft("Counter", r, top, new Vector3(-0.89f, 0.86f, 0.55f), new Vector3(0.6f, 0.04f, 1.24f), 0.015f);
			Soft("Sink", r, metal, new Vector3(-0.9f, 0.878f, 0.75f), new Vector3(0.36f, 0.015f, 0.46f), 0.007f);
			Soft("Tap", r, metal, new Vector3(-1.07f, 0.98f, 0.75f), new Vector3(0.025f, 0.2f, 0.025f), 0.01f);
			Soft("Tap", r, metal, new Vector3(-1.0f, 1.07f, 0.75f), new Vector3(0.16f, 0.025f, 0.025f), 0.01f);
			Soft("Kettle", r, blanket, new Vector3(-0.88f, 0.97f, 0.28f), new Vector3(0.17f, 0.17f, 0.17f), 0.07f);
			Soft("Sofa", r, sofa, new Vector3(-0.82f, 0.22f, -1.55f), new Vector3(0.74f, 0.42f, 2.3f), 0.06f);
			for (int i = 0; i < 3; i++)
				Soft("Sofa back", r, sofa, new Vector3(-1.08f, 0.66f, -2.3f + i * 0.76f), new Vector3(0.18f, 0.5f, 0.74f), 0.07f);
			Soft("Blanket", r, blanket, new Vector3(-0.76f, 0.46f, -1.25f), new Vector3(0.66f, 0.09f, 1.1f), 0.04f, new Vector3(0f, 7f, 2f));
			Soft("Blanket edge", r, blanket, new Vector3(-0.44f, 0.28f, -1.2f), new Vector3(0.05f, 0.36f, 0.9f), 0.024f, new Vector3(0f, 5f, -6f));
			Soft("Pillow", r, pillow, new Vector3(-0.8f, 0.5f, -2.35f), new Vector3(0.5f, 0.14f, 0.36f), 0.065f, new Vector3(8f, 12f, 0f));
			// Her side: the table with a bench, behind it the refrigerator.
			_table = Child(r, "Table");
			Soft("Table top", _table, top, new Vector3(0.72f, TableY - 0.02f, 0.17f), new Vector3(0.86f, 0.04f, 0.6f), 0.018f);
			Primitive(PrimitiveType.Cylinder, "Table leg", _table, metal, new Vector3(0.74f, 0.37f, 0.17f), Quaternion.identity, new Vector3(0.07f, 0.72f, 0.07f));
			Soft("Bench", r, vinyl, new Vector3(0.72f, 0.23f, -0.4f), new Vector3(0.86f, 0.46f, 0.48f), 0.05f);
			Soft("Bench back", r, vinyl, new Vector3(0.72f, 0.74f, -0.7f), new Vector3(0.86f, 0.56f, 0.13f), 0.055f, new Vector3(-6f, 0f, 0f));
			Soft("Refrigerator", r, cupboard, new Vector3(0.86f, 0.78f, -1.4f), new Vector3(0.6f, 1.56f, 0.7f), 0.03f);
			Soft("Wardrobe", r, wood, new Vector3(0.86f, 0.84f, -2.5f), new Vector3(0.62f, 1.7f, 1.2f), 0.02f);
			if (_part == 3)
				Supplies(Child(r, "Supplies"));
			if (_part == 4)
			{
				Supplies(Child(r, "Supplies"));
				var mug = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>("Assets/_Prefabs/Props/Diner/Mug.prefab"), _table);
				mug.transform.SetPositionAndRotation(new Vector3(0.93f, TableY, 0.2f), Quaternion.Euler(0f, 40f, 0f));
				Soft("Notes", _table, pillow, new Vector3(0.86f, TableY + 0.004f, 0.0f), new Vector3(0.2f, 0.008f, 0.28f), 0.002f, new Vector3(0f, 20f, 0f));
				var shade = Soft("Lamp", r, Glow("LampOn", new Color(3f, 1.9f, 0.95f)), new Vector3(0.6f, 2.07f, 0.3f), new Vector3(0.3f, 0.05f, 0.3f), 0.02f, default, false);
				Show(shade, 0f, T.Off);
				Show(Lamp("LampLight", r, LightType.Point, new Vector3(0.5f, 1.72f, 0.5f), new Color(1f, 0.68f, 0.38f), 2.8f, 4.2f, true).gameObject, 0f, T.Off);
				Noises.Add(new CutscenePlayer.Noise { Clip = Asset<AudioClip>("Assets/_Sounds/Cutscene/phone_click.ogg"), Time = T.Off, Volume = 0.5f });
				// The lamp of the parking lot finds him through the glass.
				Show(Lamp("LotLight", r, LightType.Point, new Vector3(-1.5f, 2.3f, 4.6f), new Color(0.5f, 0.66f, 1f), 3.4f, 7f).gameObject, 0f, T.Dawn);
				Show(Lamp("DawnFill", r, LightType.Point, new Vector3(0.2f, 1.5f, 1.1f), new Color(1f, 0.78f, 0.66f), 1.3f, 3.6f).gameObject, T.Dawn, T.Finish + 1f);
			}
			else if (_part == 2)
			{
				Lamp("MoonFill", r, LightType.Point, new Vector3(0.9f, 1.5f, 3.3f), new Color(0.5f, 0.62f, 1f), 0.9f, 3.2f);
				Lamp("DashGlow", r, LightType.Point, new Vector3(WheelAt.x + 0.05f, 0.95f, 2.3f), new Color(0.6f, 0.82f, 0.8f), 0.075f, 1f);
			}
			else
				Lamp("Fill", r, LightType.Point, new Vector3(0f, 1.5f, 3.3f), _part == 1 ? new Color(1f, 0.93f, 0.82f) : new Color(0.75f, 0.85f, 1f), _part == 1 ? 1.6f : 1.5f, 4.5f);
		}

		// What they took from the store (the level before): boxes at the back wall, his rifle on its stock next to them.
		private static void Supplies(Transform r)
		{
			Material Card(string name, string picture, Color tint)
			{
				var m = Plain(name, tint.r, tint.g, tint.b);
				LevelTextures.Apply(m, picture, tint);
				return m;
			}
			Material marked = Card("BoxMarked", LevelTextures.CardboardMarked, new Color(0.87f, 0.79f, 0.7f)), plain = Card("BoxPlain", LevelTextures.CardboardPlain, new Color(0.8f, 0.72f, 0.62f)),
				white = Card("BoxWhite", "Assets/Textures/Order/Carton_White.jpg", new Color(0.92f, 0.92f, 0.9f)), tape = Plain("BoxTape", 0.5f, 0.36f, 0.2f), metal = Cut("Room_Metal");

			// Four sides that stand on y = 0. The marks are in the right lower corner of the 2:1 picture: that corner is on every side, not stretched.
			Mesh Sides(Vector3 size, bool whole, bool inside)
			{
				var mesh = new Mesh { name = $"CardBox_{size.x:0.00}_{size.y:0.00}_{size.z:0.00}_{whole}_{inside}" };
				var v = new List<Vector3>();
				var uv = new List<Vector2>();
				var t = new List<int>();
				for (int i = 0; i < 4; i++)
				{
					var turn = Quaternion.Euler(0f, 90f * i, 0f);
					float wide = i % 2 == 0 ? size.x : size.z, deep = (i % 2 == 0 ? size.z : size.x) * 0.5f - (inside ? 0.004f : 0f);
					float u = whole ? 0f : Mathf.Max(0f, 1f - wide / size.y * 0.5f);
					int k = v.Count;
					foreach (float y in new[] { 0f, 1f })
						foreach (float x in new[] { 0f, 1f }) // seen from outside, left to right
						{
							v.Add(turn * new Vector3((0.5f - x) * wide, y * size.y, deep));
							uv.Add(new Vector2(Mathf.Lerp(u, 1f, x), y));
						}
					t.AddRange(inside ? new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 } : new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
				}
				mesh.SetVertices(v);
				mesh.SetUVs(0, uv);
				mesh.SetTriangles(t, 0);
				mesh.RecalculateNormals();
				return _soft.Keep(mesh);
			}
			Transform Box(string name, Material side, Vector3 at, float yaw, Vector3 size, bool open = false)
			{
				var box = Child(r, name);
				box.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
				Solid("Sides", box, side, Sides(size, side == white, false), Vector3.zero);
				if (open)
				{
					Solid("Inside", box, plain, Sides(size, false, true), Vector3.zero, default, false);
					foreach (float s in new[] { -1f, 1f }) // the flaps hang outward
					{
						Soft("Flap", box, plain, new Vector3(0f, size.y - 0.045f, (size.z * 0.5f + 0.035f) * s), new Vector3(size.x - 0.01f, 0.005f, 0.12f), 0.002f, new Vector3(52f * s, 0f, 0f));
						Soft("Flap", box, plain, new Vector3((size.x * 0.5f + 0.045f) * s, size.y - 0.02f, 0f), new Vector3(0.11f, 0.005f, size.z - 0.01f), 0.002f, new Vector3(0f, 0f, -26f * s));
					}
					return box;
				}
				foreach (float s in new[] { -1f, 1f })
					Soft("Lid", box, side == white ? white : plain, new Vector3(0f, size.y, (size.z * 0.25f + 0.001f) * s), new Vector3(size.x, 0.006f, size.z * 0.5f - 0.003f), 0.002f);
				if (side != white) // its picture has the tape
				{
					Soft("Tape", box, tape, new Vector3(0f, size.y + 0.0035f, 0f), new Vector3(size.x + 0.004f, 0.002f, 0.05f), 0.0008f, default, false);
					foreach (float s in new[] { -1f, 1f })
						Soft("Tape", box, tape, new Vector3((size.x * 0.5f + 0.001f) * s, size.y - 0.035f, 0f), new Vector3(0.002f, 0.075f, 0.05f), 0.0008f, default, false);
				}
				return box;
			}
			if (_part == 3) // before the store: only one, from the motorhome's own things
			{
				Box("Box", marked, new Vector3(-0.12f, 0f, -2.9f), 9f, new Vector3(0.46f, 0.36f, 0.4f));
				return;
			}
			// The aisle between the sofa and the wardrobe, as wide as the camera sees it: x −0.55 … 0.45.
			Box("Box", marked, new Vector3(-0.4f, 0f, -3.22f), 3f, new Vector3(0.46f, 0.36f, 0.4f));
			Box("Box", white, new Vector3(-0.37f, 0.367f, -3.23f), -8f, new Vector3(0.34f, 0.3f, 0.32f));
			Box("Box", marked, new Vector3(0.06f, 0f, -3.28f), -2f, new Vector3(0.4f, 0.4f, 0.28f));
			Box("Box", marked, new Vector3(0.04f, 0.407f, -3.29f), 11f, new Vector3(0.3f, 0.19f, 0.22f));
			var cans = Box("Open box", marked, new Vector3(-0.02f, 0f, -2.87f), 7f, new Vector3(0.38f, 0.23f, 0.28f), true);
			Material red = Cut("Room_CanRed"), blue = Cut("Room_CanBlue");
			for (int i = 0; i < 12; i++)
			{
				var at = new Vector3(-0.132f + i % 4 * 0.088f, 0.15f, -0.088f + i / 4 * 0.088f);
				Primitive(PrimitiveType.Cylinder, "Can", cans, i * 5 % 7 < 3 ? blue : red, at, Quaternion.identity, new Vector3(0.076f, 0.16f, 0.076f));
				Primitive(PrimitiveType.Cylinder, "Can lid", cans, metal, at + Vector3.up * 0.081f, Quaternion.identity, new Vector3(0.071f, 0.004f, 0.071f));
			}

			// The stock on the floor, the muzzle at the back wall, its side to the camera.
			var rifle = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(Asset<GunConfig>("Assets/_Data/Weapons/ARConfig.asset")), r);
			// Without the sky in its metal: at night it would shine with the dawn and be lost against the wall.
			foreach (var part in rifle.GetComponentsInChildren<Renderer>())
			{
				var matt = Own("Counter_Rifle", "Universal Render Pipeline/Lit");
				matt.CopyPropertiesFromMaterial(part.sharedMaterial);
				matt.SetFloat("_EnvironmentReflections", 0f);
				matt.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
				EditorUtility.SetDirty(matt);
				part.sharedMaterial = matt;
			}
			const float lean = 13f * Mathf.Deg2Rad;
			rifle.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(new Vector3(0f, Mathf.Cos(lean), -Mathf.Sin(lean)), Vector3.left));
			var bounds = rifle.GetComponentsInChildren<Renderer>().Select(p => p.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
			rifle.transform.position = new Vector3(0.375f - bounds.center.x, -bounds.min.y, -3.457f - bounds.min.z);
			Debug.Log($"{Log} The rifle at the back wall: {bounds.size:0.00} m.");

			// At night the lamp over the table doesn't get there: a little moon from the back window.
			Show(Lamp("BackMoon", r, LightType.Point, new Vector3(-0.05f, 1.25f, -2.45f), new Color(0.5f, 0.64f, 1f), 0.32f, 2f).gameObject, 0f, T.Dawn);
		}

		// ------------------------------------------------------------------ outside

		private const float LampPeriod = 1.9f;

		private static void World(Transform root)
		{
			Material asphalt = Plain("Asphalt", 0.16f, 0.165f, 0.175f), line = Plain("Line", 0.7f, 0.62f, 0.3f), grass = Plain("Grass", 0.2f, 0.27f, 0.13f), needles = Plain("Needles", 0.1f, 0.17f, 0.1f);
			needles.enableInstancing = true;
			var random = new System.Random(9 + _part);
			float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
			void Flat(Transform on, Material m, float x, float z, float w, float l, float y) =>
				Primitive(PrimitiveType.Quad, "Ground", on, m, new Vector3(x, GroundY + y, z), Quaternion.Euler(90f, 0f, 0f), new Vector3(w, l, 1f)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			var pines = new[] { _soft.Pine(1), _soft.Pine(2), _soft.Pine(3) };
			void Pine(Transform on, float x, float z, int kind, float h, float yaw, float wide, bool shadows) =>
				Solid("Pine", on, needles, pines[kind], new Vector3(x, GroundY - 0.2f, z), new Vector3(0f, yaw, 0f), shadows).transform.localScale = new Vector3(h * wide, h, h * wide);
			Flat(root, grass, 0f, 0f, 300f, 300f, -0.02f);
			if (_part == 4)
			{
				Arena(root, asphalt);
				for (int i = 0; i < 46; i++)
					Pine(root, R(-50f, 50f), R(-44f, -24f), i % 3, R(7f, 12f), R(0f, 360f), R(0.85f, 1.2f), false);
				return;
			}
			Flat(root, asphalt, -1.9f, 0f, 7.8f, 300f, 0f);
			// One stretch of the road over and over; every stretch has the same trees.
			const float stretch = 32f;
			float speed = _part == 3 ? 12f : 16f;
			var way = Child(root, "Goes by");
			var trees = new (float x, float z, int kind, float h, float yaw)[22];
			for (int i = 0; i < trees.Length; i++)
				trees[i] = (i % 2 == 0 ? R(5.2f, 15f) : R(-19f, -8.5f), stretch * (i / 2) / (trees.Length / 2) + R(-1f, 1f), i % 3, R(7f, 12f), R(0f, 360f));
			for (int s = -4; s < 2; s++)
			{
				for (int i = 0; i < 4; i++)
					Flat(way, line, -1.9f, (s + i / 4f) * stretch, 0.14f, 3f, 0.01f);
				foreach (var t in trees)
					Pine(way, t.x, t.z + s * stretch, t.kind, t.h, t.yaw, 1f, _part == 1 && s >= -1);
			}
			Loop(way, Vector3.zero, Vector3.back * stretch, stretch / speed);
			if (_part == 2)
			{
				// A street lamp comes over the hood, its light goes over them and away.
				var light = Lamp("Passing lamp", root, LightType.Point, Vector3.zero, new Color(1f, 0.6f, 0.27f), 16f, 9f, true);
				Loop(light, new Vector3(1.6f, 3.3f, 11f), Vector3.back * 17f, LampPeriod);
			}
			if (_part == 3)
			{
				const float wide = 3f, high = 4f;
				var m = Film("Rain", "Assets/Textures/Cutscene/rain_fall.png", new Color(0.8f, 0.88f, 1f, 0.2f), false);
				var rain = Solid("Rain", root, m, Tiled(wide, high, 1f), Vector3.zero, default, false);
				Loop(rain.transform, new Vector3(0f, 1.8f, 2.95f), Vector3.down, 0.19f);
			}
		}

		// What they see in the morning: a small town's ice arena and its sign (MappleArena_Sign.png, 3:2).
		private static void Arena(Transform root, Material asphalt)
		{
			Material wall = Plain("ArenaWall", 0.55f, 0.56f, 0.58f), blue = Plain("ArenaBlue", 0.08f, 0.17f, 0.42f), roof = Plain("ArenaRoof", 0.33f, 0.36f, 0.4f), post = Plain("SignPost", 0.16f, 0.17f, 0.19f),
				line = Plain("LotLine", 0.65f, 0.65f, 0.62f), door = Glow("ArenaDoor", new Color(1.5f, 1.25f, 0.85f));
			void Flat(Material m, float x, float z, float w, float l, float y) =>
				Primitive(PrimitiveType.Quad, "Lot", root, m, new Vector3(x, GroundY + y, z), Quaternion.Euler(90f, 0f, 0f), new Vector3(w, l, 1f)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			Flat(asphalt, 0f, 10f, 80f, 62f, 0f);
			for (int i = -8; i <= 8; i++)
			{
				Flat(line, i * 3f + 1.5f, 0f, 0.1f, 6f, 0.01f);
				Flat(line, i * 3f + 1.5f, 25f, 0.1f, 6f, 0.01f);
			}
			var hall = Child(root, "Arena");
			hall.position = new Vector3(-5f, GroundY, 44f);
			Soft("Hall", hall, wall, new Vector3(0f, 3f, 0f), new Vector3(46f, 6f, 18f), 0.05f);
			Soft("Stripe", hall, blue, new Vector3(0f, 4.6f, -9.02f), new Vector3(46.1f, 1f, 0.1f), 0.02f);
			Primitive(PrimitiveType.Cylinder, "Vault", hall, roof, new Vector3(0f, 5.6f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(8f, 46f, 18f));
			Soft("Entrance", hall, blue, new Vector3(4f, 1.7f, -10f), new Vector3(9f, 3.4f, 2.4f), 0.05f);
			for (int i = 0; i < 4; i++)
				Soft("Door", hall, door, new Vector3(1.3f + i * 1.8f, 1.35f, -11.22f), new Vector3(1.5f, 2.3f, 0.05f), 0.01f, default, false);

			var sign = Child(root, "Sign");
			sign.position = new Vector3(SignAt.x, 0f, SignAt.z);
			const float w = 4.8f, h = 3.2f;
			Soft("Case", sign, post, new Vector3(0f, SignAt.y, 0.2f), new Vector3(w + 0.25f, h + 0.25f, 0.36f), 0.06f);
			foreach (float s in new[] { -1f, 1f })
				Soft("Post", sign, post, new Vector3(1.9f * s, (GroundY + SignAt.y - h * 0.5f) * 0.5f, 0.2f), new Vector3(0.24f, SignAt.y - h * 0.5f - GroundY + 0.1f, 0.24f), 0.03f);
			var lit = Own("Counter_ArenaSign", "Universal Render Pipeline/Unlit");
			lit.SetTexture("_BaseMap", Asset<Texture2D>("Assets/Textures/Cutscene/MappleArena_Sign.png"));
			lit.SetColor("_BaseColor", new Color(1.15f, 1.12f, 1.05f));
			EditorUtility.SetDirty(lit);
			Primitive(PrimitiveType.Quad, "Picture", sign, lit, new Vector3(0f, SignAt.y, 0.01f), Quaternion.identity, new Vector3(w, h, 1f));
			// The girl is a cardboard cut-out screwed onto the board: it stands on the same base, her head and the raised arm are above it.
			const float tall = 5.5f, wide = tall * 909f / 1506f, left = -w * 0.5f + 2.3f;
			var cut = Asset<Texture2D>("Assets/Textures/Cutscene/MappleArena_Cheerleader.png");
			Material Cut(string name, Texture2D picture, Color color)
			{
				var m = Own(name, "Universal Render Pipeline/Unlit");
				m.shader = Shader.Find("Universal Render Pipeline/Unlit");
				m.SetTexture("_BaseMap", picture);
				m.SetColor("_BaseColor", color);
				m.SetFloat("_AlphaClip", 1f);
				m.SetFloat("_Cutoff", 0.5f);
				m.SetFloat("_Cull", (float)CullMode.Off);
				m.EnableKeyword("_ALPHATEST_ON");
				m.renderQueue = (int)RenderQueue.AlphaTest;
				EditorUtility.SetDirty(m);
				return m;
			}
			float bottom = SignAt.y - h * 0.5f;
			// Damp has bent what stands above the board: one smooth arc toward us, from the height it starts at (left / right edge, m) to the top,
			// `bow` degrees in all. The more it hangs over, the less light from above it gets (painted into the picture).
			const float startLeft = 3.05f, startRight = 3.3f, bow = 84f;
			const int rows = 24;
			var girl = Cut("Counter_ArenaGirl", Shaded(cut, (u, v) =>
			{
				float start = Mathf.Lerp(startLeft, startRight, u);
				return Mathf.Lerp(1f, 0.3f, Mathf.Pow(Mathf.InverseLerp(start, tall, v * tall), 0.85f));
			}), new Color(1.12f, 1.09f, 1.03f));
			var board = Cut("Counter_ArenaGirlEdge", cut, new Color(0.34f, 0.27f, 0.2f));
			// back = how far behind the picture, along the normal: the layers of its thickness.
			Mesh Sheet(string name, float back)
			{
				var points = new List<Vector3>();
				var picture = new List<Vector2>();
				var faces = new List<int>();
				for (int i = 0; i <= rows + 1; i++)
					foreach (float x in new[] { 0f, wide })
					{
						float start = Mathf.Lerp(startLeft, startRight, x / wide), along = Mathf.Max(0, i - 1) / (float)rows * (tall - start);
						float radius = (tall - start) / (bow * Mathf.Deg2Rad), angle = along / radius;
						points.Add(new Vector3(x, i == 0 ? 0f : start + radius * Mathf.Sin(angle), -radius * (1f - Mathf.Cos(angle))) +
						           new Vector3(0f, Mathf.Sin(angle), Mathf.Cos(angle)) * back);
						picture.Add(new Vector2(x / wide, i == 0 ? 0f : (start + along) / tall));
						if (i > 0 && x > 0f)
						{
							int k = points.Count - 1;
							faces.AddRange(new[] { k - 3, k - 1, k, k - 3, k, k - 2 });
						}
					}
				var sheet = new Mesh { name = name };
				sheet.SetVertices(points);
				sheet.SetUVs(0, picture);
				sheet.SetTriangles(faces, 0);
				sheet.RecalculateNormals();
				return _soft.Keep(sheet);
			}
			Solid("Girl", sign, girl, Sheet("Girl", 0f), new Vector3(left, bottom, -0.14f), default, false);
			for (int k = 1; k <= 3; k++)
				Solid("Girl edge", sign, board, Sheet("GirlEdge" + k, 0.015f * k), new Vector3(left + 0.008f * k, bottom, -0.14f), default, false);
			// Her shadow, only where the board is.
			var dim = new Mesh { name = "GirlShadow" };
			float x0 = left + 0.12f, x1 = w * 0.5f, v1 = (h + 0.08f) / tall;
			dim.vertices = new Vector3[] { new(x0, bottom), new(x1, bottom), new(x1, bottom + h), new(x0, bottom + h) };
			dim.uv = new Vector2[] { new(0f, 0.08f / tall), new((x1 - x0) / wide, 0.08f / tall), new((x1 - x0) / wide, v1), new(0f, v1) };
			dim.triangles = new[] { 0, 2, 1, 0, 3, 2 };
			Solid("Girl shadow", sign, Film("ArenaGirlShadow", "Assets/Textures/Cutscene/MappleArena_Cheerleader.png", new Color(0f, 0f, 0f, 0.42f), false), _soft.Keep(dim), Vector3.zero, default, false);
			foreach (float y in new[] { 1.1f }) // what holds it above the board
				Soft("Strut", sign, post, new Vector3(left + wide * 0.5f + 0.1f, bottom + y + 0.9f, 0.12f), new Vector3(0.07f, 2.4f, 0.05f), 0.01f);
			Lamp("SignLight", sign, LightType.Point, new Vector3(0f, 0.4f, -1.5f), new Color(0.85f, 0.9f, 1f), 3f, 7f);
		}

		// A copy of the picture next to it ("…_Shaded.png"), darkened by shade(u, v).
		private static Texture2D Shaded(Texture2D picture, System.Func<float, float, float> shade)
		{
			string from = AssetDatabase.GetAssetPath(picture), to = from.Replace(".png", "_Shaded.png");
			if (AssetDatabase.LoadAssetAtPath<Texture2D>(to) == null)
				AssetDatabase.CopyAsset(from, to); // with its import settings
			var t = new Texture2D(2, 2);
			t.LoadImage(System.IO.File.ReadAllBytes(from));
			var pixels = t.GetPixels32();
			for (int y = 0; y < t.height; y++)
				for (int x = 0; x < t.width; x++)
				{
					float s = shade((x + 0.5f) / t.width, (y + 0.5f) / t.height);
					ref var p = ref pixels[y * t.width + x];
					p = new Color32((byte)(p.r * s), (byte)(p.g * s), (byte)(p.b * s), p.a);
				}
			t.SetPixels32(pixels);
			System.IO.File.WriteAllBytes(to, t.EncodeToPNG());
			Object.DestroyImmediate(t);
			AssetDatabase.ImportAsset(to);
			return Asset<Texture2D>(to);
		}
	}
}
