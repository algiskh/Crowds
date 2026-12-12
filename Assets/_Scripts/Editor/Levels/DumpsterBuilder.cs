using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Reinforced dumpster — Tools ▸ Crowds ▸ Content ▸ Build Dumpster. A textured green steel dumpster (refs
	/// Assets/REFs/Props/dumpster*.jpg → atlas Assets/Textures/Dumpster.jpg by ArtSource/make_level_textures.py `dumpster`):
	/// slanted body, two ribbed black lids, fork pockets, skid and casters, all in one mesh with one material.
	/// It is a <see cref="Breakable"/> (config _Data/Breakables/Dumpster.asset, id "dumpster"): very tough (1500 HP,
	/// bullets / explosions / melee, mobs can't bash it), stops bullets like any box breakable, sparks on hits; on
	/// destruction it bursts open (lids blown off, bags spilled — the debris still blocks) and drops 4 rolls of valuable
	/// loot (weapons, grenades, medkits, bonuses, a lot of ammo). Registered in BreakableConfigHolder, so it can also
	/// be spawned at runtime by id. Local frame: front (stickers, graffiti) = +Z, length along X, ground at y = 0.
	/// Prefab: _Prefabs/Breakables/Dumpster.prefab — placed by the Main Street level and Dinery. Safe to re-run.
	/// </summary>
	public static class DumpsterBuilder
	{
		private const string Log = "[DumpsterBuilder]";
		internal const string PrefabPath = "Assets/_Prefabs/Breakables/Dumpster.prefab";
		internal const string ConfigPath = "Assets/_Data/Breakables/Dumpster.asset";
		private const string HolderPath = "Assets/_Data/BreakableConfigHolder.asset";
		private const string MeshDir = "Assets/_Prefabs/Props/Meshes";
		internal const string Id = "dumpster";
		internal const float MaxHealth = 1500f;

		// Body: length (X), depth (Z), bottom, front / back top heights.
		private const float L = 1.9f, D = 1.2f, Yb = 0.2f, Yf = 1.18f, Yr = 1.38f;

		// Atlas rects (u, v, w, h) — see make_level_textures.py dumpster(): v = 0 is the bottom of the image.
		private static readonly Rect UvFront = new(0f, 0.5f, 1f, 0.5f);
		private static readonly Rect UvSide = new(0f, 0f, 0.5f, 0.5f);
		private static readonly Rect UvLid = new(0.5f, 0.25f, 0.5f, 0.25f);
		private static readonly Rect UvDark = new(0.5f, 0f, 0.5f, 0.25f);

		private static Material _mat;

		[MenuItem("Tools/Crowds/Content/Build Dumpster")]
		public static void BuildMenu()
		{
			Build();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built {PrefabPath} + {ConfigPath} ({MaxHealth} HP).");
		}

		/// <summary>Builds (or rebuilds) the material, meshes, config and prefab; returns the prefab.</summary>
		internal static GameObject Build()
		{
			EnsureFolder(MaterialFolder);
			EnsureFolder(MeshDir);
			EnsureFolder("Assets/_Prefabs/Breakables");
			_mat = Mat("Prop_Dumpster", Color.white, 0.25f, 0.32f);
			LevelTextures.Apply(_mat, LevelTextures.Dumpster, Color.white);

			var config = LoadOrCreate<BreakableConfig>(ConfigPath);
			var intactMesh = SuburbBuilder.SaveMesh(BuildMesh(debris: false), $"{MeshDir}/Dumpster_Intact.asset");
			var debrisMesh = SuburbBuilder.SaveMesh(BuildMesh(debris: true), $"{MeshDir}/Dumpster_Debris.asset");
			var prefab = BuildPrefab(config, intactMesh, debrisMesh);
			ConfigureConfig(config, prefab);
			Register(config);
			return prefab;
		}

		// ================================================================== config

		private static void ConfigureConfig(BreakableConfig config, GameObject prefab)
		{
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = Id;
			so.FindProperty("_prefab").objectReferenceValue = prefab != null ? prefab.GetComponent<Breakable>() : null;
			so.FindProperty("_maxHealth").floatValue = MaxHealth;
			so.FindProperty("_damageableBy").intValue =
				(int)(BreakableDamageSources.Bullet | BreakableDamageSources.Explosion | BreakableDamageSources.Melee);
			so.FindProperty("_hitEffectId").stringValue = WallSparkId;    // metal: sparks, not splinters
			so.FindProperty("_hitEffectHeight").floatValue = 0.8f;
			var effects = so.FindProperty("_destructionEffects");
			effects.arraySize = 2;
			SetEffect(effects.GetArrayElementAtIndex(0), "explosion", 0f, 0);
			SetEffect(effects.GetArrayElementAtIndex(1), "box_break", 0.12f, 1);
			so.FindProperty("_damageOnDestruction").boolValue = false;

			// Valuable loot: 4 independent rolls (each picks one entry by weight; the weights sum to > 1 → never empty).
			var table = new[]
			{
				Loot(Weapon("AR"), 0.10f), Loot(Weapon("MachineGun"), 0.06f), Loot(Weapon("Shotgun"), 0.08f),
				Loot(Weapon("Rifle"), 0.05f), Loot(Grenade(), 0.22f), Loot(Health(50), 0.18f),
				Loot(Bonus("shield"), 0.08f), Loot(Bonus("rage"), 0.07f), Loot(Bonus("speedup"), 0.05f),
				Loot(Ammo(Caliber.None, 60), 0.2f),
			};
			var lootProp = so.FindProperty("_lootTable");
			lootProp.arraySize = table.Length;
			for (int i = 0; i < table.Length; i++)
			{
				var e = lootProp.GetArrayElementAtIndex(i);
				e.FindPropertyRelative("LootType").enumValueIndex = (int)table[i].LootType;
				e.FindPropertyRelative("Id").stringValue = table[i].Id ?? string.Empty;
				e.FindPropertyRelative("Count").intValue = table[i].Count;
				e.FindPropertyRelative("Chance").floatValue = table[i].Chance;
				e.FindPropertyRelative("AmmoCaliber").intValue = (int)table[i].AmmoCaliber;
			}
			so.FindProperty("_lootCount").intValue = 4;
			so.FindProperty("_lootSpread").floatValue = 1.3f;
			so.FindProperty("_afterDestruction").enumValueIndex = (int)AfterDestruction.Debris;
			so.FindProperty("_debrisKeepsObstacle").boolValue = true;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
		}

		private static PossibleLoot Loot(PossibleLoot l, float chance)
		{
			l.Chance = chance;
			return l;
		}

		private static void SetEffect(SerializedProperty fx, string id, float delay, int point)
		{
			fx.FindPropertyRelative("EffectId").stringValue = id;
			fx.FindPropertyRelative("Delay").floatValue = delay;
			fx.FindPropertyRelative("PointIndex").intValue = point;
		}

		// Adds the config to the holder (runtime spawn by id: world.RequestSpawnBreakable("dumpster", …)).
		private static void Register(BreakableConfig config)
		{
			var holder = AssetDatabase.LoadAssetAtPath<BreakableConfigHolder>(HolderPath);
			if (holder == null)
			{
				Debug.LogWarning($"{Log} {HolderPath} not found — the dumpster can't be spawned by id at runtime.");
				return;
			}
			var so = new SerializedObject(holder);
			var list = so.FindProperty("_configs");
			for (int i = 0; i < list.arraySize; i++)
				if (list.GetArrayElementAtIndex(i).objectReferenceValue == config)
					return;
			list.arraySize++;
			list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = config;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(holder);
		}

		// ================================================================== prefab

		private static GameObject BuildPrefab(BreakableConfig config, Mesh intactMesh, Mesh debrisMesh)
		{
			return SavePrefab(PrefabPath, root =>
			{
				var intact = MeshChild(root.transform, "Intact", intactMesh, castShadows: true);
				var debris = MeshChild(root.transform, "Debris", debrisMesh, castShadows: true);
				debris.SetActive(false);

				var burst = Child(root.transform, "Burst");
				burst.localPosition = new Vector3(0f, 1.1f, 0f);
				var lidPoint = Child(root.transform, "Lid");
				lidPoint.localPosition = new Vector3(0.4f, 1.4f, 0.1f);

				var size = new Vector3(L + 0.3f, Yr, D + 0.1f);
				var collider = root.AddComponent<BoxCollider>();
				collider.center = new Vector3(0f, size.y * 0.5f, 0f);
				collider.size = size;
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var obstacle = root.AddComponent<NavMeshObstacle>();
				obstacle.shape = NavMeshObstacleShape.Box;
				obstacle.center = collider.center;
				obstacle.size = size + new Vector3(0.1f, 0f, 0.1f);
				obstacle.carving = true;
				obstacle.carveOnlyStationary = true;

				var breakable = root.AddComponent<Breakable>();
				SetField(breakable, "_config", config);
				SetField(breakable, "_collider", collider);
				SetField(breakable, "_obstacle", obstacle);
				SetField(breakable, "_intactVisual", intact);
				SetField(breakable, "_debrisVisual", debris);
				SetField(breakable, "_effectPoints", new[] { burst, lidPoint });
			});
		}

		private static GameObject MeshChild(Transform parent, string name, Mesh mesh, bool castShadows)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = _mat;
			r.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
			r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			return go;
		}

		// ================================================================== mesh

		private sealed class Builder
		{
			public readonly List<Vector3> V = new();
			public readonly List<Vector2> U = new();
			public readonly List<int> T = new();
			public Matrix4x4 M = Matrix4x4.identity;

			// Quad a-b-c-d, clockwise seen from the front (Unity front face: bottom-right, bottom-left, top-left,
			// top-right), atlas rect mapped u: a→b, v: a→d (so u runs right→left on screen: flip it for text).
			public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect uv, float u0 = 0f, float u1 = 1f, float v0 = 0f,
				float v1 = 1f)
			{
				int s = V.Count;
				V.Add(M.MultiplyPoint3x4(a)); V.Add(M.MultiplyPoint3x4(b)); V.Add(M.MultiplyPoint3x4(c)); V.Add(M.MultiplyPoint3x4(d));
				U.Add(At(uv, u0, v0)); U.Add(At(uv, u1, v0)); U.Add(At(uv, u1, v1)); U.Add(At(uv, u0, v1));
				T.Add(s); T.Add(s + 1); T.Add(s + 2);
				T.Add(s); T.Add(s + 2); T.Add(s + 3);
			}

			// Axis-aligned box (in the current matrix) with one atlas rect on every face (no bottom).
			public void Box(Vector3 c, Vector3 size, Rect uv, bool bottom = false)
			{
				var h = size * 0.5f;
				Vector3 P(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
				Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), uv);     // +Z
				Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), uv); // −Z
				Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), uv);     // +X
				Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), uv); // −X
				Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), uv);     // +Y
				if (bottom)
					Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), uv);
			}

			// Trash bag: a low-poly unit blob (radius 0.5, flattened bottom, tied neck on top), dark plastic.
			public void Bag(Rect uv)
			{
				const int seg = 8, rings = 5;
				int start = V.Count;
				for (int r = 0; r <= rings; r++)
				{
					float a = Mathf.PI * r / rings;                       // 0 = top, π = bottom
					float y = Mathf.Cos(a) * 0.5f, rad = Mathf.Sin(a) * 0.5f;
					if (y < -0.3f) { rad *= 0.85f; y = -0.3f; }          // sits flat
					if (r == 0) rad = 0.06f;                            // knot
					for (int k = 0; k <= seg; k++)
					{
						float t = k * Mathf.PI * 2f / seg;
						float wob = 1f + 0.08f * Mathf.Sin(t * 3f + r);
						V.Add(M.MultiplyPoint3x4(new Vector3(Mathf.Cos(t) * rad * wob, y, Mathf.Sin(t) * rad * wob)));
						U.Add(At(uv, k / (float)seg, r / (float)rings));
					}
				}
				for (int r = 0; r < rings; r++)
					for (int k = 0; k < seg; k++)
					{
						int i0 = start + r * (seg + 1) + k, i1 = i0 + 1, i2 = i0 + seg + 1, i3 = i2 + 1;
						T.Add(i0); T.Add(i1); T.Add(i3);
						T.Add(i0); T.Add(i3); T.Add(i2);
					}
			}

			private static Vector2 At(Rect r, float u, float v) => new(r.x + r.width * u, r.y + r.height * v);

			public Mesh ToMesh(string name)
			{
				var mesh = new Mesh { name = name };
				mesh.SetVertices(V);
				mesh.SetUVs(0, U);
				mesh.SetTriangles(T, 0);
				mesh.RecalculateNormals();
				mesh.RecalculateTangents();
				mesh.RecalculateBounds();
				return mesh;
			}
		}

		private static Mesh BuildMesh(bool debris)
		{
			var b = new Builder();
			// Debris: the body pushed forward off the wall and leaning (one caster gave way), so the lid flung open over
			// the back doesn't sink into the wall a dumpster usually stands against.
			var bodyM = debris ? Matrix4x4.TRS(new Vector3(0.05f, -0.03f, 0.3f), Quaternion.Euler(-3f, 7f, 4f), Vector3.one) : Matrix4x4.identity;
			b.M = bodyM;
			Body(b, debris);

			if (!debris)
			{
				// Two lids from the back top edge down to the front edge, slight overhang, thickness 6 cm.
				Lid(b, bodyM, -L * 0.25f, 0f);
				Lid(b, bodyM, L * 0.25f, 0f);
			}
			else
			{
				// One lid flung open over the back (hinge on the back edge), the other blown off onto the ground.
				Lid(b, bodyM, -L * 0.25f, -104f); // just past upright: leans back ~0.1 m behind the hinge
				b.M = Matrix4x4.TRS(new Vector3(1.75f, 0.02f, 0.2f), Quaternion.Euler(-4f, 35f, 6f), Vector3.one);
				LidPanel(b);
				// Spilled black bags + a crushed carton in front.
				foreach (var (x, z, s, yaw) in new[] { (-0.6f, 1.35f, 0.55f, 20f), (0.15f, 1.55f, 0.48f, -35f), (-1.25f, 0.85f, 0.5f, 60f), (0.7f, 1.25f, 0.42f, 10f) })
				{
					b.M = Matrix4x4.TRS(new Vector3(x, s * 0.3f, z), Quaternion.Euler(0f, yaw, 8f), new Vector3(s, s * 0.62f, s * 0.8f));
					b.Bag(UvDark);
				}
				b.M = Matrix4x4.TRS(new Vector3(1.05f, 0.08f, 1.8f), Quaternion.Euler(0f, -20f, 0f), Vector3.one);
				b.Box(Vector3.zero, new Vector3(0.5f, 0.16f, 0.4f), UvSide);
			}
			return b.ToMesh(debris ? "Dumpster_Debris" : "Dumpster_Intact");
		}

		// Slanted body (front Yf, back Yr), open top with a dark inner rim, fork pockets, skid, casters.
		private static void Body(Builder b, bool debris)
		{
			float x0 = -L * 0.5f, x1 = L * 0.5f, z0 = -D * 0.5f, z1 = D * 0.5f;
			// Front (+Z): the photo panel; back (−Z): plain side steel.
			b.Quad(new Vector3(x0, Yb, z1), new Vector3(x1, Yb, z1), new Vector3(x1, Yf, z1), new Vector3(x0, Yf, z1), UvFront, 1f, 0f);
			b.Quad(new Vector3(x1, Yb, z0), new Vector3(x0, Yb, z0), new Vector3(x0, Yr, z0), new Vector3(x1, Yr, z0), UvSide);
			// Sides: trapezoids as two quads (the top edge slopes back→front). v by height over Yr.
			b.Quad(new Vector3(x1, Yb, z1), new Vector3(x1, Yb, z0), new Vector3(x1, Yr, z0), new Vector3(x1, Yf, z1), UvSide, 0f, 1f, 0f, 1f);
			b.Quad(new Vector3(x0, Yb, z0), new Vector3(x0, Yb, z1), new Vector3(x0, Yf, z1), new Vector3(x0, Yr, z0), UvSide, 0f, 1f, 0f, 1f);
			// Inside (seen when the lids are open): dark walls + floor with a few bags.
			const float t = 0.04f;
			b.Quad(new Vector3(x1 - t, Yb, z1 - t), new Vector3(x0 + t, Yb, z1 - t), new Vector3(x0 + t, Yf, z1 - t), new Vector3(x1 - t, Yf, z1 - t), UvDark);
			b.Quad(new Vector3(x0 + t, Yb, z0 + t), new Vector3(x1 - t, Yb, z0 + t), new Vector3(x1 - t, Yr, z0 + t), new Vector3(x0 + t, Yr, z0 + t), UvDark);
			b.Quad(new Vector3(x0 + t, Yb, z1 - t), new Vector3(x0 + t, Yb, z0 + t), new Vector3(x0 + t, Yr, z0 + t), new Vector3(x0 + t, Yf, z1 - t), UvDark);
			b.Quad(new Vector3(x1 - t, Yb, z0 + t), new Vector3(x1 - t, Yb, z1 - t), new Vector3(x1 - t, Yf, z1 - t), new Vector3(x1 - t, Yr, z0 + t), UvDark);
			float fill = debris ? 0.75f : 0.55f;
			b.Quad(new Vector3(x0 + t, fill, z1 - t), new Vector3(x1 - t, fill, z1 - t), new Vector3(x1 - t, fill, z0 + t), new Vector3(x0 + t, fill, z0 + t), UvDark);
			// Top rim: thin lips on the edges (front, back, sides follow the slope).
			b.Box(new Vector3(0f, Yf - 0.01f, z1 - 0.02f), new Vector3(L + 0.04f, 0.05f, 0.08f), UvFront.Sub(0.02f, 0.94f, 0.96f, 0.05f));
			b.Box(new Vector3(0f, Yr - 0.01f, z0 + 0.02f), new Vector3(L + 0.04f, 0.05f, 0.08f), UvSide);
			// Fork pockets on both ends.
			foreach (float s in new[] { -1f, 1f })
				b.Box(new Vector3(s * (L * 0.5f + 0.08f), 0.92f, 0f), new Vector3(0.16f, 0.2f, 0.8f), UvSide);
			// Skid frame + four casters (dark steel).
			b.Box(new Vector3(0f, Yb - 0.03f, 0f), new Vector3(L - 0.1f, 0.06f, D - 0.1f), UvDark);
			foreach (float sx in new[] { -1f, 1f })
				foreach (float sz in new[] { -1f, 1f })
				{
					b.Box(new Vector3(sx * (L * 0.5f - 0.14f), 0.1f, sz * (D * 0.5f - 0.14f)), new Vector3(0.07f, 0.17f, 0.17f), UvDark, bottom: true);
					b.Box(new Vector3(sx * (L * 0.5f - 0.14f), 0.165f, sz * (D * 0.5f - 0.14f)), new Vector3(0.16f, 0.03f, 0.16f), UvDark);
				}
		}

		// Lid half centred at x (body frame), hinged on the back top edge; openDeg rotates it about that edge.
		private static void Lid(Builder b, Matrix4x4 bodyM, float x, float openDeg)
		{
			var hinge = new Vector3(x, Yr + 0.03f, -D * 0.5f - 0.02f);
			float slope = Mathf.Atan2(Yr - Yf, D + 0.06f) * Mathf.Rad2Deg; // closed: falls toward the front
			b.M = bodyM * Matrix4x4.TRS(hinge, Quaternion.Euler(slope + openDeg, 0f, 0f), Vector3.one);
			LidPanel(b, x);
		}

		// One lid panel in its hinge frame: extends along +Z (toward the front) from the hinge, top up.
		private static void LidPanel(Builder b, float x = 0f)
		{
			const float w = L * 0.5f - 0.01f, len = D + 0.1f, th = 0.06f;
			// The lid strip of the atlas spans both lids side by side: each half takes its half of the strip.
			float u0 = x < 0f ? 0f : 0.5f, u1 = x < 0f ? 0.5f : 1f;
			var o = new Vector3(-w * 0.5f, 0f, 0f);
			// Top (ribs run front-back): u across, v along the length (front edge = v 0).
			b.Quad(o + new Vector3(0f, th, len), o + new Vector3(w, th, len), o + new Vector3(w, th, 0f), o + new Vector3(0f, th, 0f), UvLid, u0, u1, 0f, 1f);
			// Edges and underside.
			b.Quad(o + new Vector3(0f, 0f, len), o + new Vector3(w, 0f, len), o + new Vector3(w, th, len), o + new Vector3(0f, th, len), UvDark);
			b.Quad(o + new Vector3(w, 0f, 0f), o + new Vector3(0f, 0f, 0f), o + new Vector3(0f, th, 0f), o + new Vector3(w, th, 0f), UvDark);
			b.Quad(o + new Vector3(w, 0f, len), o + new Vector3(w, 0f, 0f), o + new Vector3(w, th, 0f), o + new Vector3(w, th, len), UvDark);
			b.Quad(o + new Vector3(0f, 0f, 0f), o + new Vector3(0f, 0f, len), o + new Vector3(0f, th, len), o + new Vector3(0f, th, 0f), UvDark);
			b.Quad(o + new Vector3(0f, 0f, 0f), o + new Vector3(w, 0f, 0f), o + new Vector3(w, 0f, len), o + new Vector3(0f, 0f, len), UvDark);
		}

		private static Rect Sub(this Rect r, float u, float v, float w, float h) =>
			new(r.x + r.width * u, r.y + r.height * v, r.width * w, r.height * h);

		// ================================================================== placement helper

		/// <summary>Places the dumpster prefab (builds it if missing) at <paramref name="pos"/>; front faces <paramref name="yaw"/>.</summary>
		internal static GameObject Place(Transform parent, Vector3 pos, float yaw, string name = "Dumpster")
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? Build();
			if (prefab == null)
				return null;
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.name = name;
			go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
			return go;
		}
	}
}
