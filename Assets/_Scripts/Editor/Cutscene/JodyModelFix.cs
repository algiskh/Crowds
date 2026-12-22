using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Jody.fbx: the left strap of her apron is the right one mirrored with its faces turned inward, so from the front it isn't
	/// drawn at all. On import its triangles get their winding and normals turned back. The strap = triangles of the apron's
	/// submesh above the bib; the bad side is the one whose front faces look into the body. Both Jody prefabs use the fixed mesh.
	/// </summary>
	internal sealed class JodyModelFix : AssetPostprocessor
	{
		/// <summary>The skirt is one layer of triangles: its inside is drawn too. A material of its own in place of the one inside the FBX.</summary>
		[MenuItem("Tools/Crowds/Content/Fix Jody Skirt")]
		public static void FixSkirt()
		{
			const string model = "Assets/Model/Jody/Jody.fbx", name = "Jody_material.010", path = "Assets/Model/Jody/Jody_Skirt.mat";
			var importer = (ModelImporter)AssetImporter.GetAtPath(model);
			var skirt = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (skirt == null)
			{
				Material inside = null;
				foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(model))
					if (asset is Material m && m.name == name)
						inside = m;
				AssetDatabase.CreateAsset(skirt = new Material(inside) { name = "Jody_Skirt" }, path);
			}
			var all = new System.Collections.Generic.List<Material> { skirt };
			foreach (string copy in new[] { "K2_Jody_10", "Roof_Jody_5" })
				if (AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Materials/Cutscene/{copy}.mat") is { } m)
					all.Add(m);
			foreach (var m in all)
			{
				m.SetFloat("_Cull", 0f);
				m.doubleSidedGI = true;
				EditorUtility.SetDirty(m);
			}
			importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), skirt);
			importer.SaveAndReimport();
			AssetDatabase.SaveAssets();
		}

		private const int ApronSubmesh = 3;      // Jody_material.003: the red apron
		private const float BibTop = 1.455f / 1.801f; // the straps start above this share of her height

		private void OnPostprocessModel(GameObject root)
		{
			if (assetPath != CutsceneCharacters.JodyModel)
				return;
			foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
				if (skin.sharedMesh != null && skin.sharedMesh.subMeshCount > ApronSubmesh)
					Fix(skin.sharedMesh);
		}

		private static void Fix(Mesh mesh)
		{
			var v = mesh.vertices;
			var b = mesh.bounds;
			// The FBX keeps its mesh Z-up; T-posed arms make X the widest, so up is the taller of Y and Z.
			var up = b.size.z > b.size.y ? Vector3.forward : Vector3.up;
			float H(Vector3 p) => Vector3.Dot(p, up);
			float top = H(b.min) + H(b.size) * BibTop;
			var tris = mesh.GetTriangles(ApronSubmesh);

			// The way the bib looks: its triangles below the straps.
			Vector3 front = Vector3.zero;
			float middle = 0f;
			int bib = 0;
			for (int i = 0; i < tris.Length; i += 3)
			{
				Vector3 a = v[tris[i]], c = (a + v[tris[i + 1]] + v[tris[i + 2]]) / 3f;
				if (H(c) >= top)
					continue;
				front += Vector3.Cross(v[tris[i + 1]] - a, v[tris[i + 2]] - a);
				bib++;
			}
			front = Vector3.ProjectOnPlane(front, up).normalized;
			if (bib == 0 || front == Vector3.zero)
			{
				Debug.LogWarning("[JodyModelFix] No bib in the apron submesh: nothing done.");
				return;
			}
			middle = Vector3.Dot(b.center, front);
			var side = Vector3.Cross(up, front);

			// Strap triangles on both sides; on the bad side the front ones look into the body.
			var strap = new List<int>[2] { new(), new() };
			var inward = new int[2];
			for (int i = 0; i < tris.Length; i += 3)
			{
				Vector3 a = v[tris[i]], c = (a + v[tris[i + 1]] + v[tris[i + 2]]) / 3f;
				if (H(c) < top)
					continue;
				int s = Vector3.Dot(c - b.center, side) > 0f ? 1 : 0;
				strap[s].Add(i);
				if (Vector3.Dot(c, front) > middle && Vector3.Dot(Vector3.Cross(v[tris[i + 1]] - a, v[tris[i + 2]] - a), front) < 0f)
					inward[s]++;
			}
			int bad = inward[0] > inward[1] ? 0 : 1, good = 1 - bad;
			if (inward[bad] < 5 || inward[good] > 1)
			{
				Debug.Log($"[JodyModelFix] Straps look fine ({inward[0]} / {inward[1]} inward of {strap[0].Count} / {strap[1].Count}): nothing done. " +
				          $"Bounds {b.min}..{b.max}, front {front}, {mesh.subMeshCount} submeshes, apron {tris.Length / 3} triangles.");
				return;
			}

			var normals = mesh.normals;
			var tangents = mesh.tangents;
			var turned = new HashSet<int>();
			var flipped = new HashSet<int>(strap[bad]);
			foreach (int i in strap[bad])
			{
				(tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
				for (int k = 0; k < 3; k++)
					turned.Add(tris[i + k]);
			}
			// Vertices shared with faces that stay as they are keep their normals (the seam with the bib).
			for (int m = 0; m < mesh.subMeshCount; m++)
			{
				var other = m == ApronSubmesh ? tris : mesh.GetTriangles(m);
				for (int i = 0; i < other.Length; i += 3)
					if (m != ApronSubmesh || !flipped.Contains(i))
						for (int k = 0; k < 3; k++)
							turned.Remove(other[i + k]);
			}
			foreach (int i in turned)
			{
				if (normals.Length > i)
					normals[i] = -normals[i];
				if (tangents.Length > i)
					tangents[i] = new Vector4(-tangents[i].x, -tangents[i].y, -tangents[i].z, tangents[i].w);
			}
			mesh.SetTriangles(tris, ApronSubmesh);
			if (normals.Length == v.Length)
				mesh.normals = normals;
			if (tangents.Length == v.Length)
				mesh.tangents = tangents;
			Debug.Log($"[JodyModelFix] Apron strap turned out: {strap[bad].Count} triangles, {turned.Count} vertices.");
		}
	}
}
