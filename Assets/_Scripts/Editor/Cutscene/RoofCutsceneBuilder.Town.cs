using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// What lies under the roof of the motorhome. Near: the hillside and a country road with our own cars on it. 700–1200 m away: a small
	/// town of plain boxes (houses with gables, a brick downtown of three or four storeys, a steeple, a water tower, primitive cars), baked
	/// into one mesh without the faces that look away. All the light of a piece of the town (windows, halos of the lamps, their pools) is
	/// one more mesh, switched off at its moment. Two fires of Epic Toon FX. Mountains and the flash behind them.
	/// </summary>
	public static partial class RoofCutsceneBuilder
	{
		private static readonly Vector3 Eye = new(0f, RoofY + 1f, 0f);
		private const float TownY = -118f, PitchX = 78f, PitchZ = 66f, BlockW = 64f, BlockD = 52f, FirstZ = 704f;
		private const int Rows = 8;
		private const string ClunkPath = "Assets/_Sounds/Cutscene/power_clunk.wav", FlashPath = "Assets/_Sounds/Cutscene/far_flash.wav";

		private sealed class Bag
		{
			private readonly List<Vector3> _v = new(), _n = new();
			private readonly List<Vector2> _uv = new();
			private readonly List<Color> _c = new();
			private readonly Dictionary<Material, List<int>> _t = new();

			public int Vertex(Vector3 p, Vector3 n, Vector2 uv, Color c = default)
			{
				_v.Add(p);
				_n.Add(n);
				_uv.Add(uv);
				_c.Add(c);
				return _v.Count - 1;
			}

			public List<int> Of(Material m) => _t.TryGetValue(m, out var list) ? list : _t[m] = new List<int>();

			/// <param name="a">Half an edge, <paramref name="b"/> the other one.</param>
			public void Quad(Material m, Vector3 centre, Vector3 a, Vector3 b, Color c = default)
			{
				var n = Vector3.Cross(b, a).normalized;
				int i = Vertex(centre - a - b, n, Vector2.zero, c);
				Vertex(centre - a + b, n, Vector2.up, c);
				Vertex(centre + a + b, n, Vector2.one, c);
				Vertex(centre + a - b, n, Vector2.right, c);
				Of(m).AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
			}

			public void Floor(Material m, float x0, float x1, float z0, float z1, float y) =>
				Quad(m, new Vector3((x0 + x1) * 0.5f, TownY + y, (z0 + z1) * 0.5f), new Vector3((x1 - x0) * 0.5f, 0f, 0f), new Vector3(0f, 0f, (z1 - z0) * 0.5f));

			public MeshRenderer Make(string name, Transform parent, bool colors)
			{
				var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
				mesh.SetVertices(_v);
				mesh.SetNormals(_n);
				mesh.SetUVs(0, _uv);
				if (colors)
					mesh.SetColors(_c);
				mesh.subMeshCount = _t.Count;
				int s = 0;
				foreach (var list in _t.Values)
					mesh.SetTriangles(list, s++);
				var go = Child(parent, name).gameObject;
				go.AddComponent<MeshFilter>().sharedMesh = _soft.Keep(mesh);
				var r = go.AddComponent<MeshRenderer>();
				r.sharedMaterials = _t.Keys.ToArray();
				r.shadowCastingMode = ShadowCastingMode.Off;
				r.lightProbeUsage = LightProbeUsage.Off;
				r.reflectionProbeUsage = ReflectionProbeUsage.Off;
				Debug.Log($"{Log} {name}: {_v.Count} vertices, {_t.Values.Sum(l => l.Count) / 3} triangles, {_t.Count} materials.");
				return r;
			}
		}

		private static System.Random _random;
		private static float R(float min, float max) => min + (float)_random.NextDouble() * (max - min);
		private static Material Level(string name) => Asset<Material>($"Assets/_Materials/Level/{name}.mat");
		private static Material Suburb(string name) => Asset<Material>($"Assets/_Materials/Suburb/{name}.mat");

		private static TAsset Asset<TAsset>(string path) where TAsset : Object
		{
			var asset = AssetDatabase.LoadAssetAtPath<TAsset>(path);
			if (asset == null)
				Debug.LogError($"{Log} No {path}.");
			return asset;
		}

		private static Material _glow;
		private static Bag _town, _light;

		// Inside 1 = the town, round like a blot.
		private static float Outskirts(float x, float z) => new Vector2((x - 20f) / 590f, (z - 925f) / 285f).magnitude;

		private static void Town(Transform outside)
		{
			_random = new System.Random(2007);
			_town = new Bag();
			_glow = GlowMaterial("Roof_TownLights", new Color(1.15f, 1.15f, 1.15f, 1f));
			Material lawn = Plain("Roof_Lawn", new Color(0.2f, 0.27f, 0.2f)), asphalt = Plain("Roof_Street", new Color(0.17f, 0.175f, 0.19f));
			_town.Floor(lawn, -1100f, 1100f, 640f, 1300f, 0f);

			var pieces = new Dictionary<(int, int), (Bag lights, Vector3 at, int blocks)>();
			for (int row = 0; row < Rows; row++)
				for (int column = -9; column < 9; column++)
				{
					var at = new Vector3((column + 0.5f) * PitchX, TownY, FirstZ + row * PitchZ);
					if (Outskirts(at.x, at.z) > 1f || Mathf.Abs(at.x) > 0.72f * at.z + 30f)
						continue;
					var key = (row, Mathf.FloorToInt(column / 2f));
					if (!pieces.TryGetValue(key, out var piece))
						piece = (new Bag(), Vector3.zero, 0);
					pieces[key] = (piece.lights, piece.at + at, piece.blocks + 1);
					_light = piece.lights;
					_town.Floor(asphalt, at.x - PitchX * 0.5f - 6f, at.x + PitchX * 0.5f + 6f, at.z - PitchZ * 0.5f - 6f, at.z + PitchZ * 0.5f + 6f, 0.2f);
					_town.Floor(lawn, at.x - BlockW * 0.5f, at.x + BlockW * 0.5f, at.z - BlockD * 0.5f, at.z + BlockD * 0.5f, 0.7f);
					bool downtown = row is >= 2 and <= 4 && column is >= -2 and <= 1;
					if (downtown)
						Downtown(at);
					else
						Homes(at);
					Lamps(at, downtown);
					for (int i = R(0f, 1f) < 0.5f ? 1 : 2; i > 0; i--)
						Car(_town, at + new Vector3(R(-28f, 28f), 0.25f, -BlockD * 0.5f - 2.4f), 90f, R(0f, 1f));
					if (R(0f, 1f) < 0.7f)
						Car(_town, at + new Vector3((at.x < 0f ? 1f : -1f) * (BlockW * 0.5f + 2.4f), 0.25f, R(-20f, 20f)), 0f, R(0f, 1f));
				}
			_light = pieces.Values.OrderBy(p => (p.at / p.blocks - new Vector3(250f, TownY, 1000f)).sqrMagnitude).First().lights;
			Tower(new Vector3(246f, TownY, 1000f));
			Steeple(new Vector3(-196f, TownY, 805f));
			Woods();
			_town.Make("Town", outside, false);
			Traffic(outside);
			Fires(outside);

			// From the mountains toward us, piece by piece; the last one is right in front of them.
			var order = pieces.Values.Select(p => (p.lights, at: p.at / p.blocks)).OrderByDescending(p => p.at.z + R(-38f, 38f) + Mathf.Abs(p.at.x) * 0.12f).ToList();
			var last = order.OrderBy(p => p.at.z + Mathf.Abs(p.at.x) * 0.2f).First();
			order.Remove(last);
			order.Add(last);
			var clunk = Asset<AudioClip>(ClunkPath);
			for (int i = 0; i < order.Count; i++)
			{
				float k = i / (order.Count - 1f);
				// Quicker and quicker, then a wait before the last one.
				float time = i == order.Count - 1 ? T.Last : T.Out + (T.Last - T.Out - 1.2f) * Mathf.Pow(k, 0.72f);
				var lights = order[i].lights.Make($"Lights_{order[i].at.x:0}_{order[i].at.z:0}", outside, true);
				Show(lights.gameObject, 0f, time);
				var again = Object.Instantiate(lights.gameObject, outside); // a flicker before it is out for good
				again.name = lights.name + "_again";
				float gap = R(0.07f, 0.12f);
				Show(again, time + gap, time + gap + R(0.05f, 0.1f));
				if (i % 3 == 0 || i == order.Count - 1)
					Noises.Add(new CutscenePlayer.Noise { Clip = clunk, Time = time, Volume = i == order.Count - 1 ? 0.55f : Mathf.Lerp(0.1f, 0.34f, k) });
			}
		}

		private static Color Alpha(Color c, float a) => new(c.r, c.g, c.b, a);

		private static void Show(GameObject go, float from, float to)
		{
			var mover = go.AddComponent<CutsceneMover>();
			mover.Shown = new Vector2(from, to);
			Movers.Add(mover);
		}

		// Windows, lamps and pools of light: additive, the colour in the vertices. The middle of the picture is solid.
		private static Material GlowMaterial(string name, Color color)
		{
			const string path = "Assets/Textures/Glow_Radial.png";
			if (!File.Exists(path))
			{
				const int n = 64;
				var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
				for (int y = 0; y < n; y++)
					for (int x = 0; x < n; x++)
					{
						float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude;
						t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - r), 1.7f)));
					}
				File.WriteAllBytes(path, t.EncodeToPNG());
				AssetDatabase.ImportAsset(path);
				var importer = (TextureImporter)AssetImporter.GetAtPath(path);
				importer.alphaIsTransparency = true;
				importer.wrapMode = TextureWrapMode.Clamp;
				importer.SaveAndReimport();
			}
			var m = Own(name, "Universal Render Pipeline/Particles/Unlit");
			m.SetTexture("_BaseMap", Asset<Texture2D>(path));
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_Blend", 2f);
			m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
			m.SetFloat("_DstBlend", (float)BlendMode.One);
			m.SetFloat("_ZWrite", 0f);
			m.SetFloat("_Cull", (float)CullMode.Off);
			m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			m.SetOverrideTag("RenderType", "Transparent");
			m.renderQueue = (int)RenderQueue.Transparent;
			EditorUtility.SetDirty(m);
			return m;
		}

		// ================================================================== pieces

		private static readonly Color Sodium = new(1f, 0.2f, 0.02f);

		private static Material Paint(string name) => Plain("Roof_" + name, name switch
		{
			"WallCream" => new Color(0.5f, 0.46f, 0.38f), "WallBlue" => new Color(0.32f, 0.4f, 0.48f), "WallSage" => new Color(0.36f, 0.42f, 0.35f), "WallWhite" => new Color(0.56f, 0.56f, 0.55f),
			"BrickRed" => new Color(0.36f, 0.19f, 0.15f), "BrickBrown" => new Color(0.31f, 0.23f, 0.18f), "BrickPale" => new Color(0.46f, 0.4f, 0.33f),
			"RoofDark" => new Color(0.15f, 0.15f, 0.17f), "RoofBrown" => new Color(0.23f, 0.17f, 0.14f), "Steel" => new Color(0.4f, 0.45f, 0.5f),
			"CarRed" => new Color(0.45f, 0.1f, 0.09f), "CarSilver" => new Color(0.5f, 0.52f, 0.55f), "CarBlue" => new Color(0.12f, 0.2f, 0.36f), _ => new Color(0.05f, 0.055f, 0.065f),
		});

		// A face that looks along the normal; only if it looks at them.
		private static bool Face(Bag bag, Material m, Vector3 centre, Vector3 normal, Vector3 up, float width, float height)
		{
			if (Vector3.Dot(normal, Eye - centre) <= 0f)
				return false;
			bag.Quad(m, centre, Vector3.Cross(normal, up) * (width * 0.5f), up * (height * 0.5f));
			return true;
		}

		private static void Box(Bag bag, Material wall, Material top, Vector3 foot, Vector3 size, float yaw)
		{
			var turn = Quaternion.Euler(0f, yaw, 0f);
			for (int i = 0; i < 4; i++)
			{
				var n = turn * Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward;
				float w = i % 2 == 0 ? size.x : size.z, d = i % 2 == 0 ? size.z : size.x;
				Face(bag, wall, foot + n * (d * 0.5f) + Vector3.up * (size.y * 0.5f), n, Vector3.up, w, size.y);
			}
			Face(bag, top, foot + Vector3.up * size.y, Vector3.up, turn * Vector3.forward, size.x, size.z);
		}

		private static void Triangle(Bag bag, Material m, Vector3 a, Vector3 b, Vector3 c)
		{
			var n = Vector3.Cross(b - a, c - a).normalized;
			if (Vector3.Dot(n, Eye - a) <= 0f)
				return;
			int v = bag.Vertex(a, n, Vector2.zero);
			bag.Vertex(b, n, Vector2.zero);
			bag.Vertex(c, n, Vector2.zero);
			bag.Of(m).AddRange(new[] { v, v + 1, v + 2 });
		}

		private static Color Window()
		{
			float kind = R(0f, 1f);
			return Alpha((kind < 0.62f ? new Color(1f, 0.24f, 0.035f) : kind < 0.9f ? new Color(1f, 0.42f, 0.12f) : new Color(0.28f, 0.48f, 1f)) * R(0.45f, 1.15f), 1f);
		}

		private static void Pane(Vector3 centre, Vector3 normal, float width, float height, Color color)
		{
			Vector3 a = Vector3.Cross(normal, Vector3.up) * (width * 0.5f), b = Vector3.up * (height * 0.5f), at = centre + normal * 0.25f;
			var middle = new Vector2(0.5f, 0.5f);
			int v = _light.Vertex(at - a - b, normal, middle, color);
			_light.Vertex(at - a + b, normal, middle, color);
			_light.Vertex(at + a + b, normal, middle, color);
			_light.Vertex(at + a - b, normal, middle, color);
			_light.Of(_glow).AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
		}

		// Two rows of houses back to back.
		private static void Homes(Vector3 block)
		{
			string[] walls = { "WallCream", "WallBlue", "WallSage", "WallWhite" }, roofs = { "RoofDark", "RoofBrown" };
			foreach (float side in new[] { -1f, 1f })
				for (int i = 0; i < 4; i++)
				{
					if (R(0f, 1f) < 0.07f)
						continue;
					bool high = R(0f, 1f) < 0.35f, across = R(0f, 1f) < 0.35f;
					float w = R(9.5f, 12.5f), d = R(7.5f, 9f), h = high ? 5.8f : 3.2f, rise = R(2.2f, 3.2f);
					var at = block + new Vector3((i - 1.5f) * 15.6f + R(-1f, 1f), 0.7f, side * (14.5f + R(-1.5f, 1.5f)));
					Material wall = Paint(walls[_random.Next(4)]), roof = Paint(roofs[_random.Next(2)]);
					float yaw = across ? 90f : 0f;
					Box(_town, wall, roof, at, new Vector3(w, h, d), yaw);
					var turn = Quaternion.Euler(0f, yaw, 0f);
					Vector3 x = turn * Vector3.right * (w * 0.5f + 0.4f), z = turn * Vector3.forward * (d * 0.5f + 0.5f), e = at + Vector3.up * h, top = e + Vector3.up * rise;
					foreach (float s in new[] { -1f, 1f })
					{
						// The slopes and the gable ends.
						var n = (z.normalized * s * rise + Vector3.up * (d * 0.5f)).normalized;
						if (Vector3.Dot(n, Eye - top) > 0f)
							_town.Quad(roof, (e + z * s + top) * 0.5f, x * s, (top - e - z * s) * 0.5f);
						Vector3 a = e + x * s - z * s, b = e + x * s + z * s;
						Triangle(_town, wall, a, top + x * s, b);
					}
					for (int f = 0; f < 4; f++)
					{
						var n = turn * Quaternion.Euler(0f, f * 90f, 0f) * Vector3.forward;
						float width = f % 2 == 0 ? w : d, deep = f % 2 == 0 ? d : w;
						if (Vector3.Dot(n, (Eye - at).normalized) < 0.2f)
							continue;
						for (int floor = 0; floor < (high ? 2 : 1); floor++)
							for (int k = 0; k < 3; k++)
								if (R(0f, 1f) < 0.42f)
									Pane(at + n * (deep * 0.5f) + Vector3.Cross(n, Vector3.up) * ((k - 1) * width * 0.3f) + Vector3.up * (1.8f + floor * 2.7f), n, R(1.3f, 1.9f), 1.35f, Window());
					}
				}
			for (int i = 0; i < 6; i++)
				Fir(block + new Vector3(R(-31f, 31f), 0.5f, R(0f, 1f) < 0.5f ? R(-5f, 5f) : R(0f, 1f) < 0.5f ? -23f : 23f), R(5f, 10f));
		}

		// Brick boxes with rows of windows and shops on the ground floor, four storeys at most.
		private static void Downtown(Vector3 block)
		{
			string[] bricks = { "BrickRed", "BrickBrown", "BrickPale" };
			foreach (float side in new[] { -1f, 1f })
			{
				float x = -BlockW * 0.5f + 1.5f;
				while (x < BlockW * 0.5f - 9f)
				{
					float w = Mathf.Min(R(11f, 21f), BlockW * 0.5f - 1.5f - x), d = R(14f, 20f);
					int storeys = R(0f, 1f) < 0.3f ? 4 : R(0f, 1f) < 0.55f ? 3 : 2;
					float h = 1f + storeys * 3.7f;
					var at = block + new Vector3(x + w * 0.5f, 0.7f, side * (BlockD * 0.5f - 1.5f - d * 0.5f));
					x += w + (R(0f, 1f) < 0.25f ? 4f : 0.1f);
					var brick = Paint(bricks[_random.Next(3)]);
					Box(_town, brick, Paint("RoofDark"), at, new Vector3(w, h, d), 0f);
					Box(_town, brick, Paint("RoofDark"), at + new Vector3(0f, h, -d * 0.5f + 0.3f), new Vector3(w, 0.9f, 0.6f), 0f);
					if (R(0f, 1f) < 0.5f)
						Box(_town, Paint("Steel"), Paint("Steel"), at + new Vector3(R(-3f, 3f), h, R(-2f, 3f)), new Vector3(2.6f, 1.8f, 2.2f), 0f);
					foreach (var n in new[] { Vector3.back, at.x > 0f ? Vector3.left : Vector3.right })
					{
						float width = n.z != 0f ? w : d, deep = n.z != 0f ? d : w;
						Vector3 wall = at + n * (deep * 0.5f), along = Vector3.Cross(n, Vector3.up);
						int count = Mathf.FloorToInt(width / 3f);
						for (int s = 1; s < storeys; s++)
							for (int k = 0; k < count; k++)
								if (R(0f, 1f) < 0.5f)
									Pane(wall + along * ((k + 0.5f) / count - 0.5f) * width + Vector3.up * (2.4f + s * 3.7f), n, 1.5f, 1.9f, Window());
						if (n.z != 0f && R(0f, 1f) < 0.8f)
							Pane(wall + Vector3.up * 1.9f, n, width * 0.8f, 2.1f, Window());
					}
				}
			}
		}

		private static void Lamps(Vector3 block, bool downtown)
		{
			void Lamp(float x, float z)
			{
				Vector3 head = block + new Vector3(x, 8f, z), look = (Eye - head).normalized, right = Vector3.Cross(Vector3.up, look).normalized;
				_light.Quad(_glow, head + look, right * 2.3f, Vector3.Cross(look, right) * 2.3f, Alpha(Sodium, 0.95f));
				_light.Quad(_glow, new Vector3(head.x, TownY + 1f, head.z), Vector3.right * 14f, Vector3.forward * 14f, Alpha(Sodium, 0.3f));
			}
			foreach (float x in downtown ? new[] { -24f, 0f, 24f } : new[] { -18f, 18f })
				Lamp(x, -BlockD * 0.5f - 1f);
			foreach (float z in downtown ? new[] { -12f, 12f } : new[] { 6f })
				Lamp((block.x < 0f ? 1f : -1f) * (BlockW * 0.5f + 1f), z);
		}

		// Two boxes are a car from here.
		private static void Car(Bag bag, Vector3 at, float yaw, float kind)
		{
			var paint = Paint(kind < 0.3f ? "CarRed" : kind < 0.65f ? "CarSilver" : "CarBlue");
			var forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
			Box(bag, paint, paint, at + Vector3.up * 0.35f, new Vector3(1.9f, 0.75f, 4.6f), yaw);
			Box(bag, Paint("Glass"), paint, at + Vector3.up * 1.1f - forward * 0.25f, new Vector3(1.65f, 0.6f, 2.4f), yaw);
		}

		// A fir of three tiers.
		private static void Fir(Vector3 at, float height)
		{
			var needles = Plain("Roof_Fir", new Color(0.12f, 0.2f, 0.16f));
			const int sides = 6, tiers = 3;
			float turn = R(0f, 1f);
			for (int t = 0; t < tiers; t++)
			{
				float radius = height * (0.27f - 0.07f * t), low = height * (0.1f + 0.25f * t);
				Vector3 top = at + Vector3.up * (t == tiers - 1 ? height : low + height * 0.42f);
				Vector3 Rim(int k)
				{
					float a = (k / (float)sides + turn) * Mathf.PI * 2f;
					return at + new Vector3(Mathf.Cos(a) * radius, low, Mathf.Sin(a) * radius);
				}
				for (int i = 0; i < sides; i++)
					Triangle(_town, needles, Rim(i), top, Rim(i + 1));
			}
		}

		private static void Beacon(Vector3 at, float size, Color color)
		{
			Vector3 look = (Eye - at).normalized, right = Vector3.Cross(Vector3.up, look).normalized;
			_light.Quad(_glow, at, right * size, Vector3.Cross(look, right) * size, color);
		}

		// A landmark of every small town, with a red light on top.
		private static void Tower(Vector3 at)
		{
			Material steel = Paint("Steel");
			const float h = 26f;
			void Ring(float y0, float r0, float y1, float r1)
			{
				for (int i = 0; i < 10; i++)
				{
					Vector3 P(int k, float r, float y) => at + new Vector3(Mathf.Cos(k * 0.2f * Mathf.PI) * r, y, Mathf.Sin(k * 0.2f * Mathf.PI) * r);
					Vector3 a = P(i, r0, y0), b = P(i + 1, r0, y0), c = P(i, r1, y1), d = P(i + 1, r1, y1);
					Triangle(_town, steel, a, c, b);
					Triangle(_town, steel, b, c, d);
				}
			}
			Ring(0f, 1f, h, 1f);
			Ring(h - 1f, 1f, h + 2.5f, 7.5f);
			Ring(h + 2.5f, 7.5f, h + 8f, 7.5f);
			Ring(h + 8f, 7.5f, h + 12f, 0.1f);
			for (int i = 0; i < 4; i++)
				Box(_town, steel, steel, at + Quaternion.Euler(0f, 45f + i * 90f, 0f) * Vector3.forward * 6f, new Vector3(0.8f, h + 3f, 0.8f), 0f);
			Beacon(at + Vector3.up * (h + 13f), 3.4f, new Color(1f, 0.08f, 0.05f, 1f));
		}

		private static void Steeple(Vector3 at)
		{
			Material white = Paint("WallWhite"), roof = Paint("RoofDark");
			Box(_town, white, roof, at, new Vector3(5f, 15f, 5f), 0f);
			Vector3 tip = at + Vector3.up * 29f;
			for (int i = 0; i < 4; i++)
			{
				Vector3 C(int k) => at + Vector3.up * 15f + Quaternion.Euler(0f, 45f + k * 90f, 0f) * Vector3.forward * 3.7f;
				Triangle(_town, roof, C(i + 1), tip, C(i));
			}
			Pane(at + new Vector3(0f, 12f, -2.5f), Vector3.back, 1.6f, 2.6f, new Color(1f, 0.6f, 0.3f, 1f));
		}

		// ================================================================== cars on the way

		private static GameObject Vehicle(Transform outside, string name, Vector3 at, float yaw)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>($"Assets/_Prefabs/Vehicles/{name}.prefab"), outside);
			go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
			return go;
		}

		// Halos of the lamps of a car; they hang on it, the radial picture turned to the couple.
		private static void CarLights(Transform car, float half, float size, bool front, bool back)
		{
			void Halo(string name, Material m, Vector3 at, float s)
			{
				var t = Primitive(PrimitiveType.Quad, name, car, m, at, Quaternion.identity, Vector3.one * s).transform;
				t.rotation = Quaternion.LookRotation(t.position - Eye);
				t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			}
			foreach (float x in new[] { -0.7f, 0.7f })
			{
				if (front)
					Halo("Headlight", GlowMaterial("Roof_Headlight", new Color(3.2f, 2.9f, 2.3f, 1f)), new Vector3(x, 0.75f, half), size);
				if (back)
					Halo("Taillight", GlowMaterial("Roof_Taillight", new Color(2.6f, 0.16f, 0.1f, 1f)), new Vector3(x, 0.85f, -half), size * 0.75f);
			}
			if (!front)
				return;
			var pool = Primitive(PrimitiveType.Quad, "Beam on the road", car, GlowMaterial("Roof_Beam", new Color(0.5f, 0.45f, 0.36f, 1f)), new Vector3(0f, 0.12f, half + 7f), Quaternion.Euler(90f, 0f, 0f), new Vector3(5.5f, 15f, 1f));
			pool.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
		}

		// Our own cars on the near road, a few of them left there for good; boxes with lamps in the streets.
		private static void Traffic(Transform outside)
		{
			Vector3 On(float x, float lane)
			{
				float z = RoadZ(x) + lane;
				return new Vector3(x, RoadY(x) + 0.3f, z);
			}
			float Yaw(float x) => Mathf.Atan2(1f, (RoadZ(x + 1f) - RoadZ(x - 1f)) * 0.5f) * Mathf.Rad2Deg;
			Vehicle(outside, "PickupOld_Rust", On(-31f, 5.4f) + Vector3.down * 0.15f, Yaw(-31f) + 14f);
			// On the shoulder, the lanes (±2) stay free for those who still drive.
			Vehicle(outside, "Sedan_Silver", On(13.5f, 5.7f) + Vector3.down * 0.15f, Yaw(13.5f) - 9f);
			Vehicle(outside, "Sedan_Red", On(23f, 5.6f) + Vector3.down * 0.15f, Yaw(23f) + 7f);
			CarLights(Vehicle(outside, "Truck_Mail", On(43f, 5.4f) + Vector3.down * 0.15f, Yaw(43f) + 6f).transform, 2.6f, 2.2f, false, true);

			// Two lamps at the turn: the cars under them are to be seen.
			foreach (var (x, z) in new[] { (18f, 8f), (-40f, 8f) })
			{
				var lamp = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>("Assets/_Prefabs/Suburb/Prop_StreetLamp.prefab"), outside);
				lamp.transform.SetLocalPositionAndRotation(On(x, z), Quaternion.Euler(0f, Yaw(x) + 90f, 0f));
				var on = Child(outside, "Road lamp");
				Lamp("Light", on, LightType.Point, On(x, z - 3f) + Vector3.up * 5.6f, new Color(1f, 0.6f, 0.28f), 95f, 24f);
				var kept = _light;
				_light = new Bag();
				Beacon(On(x, z - 2f) + Vector3.up * 5.8f, 0.9f, Alpha(Sodium, 0.9f));
				_light.Make("Halo", on, true);
				_light = kept;
				Show(on.gameObject, 0f, T.Last - 0.5f);
			}

			void Drive(string name, float from, float to, float lane, float start, float seconds, float lightsOut)
			{
				var car = Vehicle(outside, name, Vector3.zero, 0f);
				const int n = 14;
				var keys = new CutsceneMover.Key[n];
				for (int i = 0; i < n; i++)
				{
					float x = Mathf.Lerp(from, to, i / (n - 1f));
					keys[i] = K(start + seconds * i / (n - 1f), On(x, lane), new Vector3(0f, Yaw(x) + (to < from ? 180f : 0f), 0f), go: true);
				}
				var mover = car.AddComponent<CutsceneMover>();
				mover.Keys = keys;
				Movers.Add(mover);
				car.transform.SetLocalPositionAndRotation(keys[n / 2].Position, Quaternion.Euler(keys[n / 2].Euler));
				CarLights(car.transform, 2.4f, 2.4f, true, true);
				if (lightsOut > 0f)
					foreach (Transform t in car.transform.Cast<Transform>().Where(t => t.name is "Headlight" or "Taillight" or "Beam on the road").ToArray())
						Show(t.gameObject, 0f, lightsOut);
			}
			Drive("Pickup_Teal", 120f, -120f, 2f, 0f, 17f, 0f);
			Drive("Sedan_Navy", -150f, 5f, -2f, T.Flash - 10f, 14.5f, T.Out - 0.35f); // dies with the town

			// Streets: they go on until their quarter is dark.
			var white = new Color(1f, 0.85f, 0.65f, 1f);
			var red = new Color(1f, 0.07f, 0.04f, 1f);
			void Street(Vector3 from, Vector3 to, float seconds, float start, float until, float kind)
			{
				var body = new Bag();
				float yaw = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
				bool toUs = Vector3.Dot((to - from).normalized, (Eye - from).normalized) > 0f;
				// Built where it starts, so that the faces turned away are left out, then moved to its own zero.
				Car(body, from, yaw, kind);
				var (town, light) = (_town, _light);
				_light = body;
				Beacon(from + Vector3.up * 1f, 2.2f, toUs ? white : red);
				(_town, _light) = (town, light);
				var r = body.Make("Street car", outside, true);
				var mover = r.gameObject.AddComponent<CutsceneMover>();
				mover.Keys = new[] { K(start, Vector3.zero, Vector3.zero, go: true), K(start + seconds, to - from, Vector3.zero, go: true) };
				mover.Shown = new Vector2(0f, until);
				Movers.Add(mover);
			}
			float y = TownY + 0.3f, slower = (T.Last - T.Out - 1.2f) / 4.8f; // the times below were set for a town that goes out in 6 s
			Street(new Vector3(1.8f, y, 690f), new Vector3(1.8f, y, 1150f), 42f, -4f, T.Out + 3f * slower, 0.1f);
			Street(new Vector3(-1.8f, y, 1140f), new Vector3(-1.8f, y, 690f), 44f, -8f, T.Out + 3.2f * slower, 0.5f);
			Street(new Vector3(-420f, y, 737f), new Vector3(380f, y, 737f), 60f, -10f, T.Out + 4.2f * slower, 0.9f);
			Street(new Vector3(400f, y, 869f), new Vector3(-400f, y, 869f), 58f, -18f, T.Out + 2.4f * slower, 0.4f);
			Street(new Vector3(154f, y, 1120f), new Vector3(154f, y, 690f), 46f, -12f, T.Out + 3.4f * slower, 0.2f);
			Street(new Vector3(-236f, y, 700f), new Vector3(-236f, y, 1100f), 46f, -15f, T.Out + 2.8f * slower, 0.7f);
		}

		// ================================================================== fires (Epic Toon FX)

		private static void Fires(Transform outside)
		{
			var glow = new Bag();
			var kept = _light;
			void Fire(Vector3 at, float size, float smoke, float wind)
			{
				const string folder = "Assets/Epic Toon FX/Prefabs/Environment/";
				Box(_town, Paint("Glass"), Paint("Glass"), at, new Vector3(13f, 4f, 9f), 12f);
				GameObject Effect(string path, float scale, float speed, Vector3 shift)
				{
					var go = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(folder + path), outside);
					go.transform.localPosition = at + shift;
					go.transform.localScale = Vector3.one * scale;
					foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
					{
						var main = ps.main;
						main.scalingMode = ParticleSystemScalingMode.Hierarchy;
						main.simulationSpeed = speed; // as big as a house it moves slowly
						main.prewarm = main.loop;
						main.playOnAwake = true;
					}
					return go;
				}
				var fire = Effect("Fire/Spiky/Big/SpikyFireBigAdditiveRed.prefab", size, 0.45f, Vector3.up * 3f);
				foreach (Transform t in fire.transform)
					if (t.name == "Smoke")
						t.gameObject.SetActive(false); // the column is its own effect
				var column = Effect("Smoke/White/SmokeWhiteSoft.prefab", smoke, 0.16f, Vector3.up * (size * 1.2f));
				column.transform.localRotation *= Quaternion.Euler(0f, wind, 0f);
				foreach (var ps in column.GetComponentsInChildren<ParticleSystem>(true))
				{
					var main = ps.main;
					main.startLifetime = 5f;
					main.startSpeed = 6.5f;
					main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
					main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.17f, 0.15f, 0.165f, 0.6f), new Color(0.3f, 0.21f, 0.18f, 0.6f));
					var blow = ps.velocityOverLifetime;
					blow.enabled = true;
					blow.space = ParticleSystemSimulationSpace.World;
					blow.x = new ParticleSystem.MinMaxCurve(wind * 0.05f);
					blow.y = new ParticleSystem.MinMaxCurve(0f);
					blow.z = new ParticleSystem.MinMaxCurve(0f);
				}
				_light = glow;
				glow.Quad(_glow, new Vector3(at.x, TownY + 1.1f, at.z), Vector3.right * (size * 3.8f), Vector3.forward * (size * 3.8f), new Color(1f, 0.12f, 0.008f, 0.7f));
				Beacon(at + new Vector3(0f, size * 1.15f, -6f), size * 2.8f, new Color(1f, 0.16f, 0.015f, 0.4f));
			}
			Fire(new Vector3(-385f, TownY, 803f), 7.5f, 30f, 22f); // small, smoulders: more smoke than fire
			Fire(new Vector3(232f, TownY, 868f), 19f, 13f, 22f); // a whole house in flames
			_light = kept;
			glow.Make("Fire light", outside, true);
		}

		// ================================================================== the flash

		private static CutsceneFlash.Pulse[] Pulses => new[]
		{
			// Times as in ArtSource/make_roof_sounds.py.
			new CutsceneFlash.Pulse { Time = T.Flash, Rise = 0.16f, Fall = 0.75f, Power = 0.6f },
			new CutsceneFlash.Pulse { Time = T.Flash + 0.8f, Rise = 0.16f, Fall = 0.85f, Power = 0.75f },
			new CutsceneFlash.Pulse { Time = T.Flash + 1.7f, Rise = 0.18f, Fall = 0.9f, Power = 0.95f },
			new CutsceneFlash.Pulse { Time = T.Flash + 2.6f, Rise = 0.12f, Fall = 2.1f, Power = 1.7f },
			new CutsceneFlash.Pulse { Time = T.Flash + 3.3f, Rise = 0.1f, Fall = 0.6f, Power = 0.5f },
		};

		private static CutsceneFlash Flash(Transform outside)
		{
			var root = Child(outside, "Flash");
			root.position = new Vector3(120f, TownY + 150f, 1950f);
			Renderer Glow(string name, Vector3 at, float width, float height)
			{
				var r = Primitive(PrimitiveType.Quad, name, root, GlowMaterial("Roof_Flash", Color.white), at, Quaternion.identity, new Vector3(width, height, 1f)).GetComponent<MeshRenderer>();
				r.shadowCastingMode = ShadowCastingMode.Off;
				return r;
			}
			var glows = new[] { Glow("Wide", Vector3.zero, 2600f, 1300f), Glow("Core", new Vector3(0f, -10f, -5f), 900f, 560f) };
			var light = Lamp("FlashLight", outside, LightType.Directional, Vector3.zero, new Color(0.62f, 0.85f, 1f), 0f, 10f);
			light.transform.rotation = Quaternion.LookRotation(new Vector3(-0.1f, -0.2f, -1f));
			var flash = root.gameObject.AddComponent<CutsceneFlash>();
			flash.Set(Pulses, light, 2.6f, glows, new[] { new Color(0.3f, 0.55f, 1.5f), new Color(2.4f, 3.4f, 5.4f) }, new Color(0.05f, 0.08f, 0.11f), new Color(0.05f, 0.085f, 0.12f));
			Noises.Add(new CutscenePlayer.Noise { Clip = Asset<AudioClip>(FlashPath), Time = T.Flash, Volume = 0.9f });
			return flash;
		}

		// ================================================================== hill, roads, woods, mountains

		private static float RoadZ(float x) => 118f + 9f * Mathf.Sin(x * 0.021f + 0.6f);
		private static float RoadY(float x) => Slope(118f) + 1.2f * Mathf.Sin(x * 0.013f);
		private static float DownX(float z) => -66f * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(122f, 620f, z)) + 46f * Mathf.Sin(Mathf.InverseLerp(122f, 640f, z) * Mathf.PI * 2f);

		private static AnimationCurve _slope;

		private static float Slope(float z)
		{
			if (_slope == null)
			{
				_slope = new AnimationCurve(new Keyframe(6f, 0f), new Keyframe(22f, -5.5f), new Keyframe(60f, -16.5f), new Keyframe(118f, -25.5f), new Keyframe(160f, -32f), new Keyframe(210f, -44f),
					new Keyframe(340f, -73f), new Keyframe(540f, -110f), new Keyframe(650f, TownY - 0.2f));
				for (int i = 1; i < _slope.length - 1; i++)
					_slope.SmoothTangents(i, 0f);
			}
			return z <= 6f ? 0f : _slope.Evaluate(Mathf.Min(z, 650f));
		}

		private static float HillY(float x, float z)
		{
			float y = -0.02f + Slope(z + Mathf.Abs(x) * 0.06f * Mathf.InverseLerp(150f, 20f, z));
			float bumps = (Mathf.PerlinNoise(x * 0.09f + 7f, z * 0.09f + 3f) - 0.5f) * 2.4f * Mathf.Clamp01((new Vector2(x, z).magnitude - 7f) / 8f) * Mathf.InverseLerp(260f, 60f, z)
				+ (Mathf.PerlinNoise(x * 0.012f + 3f, z * 0.012f + 8f) - 0.5f) * 26f * Mathf.InverseLerp(60f, 260f, z) * Mathf.InverseLerp(640f, 520f, z);
			float road = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(z - RoadZ(x)) - 6f) / 18f);
			float down = z < 120f ? 0f : 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(x - DownX(z)) - 8f) / 30f);
			y += bumps * (1f - Mathf.Max(road, down));
			return Mathf.Lerp(y, RoadY(x), road);
		}

		private static float RidgeY(float x, float z)
		{
			float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1290f, 1740f, z));
			float ridge = 120f + 170f * Mathf.PerlinNoise(x * 0.0021f + 1.7f, 0.6f) + 90f * Mathf.Exp(-(x + 430f) * (x + 430f) / 70000f);
			return TownY - 0.4f + up * ridge + (Mathf.PerlinNoise(x * 0.011f + 9f, z * 0.011f + 5f) - 0.5f) * 55f * up;
		}

		private static void Grid(Bag bag, Material m, float x0, float x1, int nx, float z0, float z1, int nz, System.Func<float, float, float> height)
		{
			int first = -1;
			for (int i = 0; i <= nx; i++)
				for (int k = 0; k <= nz; k++)
				{
					float x = Mathf.Lerp(x0, x1, i / (float)nx), z = Mathf.Lerp(z0, z1, k / (float)nz);
					const float e = 0.8f;
					var normal = new Vector3(height(x - e, z) - height(x + e, z), 2f * e, height(x, z - e) - height(x, z + e)).normalized;
					int at = bag.Vertex(new Vector3(x, height(x, z), z), normal, new Vector2(x, z));
					if (first < 0)
						first = at;
				}
			for (int i = 0; i < nx; i++)
				for (int k = 0; k < nz; k++)
				{
					int a = first + i * (nz + 1) + k, b = a + nz + 1;
					bag.Of(m).AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
				}
		}

		private static Bag _land;

		private static void Hill(Transform outside)
		{
			_random = new System.Random(49);
			_slope = null;
			_land = new Bag();
			var field = Plain("Roof_Field", new Color(0.15f, 0.2f, 0.15f));
			Grid(_land, Level("Tunnel_Grass"), -190f, 190f, 76, -70f, 70f, 32, HillY);
			Grid(_land, field, -260f, 260f, 104, 70f, 230f, 44, HillY);
			Grid(_land, field, -620f, 620f, 100, 226f, 652f, 50, (x, z) => HillY(x, z) - 0.35f * Mathf.InverseLerp(232f, 226f, z));
			Grid(_land, Plain("Roof_Mountain", new Color(0.12f, 0.155f, 0.17f)), -1700f, 1700f, 130, 1260f, 1760f, 16, RidgeY);
			Roads();
			var pines = new[] { SoftMesh.PineShape(1), SoftMesh.PineShape(2), SoftMesh.PineShape(3) };
			var pine = Level("Tunnel_Pine");
			void Pine(float x, float z, float y, float height) => Tree(pines[_random.Next(3)], pine, new Vector3(x, y, z), height);
			// Behind the motorhome a wood (the front shot looks there), on both sides a frame for the town.
			for (int i = 0; i < 120; i++)
			{
				float x = R(-48f, 48f), z = R(-62f, -9f);
				if (Mathf.Abs(x) > 6f || z < -14f)
					Pine(x, z, HillY(x, z) - 0.2f, R(7f, 13f));
			}
			for (int i = 0; i < 70; i++)
			{
				float side = i % 2 == 0 ? -1f : 1f, z = R(6f, 60f), x = side * (10f + z * 0.66f + R(0f, 22f));
				Pine(x, z, HillY(x, z) - 0.3f, R(7f, 11f));
			}
			_land.Make("Hill", outside, false);
		}

		// The road under the hill and the one that goes down to the town from it.
		private static void Roads()
		{
			Material asphalt = Plain("Roof_Road", new Color(0.135f, 0.14f, 0.155f)), gravel = Plain("Roof_Shoulder", new Color(0.24f, 0.225f, 0.2f)), yellow = Plain("Roof_RoadLine", new Color(0.75f, 0.55f, 0.16f));
			void Strip(Material m, System.Func<float, Vector3> at, float from, float to, float step, float half, float lift, float dash = 0f)
			{
				int last = -1;
				float gone = 0f;
				for (float t = from; t <= to; t += step)
				{
					Vector3 p = at(t) + Vector3.up * lift, way = at(t + 0.5f) - at(t - 0.5f), side = Vector3.Cross(Vector3.up, new Vector3(way.x, 0f, way.z)).normalized * half;
					int a = _land.Vertex(p - side, Vector3.up, Vector2.zero);
					_land.Vertex(p + side, Vector3.up, Vector2.zero);
					gone += step;
					if (last >= 0 && (dash <= 0f || Mathf.Repeat(gone, dash * 2f) < dash))
						_land.Of(m).AddRange(new[] { last, a, last + 1, last + 1, a, a + 1 });
					last = a;
				}
			}
			Vector3 Near(float x) => new(x, RoadY(x), RoadZ(x));
			Vector3 Down(float z) => new(DownX(z), HillY(DownX(z), z), z);
			Strip(gravel, Near, -250f, 250f, 4f, 7f, 0.15f);
			Strip(asphalt, Near, -250f, 250f, 4f, 4.2f, 0.3f);
			Strip(yellow, Near, -250f, 250f, 2f, 0.14f, 0.36f, 4f);
			float start = RoadZ(-66f) + 3f;
			Strip(gravel, Down, start, 640f, 5f, 6.5f, 0.4f);
			Strip(asphalt, Down, start, 668f, 5f, 4.2f, 0.75f);
		}

		private static void Tree(Mesh shape, Material m, Vector3 at, float height)
		{
			var place = Matrix4x4.TRS(at, Quaternion.Euler(0f, R(0f, 360f), 0f), Vector3.one * height);
			Vector3[] v = shape.vertices, n = shape.normals;
			var list = _land != null ? _land.Of(m) : null;
			int first = -1;
			for (int i = 0; i < v.Length; i++)
			{
				int to = _land.Vertex(place.MultiplyPoint3x4(v[i]), place.MultiplyVector(n[i]).normalized, Vector2.zero);
				if (first < 0)
					first = to;
			}
			foreach (int i in shape.triangles)
				list.Add(first + i);
		}

		// Low cones are enough: between the road and the town, round it and up to the mountains.
		private static void Woods()
		{
			var pine = Level("Tunnel_Pine");
			for (int i = 0; i < 1900; i++)
			{
				float z = R(0f, 1f) < 0.45f ? R(205f, 660f) : R(640f, 1420f), x = R(-1f, 1f) * (z * 0.72f + 40f);
				if (z < 660f && (Mathf.Abs(x) > 600f || Mathf.Abs(x - DownX(z)) < 16f || Mathf.PerlinNoise(x * 0.011f + 2f, z * 0.011f + 4f) < 0.47f) || z >= 640f && Outskirts(x, z) < 1.12f)
					continue;
				Cone(pine, new Vector3(x, z < 652f ? HillY(x, z) - 0.6f : z > 1290f ? RidgeY(x, z) : TownY, z), R(8f, 15f));
			}
		}

		private static void Cone(Material m, Vector3 at, float height)
		{
			const int sides = 5;
			float turn = R(0f, 1f);
			for (int tier = 0; tier < 2; tier++)
			{
				float y0 = height * (0.06f + tier * 0.36f), y1 = height * (tier == 0 ? 0.68f : 1f), r = height * (tier == 0 ? 0.23f : 0.16f);
				Vector3 Rim(int k) => at + new Vector3(Mathf.Cos((k / (float)sides + turn) * Mathf.PI * 2f) * r, y0, Mathf.Sin((k / (float)sides + turn) * Mathf.PI * 2f) * r);
				for (int i = 0; i < sides; i++)
					Triangle(_town, m, Rim(i), at + Vector3.up * y1, Rim(i + 1));
			}
		}
	}
}
