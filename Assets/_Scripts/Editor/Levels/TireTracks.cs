using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tire tracks on the street levels — Tools ▸ Crowds ▸ Level Tools ▸ Apply Tire Tracks. Puts a "TireTracks" child on every
	/// level of <see cref="Levels"/> (on Infinite Scroll and Night Street: one per FloorSector, so they travel with it): flat
	/// strips along curves, one mesh and one draw call each, Crowds/Tire Tracks shader over Tire_Tracks.png (4 treads).
	/// Visual only. Nothing else on the prefab is touched, so it is safe to re-run; the level builders call
	/// <see cref="Apply(string)"/> last, because a rebuilt prefab loses the child. See Docs/LevelSurfacesFeature.md ▸ Tire tracks.
	/// </summary>
	public static class TireTracks
	{
		private const string Log = "[TireTracks]";
		private const string ChildName = "TireTracks";
		private const string Folder = "Assets/_Prefabs/Levels/";
		private const string TrackMeshFolder = Folder + "Meshes";
		private const float Height = 0.062f;  // above the floor top: over the ground paint (lines, gravel, walks)
		private const float TreadLength = 2f; // metres of track per texture

		// Vertex colours (linear, unlit).
		private static readonly Color Rubber = new(0.012f, 0.012f, 0.013f), Mud = new(0.05f, 0.032f, 0.018f);

		private readonly struct Track
		{
			public readonly Vector2[] Points;
			public readonly Color Colour;
			public readonly float Opacity, HalfGauge, Width;
			public readonly int Tread;

			public Track(Color colour, float opacity, int tread, float halfGauge, float width, (float x, float z)[] points)
			{
				Colour = colour; Opacity = opacity; Tread = tread; HalfGauge = halfGauge; Width = width;
				Points = System.Array.ConvertAll(points, p => new Vector2(p.x, p.z));
			}
		}

		private static Track Car(float opacity, int tread, params (float x, float z)[] points) => new(Rubber, opacity, tread, 0.72f, 0.26f, points);
		private static Track Truck(float opacity, int tread, params (float x, float z)[] points) => new(Rubber, opacity, tread, 0.98f, 0.34f, points);
		private static Track Dirt(float opacity, int tread, params (float x, float z)[] points) => new(Mud, opacity, tread, 0.74f, 0.27f, points);

		// Part of a circle (a donut) around (x, z), from a0 over span degrees.
		private static (float x, float z)[] Arc(float x, float z, float r, float a0, float span)
		{
			int n = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(span) / 20f));
			var points = new (float x, float z)[n + 1];
			for (int i = 0; i <= n; i++)
			{
				float a = (a0 + span * i / n) * Mathf.Deg2Rad;
				points[i] = (x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r);
			}
			return points;
		}

		// ================================================================== levels

		private sealed class Spec
		{
			public string Level;
			public Track[][] Sets; // one set for the level, or one per FloorSector (by z, repeated)
			public bool PerSector;
			public float Fog;
		}

		// Infinite Scroll: the road is x −11…3, a sector z −25…24 (local). Every track fades out before the sector's ends.
		private static readonly Track[][] StreetSectors =
		{
			new[]
			{
				Car(0.34f, 0, (-7.6f, -24f), (-7.3f, -8f), (-7.7f, 6f), (-7.4f, 23f)),
				Car(0.6f, 1, (-0.6f, 22f), (-0.9f, 12f), (-2.6f, 4f), (-3.2f, -3f), (-1.4f, -8f)),
			},
			new[]
			{
				Car(0.32f, 2, (-0.3f, -24f), (-0.6f, -6f), (-0.2f, 10f), (-0.5f, 23f)),
				Truck(0.42f, 3, (-7.2f, 23f), (-7.4f, 8f), (-7f, -6f), (-7.5f, -22f)),
				Car(0.65f, 0, (-7.8f, -16f), (-6.6f, -9f), (-3.4f, -5.5f), (0.4f, -6.5f), (1.4f, -10f)),
			},
			new[]
			{
				Car(0.36f, 3, (-7.4f, 22f), (-6.9f, 9f), (-4.2f, 1f), (-1f, -6f), (-0.5f, -22f)),
				Car(0.62f, 1, Arc(-3.8f, 12f, 3.6f, 200f, 300f)),
			},
		};

		private static readonly Spec[] Levels =
		{
			new() { Level = "Level_01", PerSector = true, Sets = StreetSectors },
			new() { Level = "Level_S_NightScroll", PerSector = true, Sets = StreetSectors, Fog = 0.0125f },
			// Road tunnel: skids into the overturned trucks and the pile-ups.
			Single("Level_00_Tunnel", 0.009f,
				Car(0.5f, 3, (34f, -1f), (25f, -1.8f), (17f, -2f), (11f, -1.8f), (7.6f, -2.8f), (5.4f, -4f)),
				Car(0.55f, 0, (-5.5f, -2f), (-9f, -4.4f), (-14f, -4f), (-17f, 0.4f), (-20.5f, 3.4f), (-27f, 1.2f)),
				Car(0.6f, 1, (-26f, -0.4f), (-31f, 0.6f), (-34.5f, 3.4f), (-37f, 4.8f)),
				Truck(0.7f, 2, (-41f, 1.2f), (-47f, 0.8f), (-53f, -0.8f), (-57.5f, -3.2f), (-60f, -4.4f)),
				Car(0.7f, 3, (-79f, -0.5f), (-84f, 0.2f), (-88.5f, 2.4f), (-92f, 4.4f)),
				Car(0.5f, 0, (-100f, 0.8f), (-106f, -0.6f), (-112f, 0.4f), (-116.5f, -3.4f), (-121f, -4.2f)),
				Car(0.6f, 1, (-123f, 1.5f), (-126.5f, 4.2f), (-131.5f, 3f), (-135f, -3f), (-139f, -4.2f), (-143f, -1f), (-152f, 0.6f))),
			Single("Level_01b_TrailerPark", 0f,
				// The drive: in from the road, through the park, up to the barrier.
				Dirt(0.6f, 1, (44f, 12.5f), (30f, 7.8f), (14f, 1f), (3f, -1.1f), (-9f, -1.5f), (-21f, 0f), (-34f, -1.3f), (-47f, -0.1f), (-61f, -0.8f)),
				Dirt(0.5f, 0, (44f, 15f), (30f, 10f), (14f, 3.2f), (3f, 1.1f), (-9f, 0.6f), (-21f, 2f), (-34f, 0.9f), (-47f, 1.9f), (-61f, 0.9f)),
				// Off the drive to the pads.
				Dirt(0.55f, 2, (2f, 0f), (-3.5f, -1.6f), (-6f, -4.5f), (-7.6f, -8f)),
				Dirt(0.55f, 3, (-22f, 0.6f), (-27f, -1.8f), (-28.6f, -5.2f), (-29f, -8.4f)),
				Dirt(0.55f, 1, (-41f, -0.4f), (-46.5f, -2.2f), (-48.8f, -5.4f), (-48.2f, -8.4f)),
				Dirt(0.55f, 0, (-13f, 0f), (-17.4f, 2f), (-18.8f, 5f), (-18.6f, 8.2f)),
				Dirt(0.55f, 2, (-32f, 0.8f), (-36.6f, 2.6f), (-38f, 5.4f), (-37.4f, 8.2f)),
				Dirt(0.5f, 3, (-44f, 1f), (-48.6f, 2.8f), (-50f, 5.6f), (-49.6f, 8.4f)),
				// The lot and the road out of it.
				Car(0.5f, 0, (-62f, 0.4f), (-69f, 0.6f), (-78f, -0.6f), (-90f, 0.6f), (-103f, 0f), (-112f, -0.8f), (-124f, -4f), (-148f, -3.2f)),
				Car(0.6f, 1, (-64f, 1f), (-71f, 2.6f), (-77f, 8f), (-79.5f, 13f), (-79.4f, 17f)),
				Car(0.6f, 3, (-66f, -1f), (-70f, -5f), (-70.6f, -10f), (-69.4f, -15.5f)),
				Car(0.7f, 2, Arc(-95f, 1.5f, 4f, 150f, 320f)),
				Car(0.65f, 1, (-83f, 1f), (-88.5f, -2.4f), (-91.5f, -5.4f), (-93.6f, -7.6f))),
			// Cul-de-sac: in, round the island and out, plus somebody's donut.
			Single("Level_04_CulDeSac", 0f,
				Car(0.4f, 0, (2.1f, -74f), (2.4f, -50f), (2f, -25f), (2.3f, 0f), (4.6f, 12f), (8.2f, 19f), (7f, 27.5f), (0f, 31f),
					(-7f, 27.5f), (-8.2f, 18f), (-4.4f, 11f), (-2.1f, 0f), (-1.7f, -18f)),
				Car(0.66f, 1, Arc(0.6f, 21.6f, 9.6f, 30f, 250f)),
				Car(0.65f, 3, (1.8f, -38f), (1.2f, -31f), (-0.6f, -25f), (-2.6f, -19f), (-3.3f, -14f)),
				Truck(0.4f, 2, (-2.2f, -72f), (-2f, -56f), (-2.4f, -42f), (-2.1f, -30f))),
			Single("Level_05_Backyards", 0f,
				Dirt(0.6f, 1, (0.5f, -78f), (0.1f, -52f), (0.9f, -30f), (0.2f, -10f), (0.8f, 8f), (0.1f, 30f), (0.6f, 52f), (0.2f, 78f)),
				Dirt(0.5f, 2, (-0.9f, -74f), (-1.2f, -48f), (-0.6f, -22f), (-1.1f, 2f), (-0.5f, 14f), (-1f, 38f), (-0.8f, 74f))),
			// Main Street: the crossroads and the streets into it; the alleys stay nearly clean.
			Single("Level_09_MainStreet", 0f,
				Car(0.4f, 0, (-98f, 3.2f), (-112f, 3f), (-127f, 3.4f), (-142f, 3f), (-160f, 3.3f), (-182f, 3f)),
				Car(0.4f, 2, (-182f, -3.2f), (-160f, -3f), (-141f, -3.3f), (-120f, -2.9f), (-99f, -3.2f)),
				Car(0.65f, 1, (-124.6f, 38f), (-124.4f, 24f), (-124.8f, 12f), (-127f, 4f), (-133f, -0.6f), (-141f, -2f)),
				Car(0.7f, 3, (-131.4f, -37f), (-131.6f, -22f), (-130.4f, -11f), (-126f, -4f), (-120.6f, -1.6f)),
				Car(0.55f, 0, Arc(-128f, 0.6f, 4.4f, 20f, 290f)),
				Truck(0.4f, 2, (-3f, 0.6f), (-12f, 0.2f), (-22f, 0.8f), (-33f, 0f)),
				Car(0.45f, 1, (-36f, -16f), (-44f, -20f), (-56f, -22f), (-72f, -22.2f), (-92f, -21.8f), (-108f, -22f))),
			// Curfew: army trucks on both streets, mud in the inner yard.
			Single("Level_10_Curfew", 0f,
				Truck(0.55f, 1, (-2f, 3.6f), (-18f, 3.2f), (-34f, 3.8f), (-52f, 3.3f), (-69f, 3.6f)),
				Truck(0.45f, 3, (-68f, -4f), (-48f, -3.4f), (-30f, -4.2f), (-14f, -3.6f), (-2f, -4f)),
				Car(0.65f, 0, (-10f, -1f), (-17f, 0.8f), (-23f, 4.6f), (-27f, 7f)),
				Dirt(0.6f, 1, (-56f, 13f), (-56.4f, 20f), (-54f, 27f), (-56.6f, 35f), (-56f, 43f)),
				Truck(0.55f, 2, (-44f, 59.6f), (-62f, 59.2f), (-84f, 59.8f), (-106f, 59.3f), (-130f, 59.6f)),
				Truck(0.45f, 1, (-130f, 52f), (-108f, 52.6f), (-84f, 51.8f), (-60f, 52.4f), (-45f, 52f)),
				Car(0.65f, 3, (-72f, 55f), (-79f, 56.6f), (-84f, 60.4f), (-87f, 62.4f))),
			// The diner of the campaign: the lanes of its smaller lot, a car that braked at the entrance.
			Single(DineryLevelBuilder.StoryName, 0f,
				Car(0.36f, 0, (-49f, 12.4f), (-24f, 12f), (2f, 12.6f), (28f, 12.2f), (49f, 12.5f)),
				Car(0.36f, 2, (49f, -12.4f), (26f, -12f), (-2f, -12.6f), (-26f, -12.2f), (-49f, -12.5f)),
				Car(0.34f, 3, (-49f, -30f), (-24f, -30.4f), (0f, -29.8f), (24f, -30.4f), (49f, -29.8f)),
				Car(0.34f, 1, (49f, 30f), (24f, 30.4f), (0f, 29.8f), (-24f, 30.4f), (-49f, 29.8f)),
				Car(0.7f, 1, (49f, -2.6f), (40f, -3f), (32f, -3.8f), (27f, -5.6f), (23f, -8.2f))),
			// Dinery: the lanes of the lot and the skids of the cars left in them.
			Single("Level_S_Dinery", 0f,
				Car(0.36f, 0, (-60f, 12.4f), (-30f, 12f), (2f, 12.6f), (30f, 12.2f), (60f, 12.5f)),
				Car(0.36f, 2, (60f, -12.4f), (28f, -12f), (-2f, -12.6f), (-30f, -12.2f), (-60f, -12.5f)),
				Car(0.34f, 3, (-60f, -29f), (-30f, -29.8f), (0f, -29.2f), (30f, -29.8f), (60f, -29.2f)),
				Car(0.34f, 1, (60f, 29f), (30f, 29.8f), (0f, 29.2f), (-30f, 29.8f), (-60f, 29.2f)),
				Car(0.65f, 1, (48f, 10.4f), (40f, 10f), (33f, 10.4f), (28f, 11.6f)),
				Car(0.65f, 0, (-52f, -10f), (-45f, -10.4f), (-39f, -11.6f), (-35.5f, -12.4f)),
				Car(0.65f, 3, (27f, 31f), (19f, 30.8f), (12f, 30f), (8.5f, 29.4f)),
				Car(0.6f, 2, (20f, -12f), (20.6f, -18f), (19.6f, -24f), (16f, -28.6f), (6f, -29.6f)),
				Car(0.6f, 0, (-40f, 12f), (-40.4f, 19f), (-41.4f, 25f), (-45f, 28.6f), (-49f, 29.6f))),
		};

		private static Spec Single(string level, float fog, params Track[] tracks) =>
			new() { Level = level, Fog = fog, Sets = new[] { tracks } };

		// ================================================================== apply

		[MenuItem("Tools/Crowds/Level Tools/Apply Tire Tracks")]
		public static void ApplyAll()
		{
			foreach (var spec in Levels)
				Apply(spec);
			AssetDatabase.SaveAssets();
		}

		/// <summary>For the level builders: puts the tracks back on one rebuilt level prefab (no-op for other levels).</summary>
		internal static void Apply(string prefabPath)
		{
			foreach (var spec in Levels)
				if ($"{Folder}{spec.Level}.prefab" == prefabPath)
					Apply(spec);
		}

		private static void Apply(Spec spec)
		{
			string path = $"{Folder}{spec.Level}.prefab";
			if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
			{
				Debug.LogWarning($"{Log} {path} not found — skipped.");
				return;
			}
			var material = TrackMaterial(spec.Fog);
			if (material == null)
				return;
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				var parents = new List<Transform>();
				if (spec.PerSector)
				{
					var sectors = new List<FloorSector>(root.GetComponentsInChildren<FloorSector>(true));
					sectors.Sort((a, b) => a.transform.position.z.CompareTo(b.transform.position.z));
					foreach (var sector in sectors)
						parents.Add(sector.transform);
				}
				else
					parents.Add(root.transform);

				int vertices = 0;
				for (int i = 0; i < parents.Count; i++)
				{
					var old = parents[i].Find(ChildName);
					if (old != null)
						Object.DestroyImmediate(old.gameObject);
					// Night Street shares the meshes of Infinite Scroll.
					string owner = spec.PerSector ? "Level_01" : spec.Level;
					int set = i % spec.Sets.Length;
					string suffix = spec.PerSector ? $"_{set}" : "";
					var mesh = SuburbBuilder.SaveMesh(BuildMesh(spec.Sets[set], set), $"{TrackMeshFolder}/{owner}_TireTracks{suffix}.asset");
					vertices += mesh.vertexCount;

					var go = new GameObject(ChildName);
					go.transform.SetParent(parents[i], false);
					go.AddComponent<MeshFilter>().sharedMesh = mesh;
					var r = go.AddComponent<MeshRenderer>();
					r.sharedMaterial = material;
					r.shadowCastingMode = ShadowCastingMode.Off;
					r.receiveShadows = false;
					r.lightProbeUsage = LightProbeUsage.Off;
					r.reflectionProbeUsage = ReflectionProbeUsage.Off;
					go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				}
				PrefabUtility.SaveAsPrefabAsset(root, path);
				Debug.Log($"{Log} {spec.Level}: {parents.Count} mesh(es), {vertices} vertices.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		private static Material TrackMaterial(float fog)
		{
			var shader = Shader.Find("Crowds/Tire Tracks");
			var texture = LevelTextures.Load(LevelTextures.TireTracks);
			if (shader == null || texture == null)
			{
				Debug.LogError($"{Log} Crowds/Tire Tracks shader or {LevelTextures.TireTracks} is missing.");
				return null;
			}
			// One material per fog density (the shader computes the fog itself).
			string name = fog > 0f ? $"TireTracks_Fog{Mathf.RoundToInt(fog * 10000f)}" : "TireTracks";
			string path = $"{MaterialFolder}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(shader) { name = name };
				AssetDatabase.CreateAsset(m, path);
			}
			m.SetTexture("_BaseMap", texture);
			m.SetFloat("_FogDensity", fog);
			EditorUtility.SetDirty(m);
			return m;
		}

		// ================================================================== geometry

		private static Mesh BuildMesh(Track[] tracks, int seed)
		{
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var colours = new List<Color>();
			var tris = new List<int>();
			for (int t = 0; t < tracks.Length; t++)
			{
				var track = tracks[t];
				var curve = VenueKit.Smooth(track.Points, 0.8f);
				float total = 0f;
				for (int i = 1; i < curve.Count; i++)
					total += (curve[i] - curve[i - 1]).magnitude;
				float fade = Mathf.Min(3f, total * 0.2f);
				foreach (float side in new[] { -1f, 1f })
				{
					int first = v.Count;
					float at = 0f;
					for (int i = 0; i < curve.Count; i++)
					{
						if (i > 0)
							at += (curve[i] - curve[i - 1]).magnitude;
						var d = (curve[Mathf.Min(curve.Count - 1, i + 1)] - curve[Mathf.Max(0, i - 1)]).normalized;
						var n = new Vector2(-d.y, d.x);
						var c = curve[i] + n * (side * track.HalfGauge);
						var half = n * (track.Width * 0.5f);
						// Patchy: the tire pressed harder here and there.
						float noise = Mathf.PerlinNoise(at * 0.23f + t * 7.1f + seed * 3.7f, side * 2.3f + 5f);
						float alpha = Mathf.Min(0.92f, track.Opacity * 1.3f) * (0.55f + 0.45f * Mathf.SmoothStep(0f, 1f, noise * 1.5f)) *
						              Mathf.Clamp01(Mathf.Min(at, total - at) / fade);
						float row = track.Tread * 0.25f;
						foreach (float e in new[] { -1f, 1f })
						{
							var p = c + half * e;
							v.Add(new Vector3(p.x, FloorY + Height, p.y));
							uv.Add(new Vector2(at / TreadLength, row + (e > 0f ? 0.25f : 0f)));
							colours.Add(new Color(track.Colour.r, track.Colour.g, track.Colour.b, alpha));
						}
						if (i == 0)
							continue;
						int b = first + i * 2;
						tris.AddRange(new[] { b - 2, b - 1, b, b - 1, b + 1, b });
					}
				}
			}
			var mesh = new Mesh { name = "TireTracks", indexFormat = IndexFormat.UInt32 };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetColors(colours);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			return mesh;
		}
	}
}
