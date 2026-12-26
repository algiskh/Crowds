using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Bakes a liquidator into one skinned mesh with one material: the body, the accessories of his role (LiquidatorGearBuilder) and
	/// his gun, which never changes. Called by LiquidatorBuilder for each of the three prefabs; assets in Assets/Model/Liquidator/Baked.
	///  • One atlas for all three: the suit's own texture, flat colours of the gear and the guns in a corner no triangle uses.
	///  • The gun hangs on the right hand's bone; the magazine is a bone of its own (hidden while reloading). Its empty WeaponModel
	///    stays in the hand for the muzzle and the left hand (PlayerAnimator._heldModel).
	///  • Still an Animator with blend trees, not a crowd texture (VAT): arms layered over legs, IK and the aimed barrel need live bones.
	/// See Docs/LiquidatorFeature.md.
	/// </summary>
	internal sealed class LiquidatorBaker
	{
		internal const string Folder = "Assets/Model/Liquidator/Baked";
		private const string AtlasName = "Liquidator_Atlas";
		private const int Cell = 16; // px of a flat colour; its triangles sit on one texel, so mips never blur it

		private readonly Dictionary<Material, Vector2> _colours = new();
		private readonly Dictionary<int, Vector2> _slots = new();
		private readonly Texture2D _gear;

		public Material Day { get; }
		public Material Night { get; }

		/// <summary>Paints the atlas and the two materials; <paramref name="suit"/> = the body's own material.</summary>
		public LiquidatorBaker(Mesh body, Material suit, Material gear, IEnumerable<GunConfig> guns, float nightVisor)
		{
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder("Assets/Model/Liquidator", "Baked");
			var materials = guns.SelectMany(g => g.Model.GetComponentsInChildren<MeshRenderer>(true)).SelectMany(r => r.sharedMaterials).Distinct().ToList();
			Texture2D colour = Pixels(suit.GetTexture("_BaseMap")), glow = Pixels(suit.GetTexture("_EmissionMap"));
			_gear = Pixels(gear.GetTexture("_BaseMap"));
			var gearGlow = Pixels(gear.GetTexture("_EmissionMap"));
			float gearPower = gear.GetColor("_EmissionColor").r;
			int slots = _gear.width / _gear.height;
			if (glow.width != colour.width || glow.height != colour.height)
				throw new Exception("[LiquidatorBaker] The emission map must be the size of the colour map.");

			var free = FreeCells(body, colour.width / Cell, colour.height / Cell, slots + materials.Count);
			int next = 0;
			Vector2 Paint(Color c, Color light)
			{
				var cell = free[next++];
				for (int x = 0; x < Cell; x++)
					for (int y = 0; y < Cell; y++)
					{
						colour.SetPixel(cell.x * Cell + x, cell.y * Cell + y, c);
						glow.SetPixel(cell.x * Cell + x, cell.y * Cell + y, light);
					}
				return new Vector2((cell.x + 0.5f) * Cell / colour.width, (cell.y + 0.5f) * Cell / colour.height);
			}
			for (int i = 0; i < slots; i++)
			{
				int x = (int)((i + 0.5f) * _gear.width / slots), y = _gear.height / 2;
				_slots[i] = Paint(_gear.GetPixel(x, y), gearGlow.GetPixel(x, y) * gearPower);
			}
			foreach (var m in materials)
				_colours[m] = Paint(m.GetColor("_BaseColor"), Color.black);

			var colourMap = SaveTexture(colour, AtlasName, suit.GetTexture("_BaseMap"));
			var glowMap = SaveTexture(glow, AtlasName + "_Emission", suit.GetTexture("_EmissionMap"));
			Day = Skin("Liquidator_Baked", suit, colourMap, glowMap, 1f);
			Night = Skin("Liquidator_Baked_Night", suit, colourMap, glowMap, nightVisor);
		}

		/// <summary>Everything the body wears and holds goes into its own skinned renderer; <paramref name="view"/> gets the gun in the hand.</summary>
		public void Bake(PlayerAnimator view, GunConfig gun, string name)
		{
			var skins = view.GetComponentsInChildren<SkinnedMeshRenderer>(true);
			var body = skins[0]; // the gear is worn as the last sibling (LiquidatorGearBuilder.Wear)
			var source = body.sharedMesh;
			var binds = source.bindposes.ToList();
			var bones = body.bones.ToList();
			var so = new SerializedObject(view);
			var hand = (Transform)so.FindProperty("_weaponBone").objectReferenceValue;
			var parts = new Parts();
			parts.Add(source, Matrix4x4.identity, source.boneWeights, (_, uv) => uv, false);

			// Skinned gear: its bind pose is the model's root space, the body's is its own.
			int slots = _slots.Count;
			Vector2 Slot(int _, Vector2 uv) => _slots[Mathf.Clamp((int)(uv.x * slots), 0, slots - 1)];
			foreach (var worn in skins.Skip(1))
			{
				var mesh = worn.sharedMesh;
				parts.Add(mesh, binds[0].inverse * mesh.bindposes[0], mesh.boneWeights, Slot, true);
				Object.DestroyImmediate(worn.gameObject);
			}

			// Rigid gear on a bone (the sniper's helmet); its object stays for the lens.
			foreach (var filter in view.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name is "Gear_SniperHelmet"))
			{
				Rigid(filter, filter.transform.parent, Slot, true);
				Strip(filter);
			}

			// The gun, posed as PlayerAnimator does it.
			var model = Object.Instantiate(gun.Model, hand);
			model.name = gun.Model.name;
			float scale = Mathf.Max(hand.lossyScale.x, 1e-4f);
			model.transform.SetLocalPositionAndRotation(so.FindProperty("_weaponLocalPosition").vector3Value / scale,
				Quaternion.Euler(so.FindProperty("_weaponLocalEuler").vector3Value));
			model.transform.localScale = Vector3.one * (so.FindProperty("_weaponScale").floatValue / scale);
			var gunSo = new SerializedObject(model);
			var magazines = gunSo.FindProperty("_magazines");
			var clips = Enumerable.Range(0, magazines.arraySize).Select(i => (GameObject)magazines.GetArrayElementAtIndex(i).objectReferenceValue)
				.Where(m => m != null).Select(m => m.transform).ToList();
			foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
			{
				var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
				Rigid(filter, clips.FirstOrDefault(c => filter.transform.IsChildOf(c)) ?? hand, (sub, _) => _colours[materials[sub]], false);
				Strip(filter);
			}
			gunSo.FindProperty("_magazinesAreBones").boolValue = true;
			gunSo.ApplyModifiedPropertiesWithoutUndo();
			so.FindProperty("_heldModel").objectReferenceValue = model;
			so.ApplyModifiedPropertiesWithoutUndo();

			var baked = parts.ToMesh(binds);
			baked.name = name + "_Baked";
			int triangles = baked.triangles.Length / 3, vertices = baked.vertexCount;
			body.sharedMesh = SaveMesh(baked);
			body.bones = bones.ToArray();
			body.sharedMaterials = new[] { Day };
			var bounds = body.localBounds;
			bounds.Expand(1.2f / Mathf.Max(body.rootBone != null ? body.rootBone.lossyScale.x : 1f, 1e-4f)); // the barrel sticks out
			body.localBounds = bounds;
			Debug.Log($"[LiquidatorBaker] {name}: {triangles} triangles, {vertices} vertices, {bones.Count} bones, 1 renderer, 1 material.");

			// Glued to one bone; an object that isn't a bone of the body yet becomes one.
			void Rigid(MeshFilter filter, Transform bone, Func<int, Vector2, Vector2> uv, bool twoSided)
			{
				int index = bones.IndexOf(bone);
				if (index < 0)
				{
					int parent = bones.IndexOf(hand);
					bones.Add(bone);
					binds.Add(bone.worldToLocalMatrix * hand.localToWorldMatrix * binds[parent]);
					index = bones.Count - 1;
				}
				var mesh = filter.sharedMesh;
				var weights = Enumerable.Repeat(new BoneWeight { boneIndex0 = index, weight0 = 1f }, mesh.vertexCount).ToArray();
				parts.Add(mesh, binds[index].inverse * bone.worldToLocalMatrix * filter.transform.localToWorldMatrix, weights, uv, twoSided);
			}
		}

		private static void Strip(MeshFilter filter)
		{
			Object.DestroyImmediate(filter.GetComponent<MeshRenderer>());
			Object.DestroyImmediate(filter);
		}

		private sealed class Parts
		{
			private readonly List<Vector3> _verts = new(), _normals = new();
			private readonly List<Vector2> _uvs = new();
			private readonly List<BoneWeight> _weights = new();
			private readonly List<int> _tris = new();

			// Two-sided: thin plates get an inner side of their own, so the material can cull back faces.
			public void Add(Mesh mesh, Matrix4x4 to, BoneWeight[] weights, Func<int, Vector2, Vector2> uv, bool twoSided)
			{
				var (v, n, t) = (mesh.vertices, mesh.normals, mesh.uv);
				if (weights.Length != v.Length)
					throw new Exception($"[LiquidatorBaker] {mesh.name}: {weights.Length} weights for {v.Length} vertices.");
				for (int s = 0; s < mesh.subMeshCount; s++)
				{
					var indices = mesh.GetTriangles(s);
					for (int side = 0; side < (twoSided ? 2 : 1); side++)
					{
						var map = new Dictionary<int, int>();
						int At(int i)
						{
							if (map.TryGetValue(i, out int at))
								return at;
							map[i] = at = _verts.Count;
							_verts.Add(to.MultiplyPoint3x4(v[i]));
							_normals.Add(to.MultiplyVector(n[i]).normalized * (side == 0 ? 1f : -1f));
							_uvs.Add(uv(s, i < t.Length ? t[i] : Vector2.zero));
							_weights.Add(weights[i]);
							return at;
						}
						for (int i = 0; i < indices.Length; i += 3)
						{
							int a = At(indices[i]), b = At(indices[i + 1]), c = At(indices[i + 2]);
							_tris.Add(a);
							_tris.Add(side == 0 ? b : c);
							_tris.Add(side == 0 ? c : b);
						}
					}
				}
			}

			public Mesh ToMesh(List<Matrix4x4> binds)
			{
				var mesh = new Mesh();
				mesh.SetVertices(_verts);
				mesh.SetNormals(_normals);
				mesh.SetUVs(0, _uvs);
				mesh.SetTriangles(_tris, 0);
				mesh.boneWeights = _weights.ToArray();
				mesh.bindposes = binds.ToArray();
				mesh.RecalculateBounds();
				return mesh;
			}
		}

		// ------------------------------------------------------------------ assets

		// Cells no triangle of the body touches, nor their neighbours (the mips of the suit).
		private static List<Vector2Int> FreeCells(Mesh body, int columns, int rows, int count)
		{
			var used = new bool[columns, rows];
			var uv = body.uv;
			var triangles = body.triangles;
			for (int t = 0; t < triangles.Length; t += 3)
			{
				Vector2 a = uv[triangles[t]], b = uv[triangles[t + 1]], c = uv[triangles[t + 2]];
				int steps = Mathf.CeilToInt(Mathf.Max((a - b).magnitude, (b - c).magnitude, (c - a).magnitude) * columns * 3f) + 1;
				for (int i = 0; i <= steps; i++)
					for (int j = 0; i + j <= steps; j++)
					{
						var p = a + (b - a) * ((float)i / steps) + (c - a) * ((float)j / steps);
						used[Mathf.Clamp((int)(Mathf.Repeat(p.x, 1f) * columns), 0, columns - 1), Mathf.Clamp((int)(Mathf.Repeat(p.y, 1f) * rows), 0, rows - 1)] = true;
					}
			}
			bool Free(int x, int y)
			{
				for (int dx = -1; dx <= 1; dx++)
					for (int dy = -1; dy <= 1; dy++)
						if (x + dx >= 0 && x + dx < columns && y + dy >= 0 && y + dy < rows && used[x + dx, y + dy])
							return false;
				return true;
			}
			var free = new List<Vector2Int>();
			for (int y = 0; y < rows; y++)
				for (int x = 0; x < columns; x++)
					if (Free(x, y))
						free.Add(new Vector2Int(x, y));
			if (free.Count < count)
				throw new Exception($"[LiquidatorBaker] The suit's texture has {free.Count} free cells of {count}.");
			return free;
		}

		private static Texture2D Pixels(Texture asset)
		{
			var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			t.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(asset)));
			return t;
		}

		private static Texture2D SaveTexture(Texture2D texture, string name, Texture like)
		{
			string path = $"{Folder}/{name}.png";
			byte[] png = texture.EncodeToPNG();
			if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(png))
			{
				File.WriteAllBytes(path, png);
				AssetDatabase.ImportAsset(path);
			}
			var from = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(like));
			var to = (TextureImporter)AssetImporter.GetAtPath(path);
			var settings = new TextureImporterSettings();
			from.ReadTextureSettings(settings);
			to.SetTextureSettings(settings);
			to.maxTextureSize = from.maxTextureSize;
			to.textureCompression = from.textureCompression;
			foreach (string platform in new[] { "Standalone", "Android", "iPhone" })
				to.SetPlatformTextureSettings(from.GetPlatformTextureSettings(platform));
			to.SaveAndReimport();
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		private static Material Skin(string name, Material suit, Texture colour, Texture glow, float visor)
		{
			string path = $"{Folder}/{name}.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat == null)
			{
				mat = new Material(suit);
				AssetDatabase.CreateAsset(mat, path);
			}
			mat.SetTexture("_BaseMap", colour);
			mat.SetTexture("_EmissionMap", glow);
			mat.SetColor("_EmissionColor", new Color(visor, visor, visor, 1f));
			mat.EnableKeyword("_EMISSION");
			mat.SetFloat("_Smoothness", 0.25f); // between the cloth and the plates
			EditorUtility.SetDirty(mat);
			return mat;
		}

		// In place: the guid stays, the copies standing in the levels see the new mesh.
		private static Mesh SaveMesh(Mesh mesh)
		{
			string path = $"{Folder}/{mesh.name}.asset";
			var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
			if (old == null)
			{
				AssetDatabase.CreateAsset(mesh, path);
				return mesh;
			}
			old.Clear();
			old.vertices = mesh.vertices;
			old.normals = mesh.normals;
			old.uv = mesh.uv;
			old.triangles = mesh.triangles;
			old.boneWeights = mesh.boneWeights;
			old.bindposes = mesh.bindposes;
			old.RecalculateBounds();
			old.UploadMeshData(false);
			Object.DestroyImmediate(mesh);
			EditorUtility.SetDirty(old);
			return old;
		}
	}
}
