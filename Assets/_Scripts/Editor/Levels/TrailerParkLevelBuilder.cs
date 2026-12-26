using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Трейлер-парк" (Level_01b_TrailerPark), the first one after the tutorial — Tools ▸ Crowds ▸ Levels ▸
	/// Build Trailer Park Level. Open grass, running toward −X = up the screen:
	///   park   x −62…0    trailers and motorhomes on gravel pads along a drive; three quota waves with breathers come
	///                     through holes in the chain-link fence; two portable toilets at the far end;
	///   lot    x −104…−62 behind a boom barrier (LevelGate with a swinging panel): an open lot with a few cars far
	///                     apart and the boss, a big fatman that charges (BossCharge); cars and fences stun him.
	/// Also builds the barrier, the toilet prop and the FatmanBoss mob. Caution signs on the fence, bare trees (Slow
	/// Swarms) beyond it. Needs Build Trailers first. Safe to re-run. See Docs/TrailerParkLevelFeature.md.
	/// </summary>
	public static class TrailerParkLevelBuilder
	{
		private const string Log = "[TrailerParkLevelBuilder]";
		private const string Name = "Level_01b_TrailerPark";
		private const string PrefabPath = "Assets/_Prefabs/Levels/" + Name + ".prefab";
		private const string ConfigPath = "Assets/_Data/Levels/Configs/Level_TrailerPark.asset";
		private const string DefinitionName = "Level_TrailerPark";
		private const string DisplayName = "Трейлер-парк";
		private const string SuburbFolder = "Assets/_Prefabs/Suburb";
		private const string BarrierPath = PropFolder + "/BoomBarrier.prefab";
		private const string ToiletPath = SuburbFolder + "/Prop_PortaToilet.prefab";
		private const string BossId = "FatmanBoss";
		private const string BossPrefabPath = "Assets/_Prefabs/Mobs/FatmanBoss.prefab";
		private const string BossConfigPath = "Assets/_Data/Mobs/FatmanBoss.asset";
		// Big Bob has his own model; the fatman's clips and Toxic's "Zombie Dying" (to the knees, then on the face) are moved to his rig.
		private const string BossModelFolder = "Assets/Model/BigBobZombie";
		private const string BossModelPath = BossModelFolder + "/BigBobZombie.fbx";
		private const string FatmanModelPath = "Assets/Model/Fatman Zombie 1/FatmanZombie.fbx";
		private const string BossFallPath = "Assets/_Animations/Mob/FatmanBoss_die.anim";
		private const string BossControllerPath = "Assets/_Animations/Mob/FatmanBoss.controller";
		private const string FatmanControllerPath = "Assets/_Animations/Mob/FatmanZombie.controller";
		private const string MobHolderPath = "Assets/_Data/MobConfigHolder.asset";
		private const string LotZone = "tp_lot";

		private const float HalfZ = 24f, XStart = 0f, XMid = -62f, XEnd = -104f;
		private const float BayX = XMid - 5f, BayPitch = 3.5f, BayZ = 20.7f; // parking bays of the lot
		private const float LotZ = 23.2f; // half depth of the asphalt
		private const float FenceH = 2.2f, GapW = 4f, ApronDepth = 5f;

		private static readonly float[] SouthGaps = { -13f, -33f, -50f }, NorthGaps = { -24f, -45f };
		private const float BossGapZ = 0f; // west fence

		private static Material _grass, _grassFar, _grassDark, _tuft, _soil, _gravel, _asphalt, _white, _red, _post, _grey, _wood, _cloth;

		[MenuItem("Tools/Crowds/Levels/Build Trailer Park Level")]
		public static void Build()
		{
			Init();
			EnsureFolder(PropFolder);
			CreateMaterialsPark();
			TownLevelBuilder.PrepareFences();
			var barrier = BuildBarrier();
			var toilet = BuildToilet();
			CombatSoundSetup.Setup();
			if (!BuildBoss())
				return;

			var config = BuildConfig();
			var l = Begin(Name, new Rect(XEnd, -HalfZ, XStart - XEnd, HalfZ * 2f), _grass);
			BuildGround(l);
			BuildFences(l);
			BuildTrailers(l);
			BuildProps(l, toilet);
			BuildLot(l);
			BuildSpawns(l);
			BuildLoot(l);
			Gate(barrier, Child(l.Root.transform, "Gates"), "Barrier", V(XMid, 0f), 90f, "tp_barrier", LevelGate.OpenMode.OnStage,
				DifficultyLevel.level6, null, "Шлагбаум поднят", LotZone, "Шлагбаум закрылся!");
			Zone(l.Mission, "tp_park", V((XStart + XMid) * 0.5f, 0f), new Vector3(XStart - XMid - 1f, 2f, HalfZ * 2f));
			Zone(l.Mission, LotZone, V((XMid - 4f + XEnd) * 0.5f, 0f), new Vector3(XMid - 4f - XEnd, 2f, HalfZ * 2f));
			int dropped = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "Cars");
			if (dropped > 0)
				Debug.LogWarning($"{Log} {dropped} car(s) dropped: misleading gaps.");

			var prefab = VenueKit.Finish(l, config, V(-5f, 0f), -90f, PrefabPath);
			Definition(prefab, DefinitionName, DisplayName);
			LevelRenderOptimizer.Optimize(PrefabPath); // static merge + minimap
			FootstepSurfaceBaker.Bake(PrefabPath);
			TireTracks.Apply(PrefabPath);
			TruckCargo.Apply(PrefabPath);
			AssetDatabase.SaveAssets();
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var cleared = MobsCleared();
			var inLot = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_TrailerLot", "_zoneId", LotZone);
			var stages = new List<DifficultyStage>
			{
				Quota(DifficultyLevel.level1, 4f, 0.7f, cleared, "Волна 1/3: трейлер-парк просыпается", ("Slow", 18)),
				Breather(DifficultyLevel.level2, 10f, "Перерыв: припасы на дороге между трейлерами"),
				Quota(DifficultyLevel.level3, 3f, 0.55f, cleared, "Волна 2/3: эти уже бегут", ("Slow", 14), ("Fast", 10)),
				Breather(DifficultyLevel.level4, 10f, "Перерыв: у серебристого трейлера оставили дробовик"),
				Quota(DifficultyLevel.level5, 3f, 0.45f, cleared, "Волна 3/3: с ними толстяки", ("Slow", 16), ("Fast", 14), ("Fatman", 2)),
				Step(DifficultyLevel.level6, 0f, new[] { inLot }, "Шлагбаум поднят: уходи через стоянку"),
				Quota(DifficultyLevel.level7, 2f, 1.2f, cleared, "Большой Боб! Замани его разгон в забор или машину: он оглушит сам себя", (BossId, 1), ("Slow", 8)),
				VenueKit.Finish(),
			};
			return Config(ConfigPath, stages, new Vector2(6f, 60f), new[] { "Pistol", "SMG", "Shotgun" }, new[] { "speedup" });
		}

		// ================================================================== ground, fence

		private static readonly (float x, float z)[]
			Drive = { (46f, 14.8f), (30f, 9f), (14f, 2f), (3f, -0.1f), (-9f, -0.5f), (-21f, 1f), (-34f, -0.3f), (-47f, 0.9f), (-56f, 0.1f), (-62.5f, 0f) },
			RoadOut = { (XEnd, 0f), (-112f, -0.8f), (-124f, -4f), (-137f, -4.6f), (-150f, -3f) };

		private static readonly (float x, float z)[][] Paths =
		{
			new[] { (-10.6f, 0f), (-12.6f, -7f), (-12.4f, -15f), (-13.3f, -24f), (-10.5f, -35f), (-13.5f, -48f), (-11f, -69f) },
			new[] { (-30.6f, 0f), (-33.4f, -7f), (-32.4f, -15f), (-33.2f, -24f), (-36f, -36f), (-33f, -50f), (-37f, -69f) },
			new[] { (-50f, 0.4f), (-52.6f, -8f), (-52f, -16f), (-50f, -24f), (-52.6f, -34f), (-49f, -48f), (-53f, -69f) },
			new[] { (-22f, 0.5f), (-24.6f, 8f), (-23.4f, 15f), (-24.2f, 24f), (-21.5f, 36f), (-25f, 50f), (-22f, 69f) },
			new[] { (-42f, 0.5f), (-45.8f, 7f), (-45.4f, 14f), (-45f, 24f), (-47.5f, 35f), (-44f, 50f), (-46f, 69f) },
		};

		// The wood round the fence; the drive, the road and the paths go through it.
		private static void Pines(Transform props)
		{
			static Vector2[] Line((float x, float z)[] points) => System.Array.ConvertAll(points, p => new Vector2(p.x, p.z));
			var clear = new List<(Vector2[], float)> { (Line(Drive), 5.2f), (Line(RoadOut), 6f) };
			foreach (var path in Paths)
				clear.Add((Line(path), 1.6f));
			VenueKit.PineBorder(props, Name, XEnd, XStart, HalfZ, clear.ToArray());
		}

		/// <summary>Only the pines of the built level, the rest of the prefab stays as it is.</summary>
		[MenuItem("Tools/Crowds/Level Tools/Refresh Trailer Park Pines")]
		public static void RefreshPines()
		{
			var root = PrefabUtility.LoadPrefabContents(PrefabPath);
			try
			{
				var props = System.Array.Find(root.GetComponentsInChildren<Transform>(true), t => t.name == "Props");
				if (props.Find("PineBorder"))
					Object.DestroyImmediate(props.Find("PineBorder").gameObject);
				Pines(props);
				PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Pines refreshed: {PrefabPath}");
		}

		private static void BuildGround(Level l)
		{
			var paint = new GroundPainter();
			var random = new System.Random(17);
			_trails.Clear();
			void Trail(Material m, float h, float width, float rough, params (float x, float z)[] points)
			{
				var curve = paint.Trail(m, h, System.Array.ConvertAll(points, p => new Vector2(p.x, p.z)), width, rough, random);
				_trails.Add((curve, width * 0.5f + rough));
			}
			// The drive: comes from far across the field, winds through the park up to the barrier. Overlapping layers ≥ 1 cm apart.
			Trail(_gravel, 0.024f, 5.6f, 0.35f, Drive);
			// Turn-ins to the pads.
			foreach (var (_, x, z, _) in Trailers)
			{
				float side = Mathf.Sign(z);
				Trail(_gravel, 0.036f, 3f, 0.25f, (x + 3.4f, side * 1f), (x + 1.4f, side * 4f), (x + 0.3f, side * 8f));
				Pad(paint, x + 0.3f, z);
			}
			// Trodden paths from the drive out through the holes in the fence and on across the field: where the mobs come from.
			foreach (var path in Paths)
				Trail(_soil, 0.012f, 1.7f, 0.22f, path);
			// The lot and the road that leaves it on the far side.
			paint.Rect(_asphalt, 0.036f, XEnd - 1f, XMid + 1f, -LotZ, LotZ);
			Trail(_asphalt, 0.036f, 7f, 0.12f, RoadOut);
			// Darker grass in the open spots.
			for (int i = 0; i < 90; i++)
			{
				float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
				var c = new Vector2(R(XMid + 1.5f, XStart - 1f), R(-22.5f, 22.5f));
				float r = R(1.2f, 3.2f);
				if (!IsGrass(c, r * 1.25f))
					continue;
				var rim = new Vector2[16];
				for (int k = 0; k < rim.Length; k++)
					rim[k] = c + Dir(k * 360f / rim.Length) * (r * R(0.75f, 1.2f));
				for (int k = 0; k < rim.Length; k++)
					paint.Poly(_grassDark, 0.012f, new[] { c, rim[k], rim[(k + 1) % rim.Length] });
			}
			// Bay lines along the two long sides.
			foreach (float side in new[] { -1f, 1f })
				for (float x = BayX; x > XEnd + 1f; x -= BayPitch)
					paint.Rect(_white, 0.048f, x - 0.06f, x + 0.06f, side > 0f ? 17.8f : -LotZ, side > 0f ? LotZ : -17.8f);
			paint.Build(l.Props, Name + "_Paint");

			// The field beyond the fence, a little lower (no z-fighting with the slab and the aprons).
			var field = new GroundPainter();
			const float far = 45f;
			field.Rect(_grassFar, -0.04f, XEnd - far, XStart + far, HalfZ, HalfZ + far);
			field.Rect(_grassFar, -0.04f, XEnd - far, XStart + far, -HalfZ - far, -HalfZ);
			field.Rect(_grassFar, -0.04f, XEnd - far, XEnd, -HalfZ, HalfZ);
			field.Rect(_grassFar, -0.04f, XStart, XStart + far, -HalfZ, HalfZ);
			field.Build(l.Props, Name + "_Field");

			Tufts(l);
			Pines(l.Props);

			var trees = new GameObject("Trees");
			random = new System.Random(62);
			// Only behind the far sides: in front of the camera they would cover the view.
			foreach (var (x, z, h) in new[]
			         {
				         (4f, -31f, 7f), (-8f, -35f, 8f), (-21f, -30.5f, 6.5f), (-28f, -38f, 8f), (-42f, -31f, 7.5f), (-56f, -34f, 7f),
				         (-64f, -30f, 6.5f), (-76f, -36f, 8f), (-88f, -30.5f, 7f), (-101f, -33f, 7.5f), (-111f, -24f, 7f),
				         (-113f, -13f, 8f), (-112f, 9f, 6.5f), (-116f, 18f, 7.5f), (-110.5f, 27f, 7f),
			         })
				SwarmsLevelBuilder.BareTree(trees.transform, V(x, z), h, random);
			Combine(trees, l.Props, Name + "_Trees", false);
		}

		// Centre lines of everything trodden or driven on, with half widths (grass grows elsewhere).
		private static readonly List<(List<Vector2> curve, float half)> _trails = new();

		private static bool IsGrass(Vector2 p, float margin)
		{
			if (p.x < XMid + 1f + margin && p.x > XEnd - 1f - margin && Mathf.Abs(p.y) < LotZ + margin)
				return false; // the lot
			foreach (var (_, x, z, _) in Trailers)
			{
				// The pad, a 5.4 × 10 m squircle, as a capsule.
				var d = new Vector2(p.x - x - 0.3f, Mathf.Max(0f, Mathf.Abs(p.y - z) - 2.2f));
				if (d.magnitude < 3f + margin)
					return false;
			}
			foreach (var (curve, half) in _trails)
				foreach (var q in curve)
					if ((q - p).sqrMagnitude < (half + margin) * (half + margin))
						return false;
			return true;
		}

		// Low grass blades over the park, thicker along the fences; a mesh per 21 m of the level.
		private static void Tufts(Level l)
		{
			var random = new System.Random(5);
			float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
			const int cells = 5;
			var v = new List<Vector3>[cells];
			for (int i = 0; i < cells; i++)
				v[i] = new List<Vector3>();
			void Tuft(float x, float z)
			{
				var p = new Vector2(x, z);
				if (IsGrass(p, 0.15f))
					GrassTufts.Add(v[Mathf.Clamp((int)((x - XEnd) / (XStart - XEnd) * cells), 0, cells - 1)], p, random);
			}
			for (int i = 0; i < 1100; i++)
				Tuft(R(XMid, XStart), R(-HalfZ, HalfZ));
			for (float x = XEnd; x < XStart; x += 0.42f)
			{
				Tuft(x + R(-0.2f, 0.2f), -HalfZ + R(-0.9f, 0.9f));
				Tuft(x + R(-0.2f, 0.2f), HalfZ + R(-0.9f, 0.5f));
			}
			for (float z = -HalfZ; z < HalfZ; z += 0.42f)
				Tuft(R(-0.9f, 0.5f), z);
			for (int i = 0; i < 260; i++) // beyond the far fence
				Tuft(R(XEnd, XStart), -HalfZ - R(0.8f, 8f));
			for (int i = 0; i < cells; i++)
				GrassTufts.Build(l.Props, $"{Name}_Tufts_{i}", v[i], _tuft);
		}

		// Worn gravel patch with a ragged edge under a trailer.
		private static void Pad(GroundPainter paint, float x, float z)
		{
			var shape = new List<Vector2>();
			const int n = 22;
			for (int i = 0; i < n; i++)
			{
				var d = Dir(i * 360f / n);
				// A squircle 5.4 × 10 m, ±8 % rough.
				float k = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(d.x), 3.5f) + Mathf.Pow(Mathf.Abs(d.y), 3.5f), 1f / 3.5f);
				k *= 0.92f + 0.16f * Mathf.PerlinNoise(x * 3.17f + i * 7.73f, 0.37f);
				shape.Add(new Vector2(x + d.x * k * 2.7f, z + d.y * k * 5f));
			}
			paint.Poly(_gravel, 0.048f, shape);
		}

		private static void BuildFences(Level l)
		{
			var solids = Child(l.Walls, "Fences");
			var sw = new Vector2(XEnd, -HalfZ);
			var nw = new Vector2(XEnd, HalfZ);
			var se = new Vector2(XStart, -HalfZ);
			var ne = new Vector2(XStart, HalfZ);
			void Run(string name, Vector2 a, Vector2 b, params float[] gaps)
			{
				var temp = new GameObject(name);
				TownLevelBuilder.ChainFenceGaps(temp.transform, solids, a, b, FenceH, GapW, gaps);
				Combine(temp, l.Props, $"{Name}_Fence{name}", false);
			}
			float[] Along(float[] xs) => System.Array.ConvertAll(xs, x => XStart - x);
			Run("South", se, sw, Along(SouthGaps));
			Run("North", ne, nw, Along(NorthGaps));
			Run("East", se, ne);
			Run("West", sw, nw, BossGapZ + HalfZ);
			float post = GateWidth * 0.5f + 0.5f;
			Run("MidS", new Vector2(XMid, -HalfZ), new Vector2(XMid, -post));
			Run("MidN", new Vector2(XMid, post), new Vector2(XMid, HalfZ));

			// Caution signs along the whole boundary, facing in; hazard tape over the closed entrance.
			var signs = new WarningKit.Batch();
			int n = 0;
			void Sign(Vector2 a, Vector2 b, float t) =>
				TownLevelBuilder.FenceSign(signs, a, b, t, new Vector2(Mathf.Lerp(a.x, b.x, t), 0f) * 0.9f, WarningKit.Sign.Caution,
					(n++ * 37 % 11) - 5f);
			foreach (float t in new[] { 0.05f, 0.22f, 0.4f, 0.56f, 0.7f, 0.82f, 0.94f })
			{
				Sign(se, sw, t);
				Sign(ne, nw, t + 0.015f);
			}
			foreach (float t in new[] { 0.15f, 0.42f, 0.58f, 0.85f })
			{
				TownLevelBuilder.FenceSign(signs, se, ne, t, new Vector2(-10f, 0f), WarningKit.Sign.Caution, (n++ * 37 % 11) - 5f);
				TownLevelBuilder.FenceSign(signs, sw, nw, t, new Vector2(XEnd + 10f, 0f), WarningKit.Sign.Caution, (n++ * 37 % 11) - 5f);
			}
			foreach (float z in new[] { -5f, 5f })
				TownLevelBuilder.FenceSign(signs, new Vector2(XMid, z - 1f), new Vector2(XMid, z + 1f), 0.5f, new Vector2(XMid + 5f, z),
					WarningKit.Sign.Caution, z * 0.6f);
			signs.TapeLine(new Vector3(XStart - 0.1f, FloorY + 1.2f, -3f), new Vector3(XStart - 0.1f, FloorY + 0.9f, 3f), WarningKit.Tape.Caution);
			signs.TapeLine(new Vector3(XStart - 0.12f, FloorY + 0.8f, -3f), new Vector3(XStart - 0.12f, FloorY + 1.4f, 3f), WarningKit.Tape.Caution);
			var signRoot = new GameObject("Signs");
			signs.Emit(signRoot.transform, "Warnings");
			Combine(signRoot, l.Props, Name + "_Signs", false);
		}

		// ================================================================== park

		// (prefab, footprint centre x, z, yaw). The doors (+X) and the tall sides look at the camera.
		private static readonly (string name, float x, float z, float yaw)[] Trailers =
		{
			("Trailer_Retro_Blue", -8.5f, -11.5f, 6f), ("Trailer_Travel", -17f, -12.5f, -4f), ("Trailer_Retro_Red", -28.5f, -11.8f, -8f),
			("Trailer_Silver", -37.5f, -12.6f, 5f), ("Trailer_Retro_Turquoise", -48.5f, -11.8f, 10f),
			("Motorhome_Cream", -10.5f, 12f, 184f), ("Trailer_Retro_Turquoise", -18.5f, 11.8f, 172f), ("Trailer_Travel", -29.5f, 12.6f, 183f),
			("Trailer_Retro_Blue", -37.5f, 11.6f, 190f), ("Trailer_Silver", -49.5f, 12.6f, 176f), ("Motorhome_Cream", -56f, -12.5f, -3f),
		};

		private static void BuildTrailers(Level l)
		{
			var root = Child(l.Props, "Trailers");
			foreach (var (name, x, z, yaw) in Trailers)
				TunnelLevelBuilder.Car(root, name, x, z, yaw);
		}

		private static void BuildProps(Level l, GameObject toilet)
		{
			var root = Child(l.Props, "ParkProps");
			void Put(string name, float x, float z, float yaw)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_{name}.prefab");
				if (prefab == null)
				{
					Debug.LogError($"{Log} Prop_{name} is missing in {SuburbFolder} — run Build Suburb Levels.");
					return;
				}
				Place(prefab, root, x, z, yaw);
			}
			Place(toilet, root, -59.6f, 17.2f, 90f); // the far end of the park
			Place(toilet, root, -59.6f, 18.45f, 90f);
			Put("PicnicTable", -14.6f, 8.6f, 100f);
			Put("Grill", -22.4f, -9.4f, 55f);
			Put("PicnicTable", -33f, 8f, 85f);
			Put("Grill", -33.4f, 12.4f, 62f);
			Put("PicnicTable", -43f, -8f, 30f);
			Put("TrashCans", -28.4f, 21.8f, 180f);
			Put("TrashCans", -59f, 8f, 90f);
			Put("TrashCans", -2f, -20f, -90f);
			Put("Trampoline", -14f, 20.3f, 0f);
			Put("SwingSet", -41f, -20.5f, 0f);

			// Camp fires with folding chairs.
			var temp = new GameObject("Camp");
			foreach (var (x, z, yaw) in new[] { (-23f, -14.5f, 20f), (-43f, 9.5f, 80f), (-5f, 8.5f, 140f) })
			{
				var camp = Child(temp.transform, "Fire");
				camp.SetPositionAndRotation(V(x, z) + Vector3.up * 0.03f, Quaternion.Euler(0f, yaw, 0f));
				Primitive(PrimitiveType.Cylinder, "Ash", camp, _grey, new Vector3(0f, 0.02f, 0f), Quaternion.identity, new Vector3(0.9f, 0.03f, 0.9f));
				for (int i = 0; i < 9; i++)
				{
					var d = Dir(i * 40f);
					Primitive(PrimitiveType.Cube, "Stone", camp, _post, new Vector3(d.x * 0.48f, 0.08f, d.y * 0.48f), Quaternion.Euler(0f, -i * 40f + 8f, 6f),
						new Vector3(0.2f, 0.18f, 0.3f));
				}
				for (int i = 0; i < 3; i++)
					Primitive(PrimitiveType.Cube, "Log", camp, _wood, new Vector3(0f, 0.1f + i * 0.04f, 0f), Quaternion.Euler(0f, i * 62f, 4f),
						new Vector3(0.7f, 0.09f, 0.1f));
				for (int i = 0; i < 3; i++)
				{
					var chair = Child(camp, "Chair");
					var d = Dir(30f + i * 85f);
					chair.localPosition = new Vector3(d.x * 1.35f, 0f, d.y * 1.35f);
					chair.localRotation = Quaternion.LookRotation(new Vector3(-d.x, 0f, -d.y));
					var cloth = i == 1 ? _cloth : _red;
					Primitive(PrimitiveType.Cube, "Seat", chair, cloth, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(0.5f, 0.05f, 0.48f));
					Primitive(PrimitiveType.Cube, "Back", chair, cloth, new Vector3(0f, 0.68f, -0.28f), Quaternion.Euler(-14f, 0f, 0f), new Vector3(0.5f, 0.55f, 0.04f));
					foreach (float s in new[] { -1f, 1f })
						foreach (float t in new[] { -1f, 1f })
							Primitive(PrimitiveType.Cube, "Leg", chair, _post, new Vector3(s * 0.24f, 0.2f, t * 0.2f), Quaternion.identity, new Vector3(0.03f, 0.4f, 0.03f));
				}
			}
			Combine(temp, l.Props, Name + "_Camp", false);
		}

		private static void Place(GameObject prefab, Transform parent, float x, float z, float yaw)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
		}

		// ================================================================== lot

		// An open lot: few cars, far apart, so that the boss has room for his run and there is nothing to sit behind. Each car
		// (and any fence) is a post to bait him into.
		private static void BuildLot(Level l)
		{
			var cars = Child(l.Props, "Cars");
			// Tail against the fence: no lane behind them. Never in neighbouring bays: no nooks between them.
			void Bay(int bay, float side, string name, float lean) =>
				TunnelLevelBuilder.Car(cars, name, BayX - BayPitch * (bay + 0.5f), side * BayZ, (side > 0f ? 0f : 180f) + lean);
			Bay(1, 1f, "Sedan_Silver", 0f); Bay(6, 1f, "PickupOld_Teal", 181f);
			Bay(0, -1f, "Truck_Mail", 0f); Bay(3, -1f, "Sedan_Red", -2f); Bay(8, -1f, "Pickup_Teal", 180f);
			// Loose cars in the middle; the lane from the barrier to the west hole stays free.
			TunnelLevelBuilder.Car(cars, "Sedan_Navy", -76f, -8.5f, 70f);
			TunnelLevelBuilder.Car(cars, "Pickup_Red", -84f, 8f, -62f);
			TunnelLevelBuilder.Car(cars, "Sedan_Silver", -92f, -9f, 24f);
			TunnelLevelBuilder.Car(cars, "Sheriff_Cruiser_Lights", -97f, 11f, 165f);
			// Every car here stops the boss once: his charge smashes it.
			foreach (Transform car in cars)
				if (car.GetComponent<UnityEngine.AI.NavMeshObstacle>() != null)
					SetField(car.gameObject.AddComponent<WreckableVehicle>(), "_debris",
						VehicleDebrisBuilder.For(car.GetComponent<MeshFilter>().sharedMesh));
		}

		// ================================================================== spawns, loot

		private static void BuildSpawns(Level l)
		{
			var aprons = Child(l.Walls, "Aprons");
			Vector3 Apron(string name, Vector2 mouth, Vector2 outward, Material ground)
			{
				var rot = Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y));
				var apron = Primitive(PrimitiveType.Cube, name, aprons, ground,
					To3(mouth + outward * (ApronDepth * 0.5f - 0.02f)) + Vector3.down * 0.025f, rot, new Vector3(GapW, 0.05f, ApronDepth));
				apron.GetComponent<MeshRenderer>().renderingLayerMask = FloorRenderingLayers;
				var modifier = apron.AddComponent<NavMeshModifier>();
				modifier.overrideArea = true;
				int area = UnityEngine.AI.NavMesh.GetAreaFromName("MobOnly");
				modifier.area = area >= 0 ? area : 3;
				return To3(mouth + outward * (ApronDepth * 0.65f));
			}

			MobEntry[] Waves() => new[]
			{
				Mob("Slow", 3f, (DifficultyLevel.level1, 3.2f), (DifficultyLevel.level3, 3.6f), (DifficultyLevel.level5, 3.2f)),
				Mob("Fast", 2f, (DifficultyLevel.level3, 4f), (DifficultyLevel.level5, 3.2f)),
				Mob("Fatman", 1f, (DifficultyLevel.level5, 12f)),
			};
			foreach (float x in SouthGaps)
				Spawn(l.Spawns, $"South{x:0}", Apron($"Apron_S{x:0}", new Vector2(x, -HalfZ), Vector2.down, _grassFar), Waves());
			foreach (float x in NorthGaps)
				Spawn(l.Spawns, $"North{x:0}", Apron($"Apron_N{x:0}", new Vector2(x, HalfZ), Vector2.up, _grassFar), Waves());
			Spawn(l.Spawns, "Boss", Apron("Apron_Boss", new Vector2(XEnd, BossGapZ), Vector2.left, _asphalt), new[]
			{
				Mob(BossId, 10f, (DifficultyLevel.level7, 1f)),
				Mob("Slow", 1f, (DifficultyLevel.level7, 2.5f)),
			});
		}

		private static void BuildLoot(Level l)
		{
			StageLootPoint(l.Loot, "Start", V(-9f, 0f), DifficultyLevel.level1, 0.8f, Ammo(Caliber.Mm9, 40));
			StageLootPoint(l.Loot, "Break1", V(-33f, 0f), DifficultyLevel.level2, 1.2f,
				Weapon("SMG"), Ammo(Caliber.Mm9, 60), Health(30), Grenade());
			StageLootPoint(l.Loot, "Break2", V(-37.5f, -6f), DifficultyLevel.level4, 1.2f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 24), Ammo(Caliber.Mm9, 60), Health(30));
			StageLootPoint(l.Loot, "Barrier", V(-57f, 0f), DifficultyLevel.level6, 1f, Ammo(Caliber.Gauge12, 16), Ammo(Caliber.Mm9, 60), Health(40));
			// Bait beside the loose cars.
			StageLootPoint(l.Loot, "BaitA", V(-77f, -13f), DifficultyLevel.level7, 0.8f, Ammo(Caliber.Gauge12, 24), Grenade(), Grenade());
			StageLootPoint(l.Loot, "BaitB", V(-85f, 12.5f), DifficultyLevel.level7, 0.8f, Ammo(Caliber.Mm9, 90), Health(40), Bonus("shield"));
			foreach (var p in new[]
			         {
				         V(-6f, 5f), V(-23f, -3f), V(-23f, 14f), V(-43f, 6f), V(-43f, -15f), V(-55f, 2f), V(-67f, 0f), V(-74f, 2f),
				         V(-90f, -3f), V(-98f, 6f),
			         })
				FallbackPoint(l, p);
		}

		// ================================================================== prefabs

		// Red-and-white boom on a post with a counterweight; swings up when its stage comes.
		private static GameObject BuildBarrier() => SavePrefab(BarrierPath, root =>
		{
			root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var gate = root.AddComponent<LevelGate>();
			var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
			obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
			obstacle.center = new Vector3(0f, 1f, 0f);
			obstacle.size = new Vector3(GateWidth + 0.4f, 2f, 1f);
			obstacle.carving = true;
			obstacle.carveOnlyStationary = false;

			var id = Quaternion.identity;
			const float y = 1.05f;
			float x0 = -GateWidth * 0.5f - 0.15f;
			Primitive(PrimitiveType.Cube, "Housing", root.transform, _red, new Vector3(x0, 0.55f, 0f), id, new Vector3(0.42f, 1.1f, 0.5f));
			Primitive(PrimitiveType.Cube, "HousingTop", root.transform, _grey, new Vector3(x0, 1.12f, 0f), id, new Vector3(0.48f, 0.08f, 0.56f));
			Primitive(PrimitiveType.Cube, "Rest", root.transform, _post, new Vector3(-x0, 0.47f, 0f), id, new Vector3(0.14f, 0.94f, 0.14f));

			var panel = new GameObject("Panel").transform;
			panel.SetParent(root.transform, false);
			panel.localPosition = new Vector3(x0, y, 0.34f);
			const int stripes = 8;
			float length = GateWidth + 0.4f, step = length / stripes;
			for (int i = 0; i < stripes; i++)
				Primitive(PrimitiveType.Cube, "Stripe", panel, i % 2 == 0 ? _white : _red, new Vector3(step * (i + 0.5f), 0f, 0f), id,
					new Vector3(step, 0.16f, 0.09f));
			Primitive(PrimitiveType.Cube, "Weight", panel, _grey, new Vector3(-0.4f, 0f, 0f), id, new Vector3(0.55f, 0.34f, 0.2f));

			var so = new SerializedObject(gate);
			so.FindProperty("_panel").objectReferenceValue = panel;
			so.FindProperty("_obstacle").objectReferenceValue = obstacle;
			so.FindProperty("_swingAngles").vector3Value = new Vector3(0f, 0f, 82f);
			so.ApplyModifiedPropertiesWithoutUndo();
		});

		// Portable toilet (Assets/REFs/Props/trailer_toilet.jpg) on the wheelie-bin plastic: green cabin, grey frame and roof.
		private static GameObject BuildToilet()
		{
			Rect Plain(int variant) => SuburbLevelsBuilder.TcUV(SuburbLevelsBuilder.TcPlain, variant);
			Rect green = Plain(0), grey = Plain(1), dark = SuburbLevelsBuilder.TcUV(SuburbLevelsBuilder.TcRubber, 0);
			var m = new UvMesh();
			const float half = 0.56f, y0 = 0.14f, y1 = 2.08f;
			m.Box(new Vector3(0f, 0.09f, 0f), new Vector3(1.2f, 0.1f, 1.25f), dark);                     // skid
			m.Box(new Vector3(0f, (y0 + y1) * 0.5f, 0f), new Vector3(half * 2f, y1 - y0, half * 2f), green); // cabin
			foreach (float x in new[] { -1f, 1f })
			{
				foreach (float z in new[] { -1f, 1f })
					m.Box(new Vector3(x * half, (y0 + y1) * 0.5f, z * half), new Vector3(0.1f, y1 - y0, 0.1f), grey);
				m.Box(new Vector3(x * half, 1.87f, 0f), new Vector3(0.03f, 0.18f, 0.8f), dark);          // vents
				for (int i = -1; i <= 1; i++)
					m.Box(new Vector3(x * half, 0.95f, i * 0.3f), new Vector3(0.05f, 1.45f, 0.06f), green); // ribs
			}
			for (int i = -1; i <= 1; i++)
				m.Box(new Vector3(i * 0.3f, 0.95f, -half), new Vector3(0.06f, 1.45f, 0.05f), green);
			// Door on +Z: grey frame, panel, handle, vent.
			m.Box(new Vector3(0f, 1.06f, half), new Vector3(0.86f, 1.84f, 0.05f), grey);
			m.Box(new Vector3(0f, 1.05f, half + 0.02f), new Vector3(0.74f, 1.72f, 0.05f), green);
			m.Box(new Vector3(0f, 1.72f, half + 0.04f), new Vector3(0.46f, 0.14f, 0.03f), dark);
			m.Box(new Vector3(0.28f, 1.05f, half + 0.06f), new Vector3(0.06f, 0.2f, 0.04f), dark);
			// Roof: an eaves slab, a smaller one on top, the vent pipe.
			m.Box(new Vector3(0f, y1 + 0.05f, 0f), new Vector3(1.26f, 0.1f, 1.26f), grey);
			m.Box(new Vector3(0f, y1 + 0.14f, 0f), new Vector3(0.96f, 0.1f, 0.96f), grey);
			m.Box(new Vector3(-0.4f, y1 + 0.28f, -0.4f), new Vector3(0.1f, 0.4f, 0.1f), dark);
			var mesh = SuburbBuilder.SaveMesh(m.ToMesh("Prop_PortaToilet"), $"{MeshFolder}/Prop_PortaToilet.asset");
			var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Suburb/Suburb_TrashCans.mat");
			return SavePrefab(ToiletPath, root =>
			{
				root.AddComponent<MeshFilter>().sharedMesh = mesh;
				var r = root.AddComponent<MeshRenderer>();
				r.sharedMaterial = material;
				r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				Solid(root, new Vector3(0f, 1.1f, 0f), new Vector3(1.3f, 2.2f, 1.3f), true);
			});
		}

		[MenuItem("Tools/Crowds/Content/Build Trailer Park Boss")]
		public static void BuildBossOnly()
		{
			bool ok = BuildBoss();
			AssetDatabase.SaveAssets();
			if (ok)
				Debug.Log($"{Log} Boss built.");
		}

		private static Material BossMaterial()
		{
			const string path = BossModelFolder + "/BigBobZombieMaterial.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Model/Fatman Zombie 1/FatmanZombieMaterial.mat"));
				AssetDatabase.CreateAsset(m, path);
			}
			var color = AssetDatabase.LoadAssetAtPath<Texture2D>(BossModelFolder + "/BigBobZombie_BaseColor.jpg");
			m.SetTexture("_BaseMap", color);
			m.SetTexture("_MainTex", color);
			m.SetColor("_BaseColor", Color.white);
			m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BossModelFolder + "/BigBobZombie_Normal.png"));
			EditorUtility.SetDirty(m);
			return m;
		}

		// Puts Bob's model in place of the fatman's, at the same height (collider, hit radius and reach stay valid).
		private static void SwapBossModel(GameObject root, RuntimeAnimatorController controller)
		{
			float Height(GameObject g)
			{
				var bounds = g.GetComponentInChildren<SkinnedMeshRenderer>(true).bounds;
				return bounds.size.y;
			}
			var old = root.GetComponentInChildren<SimpleAnimator>(true).gameObject;
			var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BossModelPath), root.transform);
			visual.name = "BigBobZombie";
			visual.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
			visual.transform.localPosition = Vector3.zero;
			visual.transform.localRotation = Quaternion.identity;
			visual.transform.localScale = Vector3.one * (Height(old) / Height(visual));
			Object.DestroyImmediate(old);

			var animator = visual.TryGetComponent<Animator>(out var a) ? a : visual.AddComponent<Animator>();
			animator.runtimeAnimatorController = controller;
			animator.applyRootMotion = false;
			animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
			var simple = visual.AddComponent<SimpleAnimator>();
			SetField(simple, "_animator", animator);
			SetField(root.GetComponent<Mob>(), "_animator", simple);
			Debug.Log($"{Log} Boss model: scale {visual.transform.localScale.x:0.###}.");
		}

		// FatmanStrong + Boss (name, zone) + BossCharge with its ground strip; its own config in the MobConfigHolder.
		private static bool BuildBoss()
		{
			var source = AssetDatabase.LoadAssetAtPath<MeleeMobConfig>("Assets/_Data/Mobs/FatmanStrong.asset");
			var strip = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Prefabs/Props/Meshes/TentacleTelegraph_Strip.asset");
			var stripMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Fx/TentacleTelegraph.mat");
			if (source == null || strip == null || stripMaterial == null)
			{
				Debug.LogError($"{Log} FatmanStrong.asset or the telegraph strip is missing (run Content ▸ Build Tick Nest).");
				return false;
			}

			if (AssetDatabase.LoadAssetAtPath<GameObject>(BossModelPath) == null)
			{
				Debug.LogError($"{Log} {BossModelPath} is missing.");
				return false;
			}
			Crowds.EditorTools.MobModelPipeline.SetupModel(BossModelPath, BossMaterial());

			var fall = MobClipRetargeter.Retarget("Assets/Model/WorkerZombie/ToxicZombie.fbx",
				"Assets/Model/WorkerZombie/ToxicZombie@Zombie Dying.fbx", BossModelPath, BossFallPath);
			if (fall == null)
				return false;
			// The fatman's controller + the fall; copied anew each time so that it follows the original (the guid stays).
			System.IO.File.Copy(FatmanControllerPath, BossControllerPath, true);
			AssetDatabase.ImportAsset(BossControllerPath, ImportAssetOptions.ForceUpdate);
			var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(BossControllerPath);
			foreach (var s in controller.layers[0].stateMachine.states)
			{
				if (s.state.motion is not AnimationClip motion)
					continue;
				var own = MobClipRetargeter.Retarget(FatmanModelPath, motion, BossModelPath, $"Assets/_Animations/Mob/FatmanBoss_{s.state.name}.anim", true);
				if (own == null)
					return false;
				s.state.motion = own;
				if (s.state.name == "victory")
					s.state.cycleOffset = 0.9f / own.length; // he stands still before he throws his arms up
				EditorUtility.SetDirty(s.state);
			}
			controller.layers[0].stateMachine.AddState("die").motion = fall;
			EditorUtility.SetDirty(controller);

			// Unpacked: a variant would keep the fatman's model loaded under the boss.
			var go = (GameObject)PrefabUtility.InstantiatePrefab(source.Prefab.gameObject);
			PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
			Mob prefab;
			try
			{
				MeshRenderer Strip(Transform parent, string name, float y)
				{
					var t = Child(parent, name);
					t.localPosition = new Vector3(0f, y, 0f);
					t.gameObject.AddComponent<MeshFilter>().sharedMesh = strip;
					var r = t.gameObject.AddComponent<MeshRenderer>();
					r.sharedMaterial = stripMaterial;
					r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
					r.receiveShadows = false;
					r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
					r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
					return r;
				}
				var telegraph = Strip(go.transform, "ChargeTelegraph", 0.06f);
				var fill = Strip(telegraph.transform, "Fill", 0.005f);
				telegraph.gameObject.SetActive(false);
				SwapBossModel(go, controller);
				var boss = go.AddComponent<Boss>();
				SetField(boss, "_displayName", "Большой Боб");
				SetField(boss, "_zoneId", LotZone);
				// Second phase: after a run that hit no obstacle he celebrates and lets out two blood blobs.
				SetField(boss, "_rageHealth", 0.5f);
				SetField(boss, "_brood", AssetDatabase.LoadAssetAtPath<MoldBlobConfig>("Assets/_Data/Mobs/BloodBlob.asset"));
				SetField(boss, "_broodAfterCharge", true);
				SetField(boss, "_broodBurst", 2);
				SetField(boss, "_broodMaxAlive", 8); // with the pieces they split into
				SetField(boss, "_broodRadius", 2f);
				var charge = go.AddComponent<BossCharge>();
				SetField(charge, "_attackSounds", CombatSoundSetup.BossClips("boss_attack_"));
				SetField(charge, "_vehicleHitSounds", CombatSoundSetup.BossClips("metal_hit"));
				SetField(charge, "_telegraph", telegraph.transform);
				SetField(charge, "_telegraphRenderer", telegraph);
				SetField(charge, "_telegraphFill", fill.transform);
				SetField(charge, "_telegraphFillRenderer", fill);
				StepTrackBaker.Bake(go, go.GetComponentInChildren<SimpleAnimator>(true).GetComponent<Animator>(), controller);
				var saved = PrefabUtility.SaveAsPrefabAsset(go, BossPrefabPath, out bool ok);
				if (!ok)
					return false;
				prefab = saved.GetComponent<Mob>();
			}
			finally
			{
				Object.DestroyImmediate(go);
			}

			if (AssetDatabase.LoadAssetAtPath<MeleeMobConfig>(BossConfigPath) == null)
				AssetDatabase.CopyAsset("Assets/_Data/Mobs/FatmanStrong.asset", BossConfigPath);
			var config = AssetDatabase.LoadAssetAtPath<MeleeMobConfig>(BossConfigPath);
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = BossId;
			so.FindProperty("_health").floatValue = 5000f; // ~16 s of nonstop SMG fire, several charges in practice
			so.FindProperty("_speed").floatValue = 3.1f;
			so.FindProperty("_scale").floatValue = 1.2f;
			so.FindProperty("_tint").colorValue = Color.white;
			so.FindProperty("_prefab").objectReferenceValue = prefab;
			so.FindProperty("_possibleLoots").arraySize = 0;
			// One boss: the skinned model, not the instanced crowd. His cap is part of the model.
			so.FindProperty("_crowdLibrary").objectReferenceValue = null;
			so.FindProperty("_headwear").objectReferenceValue = null;
			var steps = CombatSoundSetup.BossClips("boss_step_");
			var heavySteps = so.FindProperty("_heavySteps");
			heavySteps.arraySize = steps.Length;
			for (int i = 0; i < steps.Length; i++)
				heavySteps.GetArrayElementAtIndex(i).objectReferenceValue = steps[i];
			so.FindProperty("_heavyStride").floatValue = 1.5f;
			// The level isn't won until he has fallen (+ a moment to look at it); the body stays.
			so.FindProperty("_deathAnimationTime").floatValue = fall.length + 0.8f;
			so.FindProperty("_keepBody").boolValue = true;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);

			var holder = new SerializedObject(AssetDatabase.LoadAssetAtPath<MobConfigHolder>(MobHolderPath));
			var list = holder.FindProperty("_mobConfigs");
			for (int i = 0; i < list.arraySize; i++)
				if (list.GetArrayElementAtIndex(i).objectReferenceValue == config)
					return true;
			list.arraySize++;
			list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = config;
			holder.ApplyModifiedPropertiesWithoutUndo();
			return true;
		}

		// ================================================================== materials

		private static Material Textured(string name, string texture, Color average, float smoothness, float metres)
		{
			var m = Mat(name, average, 0f, smoothness);
			LevelSurfaces.Tex(m, texture, average, metres);
			return m;
		}

		private static void CreateMaterialsPark()
		{
			_grass = Textured("Trailer_Grass", LevelTextures.Grass, new Color(0.3f, 0.43f, 0.19f), 0.05f, 3f);
			_grassFar = Textured("Trailer_GrassFar", LevelTextures.Grass, new Color(0.24f, 0.35f, 0.16f), 0.05f, 4f);
			_grassDark = Textured("Trailer_GrassDark", LevelTextures.Grass, new Color(0.245f, 0.37f, 0.16f), 0.05f, 2.2f);
			_tuft = Mat("Trailer_Tuft", new Color(0.36f, 0.5f, 0.2f), 0f, 0.05f);
			_soil = Textured("Trailer_Soil", LevelTextures.Concrete, new Color(0.42f, 0.34f, 0.25f), 0.05f, 2f);
			_gravel = Textured("Trailer_Gravel", LevelTextures.Asphalt, new Color(0.53f, 0.48f, 0.4f), 0.05f, 1.4f);
			_asphalt = Textured("Trailer_Asphalt", LevelTextures.Asphalt, new Color(0.23f, 0.23f, 0.24f), 0.12f, 3f);
			_white = Mat("Trailer_White", new Color(0.88f, 0.88f, 0.85f), 0f, 0.3f);
			_red = Mat("Trailer_Red", new Color(0.75f, 0.1f, 0.08f), 0f, 0.35f);
			_post = Mat("Trailer_Post", new Color(0.55f, 0.57f, 0.58f), 0.5f, 0.45f);
			_wood = Mat("Trailer_Wood", new Color(0.3f, 0.19f, 0.11f), 0f, 0.1f);
			_cloth = Mat("Trailer_Cloth", new Color(0.16f, 0.34f, 0.5f), 0f, 0.1f);
			_grey = Mat("Trailer_Grey", new Color(0.32f, 0.33f, 0.35f), 0.2f, 0.35f);
		}
	}
}
