using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	// The road through the depot is a checkpoint of the liquidators: boom barriers across it, walls of sandbags beside it.
	// See Docs/LiquidatorLevelFeature.md.
	public static partial class LiquidatorLevelBuilder
	{
		private const string RoadBarrierPath = PropFolder + "/RoadBarrier.prefab", SandbagPath = PropFolder + "/SandbagWall.prefab";
		private static readonly Vector3 SandbagSize = new(0.74f, 0.95f, 2.6f);

		// A red-and-white boom over the whole road with a stop disc and lamps; swings up (LevelGate). Bullets pass, people don't.
		private static GameObject RoadBarrier() => SavePrefab(RoadBarrierPath, root =>
		{
			const float width = GateHalf * 2f, y = 1.05f, x0 = -width * 0.5f + 0.25f, length = width - 0.4f;
			Material red = Mat("PitStop_Red", new Color(0.56f, 0.06f, 0.045f), 0f, 0.35f), white = Mat("PitStop_White", new Color(0.8f, 0.78f, 0.72f), 0f, 0.2f),
				dark = Surface("Level_TunnelBlack"), steel = Surface("Tunnel_Guardrail"), yellow = Surface("Town_LineYellow"),
				lamp = Mat("PitStop_BarrierLamp", new Color(0.8f, 0.05f, 0.03f), 0f, 0.5f, new Color(5f, 0.35f, 0.2f));
			var id = Quaternion.identity;
			root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var gate = root.AddComponent<LevelGate>();
			var obstacle = root.AddComponent<NavMeshObstacle>();
			obstacle.shape = NavMeshObstacleShape.Box;
			obstacle.center = Vector3.up;
			obstacle.size = new Vector3(width + 0.4f, 2f, 1.1f);
			obstacle.carving = true;
			obstacle.carveOnlyStationary = false;

			var post = new GameObject("Post");
			Box(post.transform, "Base", dark, new Vector3(x0, 0.06f, 0f), new Vector3(0.7f, 0.12f, 0.8f));
			Box(post.transform, "Housing", yellow, new Vector3(x0, 0.6f, 0f), new Vector3(0.44f, 1.1f, 0.5f));
			Box(post.transform, "Band", dark, new Vector3(x0, 0.42f, 0f), new Vector3(0.45f, 0.16f, 0.51f));
			Box(post.transform, "Top", dark, new Vector3(x0, 1.18f, 0f), new Vector3(0.5f, 0.08f, 0.56f));
			Primitive(PrimitiveType.Cylinder, "Lamp", post.transform, lamp, new Vector3(x0, 1.3f, 0f), id, new Vector3(0.18f, 0.16f, 0.18f));
			Box(post.transform, "Rest", steel, new Vector3(-x0 - 0.1f, 0.47f, 0.36f), new Vector3(0.14f, 0.94f, 0.14f));
			Combine(post, root.transform, "RoadBarrier_Post", true);

			var panel = Child(root.transform, "Panel");
			panel.localPosition = new Vector3(x0, y, 0.36f);
			var boom = new GameObject("Boom");
			const int stripes = 13;
			for (int i = 0; i < stripes; i++)
				Box(boom.transform, "Stripe", i % 2 == 0 ? red : white, new Vector3(length * (i + 0.5f) / stripes, 0f, 0f), new Vector3(length / stripes, 0.19f, 0.1f));
			Box(boom.transform, "Weight", dark, new Vector3(-0.42f, 0f, 0f), new Vector3(0.6f, 0.36f, 0.22f));
			// The stop disc in the middle, a face to each side.
			foreach (var (radius, thick, mat) in new[] { (0.36f, 0.13f, white), (0.31f, 0.15f, red) })
				Primitive(PrimitiveType.Cylinder, "Disc", boom.transform, mat, new Vector3(length * 0.5f, 0f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(radius * 2f, thick, radius * 2f));
			Box(boom.transform, "Bar", white, new Vector3(length * 0.5f, 0f, 0f), new Vector3(0.42f, 0.12f, 0.17f));
			foreach (float at in new[] { 0.25f, 0.75f, 0.985f })
				Box(boom.transform, "BoomLamp", lamp, new Vector3(length * at, 0.13f, 0f), new Vector3(0.12f, 0.08f, 0.1f));
			var mesh = Combine(boom, panel, "RoadBarrier_Boom", true);
			mesh.transform.SetLocalPositionAndRotation(Vector3.zero, id);

			var so = new SerializedObject(gate);
			so.FindProperty("_panel").objectReferenceValue = panel;
			so.FindProperty("_obstacle").objectReferenceValue = obstacle;
			so.FindProperty("_swingAngles").vector3Value = new Vector3(0f, 0f, 80f);
			so.FindProperty("_openTime").floatValue = 1.7f;
			so.ApplyModifiedPropertiesWithoutUndo();
		});

		// Five courses of bags along Z, the two lowest two bags deep.
		private static GameObject SandbagWall() => SavePrefab(SandbagPath, root =>
		{
			var bag = Bag();
			var burlap = new[] { Mat("PitStop_Burlap", new Color(0.5f, 0.44f, 0.32f), 0f, 0.05f), Mat("PitStop_BurlapDark", new Color(0.41f, 0.36f, 0.26f), 0f, 0.05f) };
			var random = new System.Random(19);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			var temp = new GameObject("Bags");
			for (int row = 0; row < 5; row++)
			{
				int count = row % 2 == 0 ? 4 : 3;
				foreach (float x in row < 2 ? new[] { -0.18f, 0.18f } : new[] { 0f })
					for (int i = 0; i < count; i++)
					{
						var t = Child(temp.transform, "Bag");
						t.localPosition = new Vector3(x + R(-0.02f, 0.02f), 0.1f + row * 0.185f, (i - (count - 1) * 0.5f) * 0.645f + R(-0.02f, 0.02f));
						t.localRotation = Quaternion.Euler(R(-3f, 3f), R(-5f, 5f), R(-4f, 4f));
						t.localScale = new Vector3(row < 2 ? 0.38f : 0.44f, 0.22f, 0.67f);
						t.gameObject.AddComponent<MeshFilter>().sharedMesh = bag;
						t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = burlap[random.Next(4) == 0 ? 1 : 0];
					}
			}
			Combine(temp, root.transform, "SandbagWall", true);
			Object.DestroyImmediate(bag);
			Solid(root, Vector3.up * SandbagSize.y * 0.5f, SandbagSize, true);
		});

		// A full sack: a rounded box of size 1.
		private static Mesh Bag()
		{
			const int around = 10, up = 5;
			float Round(float v) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), 0.55f);
			var (v, t) = (new List<Vector3>(), new List<int>());
			for (int j = 0; j <= up; j++)
				for (int i = 0; i < around; i++)
				{
					float a = i * Mathf.PI * 2f / around, b = Mathf.PI * (j / (float)up - 0.5f);
					v.Add(new Vector3(Round(Mathf.Cos(b)) * Round(Mathf.Cos(a)), Round(Mathf.Sin(b)), Round(Mathf.Cos(b)) * Round(Mathf.Sin(a))) * 0.5f);
					if (j == up)
						continue;
					int n = (i + 1) % around, p = j * around;
					t.AddRange(new[] { p + i, p + around + i, p + n, p + n, p + around + i, p + around + n });
				}
			var mesh = new Mesh { name = "Bag" };
			mesh.SetVertices(v);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		// At both sides of the barriers and along the road; its lane (z 19…25) stays free for the motorhome.
		private static void Sandbags(Level l)
		{
			var prefab = SandbagWall();
			foreach (var (x, z, yaw) in new[]
			         {
				         (YardX + 2.2f, 27.2f, 0f), (YardX + 2.4f, 17.2f, 0f), (YardX - 2.2f, 16.9f, 0f), (YardX - 2.2f, 27.1f, 0f), // the home barrier
				         (CampX + 2.2f, 16.9f, 0f), (CampX + 2.2f, 27.2f, 0f), (CampX - 2.2f, 16.8f, 0f), (CampX - 2.2f, 27.2f, 0f),  // the camp's
				         (X0 + 2.1f, 16.9f, 0f), (-49.4f, 26.2f, 90f), (-42f, 17.8f, 90f), (-33.8f, 26f, 90f), // along the road
			         })
			{
				var wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab, l.Props);
				wall.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
				LiquidatorProbeBuilder.CoverAround(_covers, wall.transform, Vector3.up * SandbagSize.y * 0.5f, SandbagSize);
			}
		}
	}
}
