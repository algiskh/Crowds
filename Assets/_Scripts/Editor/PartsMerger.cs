using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Bakes a prefab's primitive parts into one renderer (one submesh per material). Each renderer costs a draw call
	/// per pass (forward, shadow, depth prepass), and these props ride on every armed / helmeted mob: the Gunner's
	/// 15-part rifle + 9-part helmet were ~44 draws per mob (Docs/MobilePerf.md). Used by WeaponModelBuilder and
	/// HelmetModelBuilder after they create the parts.
	/// </summary>
	internal static class PartsMerger
	{
		/// <summary>
		/// Merges the direct children of <paramref name="parts"/> that have a MeshFilter + MeshRenderer (except
		/// <paramref name="keep"/>) into the mesh asset at <paramref name="meshPath"/> (edited in place on rebuilds, so
		/// the guid stays), puts it on a new "Mesh" child (<paramref name="ownChild"/>) or on <paramref name="parts"/>
		/// itself (a magazine, so hiding that object still hides it), and deletes the merged children. The first
		/// child's renderer settings (shadows, probes) are copied.
		/// </summary>
		public static void Merge(Transform parts, string meshPath, Transform keep, bool ownChild)
		{
			var byMaterial = new List<(Material material, List<CombineInstance> pieces)>();
			var merged = new List<GameObject>();
			MeshRenderer template = null;
			var toLocal = parts.worldToLocalMatrix;
			foreach (Transform child in parts)
			{
				if (child == keep || !child.TryGetComponent<MeshFilter>(out var filter)
				                  || !child.TryGetComponent<MeshRenderer>(out var renderer) || filter.sharedMesh == null)
					continue;
				template ??= renderer;
				var material = renderer.sharedMaterial;
				int index = byMaterial.FindIndex(e => e.material == material);
				if (index < 0)
				{
					byMaterial.Add((material, new List<CombineInstance>()));
					index = byMaterial.Count - 1;
				}
				byMaterial[index].pieces.Add(new CombineInstance
					{ mesh = filter.sharedMesh, transform = toLocal * child.localToWorldMatrix });
				merged.Add(child.gameObject);
			}
			if (byMaterial.Count == 0)
				return;

			// Per material: one submesh; then the submeshes side by side in the final mesh.
			var subMeshes = new CombineInstance[byMaterial.Count];
			for (int i = 0; i < byMaterial.Count; i++)
			{
				var sub = new Mesh();
				sub.CombineMeshes(byMaterial[i].pieces.ToArray(), mergeSubMeshes: true, useMatrices: true);
				subMeshes[i] = new CombineInstance { mesh = sub, transform = Matrix4x4.identity };
			}

			var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
			bool create = mesh == null;
			if (create)
				mesh = new Mesh();
			mesh.Clear();
			mesh.name = System.IO.Path.GetFileNameWithoutExtension(meshPath);
			mesh.CombineMeshes(subMeshes, mergeSubMeshes: false, useMatrices: false);
			mesh.RecalculateBounds();
			if (create)
				AssetDatabase.CreateAsset(mesh, meshPath);
			else
				EditorUtility.SetDirty(mesh);
			foreach (var sub in subMeshes)
				Object.DestroyImmediate(sub.mesh);

			var holder = parts;
			if (ownChild)
			{
				holder = new GameObject("Mesh").transform;
				holder.SetParent(parts, false);
			}
			holder.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
			var meshRenderer = holder.gameObject.AddComponent<MeshRenderer>();
			var materials = new Material[byMaterial.Count];
			for (int i = 0; i < materials.Length; i++)
				materials[i] = byMaterial[i].material;
			meshRenderer.sharedMaterials = materials;
			meshRenderer.shadowCastingMode = template.shadowCastingMode;
			meshRenderer.lightProbeUsage = template.lightProbeUsage;
			meshRenderer.reflectionProbeUsage = template.reflectionProbeUsage;
			meshRenderer.allowOcclusionWhenDynamic = template.allowOcclusionWhenDynamic;

			foreach (var go in merged)
				Object.DestroyImmediate(go);
		}
	}
}
