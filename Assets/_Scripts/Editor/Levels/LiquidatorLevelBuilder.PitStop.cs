using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	// The tyre shop the place is named after: a small garage with a roof sign against the containers of the depot, heaps of old tyres
	// round it, walls of stacked tyres as covers. Also the jack under the motorhome and its burst wheel. See Docs/LiquidatorLevelFeature.md.
	public static partial class LiquidatorLevelBuilder
	{
		private const string SignPicture = "Assets/Textures/Pit_Stop_Sign.png", SoundFolder = "Assets/_Sounds/Level";
		private const float ShopFront = -17.7f, ShopBack = -23.4f, ShopZ0 = -3f, ShopZ1 = 11f, ShopHeight = 3.3f;
		private const float TyreRadius = 0.375f, TyreWidth = 0.23f;

		private static Material Rubber => Mat("PitStop_Rubber", new Color(0.125f, 0.125f, 0.135f), 0f, 0.3f);

		private static void PitStop(Level l)
		{
			Material wall = Mat("PitStop_Wall", new Color(0.62f, 0.6f, 0.54f), 0f, 0.15f), red = Mat("PitStop_Red", new Color(0.56f, 0.06f, 0.045f), 0f, 0.35f),
				white = Mat("PitStop_White", new Color(0.8f, 0.78f, 0.72f), 0f, 0.2f), dark = Surface("Level_TunnelBlack"), steel = Surface("Tunnel_Guardrail"),
				lit = Mat("PitStop_Window", new Color(0.5f, 0.42f, 0.28f), 0f, 0.5f, new Color(1.5f, 1f, 0.45f)), sign = SignMaterial();
			var shop = new GameObject("PitStop");
			var t = shop.transform;
			float midX = (ShopFront + ShopBack) * 0.5f, midZ = (ShopZ0 + ShopZ1) * 0.5f, depth = ShopFront - ShopBack, length = ShopZ1 - ShopZ0;
			Vector3 At(float x, float y, float z) => V(x, z) + Vector3.up * y;
			Box(t, "Walls", wall, At(midX, ShopHeight * 0.5f, midZ), new Vector3(depth, ShopHeight, length));
			Box(t, "Roof", Mat("PitStop_Roof", new Color(0.3f, 0.3f, 0.32f), 0f, 0.1f), At(midX, ShopHeight + 0.03f, midZ), new Vector3(depth - 0.3f, 0.08f, length - 0.3f));
			foreach (float x in new[] { ShopFront, ShopBack })
				Box(t, "Parapet", red, At(x, ShopHeight + 0.1f, midZ), new Vector3(0.24f, 0.4f, length + 0.24f));
			foreach (float z in new[] { ShopZ0, ShopZ1 })
				Box(t, "Parapet", red, At(midX, ShopHeight + 0.1f, z), new Vector3(depth, 0.4f, 0.24f));
			// The chequered band over the doors.
			const float cell = 0.2f;
			Box(t, "Band", white, At(ShopFront + 0.02f, 2.86f, midZ), new Vector3(0.05f, cell * 2f, length));
			for (int i = 0; i < Mathf.RoundToInt(length / cell); i++)
				Box(t, "Check", dark, At(ShopFront + 0.045f, 2.86f + (i % 2 == 0 ? 0.5f : -0.5f) * cell, ShopZ0 + (i + 0.5f) * cell), new Vector3(0.02f, cell, cell));

			// Two garage doors: one shut, the other half up over a black inside with a stack of tyres in it.
			foreach (var (z, from) in new[] { (ShopZ0 + 2.6f, 0f), (ShopZ0 + 6.8f, 1.5f) })
			{
				const float width = 3.3f, height = 2.5f;
				Box(t, "Inside", dark, At(ShopFront + 0.02f, height * 0.5f, z), new Vector3(0.05f, height, width));
				foreach (float s in new[] { -1f, 1f })
					Box(t, "Jamb", red, At(ShopFront + 0.06f, height * 0.5f, z + s * (width * 0.5f + 0.09f)), new Vector3(0.16f, height, 0.18f));
				Box(t, "Lintel", red, At(ShopFront + 0.06f, height + 0.06f, z), new Vector3(0.16f, 0.14f, width + 0.36f));
				for (float y = from + 0.13f; y < height; y += 0.26f)
					Box(t, "Slat", steel, At(ShopFront + 0.07f, y, z), new Vector3(0.06f, 0.235f, width));
			}
			for (int i = 0; i < 4; i++)
				Tyre(t, At(ShopFront + 0.42f, TyreWidth * (i + 0.5f), ShopZ0 + 7.7f), Quaternion.Euler(0f, i * 40f, 0f));

			// The office: a door and a lit window. Somebody left in a hurry.
			Box(t, "Door", red, At(ShopFront + 0.03f, 1.05f, ShopZ0 + 10.2f), new Vector3(0.08f, 2.1f, 1f));
			Box(t, "Pane", lit, At(ShopFront + 0.08f, 1.5f, ShopZ0 + 10.2f), new Vector3(0.02f, 0.8f, 0.6f));
			Box(t, "Window", lit, At(ShopFront + 0.03f, 1.55f, ShopZ0 + 12.4f), new Vector3(0.05f, 1.2f, 2f));
			foreach (float z in new[] { 11.4f, 12.4f, 13.4f })
				Box(t, "Frame", white, At(ShopFront + 0.06f, 1.55f, ShopZ0 + z), new Vector3(0.08f, 1.3f, 0.08f));
			foreach (float y in new[] { 0.93f, 2.17f })
				Box(t, "Frame", white, At(ShopFront + 0.06f, y, ShopZ0 + 12.4f), new Vector3(0.12f, 0.08f, 2.1f));
			foreach (var (z, mat) in new[] { (ShopZ0 + 4.7f, red), (ShopZ0 + 0.25f, Surface("Highway_Blue")) })
				Primitive(PrimitiveType.Cylinder, "Barrel", t, mat, At(ShopFront + 0.42f, 0.45f, z), Quaternion.identity, new Vector3(0.6f, 0.9f, 0.6f));

			// On the roof: the sign, tilted to the camera, and the largest tyre of the shop.
			var board = Child(t, "Sign");
			board.SetPositionAndRotation(At(ShopFront - 0.75f, ShopHeight + 1.1f, midZ - 1.2f), Quaternion.Euler(0f, 0f, 18f));
			Box(board, "Board", dark, Vector3.zero, new Vector3(0.14f, 2.1f, 7.9f));
			SignQuad(board, sign, 0.09f, 7.6f, 1.9f);
			foreach (float z in new[] { -3f, 0f, 3f })
				Box(board, "Post", steel, new Vector3(-0.2f, -0.6f, z), new Vector3(0.12f, 1.6f, 0.12f));
			// The same on the wall towards the road.
			var side = Child(t, "SideSign");
			side.SetPositionAndRotation(At(midX + 0.2f, 2.05f, ShopZ1), Quaternion.Euler(0f, -90f, 0f));
			Box(side, "Board", dark, Vector3.zero, new Vector3(0.1f, 1.32f, 4.9f));
			SignQuad(side, sign, 0.07f, 4.7f, 1.175f);
			Tyre(t, At(ShopFront - 1.1f, ShopHeight + 1.05f, ShopZ1 - 1.3f), Quaternion.Euler(0f, 0f, 78f), 2.7f);
			Combine(shop, l.Props, Name + "_PitStop", true);
			var solid = Child(l.Walls, "PitStop");
			solid.position = At(midX, 0f, midZ);
			Solid(solid.gameObject, Vector3.up * 1.8f, new Vector3(depth, 3.6f, length), true);
			TunnelLevelBuilder.PointLight(l.Props, "PitStopLight", At(ShopFront + 2f, 3.4f, midZ + 1f), new Color(1f, 0.8f, 0.52f), 26f, 11f);
			TunnelLevelBuilder.PointLight(l.Props, "PitStopSignLight", At(ShopFront + 1.6f, ShopHeight + 1.9f, midZ - 1.2f), new Color(1f, 0.6f, 0.45f), 9f, 7f);

			// Tyres up to the sky.
			var heaps = new GameObject("Tyres");
			Heap(l, heaps.transform, new Vector2(-20.8f, 14.3f), 2.1f, 1);
			Heap(l, heaps.transform, new Vector2(-20.2f, -7.6f), 2.3f, 2);
			var random = new System.Random(77);
			foreach (var (x, z) in new[] { (-16.3f, 12.6f), (-17.4f, 16.6f), (-16.1f, -4.6f), (-16.6f, -9.9f), (-13f, -9f), (-15.6f, 7.4f), (-18.2f, 12f) })
				Tyre(heaps.transform, At(x, TyreWidth * 0.5f, z), Quaternion.Euler(0f, random.Next(360), 0f));
			Combine(heaps, l.Props, Name + "_Tyres", false);
		}

		// A wall of four stacks: a cover to shoot over, the size of a concrete block.
		private static void TyreWall(Level l, float x, float z, float yaw = 0f)
		{
			const int layers = 6, stacks = 4;
			var random = new System.Random(Mathf.RoundToInt(x * 31f + z * 7f));
			var temp = new GameObject("TyreWall");
			temp.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			for (int s = 0; s < stacks; s++)
				for (int i = 0; i < layers; i++)
				{
					var tyre = Tyre(temp.transform, Vector3.zero, Quaternion.identity);
					tyre.localPosition = new Vector3(((float)random.NextDouble() - 0.5f) * 0.09f, TyreWidth * (i + 0.5f), (s - (stacks - 1) * 0.5f) * TyreRadius * 2f + ((float)random.NextDouble() - 0.5f) * 0.05f);
					tyre.localRotation = Quaternion.Euler(0f, random.Next(360), 0f);
				}
			Combine(temp, l.Props, $"{Name}_TyreWall_{Mathf.Abs(Mathf.RoundToInt(x))}_{Mathf.Abs(Mathf.RoundToInt(z))}", true);
			var solid = Child(l.Walls, "TyreWall");
			solid.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			var size = new Vector3(0.8f, TyreWidth * layers, stacks * TyreRadius * 2f);
			var center = Vector3.up * size.y * 0.5f;
			Solid(solid.gameObject, center, size, true);
			LiquidatorProbeBuilder.CoverAround(_covers, solid, center, size);
		}

		// The liquidators' equipment: long steel transport cases, stacked on a pallet or one big locker. The size of a concrete block.
		private static void SteelCases(Level l, Transform parent, float x, float z, float yaw, int number)
		{
			Material olive = Mat("PitStop_CaseOlive", new Color(0.3f, 0.34f, 0.2f), 0.2f, 0.35f), grey = Mat("PitStop_CaseGrey", new Color(0.36f, 0.4f, 0.43f), 0.3f, 0.4f),
				steel = Surface("Tunnel_Guardrail"), dark = Surface("Level_TunnelBlack"), yellow = Surface("Town_LineYellow"), white = Surface("Town_LineWhite");
			var size = LiquidatorProbeBuilder.BlockSize;
			var t = Child(parent, "Cases");
			t.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			var random = new System.Random(number * 13 + 5);

			// A case: body, seam of the lid, steel corners, latches and a label on both long sides.
			void Case(Vector3 at, Vector3 s, float turn, Material color, int latches)
			{
				var c = Child(t, "Case");
				c.localPosition = at;
				c.localRotation = Quaternion.Euler(0f, turn, 0f);
				Box(c, "Body", color, Vector3.zero, s - Vector3.up * 0.04f);
				Box(c, "Lid", color, Vector3.up * (s.y * 0.5f - 0.035f), new Vector3(s.x + 0.03f, 0.07f, s.z + 0.03f));
				Box(c, "Foot", dark, Vector3.down * (s.y * 0.5f - 0.025f), new Vector3(s.x + 0.02f, 0.05f, s.z + 0.02f));
				float seam = s.y * 0.22f;
				Box(c, "Seam", dark, Vector3.up * seam, new Vector3(s.x + 0.012f, 0.025f, s.z + 0.012f));
				foreach (float a in new[] { -1f, 1f })
				{
					foreach (float b in new[] { -1f, 1f })
						Box(c, "Corner", steel, new Vector3(a * (s.x * 0.5f - 0.02f), 0.006f, b * (s.z * 0.5f - 0.02f)), new Vector3(0.09f, s.y, 0.09f));
					for (int i = 0; i < latches; i++)
						Box(c, "Latch", steel, new Vector3(a * (s.x * 0.5f + 0.015f), seam, ((i + 0.5f) / latches - 0.5f) * s.z), new Vector3(0.05f, 0.15f, 0.1f));
					Box(c, "Label", white, new Vector3(a * (s.x * 0.5f + 0.004f), -s.y * 0.14f, -s.z * 0.22f), new Vector3(0.012f, s.y * 0.3f, s.y * 0.46f));
				}
			}

			Material first = number % 2 == 0 ? olive : grey, second = number % 3 == 0 ? grey : olive;
			if (number % 3 == 2)
			{
				// One big locker on skids with a warning band.
				foreach (float s in new[] { -1f, 0f, 1f })
					Box(t, "Skid", dark, new Vector3(0f, 0.05f, s * 1.15f), new Vector3(0.74f, 0.1f, 0.16f));
				Case(Vector3.up * (0.1f + (size.y - 0.1f) * 0.5f), new Vector3(size.x - 0.06f, size.y - 0.1f, size.z - 0.06f), 0f, first, 4);
				foreach (float a in new[] { -1f, 1f })
				{
					foreach (float s in new[] { -1.25f, -0.2f, 0.4f, 1f })
						Box(t, "Rib", first, new Vector3(a * (size.x * 0.5f - 0.01f), 0.55f, s), new Vector3(0.05f, 0.75f, 0.09f));
					Box(t, "Band", yellow, new Vector3(a * 0.2f, size.y + 0.006f, 0f), new Vector3(0.09f, 0.03f, size.z - 0.3f));
				}
			}
			else
			{
				foreach (float s in new[] { -1.2f, -0.4f, 0.4f, 1.2f })
					Box(t, "Pallet", Get<Material>("Assets/_Materials/Suburb/Suburb_PorchWood.mat"), new Vector3(0f, 0.06f, s), new Vector3(size.x, 0.12f, 0.2f));
				Case(Vector3.up * 0.43f, new Vector3(size.x - 0.06f, 0.62f, size.z - 0.06f), 0f, first, 3);
				foreach (float s in new[] { -1f, 1f })
					Case(new Vector3(0f, 1.02f, s * 0.735f), new Vector3(size.x - 0.12f, 0.56f, 1.38f), ((float)random.NextDouble() - 0.5f) * 5f, second, 2);
			}
			var solid = Child(l.Walls, "Cases");
			solid.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			Solid(solid.gameObject, Vector3.up * size.y * 0.5f, size, true);
			LiquidatorProbeBuilder.CoverAround(_covers, solid, Vector3.up * size.y * 0.5f, size);
		}

		private static void Heap(Level l, Transform parent, Vector2 at, float radius, int seed)
		{
			var random = new System.Random(seed);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			const float step = TyreRadius * 1.9f;
			const int layers = 7;
			for (int k = 0; k < layers; k++)
			{
				float r = radius * (1f - (float)k / layers);
				for (float x = -r; x <= r; x += step)
					for (float z = -r; z <= r; z += step)
					{
						var p = new Vector2(x + R(-0.12f, 0.12f) + (k % 2) * step * 0.5f, z + R(-0.12f, 0.12f) + (k % 2) * step * 0.5f);
						if (p.magnitude > r - 0.1f || p.magnitude < r - step * 1.6f && k < layers - 2)
							continue; // hollow: nobody sees the inside
						float edge = Mathf.Clamp01(p.magnitude / radius), lean = R(4f, 16f) + 24f * edge;
						Tyre(parent, V(at.x + p.x, at.y + p.y) + Vector3.up * (TyreWidth * (k + 0.55f) + 0.06f * edge),
							Quaternion.AngleAxis(lean, new Vector3(p.y, 0f, -p.x).normalized) * Quaternion.Euler(0f, random.Next(360), 0f));
					}
			}
			for (int i = 0; i < 5; i++) // some lean on the foot of the heap
			{
				var d = Dir(i * 72f + R(0f, 40f));
				Tyre(parent, V(at.x + d.x * (radius + 0.05f), at.y + d.y * (radius + 0.05f)) + Vector3.up * 0.33f,
					Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)) * Quaternion.Euler(62f, 0f, 0f));
			}
			var solid = Child(l.Walls, "TyreHeap");
			solid.position = V(at.x, at.y);
			float side = radius * 1.75f;
			Solid(solid.gameObject, Vector3.up * 0.9f, new Vector3(side, 1.8f, side), true);
		}

		private static Mesh _tyre;

		// Lies flat, the axis is up.
		private static Transform Tyre(Transform parent, Vector3 at, Quaternion turn, float scale = 1f)
		{
			var go = new GameObject("Tyre", typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(parent, false);
			go.transform.SetPositionAndRotation(at, turn);
			go.transform.localScale = Vector3.one * scale;
			go.GetComponent<MeshFilter>().sharedMesh = _tyre != null ? _tyre : _tyre = TyreMesh();
			go.GetComponent<MeshRenderer>().sharedMaterial = Rubber;
			return go.transform;
		}

		private static Mesh TyreMesh()
		{
			const int sides = 11;
			float w = TyreWidth * 0.5f;
			var profile = new[] { new Vector2(0.2f, -w * 0.75f), new Vector2(0.3f, -w), new Vector2(TyreRadius, -w * 0.6f), new Vector2(TyreRadius, w * 0.6f), new Vector2(0.3f, w), new Vector2(0.2f, w * 0.75f) };
			var (vertices, normals, uv, triangles) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
			for (int p = 0; p < profile.Length; p++)
			{
				Vector2 a = profile[p], b = profile[(p + 1) % profile.Length], along = (b - a).normalized, outward = new(along.y, -along.x);
				int first = vertices.Count;
				for (int i = 0; i <= sides; i++)
				{
					float angle = i * Mathf.PI * 2f / sides;
					var d = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
					foreach (var q in new[] { a, b })
					{
						vertices.Add(d * q.x + Vector3.up * q.y);
						normals.Add((d * outward.x + Vector3.up * outward.y).normalized);
						uv.Add(new Vector2((float)i / sides * 6f, q.y * 4f + q.x));
					}
					if (i < sides)
					{
						int v = first + i * 2;
						triangles.AddRange(new[] { v, v + 1, v + 3, v, v + 3, v + 2 });
					}
				}
			}
			var mesh = new Mesh { name = "Tyre" };
			mesh.SetVertices(vertices);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateTangents();
			mesh.RecalculateBounds();
			return mesh;
		}

		// Faces +X of its parent, read from there.
		private static void SignQuad(Transform parent, Material material, float x, float width, float height)
		{
			var mesh = new Mesh { name = "Sign" };
			float z = width * 0.5f, y = height * 0.5f;
			mesh.SetVertices(new List<Vector3> { new(x, -y, -z), new(x, y, -z), new(x, y, z), new(x, -y, z) });
			mesh.SetUVs(0, new List<Vector2> { new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f) });
			mesh.SetNormals(Enumerable.Repeat(Vector3.right, 4).ToList());
			mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
			mesh.RecalculateTangents();
			var go = new GameObject("Face", typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(parent, false);
			go.GetComponent<MeshFilter>().sharedMesh = mesh;
			go.GetComponent<MeshRenderer>().sharedMaterial = material;
		}

		private static Material SignMaterial()
		{
			if (AssetImporter.GetAtPath(SignPicture) is TextureImporter importer && (importer.wrapMode != TextureWrapMode.Clamp || importer.maxTextureSize != 1024))
			{
				importer.wrapMode = TextureWrapMode.Clamp;
				importer.maxTextureSize = 1024;
				importer.SaveAndReimport();
			}
			var picture = Get<Texture2D>(SignPicture);
			var material = Mat("PitStop_Sign", Color.white, 0f, 0.3f, new Color(1.1f, 1.1f, 1.1f));
			material.SetTexture("_BaseMap", picture);
			material.SetTexture("_EmissionMap", picture);
			EditorUtility.SetDirty(material);
			return material;
		}

		// ================================================================== the wheel being changed

		// The near wheel leaves the rear axle and gets a mesh of its own: it can be taken off.
		private static Transform NearWheel(Transform rear)
		{
			var filter = rear.GetComponent<MeshFilter>();
			var whole = filter.sharedMesh;
			var vertices = whole.vertices;
			Transform Half(string name, float side)
			{
				var part = Object.Instantiate(whole);
				part.name = $"{Name}_{name}";
				for (int s = 0; s < whole.subMeshCount; s++)
				{
					var all = whole.GetTriangles(s);
					part.SetTriangles(Enumerable.Range(0, all.Length / 3)
						.Where(i => (vertices[all[i * 3]].x + vertices[all[i * 3 + 1]].x + vertices[all[i * 3 + 2]].x) * side > 0f)
						.SelectMany(i => new[] { all[i * 3], all[i * 3 + 1], all[i * 3 + 2] }).ToArray(), s);
				}
				part.Optimize();
				part.RecalculateBounds();
				var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
				go.transform.SetParent(rear, false);
				go.GetComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(part, $"Assets/_Prefabs/Props/Meshes/{part.name}.asset");
				EditorUtility.CopySerialized(rear.GetComponent<MeshRenderer>(), go.GetComponent<MeshRenderer>());
				return go.transform;
			}
			Half("FarWheel", -1f);
			var near = Half("NearWheel", 1f);
			Object.DestroyImmediate(rear.GetComponent<MeshRenderer>());
			Object.DestroyImmediate(filter);
			return near;
		}

		// A big red garage jack before the bare hub, its yellow handle sticking out, and a stand behind it: seen from the game's camera.
		private static GameObject Jack(Transform scene, Vector3 wheel, float side)
		{
			Material red = Mat("PitStop_JackRed", new Color(0.85f, 0.05f, 0.03f), 0.1f, 0.5f, new Color(0.22f, 0.012f, 0.008f)),
				yellow = Mat("PitStop_JackYellow", new Color(0.95f, 0.68f, 0.05f), 0.1f, 0.45f, new Color(0.2f, 0.13f, 0.01f)),
				dark = Surface("Level_TunnelBlack"), steel = Surface("Tunnel_Guardrail");
			var root = Child(scene, "Jack");
			root.position = V(0f, 0f);
			var temp = new GameObject("JackTemp");
			var t = Child(temp.transform, "Trolley");
			t.SetPositionAndRotation(V(wheel.x - 1.25f, side + 0.3f), Quaternion.identity); // +Z = away from the motorhome
			t.localScale = Vector3.one * 1.25f;
			foreach (float s in new[] { -1f, 1f })
			{
				Box(t, "Rail", red, new Vector3(s * 0.19f, 0.17f, 0f), new Vector3(0.07f, 0.17f, 1.05f));
				foreach (float z in new[] { -0.45f, 0.42f })
					Primitive(PrimitiveType.Cylinder, "Wheel", t, dark, new Vector3(s * 0.27f, 0.09f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.18f, 0.08f, 0.18f));
			}
			Box(t, "Back", red, new Vector3(0f, 0.2f, 0.42f), new Vector3(0.42f, 0.22f, 0.22f));
			Primitive(PrimitiveType.Cube, "Arm", t, red, new Vector3(0f, 0.32f, -0.1f), Quaternion.Euler(24f, 0f, 0f), new Vector3(0.2f, 0.11f, 0.85f));
			Primitive(PrimitiveType.Cylinder, "Saddle", t, steel, new Vector3(0f, 0.53f, -0.46f), Quaternion.identity, new Vector3(0.26f, 0.08f, 0.26f));
			Primitive(PrimitiveType.Cylinder, "Handle", t, yellow, new Vector3(0f, 0.62f, 0.92f), Quaternion.Euler(52f, 0f, 0f), new Vector3(0.075f, 1.25f, 0.075f));
			Primitive(PrimitiveType.Cylinder, "Grip", t, dark, new Vector3(0f, 1f, 1.41f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.085f, 0.4f, 0.085f));

			var stand = Child(temp.transform, "Stand");
			stand.position = V(wheel.x + 0.95f, side - 0.15f);
			for (int i = 0; i < 4; i++)
				Primitive(PrimitiveType.Cube, "Leg", stand, yellow, Quaternion.Euler(0f, i * 90f + 45f, 0f) * new Vector3(0f, 0.22f, 0.13f), Quaternion.Euler(0f, i * 90f + 45f, 0f) * Quaternion.Euler(-22f, 0f, 0f), new Vector3(0.07f, 0.5f, 0.07f));
			Primitive(PrimitiveType.Cylinder, "Column", stand, steel, new Vector3(0f, 0.48f, 0f), Quaternion.identity, new Vector3(0.1f, 0.4f, 0.1f));

			// The bare hub with its studs, where the wheel was.
			var hub = Child(temp.transform, "Hub");
			hub.position = new Vector3(wheel.x, wheel.y, side - 0.2f);
			var axis = Quaternion.Euler(90f, 0f, 0f);
			Primitive(PrimitiveType.Cylinder, "Drum", hub, steel, Vector3.zero, axis, new Vector3(0.42f, 0.16f, 0.42f));
			Primitive(PrimitiveType.Cylinder, "Cap", hub, dark, new Vector3(0f, 0f, 0.1f), axis, new Vector3(0.16f, 0.1f, 0.16f));
			for (int i = 0; i < 6; i++)
			{
				var d = Dir(i * 60f) * 0.14f;
				Primitive(PrimitiveType.Cylinder, "Stud", hub, steel, new Vector3(d.x, d.y, 0.12f), axis, new Vector3(0.035f, 0.12f, 0.035f));
			}
			Combine(temp, root, Name + "_Jack", false);
			return root.gameObject;
		}

		// What is left of the tyre, on its rim beside the motorhome.
		private static GameObject BurstWheel(Transform scene, Vector2 at)
		{
			var root = Child(scene, "BurstWheel");
			root.position = V(0f, 0f);
			var temp = new GameObject("BurstTemp");
			var t = Child(temp.transform, "Wheel");
			t.SetPositionAndRotation(V(at.x, at.y) + Vector3.up * 0.13f, Quaternion.Euler(5f, 30f, 0f));
			Material steel = Surface("Tunnel_Guardrail"), dark = Surface("Level_TunnelBlack");
			Primitive(PrimitiveType.Cylinder, "Rim", t, steel, Vector3.zero, Quaternion.identity, new Vector3(0.5f, 0.24f, 0.5f));
			Primitive(PrimitiveType.Cylinder, "Hole", t, dark, Vector3.up * 0.01f, Quaternion.identity, new Vector3(0.17f, 0.25f, 0.17f));
			var random = new System.Random(5);
			for (int i = 0; i < 13; i++) // the shreds of the tyre, a gap where it burst
			{
				var turn = Quaternion.Euler(0f, i * 24f, 0f);
				Primitive(PrimitiveType.Cube, "Shred", t, Rubber, turn * new Vector3(0f, (float)random.NextDouble() * 0.1f - 0.05f, 0.35f + (float)random.NextDouble() * 0.05f),
					turn * Quaternion.Euler(random.Next(-24, 24), random.Next(-14, 14), random.Next(-18, 18)), new Vector3(0.17f, 0.17f + (float)random.NextDouble() * 0.07f, 0.13f));
			}
			foreach (var (x, z, yaw) in new[] { (0.75f, 0.2f, 20f), (-0.5f, 0.75f, 110f), (0.3f, -0.8f, 65f) })
				Primitive(PrimitiveType.Cube, "Strip", t, Rubber, new Vector3(x, -0.09f, z), Quaternion.Euler(0f, yaw, 6f), new Vector3(0.42f, 0.035f, 0.13f));
			Combine(temp, root, Name + "_BurstWheel", false);
			return root.gameObject;
		}

		// A clip ordered in Docs/SoundPlan.html: null until the file is there.
		private static AudioClip Ordered(string name) =>
			AssetDatabase.FindAssets(name + " t:AudioClip", new[] { SoundFolder }).Select(AssetDatabase.GUIDToAssetPath)
				.Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == name).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).FirstOrDefault();
	}
}
