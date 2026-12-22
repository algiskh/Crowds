using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Level Tools ▸ Optimize Level Rendering. Levels are Instantiated at runtime, so Unity's static batching never
	/// applies, and the builders make hundreds of small primitives (floor dashes, gate stripes, lamps, cages, board
	/// panels…). Almost all of them cast shadows, and each shadow cascade draws them all again. Two passes over each
	/// built level prefab, both safe to re-run. The level builders call it after a rebuild.
	/// <list type="number">
	/// <item>Shadows: renderers that are flat (bounds height &lt; 8 cm, e.g. paint, dashes, stripes) or tiny (&lt; 25 cm)
	/// stop casting shadows; they cast none you could see from the top-down camera.</item>
	/// <item>Static merge: renderers that nothing can move or toggle are merged into one mesh per 16 m cell ×
	/// material × render settings. Their GameObjects stay, only the MeshFilter and MeshRenderer are removed. A renderer
	/// is left alone when it or any ancestor (below the level root) has a component other than Transform, MeshFilter,
	/// MeshRenderer or NavMeshModifier, is referenced from any component in the prefab, carries a tag, or belongs to a
	/// nested prefab instance. Tall and low pieces are merged separately, because the see-through shader decides from
	/// the renderer bounds whether an occluder is tall enough to cut. NavMeshModifier settings are kept per group, so
	/// the navmesh bake sees the same geometry.</item>
	/// </list>
	/// See Docs/LevelRenderingPerf.md.
	/// </summary>
	public static class LevelRenderOptimizer
	{
		private const string Log = "[LevelRenderOptimizer]";
		private const string MergedRootName = "StaticMerged";
		private const string MeshFolder = "Assets/_Prefabs/Levels/Meshes";
		private const float CellSize = 16f;
		private const float FlatHeight = 0.08f, TinySize = 0.25f;
		private const float TallAboveFloor = 1.2f;

		internal static readonly string[] LevelPaths =
		{
			"Assets/_Prefabs/Levels/Level_00_Tunnel.prefab",
			HighwayLevelBuilder.Path,
			DineryLevelBuilder.StoryPath,
			"Assets/_Prefabs/Levels/Level_01b_TrailerPark.prefab",
			"Assets/_Prefabs/Levels/Level_02_Key.prefab",
			"Assets/_Prefabs/Levels/Level_03_Hockey.prefab",
			"Assets/_Prefabs/Levels/Level_06_Baseball.prefab",
			"Assets/_Prefabs/Levels/Level_07_Mall.prefab",
			"Assets/_Prefabs/Levels/Level_08_ColdStorage.prefab",
			"Assets/_Prefabs/Levels/Level_09_MainStreet.prefab",
			"Assets/_Prefabs/Levels/Level_S_Dinery.prefab",
			"Assets/_Prefabs/Levels/LevelSwarms.prefab",
		};

		[MenuItem("Tools/Crowds/Level Tools/Optimize Level Rendering")]
		public static void OptimizeAll()
		{
			foreach (var path in LevelPaths)
				Optimize(path, save: false);
			AssetDatabase.SaveAssets();
		}

		/// <summary>For the level builders: optimizes one freshly saved level prefab.</summary>
		internal static void Optimize(string prefabPath)
		{
			Optimize(prefabPath, save: true);
			MinimapBaker.Bake(prefabPath); // a rebuilt level gets its pixel minimap back (Docs/MinimapFeature.md)
		}

		private readonly struct GroupKey : System.IEquatable<GroupKey>
		{
			public readonly Material Material;
			public readonly int CellX, CellZ, Layer;
			public readonly ShadowCastingMode Shadows;
			public readonly bool ReceiveShadows, Tall, NavIgnore, NavOverride;
			public readonly uint RenderingLayers;
			public readonly int NavArea;

			public GroupKey(Material material, int cellX, int cellZ, int layer, ShadowCastingMode shadows, bool receive,
				bool tall, uint renderingLayers, bool navIgnore, bool navOverride, int navArea)
			{
				Material = material; CellX = cellX; CellZ = cellZ; Layer = layer; Shadows = shadows;
				ReceiveShadows = receive; Tall = tall; RenderingLayers = renderingLayers;
				NavIgnore = navIgnore; NavOverride = navOverride; NavArea = navArea;
			}

			public bool Equals(GroupKey o) => Material == o.Material && CellX == o.CellX && CellZ == o.CellZ &&
			                                  Layer == o.Layer && Shadows == o.Shadows && ReceiveShadows == o.ReceiveShadows &&
			                                  Tall == o.Tall && RenderingLayers == o.RenderingLayers &&
			                                  NavIgnore == o.NavIgnore && NavOverride == o.NavOverride && NavArea == o.NavArea;

			public override bool Equals(object obj) => obj is GroupKey o && Equals(o);

			public override int GetHashCode() => System.HashCode.Combine(Material, CellX, CellZ, Layer, (int)Shadows,
				System.HashCode.Combine(ReceiveShadows, Tall, RenderingLayers, NavIgnore, NavOverride, NavArea));
		}

		private static void Optimize(string path, bool save)
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
			{
				Debug.LogWarning($"{Log} {path} not found — skipped.");
				return;
			}
			string levelName = Path.GetFileNameWithoutExtension(path);
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				int before = root.GetComponentsInChildren<MeshRenderer>(true).Length;
				int shadowsOff = CullShadows(root);
				int merged = Merge(root, levelName, out int groups);
				OrderSurfaces.FitMeshes(root); // picture / box UVs of the ordered textures (Docs/LevelSurfacesFeature.md)
				PrefabUtility.SaveAsPrefabAsset(root, path);
				int after = root.GetComponentsInChildren<MeshRenderer>(true).Length;
				Debug.Log($"{Log} {levelName}: renderers {before} → {after} ({merged} merged into {groups}), " +
				          $"shadow casting off on {shadowsOff} flat/tiny renderers.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			if (save)
				AssetDatabase.SaveAssets();
		}

		// ------------------------------------------------------------------ shadows

		private static int CullShadows(GameObject root)
		{
			int count = 0;
			foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
			{
				if (r.shadowCastingMode != ShadowCastingMode.On)
					continue;
				var size = r.bounds.size;
				bool flat = size.y < FlatHeight;
				bool tiny = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < TinySize;
				if (!flat && !tiny)
					continue;
				r.shadowCastingMode = ShadowCastingMode.Off;
				count++;
			}
			return count;
		}

		// ------------------------------------------------------------------ merge

		private static int Merge(GameObject root, string levelName, out int groupCount)
		{
			groupCount = 0;
			var dynamicSet = CollectDynamic(root);
			var groups = new Dictionary<GroupKey, List<CombineInstance>>();
			var order = new List<GroupKey>();
			var sources = new List<MeshRenderer>();
			var toRoot = root.transform.worldToLocalMatrix;

			foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
			{
				if (!IsStatic(r.transform, root.transform, dynamicSet))
					continue;
				var mf = r.GetComponent<MeshFilter>();
				var mesh = mf != null ? mf.sharedMesh : null;
				var mats = r.sharedMaterials;
				if (mesh == null || mats.Length == 0 || !r.enabled || !r.gameObject.activeInHierarchy)
					continue;
				if (mesh.subMeshCount != mats.Length || System.Array.Exists(mats, m => m == null))
					continue;

				var b = r.bounds;
				var nav = r.GetComponentInParent<NavMeshModifier>(true);
				bool navIgnore = nav != null && nav.ignoreFromBuild;
				bool navOverride = nav != null && nav.overrideArea;
				int navArea = navOverride ? nav.area : 0;
				var matrix = toRoot * r.transform.localToWorldMatrix;
				for (int s = 0; s < mats.Length; s++)
				{
					var key = new GroupKey(mats[s], Mathf.FloorToInt(b.center.x / CellSize), Mathf.FloorToInt(b.center.z / CellSize),
						r.gameObject.layer, r.shadowCastingMode, r.receiveShadows, b.max.y > FloorY + TallAboveFloor,
						r.renderingLayerMask, navIgnore, navOverride, navArea);
					if (!groups.TryGetValue(key, out var list))
					{
						groups[key] = list = new List<CombineInstance>();
						order.Add(key);
					}
					list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = matrix });
				}
				sources.Add(r);
			}

			// Only worth it where more than one renderer ends up in a group, or where a lone cube needs its own UVs.
			int mergedSources = 0;
			var container = $"{MeshFolder}/{levelName}_StaticMerged.asset";
			var parent = root.transform.Find(MergedRootName);
			var keep = new HashSet<MeshRenderer>();
			var worth = new List<GroupKey>();
			foreach (var key in order)
				if (groups[key].Count > 1 || OrderSurfaces.NeedsOwnMesh(groups[key][0].mesh, key.Material))
					worth.Add(key);
			if (worth.Count == 0)
				return 0;

			// Renderers whose every submesh landed in a single-element group gain nothing: leave them.
			var worthSet = new HashSet<GroupKey>(worth);
			foreach (var r in sources)
			{
				var b = r.bounds;
				bool any = false;
				var nav = r.GetComponentInParent<NavMeshModifier>(true);
				foreach (var m in r.sharedMaterials)
				{
					var key = new GroupKey(m, Mathf.FloorToInt(b.center.x / CellSize), Mathf.FloorToInt(b.center.z / CellSize),
						r.gameObject.layer, r.shadowCastingMode, r.receiveShadows, b.max.y > FloorY + TallAboveFloor,
						r.renderingLayerMask, nav != null && nav.ignoreFromBuild, nav != null && nav.overrideArea,
						nav != null && nav.overrideArea ? nav.area : 0);
					if (!worthSet.Contains(key))
					{
						any = false;
						break;
					}
					any = true;
				}
				if (!any)
					keep.Add(r);
			}
			// A kept renderer must not also be drawn by a merged mesh: drop its instances from the groups.
			if (keep.Count > 0)
			{
				var keptMeshes = new HashSet<(Mesh, Matrix4x4)>();
				foreach (var r in keep)
					keptMeshes.Add((r.GetComponent<MeshFilter>().sharedMesh, toRoot * r.transform.localToWorldMatrix));
				foreach (var key in worth)
					groups[key].RemoveAll(ci => keptMeshes.Contains((ci.mesh, ci.transform)));
				worth.RemoveAll(k => groups[k].Count == 0);
			}

			// One container asset per level holds every merged mesh. A freshly built prefab (no StaticMerged yet)
			// starts a new container; a re-run on an already merged prefab only appends (the old meshes are in use).
			bool fresh = parent == null;
			if (fresh && AssetDatabase.LoadMainAssetAtPath(container) != null)
				AssetDatabase.DeleteAsset(container);
			EnsureFolder(MeshFolder);
			if (fresh)
			{
				parent = new GameObject(MergedRootName).transform;
				parent.SetParent(root.transform, false);
			}
			bool first = AssetDatabase.LoadMainAssetAtPath(container) == null;
			int index = parent.childCount;
			foreach (var key in worth)
			{
				var mesh = new Mesh
				{
					name = $"{levelName}_{key.Material.name}_{key.CellX}_{key.CellZ}{(key.Tall ? "_T" : "")}_{index++}",
					indexFormat = IndexFormat.UInt32,
				};
				mesh.CombineMeshes(groups[key].ToArray(), true, true);
				mesh.RecalculateBounds();
				if (first)
				{
					AssetDatabase.CreateAsset(mesh, container);
					first = false;
				}
				else
				{
					AssetDatabase.AddObjectToAsset(mesh, container);
				}

				var go = new GameObject(mesh.name) { layer = key.Layer };
				go.transform.SetParent(parent, false);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				var mr = go.AddComponent<MeshRenderer>();
				mr.sharedMaterial = key.Material;
				mr.shadowCastingMode = key.Shadows;
				mr.receiveShadows = key.ReceiveShadows;
				mr.renderingLayerMask = key.RenderingLayers;
				mr.lightProbeUsage = LightProbeUsage.Off;
				mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
				if (key.NavIgnore || key.NavOverride)
				{
					var nav = go.AddComponent<NavMeshModifier>();
					nav.ignoreFromBuild = key.NavIgnore;
					nav.overrideArea = key.NavOverride;
					nav.area = key.NavArea;
				}
				groupCount++;
			}

			foreach (var r in sources)
			{
				if (keep.Contains(r))
					continue;
				var mf = r.GetComponent<MeshFilter>();
				Object.DestroyImmediate(r);
				if (mf != null)
					Object.DestroyImmediate(mf);
				mergedSources++;
			}
			return mergedSources;
		}

		/// <summary>Transforms that may move, toggle or be looked up at runtime (their whole subtree is left alone).</summary>
		private static HashSet<Transform> CollectDynamic(GameObject root)
		{
			var set = new HashSet<Transform>();
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
			{
				if (t == root.transform)
					continue;
				if (t.name == MergedRootName || !t.CompareTag("Untagged") ||
				    PrefabUtility.IsPartOfPrefabInstance(t.gameObject))
				{
					set.Add(t);
					continue;
				}
				foreach (var c in t.GetComponents<Component>())
				{
					if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is NavMeshModifier)
						continue;
					set.Add(t);
					break;
				}
			}

			// Anything a component points at (renderers, GameObjects, transforms) — including the root's components.
			foreach (var c in root.GetComponentsInChildren<Component>(true))
			{
				if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer)
					continue;
				var so = new SerializedObject(c);
				var it = so.GetIterator();
				while (it.Next(true))
				{
					if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null)
						continue;
					switch (it.objectReferenceValue)
					{
						case GameObject go when go.transform.IsChildOf(root.transform):
							set.Add(go.transform);
							break;
						case Component comp when comp.transform.IsChildOf(root.transform) && comp.transform != root.transform:
							set.Add(comp.transform);
							break;
					}
				}
			}
			return set;
		}

		private static bool IsStatic(Transform t, Transform root, HashSet<Transform> dynamicSet)
		{
			for (var p = t; p != null && p != root; p = p.parent)
				if (dynamicSet.Contains(p))
					return false;
			return true;
		}
	}
}
