using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Shared pieces of the lesson and story levels (tunnel, highway, diner, winter intro): quota stages, the "picked it up" condition,
	/// hint arrows (floor chevrons and floating markers, TutorialArrow) with their meshes and materials. The two old tutorial levels this
	/// class used to build are deleted (2026-12-21). See Docs/TutorialLevelFeature.md.
	/// </summary>
	public static class TutorialLevelBuilder
	{
		private const string MeshFolder = PropFolder + "/Meshes";
		internal const string ArrowFloorPath = PropFolder + "/TutorialArrow_Floor.prefab";
		internal const string ArrowMarkerPath = PropFolder + "/TutorialArrow_Marker.prefab";

		private static Material _arrow;

		internal static SmartConditionWrapper LootCollected(string name, LootType type, string id) =>
			Condition<LootCollectedConditionWrapper>(name, p =>
			{
				p.FindPropertyRelative("_lootType").enumValueIndex = (int)type;
				p.FindPropertyRelative("_id").stringValue = id ?? string.Empty;
			});

		internal static DifficultyStage Quota(DifficultyLevel level, float rest, float interSpawn,
			SmartConditionWrapper[] end, string objective, params (string id, int count)[] quota)
		{
			var entries = new MobQuotaEntry[quota.Length];
			for (int i = 0; i < quota.Length; i++)
				entries[i] = new MobQuotaEntry { MobId = quota[i].id, Count = quota[i].count };
			return new DifficultyStage
			{
				DifficultyLevel = level,
				DifficultyTimer = Mathf.Max(1f, rest), // only the rest window; must stay > 0
				SpeedMultiplier = 1f,
				InterSpawnCooldown = interSpawn,
				RestTime = rest,
				EndConditions = end,
				ShowTimer = false,
				SpawnOnlyWhileTimer = false,
				Objective = objective,
				MobQuota = entries,
			};
		}

		// ================================================================== arrows

		// Floating arrow above a lesson target, tip ~1.7 m above the floor (over the loot icon).
		internal static GameObject Marker(GameObject prefab, Transform parent, DifficultyLevel stage, Vector3 target)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.name = $"Marker_{stage}";
			go.transform.SetPositionAndRotation(target, Quaternion.identity);
			SetupArrow(go, stage, 0f);
			return go;
		}

		/// <param name="target">Gone once this is broken.</param>
		internal static void SetupArrow(GameObject go, DifficultyLevel stage, float phase, Breakable target = null)
		{
			var so = new SerializedObject(go.GetComponent<TutorialArrow>());
			var stages = so.FindProperty("_stages");
			stages.arraySize = 1;
			stages.GetArrayElementAtIndex(0).intValue = (int)stage;
			so.FindProperty("_phase").floatValue = -phase; // later arrows of the chain pulse later
			so.FindProperty("_target").objectReferenceValue = target;
			so.ApplyModifiedPropertiesWithoutUndo();
			go.SetActive(false); // MissionSystem shows it on its stage
		}

		internal static GameObject BuildFloorArrowPrefab()
		{
			// Chevron (two parallelogram arms) lying flat, pointing +Z, ~1.9 m wide.
			var polys = new List<Vector2[]>
			{
				new[] { new Vector2(-0.95f, -0.45f), new Vector2(-0.95f, -0.95f), new Vector2(0f, 0f), new Vector2(0f, 0.5f) },
				new[] { new Vector2(0.95f, -0.95f), new Vector2(0.95f, -0.45f), new Vector2(0f, 0.5f), new Vector2(0f, 0f) },
			};
			var mesh = ExtrudedMesh($"{MeshFolder}/TutorialArrow_Floor.asset", polys, 0.04f, lying: true);
			return ArrowPrefab(ArrowFloorPath, mesh, TutorialArrow.Style.Floor, Vector3.zero, 1.1f, 0.35f);
		}

		internal static GameObject BuildMarkerArrowPrefab()
		{
			// Standing arrow pointing down (tip at the local origin), spun around Y by TutorialArrow.
			var polys = new List<Vector2[]>
			{
				new[] { new Vector2(0f, 0f), new Vector2(0.65f, 0.75f), new Vector2(-0.65f, 0.75f) },
				new[] { new Vector2(-0.24f, 0.75f), new Vector2(0.24f, 0.75f), new Vector2(0.24f, 1.7f), new Vector2(-0.24f, 1.7f) },
			};
			var mesh = ExtrudedMesh($"{MeshFolder}/TutorialArrow_Marker.asset", polys, 0.3f, lying: false);
			return ArrowPrefab(ArrowMarkerPath, mesh, TutorialArrow.Style.Marker, new Vector3(0f, 1.7f, 0f), 0.9f, 0.4f);
		}

		private static GameObject ArrowPrefab(string path, Mesh mesh, TutorialArrow.Style style, Vector3 visualPos,
			float speed, float amplitude)
		{
			return SavePrefab(path, root =>
			{
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var arrow = root.AddComponent<TutorialArrow>();
				var visual = new GameObject("Visual");
				visual.transform.SetParent(root.transform, false);
				visual.transform.localPosition = visualPos;
				visual.AddComponent<MeshFilter>().sharedMesh = mesh;
				var r = visual.AddComponent<MeshRenderer>();
				r.sharedMaterial = _arrow;
				r.shadowCastingMode = style == TutorialArrow.Style.Marker
					? UnityEngine.Rendering.ShadowCastingMode.On
					: UnityEngine.Rendering.ShadowCastingMode.Off;
				r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				var so = new SerializedObject(arrow);
				so.FindProperty("_style").intValue = (int)style;
				so.FindProperty("_visual").objectReferenceValue = visual.transform;
				so.FindProperty("_speed").floatValue = speed;
				so.FindProperty("_amplitude").floatValue = amplitude;
				so.ApplyModifiedPropertiesWithoutUndo();
			});
		}

		/// <summary>
		/// Extrudes convex polygons (u, v). lying: (u, v) → (x, z), thickness up along Y from 0. Otherwise (u, v) → (x, y),
		/// thickness centred on Z. Flat-shaded; rewritten in place (same guid).
		/// </summary>
		private static Mesh ExtrudedMesh(string path, List<Vector2[]> polys, float thickness, bool lying)
		{
			var verts = new List<Vector3>();
			var normals = new List<Vector3>();
			var tris = new List<int>();

			Vector3 P(Vector2 p, bool far) => lying
				? new Vector3(p.x, far ? thickness : 0f, p.y)
				: new Vector3(p.x, p.y, far ? thickness * 0.5f : -thickness * 0.5f);
			Vector3 capNormal = lying ? Vector3.up : Vector3.forward;

			void Face(IReadOnlyList<Vector3> pts, Vector3 n)
			{
				int b = verts.Count;
				foreach (var p in pts)
				{
					verts.Add(p);
					normals.Add(n);
				}
				for (int i = 1; i + 1 < pts.Count; i++)
				{
					// Unity front face = clockwise from the viewer ⇔ cross(b−a, c−a) points along the normal.
					var c = Vector3.Cross(pts[i] - pts[0], pts[i + 1] - pts[0]);
					if (Vector3.Dot(c, n) >= 0f)
					{
						tris.Add(b); tris.Add(b + i); tris.Add(b + i + 1);
					}
					else
					{
						tris.Add(b); tris.Add(b + i + 1); tris.Add(b + i);
					}
				}
			}

			foreach (var poly in polys)
			{
				var far = new List<Vector3>();
				var near = new List<Vector3>();
				foreach (var p in poly)
				{
					far.Add(P(p, true));
					near.Add(P(p, false));
				}
				Face(far, capNormal);
				Face(near, -capNormal);
				// Sides: outward normal = away from the polygon centre.
				Vector2 centre = Vector2.zero;
				foreach (var p in poly)
					centre += p;
				centre /= poly.Length;
				for (int i = 0; i < poly.Length; i++)
				{
					var a = poly[i];
					var b = poly[(i + 1) % poly.Length];
					var edge = b - a;
					var n2 = new Vector2(edge.y, -edge.x).normalized;
					if (Vector2.Dot(n2, (a + b) * 0.5f - centre) < 0f)
						n2 = -n2;
					var n = lying ? new Vector3(n2.x, 0f, n2.y) : new Vector3(n2.x, n2.y, 0f);
					Face(new[] { P(a, false), P(a, true), P(b, true), P(b, false) }, n);
				}
			}

			var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
			bool created = mesh == null;
			if (created)
				mesh = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(path) };
			mesh.Clear();
			mesh.SetVertices(verts);
			mesh.SetNormals(normals);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			if (created)
				AssetDatabase.CreateAsset(mesh, path);
			else
				EditorUtility.SetDirty(mesh);
			return mesh;
		}

		internal static void CreateTutorialMaterials()
		{
			_arrow = Mat("Tutorial_Arrow", new Color(1f, 0.62f, 0.08f), 0f, 0.3f, new Color(2.4f, 1.25f, 0.1f));
			// Loaded by name in TunnelLevelBuilder / HighwayLevelBuilder.
			Mat("Tutorial_LampHousing", new Color(0.12f, 0.12f, 0.12f), 0.5f, 0.3f);
			Mat("Tutorial_PaintYellow", new Color(0.95f, 0.75f, 0.12f), 0f, 0.15f);
			Mat("Tutorial_PaintWhite", new Color(0.85f, 0.85f, 0.82f), 0f, 0.15f);
			Mat("Tutorial_MeleeMark", new Color(1f, 0.78f, 0.1f), 0f, 0.2f, new Color(0.45f, 0.32f, 0.02f));
		}
	}
}
