using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The small things of the campaign diner (the level "Закусочная" and its cutscenes) — Tools ▸ Crowds ▸ Content ▸ Build Diner Props:
	/// textures of Assets/Textures/Dinery (256², made by ArtSource/make_dinery_textures.py from ArtSource/Textures/Dinery), their
	/// materials, a mug on the atlas Dinery_mug, a plate, half a plate; flat decals of broken glass and broken plates; the broken
	/// window blocked from the inside by a table stood on its end. Docs/DinerLevelFeature.md.
	/// </summary>
	internal static class DinerProps
	{
		private const string Log = "[DinerProps]", Tex = "Assets/Textures/Dinery/", MatFolder = "Assets/_Materials/Diner";
		private const string PrefabFolder = "Assets/_Prefabs/Props/Diner", MeshPath = PrefabFolder + "/DinerProps_Meshes.asset";
		internal const string MugPrefab = PrefabFolder + "/Mug.prefab", PlatePrefab = PrefabFolder + "/Plate.prefab", PlateHalfPrefab = PrefabFolder + "/PlateHalf.prefab";

		internal enum Decal { Glass, GlassFine, Plate }

		[MenuItem("Tools/Crowds/Content/Build Diner Props")]
		public static void Build()
		{
			Textures();
			if (!AssetDatabase.IsValidFolder(PrefabFolder))
				AssetDatabase.CreateFolder("Assets/_Prefabs/Props", "Diner");
			UpdateTableware();
		}

		[MenuItem("Tools/Crowds/Content/Update Diner Tableware")]
		private static void UpdateTableware()
		{
			var mug = Keep(MugMesh(), true);
			var plate = Keep(PlateMesh(Circle(16), Vector2.zero, "Plate"), false);
			var half = Keep(PlateMesh(HalfOutline(), new Vector2(0f, 0.04f), "PlateHalf"), false);
			SavePrefab(MugPrefab, mug, MugMaterial);
			SavePrefab(PlatePrefab, plate, PlateMaterial);
			SavePrefab(PlateHalfPrefab, half, PlateMaterial);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Mug, plate, half a plate built in {PrefabFolder}.");
		}

		/// <summary>The props exist (builds them on the first call).</summary>
		internal static void Ensure()
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(MugPrefab) == null || AssetDatabase.LoadAssetAtPath<GameObject>(PlateHalfPrefab) == null)
				Build();
		}

		// ================================================================== textures, materials

		private static readonly string[] Repeat = { "Dinery_Sofa_1", "Dinery_Sofa_1_Normal", "Dinery_Sofa_2", "Dinery_table_surface", "Dinery_Canvas", "Dinery_Rust" };

		// Bigger than 256: what is read (the menu boards, the signs) or covers a lot (the awning, the plinth).
		private static int MaxSize(string name) =>
			name.StartsWith("Dinery_Signs") ? 1024 : name.StartsWith("Dinery_menu") || (name is "Dinery_Canvas" or "Dinery_Rust") ? 512 : 256;

		/// <summary>Import settings of everything in Assets/Textures/Dinery.</summary>
		internal static void Textures()
		{
			foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Tex.TrimEnd('/') }))
			{
				var t = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
				string name = System.IO.Path.GetFileNameWithoutExtension(t.assetPath);
				var wrap = Repeat.Contains(name) ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
				int max = MaxSize(name);
				if (name.EndsWith("_Normal"))
				{
					if (t.textureType == TextureImporterType.NormalMap && t.maxTextureSize == max && t.wrapMode == wrap)
						continue;
					t.textureType = TextureImporterType.NormalMap;
					t.maxTextureSize = max;
					t.wrapMode = wrap;
					t.SaveAndReimport();
					continue;
				}
				if (t.maxTextureSize == max && t.wrapMode == wrap && t.alphaIsTransparency == t.DoesSourceTextureHaveAlpha() && t.mipmapEnabled)
					continue;
				t.textureType = TextureImporterType.Default;
				t.maxTextureSize = max;
				t.wrapMode = wrap;
				t.mipmapEnabled = true;
				t.alphaIsTransparency = t.DoesSourceTextureHaveAlpha();
				t.SaveAndReimport();
			}
		}

		internal static Texture2D Picture(string name)
		{
			var t = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + name + ".png");
			if (t == null)
				Debug.LogError($"{Log} No {Tex}{name}.png: run py -I ArtSource/make_dinery_textures.py.");
			return t;
		}

		private static Material Lit(string name, string texture, Color color, float smoothness, float perMetre = 1f)
		{
			if (!AssetDatabase.IsValidFolder(MatFolder))
				AssetDatabase.CreateFolder("Assets/_Materials", "Diner");
			string path = $"{MatFolder}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(m, path);
			}
			var map = texture == null ? null : Picture(texture);
			m.SetTexture("_BaseMap", map);
			m.SetTexture("_MainTex", map);
			m.SetTextureScale("_BaseMap", Vector2.one * perMetre);
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Smoothness", smoothness);
			m.SetFloat("_Metallic", 0f);
			m.SetFloat("_EnvironmentReflections", 0f);
			m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			EditorUtility.SetDirty(m);
			return m;
		}

		private static Material Clip(Material m, float cutoff)
		{
			m.SetFloat("_AlphaClip", 1f);
			m.SetFloat("_Cutoff", cutoff);
			m.EnableKeyword("_ALPHATEST_ON");
			m.renderQueue = (int)RenderQueue.AlphaTest;
			m.SetOverrideTag("RenderType", "TransparentCutout");
			return m;
		}

		internal static Material Transparent(Material m, bool bothSides)
		{
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_Blend", 0f);
			m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
			m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
			m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
			m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
			// No "preserve specular": with it the shine of the lamps lay over the whole quad, also where the picture is empty, a pale blue square.
			m.SetFloat("_BlendModePreserveSpecular", 0f);
			m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
			m.SetFloat("_ZWrite", 0f);
			m.SetFloat("_Cull", bothSides ? 0f : 2f);
			m.SetOverrideTag("RenderType", "Transparent");
			m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			m.renderQueue = (int)RenderQueue.Transparent;
			return m;
		}

		/// <summary>Red tufted vinyl of the booths: one picture = 0.9 m, five channels in it (UVs in metres).</summary>
		internal static Material Vinyl
		{
			get
			{
				var m = Lit("Dinery_BoothVinyl", "Dinery_Sofa_1", new Color(0.78f, 0.62f, 0.62f), 0.5f, 1.1f);
				m.SetTexture("_BumpMap", Picture("Dinery_Sofa_1_Normal")); // the channels, round
				m.SetFloat("_BumpScale", 1f);
				m.EnableKeyword("_NORMALMAP");
				return m;
			}
		}

		/// <summary>Plain leather of the same red: the seats and the edges of the backs. One picture = 0.6 m.</summary>
		internal static Material Leather => Lit("Dinery_BoothLeather", "Dinery_Sofa_2", new Color(0.78f, 0.62f, 0.62f), 0.45f, 1.65f);

		/// <summary>Formica of the tables and the counter: one picture = 0.8 m (UVs in metres).</summary>
		internal static Material TableTop => Lit("Dinery_TableTop", "Dinery_table_surface", new Color(0.82f, 0.8f, 0.76f), 0.55f, 1.25f);

		internal static Material MugMaterial => Lit("Dinery_Mug", "Dinery_mug", Color.white, 0.62f);
		internal static Material PlateMaterial => Lit("Dinery_Plate", "Dinery_plate", Color.white, 0.62f);

		private static Material DecalMaterial(Decal kind) => kind switch
		{
			Decal.Glass => Transparent(Lit("Dinery_GlassShards", "Dinery_glass_broken", Color.white, 0.92f), false),
			Decal.GlassFine => Transparent(Lit("Dinery_GlassShardsFine", "Dinery_glass_broken_2", Color.white, 0.92f), false),
			_ => Clip(Lit("Dinery_PlateShards", "Dinery_plate_broken", Color.white, 0.6f), 0.4f),
		};

		/// <summary>A chalk menu board over the counter (Dinery_menu_1..3, drawn by make_dinery_textures.py), a little self-lit to be read.</summary>
		internal static Material MenuBoard(int n)
		{
			var m = Lit($"Dinery_Menu{n}", $"Dinery_menu_{n}", Color.white, 0.15f);
			m.SetTexture("_EmissionMap", m.GetTexture("_BaseMap"));
			m.SetColor("_EmissionColor", new Color(0.22f, 0.22f, 0.21f));
			m.EnableKeyword("_EMISSION");
			m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
			return m;
		}

		internal static Material WindowGlass => Transparent(Lit("Dinery_WindowBroken", "Dinery_window_broken", Color.white, 0.94f), true);

		/// <summary>Glass of the front doors seen from the inside: a faint cold tint.</summary>
		internal static Material DoorGlass => Transparent(Lit("Dinery_DoorGlass", null, new Color(0.62f, 0.74f, 0.8f, 0.16f), 0.95f), false);

		/// <summary>A pane cracked round a bullet hole: the square middle of the windshield cracks (Assets/Textures/Windshield_Cracks.png).</summary>
		internal static Material CrackedGlass
		{
			get
			{
				var m = Transparent(Lit("Dinery_GlassCracked", null, new Color(0.9f, 0.95f, 1f, 0.9f), 0.9f), false);
				m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Windshield_Cracks.png"));
				m.SetTextureScale("_BaseMap", new Vector2(0.58f, 1f));
				m.SetTextureOffset("_BaseMap", new Vector2(0.21f, 0f));
				return m;
			}
		}

		/// <summary>The same cracks over the tall pane of a front door: the quad lies on its side, the length of the picture up the door.</summary>
		internal static Material CrackedDoor
		{
			get
			{
				var m = Transparent(Lit("Dinery_DoorCracked", null, new Color(0.9f, 0.95f, 1f, 0.9f), 0.15f), false); // smoother, the lamp over the door burns a white spot in it
				m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Windshield_Cracks.png"));
				m.SetTextureScale("_BaseMap", new Vector2(1f, 0.9f));
				m.SetTextureOffset("_BaseMap", new Vector2(0f, 0.05f));
				return m;
			}
		}

		// ================================================================== placing

		/// <summary>A flat decal lying on a floor at <paramref name="at"/> (local), a square of <paramref name="size"/> m.</summary>
		internal static GameObject PutDecal(Transform parent, Decal kind, Vector3 at, float yaw, float size, bool level = false)
		{
			var go = Primitive(PrimitiveType.Quad, "Decal_" + kind, parent, DecalMaterial(kind), at, Quaternion.Euler(90f, yaw, 0f), new Vector3(size, size, 1f));
			var r = go.GetComponent<MeshRenderer>();
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			if (level)
				go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			return go;
		}

		internal static GameObject Put(Transform parent, string prefab, Vector3 at, Vector3 euler, string name = null)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), parent);
			go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(euler));
			if (name != null)
				go.name = name;
			return go;
		}

		/// <summary>
		/// A pane knocked out, blocked from the inside by the top of a diner table, its leg off: it stands on two crates pushed to the wall,
		/// leans on the window frame and is propped by cardboard boxes. <paramref name="sill"/> = the lower edge of the pane (local, on the
		/// glass plane), <paramref name="outward"/> = out of the building, <paramref name="floor"/> = the floor inside, below the sill. With
		/// <paramref name="inside"/> off only what is seen from the outside is made (the top in the hole). <paramref name="lean"/>: how far
		/// the top leans onto the frame, degrees.
		/// </summary>
		internal static Transform BrokenWindow(Transform parent, Vector3 sill, Vector3 outward, float width, float height, float floor, bool inside, float lean)
		{
			var root = Child(parent, "BrokenWindow");
			var turn = Quaternion.LookRotation(-outward, Vector3.up); // root forward = into the room, its right = along the window
			root.SetLocalPositionAndRotation(sill, turn);
			var glass = Primitive(PrimitiveType.Quad, "Glass", root, WindowGlass, new Vector3(0f, height * 0.5f, -0.012f), Quaternion.identity, new Vector3(width, height, 1f));
			glass.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			var chrome = Lit("Dinery_TableChrome", null, new Color(0.78f, 0.79f, 0.8f), 0.85f);
			chrome.SetFloat("_Metallic", 0.8f);
			const float thick = 0.032f, depth = 0.05f, crate = 0.6f;

			// Upright, its face to the window; inside as long as the tables of the booths are, down to the crates.
			float ground = floor - sill.y, stand = inside ? ground + crate : 0f, tall = inside ? 1.6f : height - 0.2f, slope = Mathf.Tan(lean * Mathf.Deg2Rad);
			float wide = inside ? 0.94f : width - 0.1f, foot = depth + tall * Mathf.Sin(lean * Mathf.Deg2Rad); // how far from the wall it stands
			var up = Child(root, "TableTop");
			up.SetLocalPositionAndRotation(new Vector3(0.02f, stand, foot), Quaternion.Euler(-lean, 0f, 2f));
			Primitive(PrimitiveType.Cube, "Top", up, TableTop, new Vector3(0f, tall * 0.5f, thick * 0.5f), Quaternion.identity, new Vector3(wide, tall, thick));
			Primitive(PrimitiveType.Cube, "Edge", up, chrome, new Vector3(0f, tall * 0.5f, thick * 0.5f), Quaternion.identity, new Vector3(wide + 0.012f, tall + 0.012f, thick - 0.008f));
			if (!inside)
				return root;

			// Its underside, to the room: bare board and the plate the leg was screwed to.
			var board = Lit("Dinery_TableUnder", null, new Color(0.34f, 0.25f, 0.16f), 0.15f);
			Primitive(PrimitiveType.Cube, "Under", up, board, new Vector3(0f, tall * 0.5f, thick), Quaternion.identity, new Vector3(wide - 0.05f, tall - 0.05f, 0.012f));
			Primitive(PrimitiveType.Cube, "Plate", up, chrome, new Vector3(0f, tall * 0.5f, thick + 0.009f), Quaternion.identity, new Vector3(0.24f, 0.24f, 0.008f));
			Primitive(PrimitiveType.Cylinder, "Socket", up, chrome, new Vector3(0f, tall * 0.5f, thick + 0.025f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.085f, 0.03f, 0.085f));

			Material wood = Asset("Assets/_Materials/Crate.mat"), kraft = Asset("Assets/_Materials/Level/Mall_BoxKraft.mat"), brown = Asset("Assets/_Materials/Level/Mall_BoxKraftDark.mat");
			foreach (float s in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Crate", root, wood, new Vector3(s * 0.315f, ground + crate * 0.5f, 0.35f + s * 0.02f), Quaternion.Euler(0f, s * 2.5f, 0f), Vector3.one * crate);
			// On the crates, each box against the leaning top.
			float on = 0f;
			void Box(Material m, float x, float yaw, Vector3 size)
			{
				float back = foot + thick + 0.02f - slope * on + size.x * 0.5f * Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
				Primitive(PrimitiveType.Cube, "Box", root, m, new Vector3(x, stand + on + size.y * 0.5f, back + size.z * 0.5f), Quaternion.Euler(0f, yaw, 0f), size);
				on += size.y;
			}
			Box(kraft, -0.04f, 2f, new Vector3(0.7f, 0.4f, 0.4f));
			Box(brown, 0.08f, -4f, new Vector3(0.54f, 0.34f, 0.36f));
			Box(kraft, -0.02f, 5f, new Vector3(0.4f, 0.26f, 0.3f));
			Primitive(PrimitiveType.Cube, "Box", root, brown, new Vector3(0.9f, ground + 0.19f, 0.34f), Quaternion.Euler(0f, 17f, 0f), new Vector3(0.5f, 0.38f, 0.42f)); // one left over
			return root;
		}

		private static Material Asset(string path)
		{
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
				Debug.LogError($"{Log} No material {path}.");
			return m;
		}

		// ================================================================== meshes

		private static Mesh Keep(Mesh mesh, bool first)
		{
			mesh.RecalculateBounds();
			mesh.RecalculateTangents();
			var main = AssetDatabase.LoadMainAssetAtPath(MeshPath);
			var existing = first ? main as Mesh : AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().FirstOrDefault(m => m.name == mesh.name);
			if (existing != null)
			{
				existing.Clear(false);
				existing.vertices = mesh.vertices;
				existing.normals = mesh.normals;
				existing.uv = mesh.uv;
				existing.tangents = mesh.tangents;
				existing.triangles = mesh.triangles;
				existing.RecalculateBounds();
				Object.DestroyImmediate(mesh);
				EditorUtility.SetDirty(existing);
				return existing;
			}
			if (main == null)
				AssetDatabase.CreateAsset(mesh, MeshPath);
			else
				AssetDatabase.AddObjectToAsset(mesh, MeshPath);
			return mesh;
		}

		private static void SavePrefab(string path, Mesh mesh, Material material)
		{
			var go = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = material;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			PrefabUtility.SaveAsPrefabAsset(go, path);
			Object.DestroyImmediate(go);
		}

		private sealed class Builder
		{
			public readonly List<Vector3> V = new(), N = new();
			public readonly List<Vector2> UV = new();
			public readonly List<int> T = new();

			public int Add(Vector3 v, Vector3 n, Vector2 uv)
			{
				V.Add(v);
				N.Add(n);
				UV.Add(uv);
				return V.Count - 1;
			}

			// A quad a-b-c-d (around), turned to face the normal of its first vertex.
			public void Quad(int a, int b, int c, int d)
			{
				Tri(a, b, c);
				Tri(a, c, d);
			}

			public void Tri(int a, int b, int c)
			{
				var face = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
				var want = N[a] + N[b] + N[c];
				bool flip = Vector3.Dot(face, want) < 0f;
				T.Add(a);
				T.Add(flip ? c : b);
				T.Add(flip ? b : c);
			}

			public Mesh Mesh(string name)
			{
				var m = new Mesh { name = name };
				m.SetVertices(V);
				m.SetNormals(N);
				m.SetUVs(0, UV);
				m.SetTriangles(T, 0);
				return m;
			}
		}

		// Atlas Dinery_mug (1254 px): pixel → UV.
		private static Vector2 Px(float x, float y) => new(x / 1254f, 1f - y / 1254f);

		// A diner mug, 9.5 cm, the handle toward +X, the logo toward −X. Every part of it on its island of the atlas.
		private static Mesh MugMesh()
		{
			const int n = 12;
			const float r = 0.042f, wall = 0.005f, h = 0.095f, floor = 0.009f, bevel = 0.004f;
			var b = new Builder();
			Vector3 Dir(int i) => new(Mathf.Cos(2f * Mathf.PI * i / n), 0f, Mathf.Sin(2f * Mathf.PI * i / n));
			Vector2 Ring(Vector2 centre, float radius, int i, float share) // a point of a circle island, share = 0 centre … 1 edge
			{
				var d = Dir(i);
				return centre + new Vector2(d.x, d.z) * radius * share;
			}
			Vector2 inside = Px(256f, 256f), under = Px(708f, 272f);
			const float insideR = 238f / 1254f, underR = 188f / 1254f;

			// Outside: the band, its seam behind the handle.
			int[] lo = new int[n + 1], hi = new int[n + 1], bev = new int[n + 1];
			for (int i = 0; i <= n; i++)
			{
				var d = Dir(i);
				float u = Mathf.Lerp(40f, 1215f, i / (float)n);
				bev[i] = b.Add(d * (r - bevel * 0.6f), (d - Vector3.up).normalized, Px(u, 1185f));
				lo[i] = b.Add(d * r + Vector3.up * bevel, d, Px(u, 1165f));
				hi[i] = b.Add(d * r + Vector3.up * h, d, Px(u, 585f));
			}
			for (int i = 0; i < n; i++)
			{
				b.Quad(lo[i], lo[i + 1], hi[i + 1], hi[i]);
				b.Quad(bev[i], bev[i + 1], lo[i + 1], lo[i]);
			}
			// The rim, the inner wall, the bottom inside: the "inside" island, from its edge to its middle.
			(float radius, float y, float share, Vector3 normal)[] rings =
			{
				(r, h, 1f, Vector3.up), (r - wall, h, 0.95f, Vector3.up), (r - wall, h, 0.95f, Vector3.zero), (r - wall, floor, 0.66f, Vector3.zero),
				(r - wall, floor, 0.66f, Vector3.up),
			};
			var prev = new int[n];
			for (int k = 0; k < rings.Length; k++)
			{
				var row = new int[n];
				for (int i = 0; i < n; i++)
				{
					var d = Dir(i);
					var normal = rings[k].normal == Vector3.zero ? -d : rings[k].normal;
					row[i] = b.Add(d * rings[k].radius + Vector3.up * rings[k].y, normal, Ring(inside, insideR, i, rings[k].share));
				}
				if (k is 1 or 3)
					for (int i = 0; i < n; i++)
					{
						int j = (i + 1) % n;
						b.Quad(prev[i], prev[j], row[j], row[i]);
					}
				prev = row;
			}
			int centre = b.Add(Vector3.up * floor, Vector3.up, inside);
			for (int i = 0; i < n; i++)
				b.Tri(centre, prev[i], prev[(i + 1) % n]);

			// The bottom outside.
			int middle = b.Add(Vector3.up * 0.0005f, Vector3.down, under);
			var foot = new int[n];
			for (int i = 0; i < n; i++)
				foot[i] = b.Add(Dir(i) * (r - bevel * 0.6f), Vector3.down, Ring(under, underR, i, 1f));
			for (int i = 0; i < n; i++)
				b.Tri(middle, foot[(i + 1) % n], foot[i]);

			// The handle: a bent tube in the XY plane, its side view on the "D" island.
			const int along = 6, round = 5;
			const float cx = r - 0.002f, cy = 0.055f, rx = 0.024f, ry = 0.018f, ta = 0.005f, tb = 0.006f;
			Vector3 Path(float t) // t 0..1 from the top end round to the bottom end
			{
				float a = Mathf.Lerp(90f, -90f, t) * Mathf.Deg2Rad;
				return new Vector3(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry, 0f);
			}
			float x0 = r - 0.004f, x1 = cx + rx + ta, y0 = cy - ry - ta, y1 = cy + ry + ta;
			Vector2 Side(Vector3 p) => Px(Mathf.Lerp(1012f, 1244f, Mathf.InverseLerp(x0, x1, p.x)), Mathf.Lerp(500f, 46f, Mathf.InverseLerp(y0, y1, p.y)));
			var tube = new int[along + 1, round];
			for (int s = 0; s <= along; s++)
			{
				float t = s / (float)along;
				Vector3 p = Path(t), tangent = (Path(Mathf.Min(1f, t + 0.01f)) - Path(Mathf.Max(0f, t - 0.01f))).normalized;
				Vector3 normal = Vector3.Cross(Vector3.forward, tangent).normalized; // in the plane, away from the middle of the bend
				if (Vector3.Dot(normal, p - new Vector3(cx, cy, 0f)) < 0f)
					normal = -normal;
				for (int k = 0; k < round; k++)
				{
					float a = 2f * Mathf.PI * k / round;
					Vector3 off = normal * Mathf.Cos(a) * ta + Vector3.forward * Mathf.Sin(a) * tb;
					tube[s, k] = b.Add(p + off, off.normalized, Side(p + off));
				}
			}
			for (int s = 0; s < along; s++)
				for (int k = 0; k < round; k++)
					b.Quad(tube[s, k], tube[s + 1, k], tube[s + 1, (k + 1) % round], tube[s, (k + 1) % round]);
			var mesh = b.Mesh("Mug");
			return mesh;
		}

		private static List<Vector2> Circle(int n) =>
			Enumerable.Range(0, n).Select(i => new Vector2(Mathf.Cos(2f * Mathf.PI * i / n), Mathf.Sin(2f * Mathf.PI * i / n)) * PlateR).ToList();

		// Half a plate: the rim from one side round to the other, then the break back across the middle, jagged.
		private static List<Vector2> HalfOutline()
		{
			var points = new List<Vector2>();
			for (int i = 0; i <= 8; i++)
			{
				float a = Mathf.PI * i / 8f;
				points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * PlateR);
			}
			float[] jag = { 0f, -0.004f, 0.007f, -0.006f, 0.005f, -0.003f, 0.008f, -0.005f };
			for (int i = 1; i < jag.Length; i++)
				points.Add(new Vector2(Mathf.Lerp(-PlateR, PlateR, i / (float)jag.Length) * 0.97f, jag[i]));
			return points;
		}

		private const float PlateR = 0.115f;

		private static float PlateTop(float r) => r < 0.07f ? 0.006f : r < 0.105f ? Mathf.Lerp(0.006f, 0.016f, Mathf.SmoothStep(0f, 1f, (r - 0.07f) / 0.035f)) : Mathf.Lerp(0.016f, 0.0172f, (r - 0.105f) / 0.01f);
		private static float PlateBottom(float r) => r < 0.06f ? Mathf.Lerp(0.003f, 0f, r / 0.06f) : Mathf.Lerp(0f, 0.012f, (r - 0.06f) / 0.055f);

		// A plate (or a piece of it): the outline seen from above around a middle point; heights from the distance to the plate's centre.
		private static Mesh PlateMesh(List<Vector2> outline, Vector2 middle, string name)
		{
			float[] steps = { 0.61f, 1f };
			int n = outline.Count;
			var b = new Builder();
			Vector2 Uv(Vector2 p) => new(0.4944f + p.x / PlateR * 0.49f, 0.4996f + p.y / PlateR * 0.496f);
			foreach (bool top in new[] { true, false })
			{
				var normal = top ? Vector3.up : Vector3.down;
				float height = top ? PlateTop(middle.magnitude) : PlateBottom(middle.magnitude);
				int center = b.Add(new Vector3(middle.x, height, middle.y), normal, Uv(middle));
				var grid = new int[steps.Length, n];
				for (int s = 0; s < steps.Length; s++)
					for (int i = 0; i < n; i++)
					{
						var p = middle + (outline[i] - middle) * steps[s];
						float r = p.magnitude;
						grid[s, i] = b.Add(new Vector3(p.x, top ? PlateTop(r) : PlateBottom(r), p.y), top ? Vector3.up : Vector3.down, Uv(p));
					}
				for (int i = 0; i < n; i++)
					b.Tri(center, grid[0, i], grid[0, (i + 1) % n]);
				for (int s = 0; s + 1 < steps.Length; s++)
					for (int i = 0; i < n; i++)
					{
						int j = (i + 1) % n;
						b.Quad(grid[s, i], grid[s, j], grid[s + 1, j], grid[s + 1, i]);
					}
			}
			// The edge all round: glaze on the rim, plain white where it broke.
			for (int i = 0; i < n; i++)
			{
				int j = (i + 1) % n;
				Vector2 a = outline[i], c = outline[j], out2 = new Vector2(c.y - a.y, a.x - c.x).normalized;
				if (Vector2.Dot(out2, (a + c) * 0.5f - middle) < 0f)
					out2 = -out2;
				var normal = new Vector3(out2.x, 0f, out2.y);
				Vector2 white = new(0.5f, 0.5f);
				int a0 = b.Add(new Vector3(a.x, PlateBottom(a.magnitude), a.y), normal, white), a1 = b.Add(new Vector3(a.x, PlateTop(a.magnitude), a.y), normal, white);
				int c0 = b.Add(new Vector3(c.x, PlateBottom(c.magnitude), c.y), normal, white), c1 = b.Add(new Vector3(c.x, PlateTop(c.magnitude), c.y), normal, white);
				b.Quad(a0, c0, c1, a1);
			}
			var mesh = b.Mesh(name);
			mesh.RecalculateNormals(); // smooth over the dish; the edge has vertices of its own
			return mesh;
		}
	}
}
