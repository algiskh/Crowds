using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Cuts a baked vehicle mesh into pieces for <see cref="VehicleDebris"/>: each wheel whole, the rest by a 3 × 2 × 2 grid over
	/// the body (a triangle goes to the cell of its centre, so the edges come out ragged). Every triangle is doubled
	/// with a back side: the chunks are open shells. Called by the level builders for cars a boss can smash.
	/// </summary>
	public static class VehicleDebrisBuilder
	{
		private const string Folder = "Assets/_Prefabs/Vehicles/Debris";

		/// <summary>The wheel each triangle of a vehicle belongs to, −1 = the body.</summary>
		internal static int[] Wheels(Mesh mesh)
		{
			var vertices = mesh.vertices;
			var triangles = mesh.triangles;
			var bounds = mesh.bounds;
			// Shells: triangles joined by position (the mesh has split vertices along hard edges).
			var weld = new Dictionary<Vector3Int, int>();
			var parent = new List<int>();
			int Find(int i)
			{
				while (parent[i] != i)
					i = parent[i] = parent[parent[i]];
				return i;
			}
			var point = new int[vertices.Length];
			for (int i = 0; i < vertices.Length; i++)
			{
				var key = Vector3Int.RoundToInt(vertices[i] * 1000f);
				if (!weld.TryGetValue(key, out point[i]))
				{
					weld[key] = point[i] = parent.Count;
					parent.Add(parent.Count);
				}
			}
			for (int t = 0; t < triangles.Length; t += 3)
			{
				parent[Find(point[triangles[t]])] = Find(point[triangles[t + 1]]);
				parent[Find(point[triangles[t + 1]])] = Find(point[triangles[t + 2]]);
			}
			var shells = new Dictionary<int, Bounds>();
			for (int i = 0; i < vertices.Length; i++)
			{
				int root = Find(point[i]);
				if (shells.TryGetValue(root, out var b))
				{
					b.Encapsulate(vertices[i]);
					shells[root] = b;
				}
				else
				{
					shells[root] = new Bounds(vertices[i], Vector3.zero);
				}
			}

			// Wheels: round in side view, on the ground, narrow. Rims and hubs lie inside their boxes.
			var wheels = shells.Values.Where(b => b.min.y < bounds.min.y + 0.06f && b.size.y is > 0.45f and < 1.35f && // up to those of an MRAP
			                                      Mathf.Abs(b.size.y - b.size.z) < 0.08f && b.size.x < 0.5f).ToList();
			for (int i = 0; i < wheels.Count; i++)
			{
				var b = wheels[i];
				b.Expand(new Vector3(0.12f, 0.02f, 0.02f));
				wheels[i] = b;
			}
			int WheelOf(Bounds shell) => wheels.FindIndex(w => w.Contains(shell.min) && w.Contains(shell.max));
			var result = new int[triangles.Length / 3];
			for (int t = 0; t < triangles.Length; t += 3)
				result[t / 3] = WheelOf(shells[Find(point[triangles[t]])]);
			return result;
		}

		public static VehicleDebris For(Mesh mesh)
		{
			string path = $"{Folder}/{mesh.name}_Debris.asset";
			Directory.CreateDirectory(Folder);
			var vertices = mesh.vertices;
			var normals = mesh.normals;
			var uvs = mesh.uv;
			var triangles = mesh.triangles;
			var bounds = mesh.bounds;

			var wheelOf = Wheels(mesh);

			var groups = new SortedDictionary<int, List<int>>();
			for (int t = 0; t < triangles.Length; t += 3)
			{
				int group = wheelOf[t / 3];
				if (group < 0)
				{
					Vector3 c = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f - bounds.min;
					int z = Mathf.Clamp((int)(c.z / bounds.size.z * 3f), 0, 2);
					int x = c.x < bounds.extents.x ? 0 : 1;
					int y = c.y < bounds.size.y * 0.5f ? 0 : 1;
					group = 100 + z * 4 + x * 2 + y;
				}
				if (!groups.TryGetValue(group, out var list))
					groups[group] = list = new List<int>();
				list.Add(t);
			}

			var pieces = new List<Mesh>();
			var centers = new List<Vector3>();
			foreach (var pair in groups)
			{
				if (pair.Value.Count < 4)
					continue;
				var v = new List<Vector3>();
				var n = new List<Vector3>();
				var u = new List<Vector2>();
				var index = new List<int>();
				var map = new Dictionary<int, int>();
				int Vertex(int i, bool back)
				{
					int key = back ? ~i : i;
					if (map.TryGetValue(key, out int at))
						return at;
					map[key] = at = v.Count;
					v.Add(vertices[i]);
					n.Add(back ? -normals[i] : normals[i]);
					u.Add(uvs[i]);
					return at;
				}
				bool open = pair.Key >= 100; // wheels are closed
				foreach (int t in pair.Value)
				{
					int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
					index.Add(Vertex(a, false)); index.Add(Vertex(b, false)); index.Add(Vertex(c, false));
					if (!open)
						continue;
					index.Add(Vertex(a, true)); index.Add(Vertex(c, true)); index.Add(Vertex(b, true));
				}
				var box = new Bounds(v[0], Vector3.zero);
				foreach (var p in v)
					box.Encapsulate(p);
				for (int i = 0; i < v.Count; i++)
					v[i] -= box.center;
				var piece = new Mesh { name = $"{mesh.name}_{(open ? "Body" : "Wheel")}_{pieces.Count}" };
				piece.SetVertices(v);
				piece.SetNormals(n);
				piece.SetUVs(0, u);
				piece.SetTriangles(index, 0);
				piece.RecalculateBounds();
				piece.UploadMeshData(true);
				pieces.Add(piece);
				centers.Add(box.center);
			}

			var asset = AssetDatabase.LoadAssetAtPath<VehicleDebris>(path);
			if (asset == null)
			{
				asset = ScriptableObject.CreateInstance<VehicleDebris>();
				AssetDatabase.CreateAsset(asset, path);
			}
			foreach (var old in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToList())
				Object.DestroyImmediate(old, true);
			foreach (var piece in pieces)
				AssetDatabase.AddObjectToAsset(piece, asset);
			asset.Set(pieces.ToArray(), centers.ToArray());
			EditorUtility.SetDirty(asset);
			Debug.Log($"[VehicleDebris] {mesh.name}: {wheelOf.Max() + 1} wheels, {pieces.Count} pieces");
			return asset;
		}
	}
}
