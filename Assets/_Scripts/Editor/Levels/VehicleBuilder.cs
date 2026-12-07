using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Street vehicles — Tools ▸ Crowds ▸ Build Street Vehicles (Infinite Scroll) / Build Street Vehicle Models Only.
	/// Primitive-style low-poly models after the 3D references in ArtSource/3dREFS (no brands, no lettering):
	///   Pickup_Teal / Pickup_Red              — '80s square-body pickup (ref Pickup2, C10): long flat hood, quad stacked
	///                                           headlights, flat-topped arches, two-tone band between the body lines;
	///   PickupOld_Teal / PickupOld_Rust       — late-'60s pickup (ref Pickup1, F100): round headlights in a full-width
	///                                           grille, side crease, rounder cab with a white/primer roof, wood bed,
	///                                           whitewalls + dog-dish caps, patina patches;
	///   Sedan_Red / Sedan_Silver / Sedan_Navy — compact '00s sedan (ref sedan): wedge body, arched roof with a sunroof,
	///                                           wrap-around lights, trunk spoiler;
	///   Truck_Mail                            — postal delivery van (ref MailTruck, LLV): tall box, sloped windshield,
	///                                           short nose module, red + blue side stripes (no eagle/lettering);
	///   Truck_IceCream                        — step van with the serving window, awning and the giant cone;
	///   Humvee_Olive                          — military light utility truck (ref Humvee): wide flat hood with slots,
	///                                           split upright windshield, slant-back hardtop; all olive except glass,
	///                                           lights, tyres and black hardware. Not placed — for other locations.
	/// Every model is ONE mesh with ONE material: faces sample slots of a small palette texture (VehicleMeshKit), colour
	/// variants are other palette materials on the same mesh — one draw call per vehicle. The palette material of
	/// Truck_Hazmat (yellow/black/orange mail van, SuburbLevelsBuilder) is made here too, and the hazmat variant is
	/// re-derived at the end of every build.
	/// Vehicles are solid scenery: a carving NavMeshObstacle (neither the player nor mobs pass — both walk the navmesh),
	/// a BulletBlocker (bullets stop with sparks) and no Breakable (can't be destroyed). The visual is ignored by the
	/// navmesh bake. Level_01: each FloorSector gets a "Vehicles" child (rides along when the sector recycles); the
	/// untextured ProBuilder walls (Wall1, Wall1 (1)) are removed. Safe to re-run. See Docs/VehiclesFeature.md.
	/// Model local frame: front faces +Z, ground at y = 0, width along X.
	/// </summary>
	public static class VehicleBuilder
	{
		private const string PrefabFolder = "Assets/_Prefabs/Vehicles";
		private const string MeshFolder = PrefabFolder + "/Meshes";
		private const string MatFolder = "Assets/_Materials/Vehicles";
		private const string PaletteFolder = MatFolder + "/Palettes";
		private const string Level01Path = "Assets/_Prefabs/Levels/Level_01.prefab";
		private const string Log = "[VehicleBuilder]";

		/// <summary>Palette material of the hazmat mail van (Truck_Hazmat, built by SuburbLevelsBuilder).</summary>
		internal const string HazmatMaterialPath = MatFolder + "/Veh_Truck_Hazmat.mat";

		// Suburb cross-section (sector local, see SuburbBuilder / Docs/SuburbFeature.md).
		private const float Top = -0.5f;            // slab top
		private const float RoadH = 0.006f;         // asphalt above the slab
		private const float DriveH = 0.032f;        // driveway above the slab
		private const float CurbParkX = -9.95f;     // kerbside parking lane on the houses' side (road starts at x = -11)
		private const float DrivewayParkX = -23.4f; // on the ranch driveway, nose toward the garage
		private const float RanchGarageX = -6.9f;   // House_Ranch local X of the garage door centre (SuburbBuilder.BuildRanch)
		private const float ClearanceWarn = 2f;     // warn when a spawn/loot point is this close to a vehicle footprint

		// Pickups keep the nose where the old short-hood model had it (driveway spots park nose to the garage).
		private const float PickupFrontZ = 1.66f;

		private static readonly HashSet<string> BuiltMaterials = new();

		/// <summary>Where a vehicle goes: sector index (sorted by Z), prefab, spot, sector-local X/Z, yaw.</summary>
		private readonly struct Placement
		{
			public readonly int Sector;
			public readonly string Prefab;
			public readonly bool Driveway; // true → X/Z taken from the ranch garage of this sector
			public readonly float X, Z, Yaw;

			public Placement(int sector, string prefab, float x, float z, float yaw, bool driveway = false)
			{
				Sector = sector; Prefab = prefab; X = x; Z = z; Yaw = yaw; Driveway = driveway;
			}
		}

		// 3 vans on the road, 4 cars parked by the houses (2 on ranch driveways, 2 at the kerb). Points chosen clear of
		// the sectors' spawn/loot/breakable points (the builder re-checks and warns).
		private static readonly Placement[] Placements =
		{
			// Sector 0 (z −50, Row_A).
			new(0, "Truck_Mail", -7.3f, 12f, 184f),
			new(0, "Pickup_Teal", 0, 0, -90f, driveway: true),
			// Sector 1 (z 0, Row_B, player start) — the ice-cream van stands where the bare wall was.
			new(1, "Truck_IceCream", -0.6f, -17f, 4f),
			new(1, "Sedan_Red", CurbParkX, -20.5f, 180f),
			// Sector 2 (z +50, Row_C).
			new(2, "Truck_Mail", -0.7f, -12f, -5f),
			new(2, "Sedan_Silver", 0, 0, -90f, driveway: true),
			new(2, "PickupOld_Teal", CurbParkX, -2f, 180f),
		};

		private class VehicleInfo
		{
			public GameObject Prefab;
			public Bounds Footprint; // local, body only
		}

		/// <summary>Rebuilds only the vehicle prefabs (meshes, obstacles); placements in the levels are kept.</summary>
		[MenuItem("Tools/Crowds/Build Street Vehicle Models Only")]
		public static void BuildModelsOnly() => Build(placeInLevel: false);

		[MenuItem("Tools/Crowds/Build Street Vehicles (Infinite Scroll)")]
		public static void Build() => Build(placeInLevel: true);

		private static void Build(bool placeInLevel)
		{
			EnsureFolder(PrefabFolder);
			EnsureFolder(MeshFolder);
			EnsureFolder(MatFolder);
			EnsureFolder(PaletteFolder);
			BuiltMaterials.Clear();
			VehicleMesh.ResetDetails();

			var vehicles = new Dictionary<string, VehicleInfo>();
			BuildSquarePickup(vehicles);
			BuildOldPickup(vehicles);
			BuildSedan(vehicles);
			BuildMailVan(vehicles);
			BuildIceCreamVan(vehicles);
			BuildHumvee(vehicles);

			if (placeInLevel)
				ApplyToLevel(vehicles);
			AssetDatabase.SaveAssets();
			SuburbLevelsBuilder.BuildHazmatTruck();
			DeleteObsoleteMaterials();
			AssetDatabase.SaveAssets();
			AssetDatabase.Refresh();
			Debug.Log(placeInLevel ? $"{Log} Vehicles built and placed in {Level01Path}." : $"{Log} Vehicle models rebuilt.");
		}

		// ================================================================== level

		private static void ApplyToLevel(Dictionary<string, VehicleInfo> vehicles)
		{
			var root = PrefabUtility.LoadPrefabContents(Level01Path);
			try
			{
				var sectors = new List<FloorSector>(root.GetComponentsInChildren<FloorSector>(true));
				sectors.Sort((a, b) => a.transform.position.z.CompareTo(b.transform.position.z));
				if (sectors.Count == 0)
				{
					Debug.LogError($"{Log} No FloorSector in {Level01Path}.");
					return;
				}

				RemoveBareWalls(root.transform);

				var parents = new Transform[sectors.Count];
				for (int i = 0; i < sectors.Count; i++)
				{
					var sector = sectors[i].transform;
					var old = sector.Find("Vehicles");
					if (old != null)
						Object.DestroyImmediate(old.gameObject);
					parents[i] = new GameObject("Vehicles").transform;
					parents[i].SetParent(sector, false);
				}

				var points = CollectKeepClearPoints(root.transform);
				int placed = 0;
				foreach (var p in Placements)
				{
					if (p.Sector >= sectors.Count || !vehicles.TryGetValue(p.Prefab, out var info))
					{
						Debug.LogWarning($"{Log} Skipped {p.Prefab} (sector {p.Sector}).");
						continue;
					}
					var sector = sectors[p.Sector].transform;
					Vector3 local;
					if (p.Driveway)
					{
						if (!TryFindRanchDriveway(sector, out float garageZ))
						{
							Debug.LogWarning($"{Log} No House_Ranch in {sector.name} — {p.Prefab} not placed (run Build Suburb first).");
							continue;
						}
						local = new Vector3(DrivewayParkX, Top + DriveH, garageZ);
					}
					else
					{
						local = new Vector3(p.X, Top + RoadH, p.Z);
					}

					var go = (GameObject)PrefabUtility.InstantiatePrefab(info.Prefab, parents[p.Sector]);
					go.name = p.Prefab;
					go.transform.SetLocalPositionAndRotation(local, Quaternion.Euler(0, p.Yaw, 0));
					CheckClearance(go.transform, info.Footprint, points);
					placed++;
				}

				PrefabUtility.SaveAsPrefabAsset(root, Level01Path, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {Level01Path}");
				else
					Debug.Log($"{Log} {placed} vehicles placed over {sectors.Count} sectors.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		// The untextured ProBuilder placeholder walls of the original level.
		private static void RemoveBareWalls(Transform root)
		{
			var doomed = new List<GameObject>();
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
				if ((t.name == "Wall1" || t.name.StartsWith("Wall1 (")) && t.GetComponent<MeshCollider>() != null && t.childCount == 0)
					doomed.Add(t.gameObject);
			foreach (var go in doomed)
			{
				Debug.Log($"{Log} Removed placeholder wall '{go.name}'.");
				Object.DestroyImmediate(go);
			}
		}

		private static bool TryFindRanchDriveway(Transform sector, out float garageZ)
		{
			foreach (var t in sector.GetComponentsInChildren<Transform>(true))
			{
				// Far (house) side only: DrivewayParkX is on that side; the camera-side row lives under "Houses_East".
				if (!t.name.StartsWith("House_Ranch") || t.parent == null || t.parent.name != "Houses")
					continue;
				garageZ = sector.InverseTransformPoint(t.TransformPoint(new Vector3(RanchGarageX, 0, 0))).z;
				return true;
			}
			garageZ = 0;
			return false;
		}

		// Spawn points, loot points, breakable spawns and the pre-placed loot — vehicles must not sit on them.
		private static List<Transform> CollectKeepClearPoints(Transform root)
		{
			var list = new List<Transform>();
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
			{
				string n = t.name;
				bool point = n.Contains("SpawnPoint") || n.StartsWith("ToxicPoint") || n.StartsWith("LootPoint")
					|| n.StartsWith("BreakableSpawn") || (t.parent != null && t.parent.name == "_PreplacedLoot");
				if (point)
					list.Add(t);
			}
			return list;
		}

		private static void CheckClearance(Transform vehicle, Bounds footprint, List<Transform> points)
		{
			foreach (var p in points)
			{
				var local = vehicle.InverseTransformPoint(p.position);
				float dx = Mathf.Max(0f, Mathf.Abs(local.x - footprint.center.x) - footprint.extents.x);
				float dz = Mathf.Max(0f, Mathf.Abs(local.z - footprint.center.z) - footprint.extents.z);
				float d = Mathf.Sqrt(dx * dx + dz * dz);
				if (d < ClearanceWarn)
					Debug.LogWarning($"{Log} {vehicle.parent.parent.name}/{vehicle.name} is {d:0.0} m from '{p.name}' — move one of them.");
			}
		}

		// ================================================================== square-body pickup (ref Pickup2)

		// Dimensions measured off the reference mesh (ArtSource/3dREFS/Pickup2, sections every 5-10 cm, frame: nose
		// toward +Z, ground y 0; see the vehicle-ref skill): 4.73 × 1.52 (body) × 1.58 m, wheelbase 2.88, tyre r 0.335,
		// flat-topped arches, hood 1.07 at the cowl dropping to 0.95 at the nose, raked windshield (z 0.54 / y 1.56 →
		// z 1.05 / y 1.07), cab back at z −0.20, bed −2.28…−0.22 (flush with the cab) with its rails level with the cowl; door seams at
		// z 0.89 / −0.12 (the rear one up to the roof) and above the sill, one rounded side glass. The reference is a
		// narrow game model: everything is built at its width, then stretched across by Widen to the real ~2 m (body
		// 1.98); the mirrors are added after the stretch so they keep their size.
		private static void BuildSquarePickup(Dictionary<string, VehicleInfo> vehicles)
		{
			// Built with the front bumper at z 2.37 (as in the reference), shifted so it ends at PickupFrontZ.
			var m = new VehicleMesh();
			const float r = 0.335f, w = 0.21f, wx = 0.63f, zF = 1.63f, zR = -1.25f, hw = 0.735f, hwTop = 0.72f;
			const float belt = 1.07f, nose = 2.29f, tail = -2.28f, rail = 1.53f, hwRail = 0.615f;
			const float widen = 0.99f / hw;
			var archF = new Arch(1.61f, 0.29f, 0.42f, 3.5f);  // top 0.71
			var archR = new Arch(zR, 0.225f, 0.45f, 3.5f);    // top 0.675
			Wheels(m, r, w, wx, zF, zR, Sw.Rim, 0.2f, Sw.Chrome, 0.09f);
			Chassis(m, 0.6f, 0.3f, 0.38f, -1.95f, 2.05f); // kept above the sills' bottom: the reference is open underneath
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.3f, 0.72f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.3f, 0.69f);

			// Front clip + cab: flat sides, the body line (the widest point, ~0.76) as the band between the two extra
			// edges — in the second colour (same teal on Pickup_Teal like the reference, white on Pickup_Red).
			// Edges: 0 bottom, 1-2 below the band, 3 band, 4-5 above, 6 top (hood).
			m.Body(new[]
				{
					new BodyKey(-0.20f, 0.29f, belt, hw, hwTop, 0.05f, 0.04f),
					new BodyKey(1.05f, 0.29f, belt, hw, hwTop, 0.05f, 0.04f),
					new BodyKey(2.20f, 0.36f, 0.965f, hw, hwTop, 0.05f, 0.04f),
					new BodyKey(nose, 0.37f, 0.95f, 0.715f, 0.70f, 0.05f, 0.04f),
				}, new[] { archF },
				(edge, _) => edge == 0 ? Sw.Under : edge == 3 ? Sw.Paint2 : Sw.Paint, Sw.Paint, Sw.Paint, 0.78f, 0.86f);
			BodyLine(m, 0.82f, -0.18f, nose - 0.04f, archF);
			foreach (float s in new[] { -1f, 1f }) // hood seams, following the hood slope
				m.Box(Sw.Black, new Vector3(s * 0.66f, 1.03f, 1.66f), new Vector3(0.012f, 0.006f, 1.2f), Quaternion.Euler(5.3f, 0, 0));

			// Cab greenhouse: raked windshield, flat roof with rounded edges. Rings: back wall, rear pillar, door,
			// A pillar, windshield down to the cowl. The side glass is a separate panel (SideGlass) like the reference.
			var cab = Ring3(belt, 0.715f, rail, hwRail, 1.58f, 0.53f);
			m.Loft(new[]
			{
				new Ring(-0.20f, cab), new Ring(-0.07f, cab), new Ring(0.46f, cab), new Ring(0.54f, cab),
				new Ring(1.05f, Ring3(belt, 0.715f, belt + 0.001f, 0.71f, belt + 0.002f, 0.70f)),
			}, (seg, edge) => edge == 0 ? null : seg switch
			{
				3 => edge == 3 ? Sw.Glass : Sw.Paint, // windshield
				_ => Sw.Paint,
			}, Sw.Paint, null);
			m.Box(Sw.Glass, new Vector3(0, 1.36f, -0.206f), new Vector3(1.0f, 0.3f, 0.012f)); // rear window
			m.BoxPair(Sw.Paint, new Vector3(0.61f, 1.56f, 0.12f), new Vector3(0.025f, 0.025f, 0.66f)); // drip rails
			m.Box(Sw.Paint, new Vector3(0, 1.585f, 0.47f), new Vector3(1.08f, 0.02f, 0.07f));          // roof visor lip
			m.ArchLip(Sw.Paint, archF, 0.29f, hw - 0.005f, 0.025f, 0.045f);                             // arch flare lips
			m.ArchLip(Sw.Paint, archR, 0.38f, hw - 0.005f, 0.025f, 0.045f);
			// One side glass with rounded rear corners: straight rear edge at z −0.03, top under the drip rail, front
			// edge slanting less than the A pillar, so a paint sail is left at its foot (the mirror sits there).
			SideGlass(m, belt, 0.715f, rail, hwRail, new Vector2[]
			{
				new(-0.03f, 1.10f), new(-0.03f, 1.465f), new(-0.015f, 1.49f), new(0.01f, 1.50f), new(0.49f, 1.50f),
				new(0.51f, 1.49f), new(0.82f, 1.115f), new(0.80f, 1.10f),
			});
			// Door: front seam at z 0.89, rear seam at z −0.12 running up the cab side to the roof, bottom seam above
			// the sill; the handle sits under the rear corner of the glass. Seams stand proud of the body line strip.
			const float seamX = hw + 0.013f, doorBottom = 0.37f, doorFront = 0.89f, doorRear = -0.12f;
			m.BoxPair(Sw.Black, new Vector3(seamX, (doorBottom + belt) * 0.5f, doorFront), new Vector3(0.02f, belt - doorBottom, 0.012f));
			m.BoxPair(Sw.Black, new Vector3(seamX, (doorBottom + belt) * 0.5f, doorRear), new Vector3(0.02f, belt - doorBottom, 0.012f));
			m.BoxPair(Sw.Black, new Vector3(seamX, doorBottom, (doorFront + doorRear) * 0.5f), new Vector3(0.02f, 0.012f, doorFront - doorRear));
			float tumble = Mathf.Atan2(0.715f - hwRail, rail - belt) * Mathf.Rad2Deg;
			m.BoxPair(Sw.Black, new Vector3((0.715f + hwRail) * 0.5f + 0.004f, (belt + rail) * 0.5f, doorRear),
				new Vector3(0.012f, (rail - belt) / Mathf.Cos(tumble * Mathf.Deg2Rad), 0.012f), Quaternion.Euler(0, 0, tumble));
			m.BoxPair(Sw.Chrome, new Vector3(hw + 0.008f, 1.03f, -0.015f), new Vector3(0.016f, 0.03f, 0.17f)); // door handle

			// Bed: outer shell (open top) with the rear arch, liner floor, inner walls, wheel humps, rails level with
			// the cowl.
			m.Body(new[]
				{
					new BodyKey(tail, 0.41f, belt, hw, hwTop + 0.01f, 0.05f, 0.03f),
					new BodyKey(-0.22f, 0.29f, belt, hw, hwTop + 0.01f, 0.05f, 0.03f), // flush with the cab like the reference
				}, new[] { archR },
				(edge, _) => edge == 0 ? Sw.Under : edge == 6 ? null : edge == 3 ? Sw.Paint2 : Sw.Paint, Sw.Paint, Sw.Paint,
				0.78f, 0.86f);
			BodyLine(m, 0.82f, tail + 0.03f, -0.24f, archR);
			BedInside(m, tail, -0.22f, 0.665f, 0.5f, belt, Sw.Bed, archR);

			// Front: chrome-framed grille with quad stacked headlights (atlas item drawn 1.86 × 0.40: 1.40 here, 1.89
			// after the stretch), chrome bumper wrapping the corners, amber park lamps; open underneath like the reference.
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.70f, 0.56f, nose - 0.02f), new Vector3(0.70f, 0.93f, nose + 0.01f));
			m.Decal("front_c10", new Vector3(0, 0.745f, nose + 0.013f), new Vector2(1.40f, 0.37f), Vector3.forward);
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.78f, 0.36f, 2.15f), new Vector3(0.78f, 0.52f, 2.37f));
			m.DecalPair("amber_rect", new Vector3(0.50f, 0.44f, 2.373f), new Vector2(0.15f, 0.06f), Vector3.forward);
			m.DecalPair("marker_amber", new Vector3(hw + 0.003f, 0.86f, 2.13f), new Vector2(0.11f, 0.045f), Vector3.right); // side markers
			m.DecalPair("marker_red", new Vector3(hw + 0.003f, 0.88f, -2.14f), new Vector2(0.11f, 0.045f), Vector3.right);

			// Rear: vertical taillights in the bed corners, tailgate seams + handle, chrome bumper, plate.
			m.DecalPair("tail_c10", new Vector3(0.65f, 0.84f, tail - 0.004f), new Vector2(0.12f, 0.36f), Vector3.back);
			m.Box(Sw.Black, new Vector3(0, 1.04f, tail - 0.005f), new Vector3(1.16f, 0.012f, 0.008f));
			m.Box(Sw.Black, new Vector3(0, 0.6f, tail - 0.005f), new Vector3(1.16f, 0.012f, 0.008f));
			m.Box(Sw.Chrome, new Vector3(0, 0.98f, tail - 0.01f), new Vector3(0.2f, 0.045f, 0.015f));
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.72f, 0.40f, -2.37f), new Vector3(0.72f, 0.56f, tail + 0.03f));
			m.Decal("plate_a", new Vector3(0, 0.48f, -2.373f), new Vector2(0.26f, 0.13f), Vector3.back);

			// Back to the real width, then the small door mirrors on one short arm, low on the sail like the reference
			// (added after the stretch so they keep their size).
			m.ScaleX(widen);
			m.BoxPair(Sw.Chrome, new Vector3(0.71f * widen + 0.06f, 1.06f, 0.76f), new Vector3(0.12f, 0.025f, 0.025f));
			m.BoxPair(Sw.Black, new Vector3(0.71f * widen + 0.15f, 1.06f, 0.75f), new Vector3(0.1f, 0.12f, 0.06f));

			float shift = PickupFrontZ - 2.37f;
			m.Translate(new Vector3(0, 0, shift));
			var mesh = SaveMesh(m, "Pickup");
			var footprint = new Bounds(new Vector3(0, 0.8f, shift), new Vector3(0.78f * widen * 2f, 1.6f, 4.74f));
			vehicles["Pickup_Teal"] = SaveVehicle("Pickup_Teal", mesh, Variant("Pickup_Teal", new()
			{
				[Sw.Paint] = new(0.36f, 0.56f, 0.62f, 0.2f, 0.55f),
				[Sw.Paint2] = new(0.36f, 0.56f, 0.62f, 0.2f, 0.55f), // monotone, like the reference
			}), footprint);
			vehicles["Pickup_Red"] = SaveVehicle("Pickup_Red", mesh, Variant("Pickup_Red", new()
			{
				[Sw.Paint] = new(0.58f, 0.08f, 0.07f, 0.25f, 0.55f),
				[Sw.Paint2] = new(0.88f, 0.87f, 0.83f, 0.1f, 0.5f),
			}), footprint);
		}

		/// <summary>
		/// Flat glass panel on the cab side (both sides), just proud of it: <paramref name="zy"/> is its convex outline
		/// (z, y); the side leans in from (hwBelt, belt) to (hwRail, rail).
		/// </summary>
		private static void SideGlass(VehicleMesh m, float belt, float hwBelt, float rail, float hwRail, Vector2[] zy)
		{
			const float proud = 0.006f;
			float X(float y) => Mathf.Lerp(hwBelt, hwRail, Mathf.InverseLerp(belt, rail, y)) + proud;
			var c = Vector2.zero;
			foreach (var p in zy) c += p;
			c /= zy.Length;
			foreach (float side in new[] { -1f, 1f })
			{
				var out_ = new Vector3(side, 0, 0);
				var cc = new Vector3(side * X(c.y), c.y, c.x);
				for (int i = 0; i < zy.Length; i++)
				{
					var a = zy[i];
					var b = zy[(i + 1) % zy.Length];
					m.Tri(Sw.Glass, cc, new Vector3(side * X(a.y), a.y, a.x), new Vector3(side * X(b.y), b.y, b.x), out_);
				}
			}
		}

		/// <summary>Square-body crease: a thin proud strip along the side at height y, broken over the wheel arch.</summary>
		private static void BodyLine(VehicleMesh m, float y, float z0, float z1, Arch arch)
		{
			const float half = 0.012f, proud = 0.02f;
			float x = 0.735f + proud * 0.5f;
			float a0 = arch.Z - arch.Radius, a1 = arch.Z + arch.Radius;
			bool cut = arch.Y + arch.Radius > y - half; // the arch reaches the line
			foreach (var (s, e) in cut ? new[] { (z0, Mathf.Min(z1, a0)), (Mathf.Max(z0, a1), z1) } : new[] { (z0, z1) })
				if (e - s > 0.02f)
					m.BoxPair(Sw.Paint, new Vector3(x, y, (s + e) * 0.5f), new Vector3(proud, half * 2f, e - s));
		}

		// ================================================================== late-'60s pickup (ref Pickup1)

		private static void BuildOldPickup(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.35f, w = 0.22f, wx = 0.79f, zF = 1.52f, zR = -1.4f, hw = 0.98f;
			var archF = new Arch(zF, r, 0.45f, 2.3f);
			var archR = new Arch(zR, r, 0.45f, 2.3f);
			Wheels(m, r, w, wx, zF, zR, Sw.RimWhite, 0.2f, Sw.Chrome, 0.15f, whitewall: 0.27f);
			Chassis(m, 0.82f, 0.22f, 0.46f, -2.1f, 2.15f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.15f, 0.8f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.15f, 0.74f);

			// Front clip + cab: rounded shoulders. Edges: 0 bottom, 1-3 sides, 4 top.
			m.Body(new[]
				{
					new BodyKey(-0.48f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.07f),
					new BodyKey(0.98f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.07f),
					new BodyKey(1.12f, 0.45f, 1.16f, hw, 0.94f, 0.06f, 0.13f),
					new BodyKey(2.1f, 0.45f, 1.12f, hw, 0.93f, 0.06f, 0.14f),
					new BodyKey(2.25f, 0.5f, 1.06f, 0.95f, 0.88f, 0.06f, 0.12f),
				}, new[] { archF }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint);
			// The side crease running nose to tail.
			m.BoxPair(Sw.Paint, new Vector3(0.985f, 0.835f, 0.87f), new Vector3(0.03f, 0.06f, 2.7f));
			m.BoxPair(Sw.Paint, new Vector3(0.985f, 0.835f, -1.39f), new Vector3(0.03f, 0.06f, 1.66f));
			foreach (float s in new[] { -1f, 1f })
				m.Box(Sw.Black, new Vector3(s * 0.88f, 1.143f, 1.57f), new Vector3(0.012f, 0.006f, 1.14f), Quaternion.Euler(2f, 0, 0));

			// Cab: steep small windshield, narrow rounded roof in the second colour.
			// Ring edges: 1 side glass, 2-4 rounded roof edge, 5 roof.
			var cab = new[]
			{
				new Vector2(0.93f, 1.16f), new Vector2(0.86f, 1.6f), new Vector2(0.835f, 1.69f), new Vector2(0.78f, 1.75f),
				new Vector2(0.68f, 1.785f),
			};
			var cabBase = new[]
			{
				new Vector2(0.93f, 1.16f), new Vector2(0.927f, 1.1605f), new Vector2(0.924f, 1.161f), new Vector2(0.92f, 1.1615f),
				new Vector2(0.9f, 1.162f),
			};
			m.Loft(new[]
			{
				new Ring(-0.48f, cab), new Ring(-0.3f, cab), new Ring(0.64f, cab), new Ring(0.7f, cab), new Ring(0.98f, cabBase),
			}, (seg, edge) =>
			{
				if (edge == 0) return null;
				if (seg == 3) return edge == 5 ? Sw.Glass : edge >= 3 ? Sw.Paint2 : Sw.Paint;
				if (edge >= 3) return Sw.Paint2;
				return seg == 1 && edge == 1 ? Sw.Glass : Sw.Paint;
			}, Sw.Paint, null);
			m.Box(Sw.Glass, new Vector3(0, 1.46f, -0.486f), new Vector3(0.9f, 0.26f, 0.012f));
			m.BoxPair(Sw.Chrome, new Vector3(0.9f, 1.4f, 0.45f), new Vector3(0.02f, 0.46f, 0.025f), Quaternion.Euler(0, 0, 8.7f));
			m.BoxPair(Sw.Black, new Vector3(0.983f, 0.8f, 0.95f), new Vector3(0.012f, 0.7f, 0.02f));
			m.BoxPair(Sw.Black, new Vector3(0.983f, 0.8f, -0.4f), new Vector3(0.012f, 0.7f, 0.02f));
			m.BoxPair(Sw.Chrome, new Vector3(0.986f, 1.04f, -0.25f), new Vector3(0.02f, 0.035f, 0.1f));
			m.BoxPair(Sw.Chrome, new Vector3(1.02f, 1.4f, 0.7f), new Vector3(0.14f, 0.025f, 0.025f));
			m.BoxPair(Sw.Chrome, new Vector3(1.1f, 1.47f, 0.7f), new Vector3(0.03f, 0.16f, 0.2f));

			// Bed: shell (open top), wood plank floor with steel strips.
			m.Body(new[]
				{
					new BodyKey(-2.22f, 0.48f, 1.16f, hw, 0.975f, 0.06f, 0.03f),
					new BodyKey(-0.56f, 0.46f, 1.16f, hw, 0.975f, 0.06f, 0.03f),
				}, new[] { archR }, (edge, _) => edge == 0 ? Sw.Under : edge == 4 ? null : Sw.Paint, Sw.Paint, Sw.Paint);
			BedInside(m, -2.22f, -0.56f, 0.91f, 0.74f, 1.16f, Sw.Wood, archR);
			for (int i = -3; i <= 3; i++)
				m.Box(Sw.Black, new Vector3(i * 0.24f, 0.762f, -1.39f), new Vector3(0.025f, 0.006f, 1.58f));

			// Front: full-width chrome grille frame, round headlights in bezels, bar grille, slim chrome bumper.
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.95f, 0.66f, 2.24f), new Vector3(0.95f, 1.05f, 2.27f));
			m.Decal("front_f100", new Vector3(0, 0.855f, 2.273f), new Vector2(1.9f, 0.39f), Vector3.forward);
			m.BoxMinMax(Sw.Chrome, new Vector3(-1.0f, 0.46f, 2.23f), new Vector3(1.0f, 0.62f, 2.36f));

			// Rear: vertical taillights, raised tailgate band, chrome handle + bumper bar, plate.
			m.DecalPair("tail_f100", new Vector3(0.89f, 0.92f, -2.225f), new Vector2(0.1f, 0.24f), Vector3.back);
			m.Box(Sw.Paint, new Vector3(0, 0.98f, -2.23f), new Vector3(1.66f, 0.06f, 0.02f));
			m.Box(Sw.Chrome, new Vector3(0, 1.08f, -2.228f), new Vector3(0.22f, 0.04f, 0.012f));
			m.BoxMinMax(Sw.Chrome, new Vector3(-1.0f, 0.48f, -2.34f), new Vector3(1.0f, 0.6f, -2.21f));
			m.Decal("plate_b", new Vector3(0, 0.69f, -2.225f), new Vector2(0.28f, 0.14f), Vector3.back);

			// Patina: worn patches on the hood, roof, door, fender and tailgate.
			m.Box(Sw.Paint3, new Vector3(0.35f, 1.143f, 1.6f), new Vector3(0.45f, 0.008f, 0.5f), Quaternion.Euler(2f, 0, 0));
			m.Box(Sw.Paint3, new Vector3(-0.5f, 1.13f, 1.95f), new Vector3(0.3f, 0.008f, 0.25f), Quaternion.Euler(2f, 0, 0));
			m.Box(Sw.Paint3, new Vector3(0.15f, 1.787f, 0.1f), new Vector3(0.4f, 0.008f, 0.35f));
			m.Box(Sw.Paint3, new Vector3(0.986f, 0.56f, 0.2f), new Vector3(0.012f, 0.12f, 0.5f));
			m.Box(Sw.Paint3, new Vector3(-0.986f, 0.58f, -1.95f), new Vector3(0.012f, 0.12f, 0.35f));
			m.Box(Sw.Paint3, new Vector3(0.4f, 0.7f, -2.228f), new Vector3(0.3f, 0.12f, 0.01f));

			float shift = PickupFrontZ - 2.36f;
			m.Translate(new Vector3(0, 0, shift));
			var mesh = SaveMesh(m, "PickupOld");
			var footprint = new Bounds(new Vector3(0, 0.9f, (2.36f - 2.34f) * 0.5f + shift), new Vector3(2f, 1.8f, 4.7f));
			vehicles["PickupOld_Teal"] = SaveVehicle("PickupOld_Teal", mesh, Variant("PickupOld_Teal", new()
			{
				[Sw.Paint] = new(0.4f, 0.62f, 0.56f, 0.1f, 0.3f),
				[Sw.Paint2] = new(0.88f, 0.86f, 0.78f, 0f, 0.3f),
				[Sw.Paint3] = new(0.45f, 0.24f, 0.13f, 0f, 0.1f),
			}), footprint);
			vehicles["PickupOld_Rust"] = SaveVehicle("PickupOld_Rust", mesh, Variant("PickupOld_Rust", new()
			{
				[Sw.Paint] = new(0.43f, 0.21f, 0.12f, 0.05f, 0.15f),
				[Sw.Paint2] = new(0.52f, 0.52f, 0.49f, 0f, 0.1f),
				[Sw.Paint3] = new(0.62f, 0.3f, 0.09f, 0f, 0.05f),
				[Sw.Chrome] = new(0.62f, 0.62f, 0.6f, 0.6f, 0.4f),
			}), footprint);
		}

		// ================================================================== compact sedan (ref sedan)

		// Measured off the reference photoscan (ArtSource/3dREFS/sedan, an '00s compact: ground patch cut, scaled to
		// 4.55 m — its wheelbase then comes out at 2.61 like the real car; see the vehicle-ref skill): wheels r 0.31 at
		// z +1.34 / −1.27, round arches topping at 0.67, sills at 0.20, belt rising from 1.02 at the cowl to 1.08 at
		// the C pillar, roof peak 1.50 at z −0.3, windshield (0.30, 1.45) → (1.00, 1.04), rear window down to the deck
		// at (−1.68, 1.10), short trunk deck at 1.10 with a lip spoiler, hood 1.02 dropping to 0.62 at the nose, door
		// seams at z 0.88 / −0.17 / −1.18, mirrors on the door at z 0.75, a moulding at y 0.6.
		private static void BuildSedan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.31f, w = 0.2f, wx = 0.74f, zF = 1.34f, zR = -1.27f, hw = 0.87f, hwTop = 0.8f;
			var archF = new Arch(zF, 0.30f, 0.37f, 2.2f);
			var archR = new Arch(zR, 0.30f, 0.37f, 2.2f);
			Wheels(m, r, w, wx, zF, zR, Sw.Rim, 0.19f, Sw.Black, 0.05f);
			Chassis(m, 0.78f, 0.13f, 0.21f, -1.95f, 2.0f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.15f, 0.68f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.15f, 0.68f);

			// Lower body: rounded tail and nose in plan, belt rising toward the trunk, hood sloping to a low nose.
			// Edges: 0 bottom, 1-3 sides, 4 top.
			m.Body(new[]
				{
					new BodyKey(-2.30f, 0.30f, 0.95f, 0.74f, 0.68f, 0.12f, 0.1f),
					new BodyKey(-2.20f, 0.22f, 1.08f, 0.82f, 0.76f, 0.1f, 0.08f),
					new BodyKey(-1.90f, 0.20f, 1.10f, 0.86f, hwTop, 0.1f, 0.07f),
					new BodyKey(-1.60f, 0.20f, 1.09f, hw, hwTop, 0.1f, 0.07f),
					new BodyKey(-1.20f, 0.20f, 1.08f, hw, hwTop, 0.1f, 0.07f),
					new BodyKey(1.00f, 0.20f, 1.02f, hw, hwTop, 0.1f, 0.07f),
					new BodyKey(1.50f, 0.20f, 1.01f, hw, hwTop, 0.1f, 0.07f),
					new BodyKey(1.90f, 0.20f, 0.94f, 0.85f, 0.77f, 0.1f, 0.07f),
					new BodyKey(2.10f, 0.20f, 0.85f, 0.78f, 0.70f, 0.1f, 0.07f),
					new BodyKey(2.22f, 0.21f, 0.75f, 0.68f, 0.60f, 0.1f, 0.07f),
					new BodyKey(2.29f, 0.25f, 0.62f, 0.55f, 0.48f, 0.1f, 0.07f),
				}, new[] { archF, archR }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint);

			// Greenhouse: rear window down to the deck, C pillar, rear door glass, black B pillar, front door glass,
			// windshield with the black A pillar strip (rings: deck, roof rear edge, C pillar, B pillar ×2, roof front
			// edge, cowl).
			m.Loft(new[]
			{
				new Ring(-1.68f, Ring3(1.10f, 0.80f, 1.101f, 0.79f, 1.102f, 0.77f)),
				new Ring(-0.95f, Ring3(1.075f, 0.80f, 1.40f, 0.69f, 1.46f, 0.60f)),
				new Ring(-0.88f, Ring3(1.072f, 0.80f, 1.41f, 0.69f, 1.47f, 0.60f)),
				new Ring(-0.22f, Ring3(1.055f, 0.805f, 1.44f, 0.69f, 1.505f, 0.60f)),
				new Ring(-0.12f, Ring3(1.052f, 0.805f, 1.44f, 0.69f, 1.50f, 0.60f)),
				new Ring(0.30f, Ring3(1.04f, 0.81f, 1.40f, 0.70f, 1.45f, 0.61f)),
				new Ring(1.00f, Ring3(1.02f, 0.82f, 1.021f, 0.81f, 1.022f, 0.79f)),
			}, (seg, edge) => edge == 0 ? null : seg switch
			{
				0 => edge == 3 ? Sw.Glass : Sw.Paint,                                   // rear window
				2 or 4 => edge == 1 ? Sw.Glass : Sw.Paint,                              // side glass
				3 => edge == 1 ? Sw.Black : Sw.Paint,                                   // B-pillar
				5 => edge == 3 ? Sw.Glass : edge == 2 ? Sw.Black : Sw.Glass,            // windshield + A-pillar
				_ => Sw.Paint,
			}, null, null);
			m.Box(Sw.Glass, new Vector3(0, 1.503f, -0.35f), new Vector3(0.62f, 0.012f, 0.5f)); // sunroof

			// Swept headlights on the nose corners, thin grille between them, wide lower intake; taillights wrap the
			// rear corners, plate on the trunk lid between them.
			var headSide = Quaternion.Euler(0, 52f, 0);
			var tailSide = Quaternion.Euler(0, 129f, 0);
			m.DecalPair("head_sedan", new Vector3(0.36f, 0.555f, 2.296f), new Vector2(0.3f, 0.1f), Vector3.forward);
			m.BoxPair(Sw.Plastic, new Vector3(0.68f, 0.74f, 2.15f), new Vector3(0.18f, 0.1f, 0.02f), headSide);
			m.DecalPair("head_sedan_side", new Vector3(0.68f, 0.74f, 2.15f) + headSide * Vector3.forward * 0.012f,
				new Vector2(0.18f, 0.1f), headSide * Vector3.forward);
			m.Box(Sw.Black, new Vector3(0, 0.555f, 2.285f), new Vector3(0.36f, 0.08f, 0.02f));
			m.Decal("grille_sedan", new Vector3(0, 0.555f, 2.297f), new Vector2(0.36f, 0.08f), Vector3.forward);
			m.Decal("intake_sedan", new Vector3(0, 0.36f, 2.294f), new Vector2(0.7f, 0.08f), Vector3.forward);
			m.DecalPair("tail_sedan", new Vector3(0.52f, 0.86f, -2.304f), new Vector2(0.3f, 0.11f), Vector3.back);
			m.BoxPair(Sw.Plastic, new Vector3(0.74f, 0.86f, -2.23f), new Vector3(0.16f, 0.12f, 0.02f), tailSide);
			m.DecalPair("tail_sedan_side", new Vector3(0.74f, 0.86f, -2.23f) + tailSide * Vector3.forward * 0.012f,
				new Vector2(0.16f, 0.12f), tailSide * Vector3.forward);
			m.Decal("plate_c", new Vector3(0, 0.66f, -2.304f), new Vector2(0.3f, 0.15f), Vector3.back);
			// Lip spoiler at the end of the deck.
			m.Box(Sw.Paint, new Vector3(0, 1.125f, -2.14f), new Vector3(1.2f, 0.03f, 0.16f));
			m.BoxPair(Sw.Paint, new Vector3(0.5f, 1.105f, -2.14f), new Vector3(0.05f, 0.03f, 0.05f));
			// Sides: mirrors on the door, door seams, moulding, handles.
			m.BoxPair(Sw.Paint, new Vector3(0.93f, 1.07f, 0.75f), new Vector3(0.14f, 0.1f, 0.08f));
			m.BoxPair(Sw.Black, new Vector3(0.85f, 1.04f, 0.76f), new Vector3(0.06f, 0.03f, 0.04f));
			foreach (float z in new[] { 0.88f, -0.17f, -1.18f })
				m.BoxPair(Sw.Black, new Vector3(hw + 0.002f, 0.63f, z), new Vector3(0.01f, 0.8f, 0.015f));
			m.BoxPair(Sw.Chrome, new Vector3(hw + 0.006f, 0.6f, -0.08f), new Vector3(0.012f, 0.03f, 1.9f));
			m.BoxPair(Sw.Chrome, new Vector3(hw + 0.006f, 0.94f, -0.05f), new Vector3(0.012f, 0.03f, 0.13f));
			m.BoxPair(Sw.Chrome, new Vector3(hw + 0.006f, 0.96f, -1.0f), new Vector3(0.012f, 0.03f, 0.13f));

			var mesh = SaveMesh(m, "Sedan");
			var footprint = new Bounds(new Vector3(0, 0.75f, 0), new Vector3(1.76f, 1.5f, 4.6f));
			vehicles["Sedan_Red"] = SaveVehicle("Sedan_Red", mesh,
				Variant("Sedan_Red", new() { [Sw.Paint] = new(0.55f, 0.05f, 0.09f, 0.35f, 0.65f) }), footprint);
			vehicles["Sedan_Silver"] = SaveVehicle("Sedan_Silver", mesh,
				Variant("Sedan_Silver", new() { [Sw.Paint] = new(0.66f, 0.68f, 0.7f, 0.6f, 0.55f) }), footprint);
			vehicles["Sedan_Navy"] = SaveVehicle("Sedan_Navy", mesh,
				Variant("Sedan_Navy", new() { [Sw.Paint] = new(0.1f, 0.14f, 0.27f, 0.35f, 0.6f) }), footprint);
		}

		// ================================================================== postal van (ref MailTruck)

		private static void BuildMailVan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.32f, w = 0.2f, wx = 0.76f, zF = 1.55f, zR = -1.05f, hw = 0.93f;
			var archF = new Arch(zF, r, 0.4f, 2.5f);
			var archR = new Arch(zR, r, 0.4f, 2.5f);
			Wheels(m, r, w, wx, zF, zR, Sw.Rim, 0.2f, Sw.Hub, 0.08f);
			Chassis(m, 0.8f, 0.18f, 0.42f, -2.05f, 1.55f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.12f, 0.72f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.12f, 0.72f);

			// One tall box: flat sides, sloped windshield up front. Side bands: rub strip, red stripe, blue band.
			// Edges: 0 bottom, 3 rub strip, 5 red, 7 blue, 9 roof edge, 10 top (glass over the windshield slope).
			m.Body(new[]
				{
					new BodyKey(-2.15f, 0.4f, 2.06f, hw, 0.92f, 0.03f, 0.08f),
					new BodyKey(1.08f, 0.4f, 2.06f, hw, 0.92f, 0.03f, 0.08f),
					new BodyKey(1.6f, 0.4f, 1.18f, hw, 0.92f, 0.03f, 0.08f),
				}, new[] { archF, archR }, (edge, z) =>
				{
					if (z > 1.08f && edge >= 9) return edge == 10 ? Sw.Glass : Sw.Black;
					return edge switch
					{
						0 => Sw.Under,
						3 => Sw.Black,
						5 => Sw.MailRed,
						7 => Sw.MailBlue,
						_ => Sw.White,
					};
				}, Sw.White, Sw.White, 0.62f, 0.66f, 1.12f, 1.17f, 1.21f, 1.36f);
			m.BoxMinMax(Sw.White, new Vector3(-0.95f, 2.04f, -2.18f), new Vector3(0.95f, 2.12f, 1.1f)); // roof cap
			m.Cyl(Sw.White, Sw.White, new Vector3(0, 2.14f, -0.6f), 0.12f, 0.05f, Vector3.up, 10);   // roof vent

			// Cab: door window + door seams both sides (the driver's sliding door is on the right), big mirrors.
			m.BoxPair(Sw.Glass, new Vector3(0.935f, 1.68f, 0.78f), new Vector3(0.012f, 0.5f, 0.56f));
			m.BoxPair(Sw.Black, new Vector3(0.934f, 1.2f, 0.45f), new Vector3(0.01f, 1.55f, 0.02f));
			m.BoxPair(Sw.Black, new Vector3(0.934f, 1.2f, 1.1f), new Vector3(0.01f, 1.55f, 0.02f));
			m.BoxPair(Sw.Black, new Vector3(0.936f, 1.05f, 0.55f), new Vector3(0.012f, 0.04f, 0.12f)); // handle
			m.BoxPair(Sw.Black, new Vector3(1.04f, 1.78f, 1.45f), new Vector3(0.22f, 0.025f, 0.025f));
			m.BoxPair(Sw.Black, new Vector3(1.04f, 1.42f, 1.45f), new Vector3(0.22f, 0.025f, 0.025f));
			m.BoxPair(Sw.Black, new Vector3(1.16f, 1.6f, 1.45f), new Vector3(0.05f, 0.38f, 0.2f));

			// Nose module: short hood ahead of the windshield, black grille, square headlights, heavy black bumper.
			m.Extrude(Sw.White, new[]
			{
				new Vector2(1.58f, 0.72f), new Vector2(2.02f, 0.5f), new Vector2(2.1f, 0.58f), new Vector2(2.1f, 0.98f),
				new Vector2(2.03f, 1.1f), new Vector2(1.58f, 1.16f),
			}, -0.86f, 0.86f);
			m.BoxMinMax(Sw.Black, new Vector3(-0.4f, 0.62f, 2.09f), new Vector3(0.4f, 0.94f, 2.112f));
			m.Decal("grille_llv", new Vector3(0, 0.78f, 2.115f), new Vector2(0.8f, 0.32f), Vector3.forward);
			m.BoxPair(Sw.Black, new Vector3(0.63f, 0.83f, 2.103f), new Vector3(0.3f, 0.23f, 0.012f));
			m.DecalPair("head_llv", new Vector3(0.63f, 0.83f, 2.112f), new Vector2(0.3f, 0.23f), Vector3.forward);
			m.DecalPair("amber_rect", new Vector3(0.63f, 0.66f, 2.104f), new Vector2(0.2f, 0.07f), Vector3.forward);
			m.BoxMinMax(Sw.Black, new Vector3(-0.96f, 0.3f, 2.0f), new Vector3(0.96f, 0.52f, 2.21f));

			// Rear: door frame + window, stacked round lights in the corners, black bumper, plate.
			m.Box(Sw.Black, new Vector3(0, 1.98f, -2.156f), new Vector3(1.5f, 0.02f, 0.01f));
			m.BoxPair(Sw.Black, new Vector3(0.75f, 1.2f, -2.156f), new Vector3(0.02f, 1.56f, 0.01f));
			m.Box(Sw.Glass, new Vector3(0, 1.62f, -2.158f), new Vector3(0.9f, 0.42f, 0.012f));
			m.DecalPair("tail_llv", new Vector3(0.84f, 1.24f, -2.155f), new Vector2(0.13f, 0.42f), Vector3.back);
			m.BoxMinMax(Sw.Black, new Vector3(-0.93f, 0.3f, -2.26f), new Vector3(0.93f, 0.5f, -2.12f));
			m.Decal("plate_a", new Vector3(0, 0.62f, -2.155f), new Vector2(0.3f, 0.15f), Vector3.back);

			var mesh = SaveMesh(m, "Truck_Mail");
			var footprint = new Bounds(new Vector3(0, 1.06f, -0.025f), new Vector3(1.92f, 2.12f, 4.47f));
			vehicles["Truck_Mail"] = SaveVehicle("Truck_Mail", mesh, Variant("Truck_Mail", null), footprint);
			// Hazmat repaint (Truck_Hazmat variant, SuburbLevelsBuilder): yellow body, black band, orange stripe.
			Variant("Truck_Hazmat", new()
			{
				[Sw.White] = new(0.98f, 0.78f, 0.08f, 0f, 0.35f),
				[Sw.MailBlue] = new(0.06f, 0.06f, 0.06f, 0f, 0.3f),
				[Sw.MailRed] = new(0.95f, 0.38f, 0.05f, 0f, 0.4f),
			});
		}

		// ================================================================== ice-cream step van

		private static void BuildIceCreamVan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.1f, z0 = -2.6f, z1 = 1.95f, floor = 0.6f, roof = 2.75f;
			Wheels(m, 0.42f, 0.3f, 0.98f, 1.75f, -1.45f, Sw.RimWhite, 0.25f, Sw.Black, 0.075f);
			m.Box(Sw.Black, new Vector3(0, 0.5f, -0.3f), new Vector3(1.8f, 0.2f, 4.6f)); // chassis

			// Body bands: white top fading to blue (ref truck1/2).
			void Band(Sw s, float y0, float y1) =>
				m.Box(s, new Vector3(0, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(half * 2f, y1 - y0, z1 - z0));
			Band(Sw.IceBlue, floor, 1.45f);
			Band(Sw.PaleBlue, 1.45f, 1.95f);
			Band(Sw.White, 1.95f, roof);
			m.Box(Sw.White, new Vector3(0, roof + 0.04f, (z0 + z1) * 0.5f), new Vector3(half * 2f - 0.08f, 0.08f, z1 - z0 - 0.08f));
			m.BoxPair(Sw.Amber, new Vector3(0.95f, roof - 0.05f, z1 + 0.01f), new Vector3(0.1f, 0.06f, 0.03f));
			m.BoxPair(Sw.Tail, new Vector3(0.9f, roof - 0.05f, z0 - 0.01f), new Vector3(0.1f, 0.06f, 0.03f));

			// Nose (hood over the engine) + flat two-pane windshield.
			m.Extrude(Sw.IceBlue, new[] { V(1.9f, floor), V(2.6f, floor), V(2.6f, 1.05f), V(2.25f, 1.42f), V(1.9f, 1.45f) }, -1.05f, 1.05f);
			m.BoxPair(Sw.Glass, new Vector3(0.48f, 2.15f, z1 + 0.01f), new Vector3(0.82f, 0.72f, 0.03f));
			m.Box(Sw.White, new Vector3(0, 2.15f, z1 + 0.012f), new Vector3(0.1f, 0.74f, 0.03f));
			m.BoxPair(Sw.Chrome, new Vector3(0.72f, 0.95f, 2.6f), new Vector3(0.26f, 0.26f, 0.02f));
			m.DecalPair("head_round_sq", new Vector3(0.72f, 0.95f, 2.613f), new Vector2(0.26f, 0.26f), Vector3.forward);
			m.DecalPair("marker_amber", new Vector3(1.053f, 1.0f, 2.4f), new Vector2(0.12f, 0.05f), Vector3.right);
			m.Box(Sw.Grille, new Vector3(0, 0.92f, 2.605f), new Vector3(0.8f, 0.42f, 0.02f));
			m.Decal("grille_icecream", new Vector3(0, 0.92f, 2.618f), new Vector2(0.8f, 0.42f), Vector3.forward);
			m.Box(Sw.Chrome, new Vector3(0, 0.62f, 2.68f), new Vector3(2.2f, 0.2f, 0.16f));

			// Cab sides: front side window, door with window + handle, mirror on an arm.
			float x = half + 0.006f;
			m.BoxPair(Sw.Glass, new Vector3(x, 2.12f, 1.72f), new Vector3(0.012f, 0.72f, 0.36f));
			m.BoxPair(Sw.Glass, new Vector3(x, 2.05f, 1.0f), new Vector3(0.012f, 0.6f, 0.62f));
			foreach (float dz in new[] { 0.6f, 1.45f })
				m.BoxPair(Sw.Black, new Vector3(x, 1.6f, dz), new Vector3(0.01f, 1.8f, 0.03f));
			m.BoxPair(Sw.Black, new Vector3(x, 2.5f, 1.025f), new Vector3(0.01f, 0.03f, 0.88f));
			m.BoxPair(Sw.Chrome, new Vector3(half + 0.02f, 1.55f, 0.72f), new Vector3(0.03f, 0.05f, 0.14f));
			m.BoxPair(Sw.Black, new Vector3(half + 0.15f, 2.0f, 1.9f), new Vector3(0.3f, 0.03f, 0.03f));
			m.BoxPair(Sw.Chrome, new Vector3(half + 0.29f, 1.95f, 1.9f), new Vector3(0.06f, 0.34f, 0.18f));

			// Rear: split doors with small windows, taillights, step bumper, plate.
			m.Box(Sw.Black, new Vector3(0, 1.6f, z0 - 0.006f), new Vector3(0.02f, 1.9f, 0.01f));
			m.BoxPair(Sw.Glass, new Vector3(0.45f, 2.15f, z0 - 0.01f), new Vector3(0.45f, 0.45f, 0.02f));
			m.DecalPair("tail_rect", new Vector3(0.95f, 1.0f, z0 - 0.003f), new Vector2(0.12f, 0.2f), Vector3.back);
			m.Box(Sw.Chrome, new Vector3(0, 0.55f, z0 - 0.1f), new Vector3(1.6f, 0.12f, 0.25f));
			m.Decal("plate_b", new Vector3(0, 0.78f, z0 - 0.003f), new Vector2(0.32f, 0.16f), Vector3.back);

			IceCreamDressing(m, half);

			var mesh = SaveMesh(m, "Truck_IceCream");
			vehicles["Truck_IceCream"] = SaveVehicle("Truck_IceCream", mesh, Variant("Truck_IceCream", null),
				new Bounds(new Vector3(0, 1.4f, (z0 - 0.2f + 2.7f) * 0.5f), new Vector3(half * 2f + 0.04f, 2.8f, 2.7f - z0 + 0.2f)));
		}

		// Serving window on the right (kerb) side with a pink/white awning, menu tiles, a giant cone on the roof.
		private static void IceCreamDressing(VehicleMesh m, float half)
		{
			const float wz = -1.0f, wLen = 1.5f, wy0 = 1.5f, wy1 = 2.35f;
			float x = half + 0.006f;
			m.Box(Sw.Glass, new Vector3(x, (wy0 + wy1) * 0.5f, wz), new Vector3(0.012f, wy1 - wy0, wLen));
			// Insect screen (ref truck3).
			for (int i = 1; i < 6; i++)
				m.Box(Sw.Grille, new Vector3(x + 0.004f, (wy0 + wy1) * 0.5f, wz - wLen * 0.5f + wLen * i / 6f), new Vector3(0.008f, wy1 - wy0, 0.015f));
			for (int i = 1; i < 4; i++)
				m.Box(Sw.Grille, new Vector3(x + 0.004f, wy0 + (wy1 - wy0) * i / 4f, wz), new Vector3(0.008f, 0.015f, wLen));
			m.Box(Sw.Chrome, new Vector3(half + 0.01f, wy1 + 0.03f, wz), new Vector3(0.02f, 0.06f, wLen + 0.1f));
			m.Box(Sw.Chrome, new Vector3(half + 0.1f, wy0 - 0.03f, wz), new Vector3(0.2f, 0.05f, wLen + 0.1f)); // counter
			// Awning: hinged above the window, tilted 20° down, pink/white stripes across.
			const int stripes = 5;
			float len = 0.72f, tilt = 20f * Mathf.Deg2Rad;
			var centre = new Vector3(half + len * 0.5f * Mathf.Cos(tilt), wy1 + 0.1f - len * 0.5f * Mathf.Sin(tilt), 0);
			for (int i = 0; i < stripes; i++)
			{
				float sz = (wLen + 0.2f) / stripes;
				centre.z = wz - (wLen + 0.2f) * 0.5f + sz * (i + 0.5f);
				m.Box(i % 2 == 0 ? Sw.AwningPink : Sw.White, centre, new Vector3(len, 0.035f, sz), Quaternion.Euler(0, 0, -20f));
			}
			// Menu tiles (abstract ice-cream pictures) next to the window and on the far side.
			var tiles = new[] { Sw.Strawberry, Sw.Mint, Sw.Lemon, Sw.Choco };
			foreach (float s in new[] { -1f, 1f })
			{
				float tz = s > 0 ? 0.1f : -1.0f;
				for (int i = 0; i < 4; i++)
				{
					var p = new Vector3(s * (half + 0.007f), 1.95f + (i / 2) * 0.32f, tz + (i % 2) * 0.32f - 0.16f);
					m.Box(Sw.White, p, new Vector3(0.008f, 0.29f, 0.29f));
					m.Box(tiles[i], p + new Vector3(s * 0.004f, 0.02f, 0), new Vector3(0.008f, 0.17f, 0.17f));
				}
			}
			// Giant cone on the roof: waffle cone point-down on a stand, two scoops and a cherry.
			const float cz = -0.6f, roofTop = 2.83f;
			m.Box(Sw.Chrome, new Vector3(0, roofTop + 0.05f, cz), new Vector3(0.3f, 0.1f, 0.3f));
			m.Cone(Sw.Waffle, new Vector3(0, roofTop + 0.08f, cz), 0.32f, 0.85f, 12);
			m.Sphere(Sw.Strawberry, new Vector3(0, roofTop + 1.02f, cz), 0.36f, 12, 7);
			m.Sphere(Sw.Vanilla, new Vector3(0, roofTop + 1.3f, cz), 0.26f, 10, 6);
			m.Sphere(Sw.Tail, new Vector3(0, roofTop + 1.58f, cz), 0.07f, 6, 4);
		}

		// ================================================================== military utility truck (ref Humvee)

		// Measured from ArtSource/3dREFS/Humvee_models/Humvee.obj scaled to 4.6 m (vref.py, /vehicle-ref): body half
		// width 1.1, axles +1.72 / −1.58 (wheelbase 3.3), wheel r ≈ 0.47, sills 0.42, hood 1.29 at the cowl → 1.09 at the
		// nose, near-upright windshield z 0.66…0.86, flat roof 1.77 back to z −0.74, a long slant back down to the rear
		// deck (1.29 at z −2.28).
		private static void BuildHumvee(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.47f, w = 0.32f, wx = 0.86f, zF = 1.72f, zR = -1.58f, hw = 1.08f;
			var archF = new Arch(zF, r, 0.52f, 4.5f);
			var archR = new Arch(zR, r, 0.52f, 4.5f);
			Wheels(m, r, w, wx, zF, zR, Sw.Rim, 0.27f, Sw.Black, 0.09f, seg: 12);
			Chassis(m, 0.9f, 0.4f, 0.6f, -2.1f, 2.0f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.3f, 0.98f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.3f, 0.98f);

			// Wide low body: the hood spans the full width over the wheels. Edges: 0 bottom, 1-3 sides, 4 top.
			m.Body(new[]
				{
					new BodyKey(-2.3f, 0.62f, 1.27f, 1.06f, 1.05f, 0.04f, 0.04f),
					new BodyKey(-2.22f, 0.48f, 1.29f, hw, 1.07f, 0.04f, 0.04f),
					new BodyKey(0.86f, 0.43f, 1.29f, hw, 1.07f, 0.04f, 0.04f),
					new BodyKey(2.0f, 0.55f, 1.14f, hw, 1.06f, 0.04f, 0.04f),
					new BodyKey(2.16f, 0.68f, 1.08f, 1.04f, 1.01f, 0.04f, 0.06f),
				}, new[] { archF, archR }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint);

			// Hardtop: upright split windshield, flat roof, long slant back. Edges: 1 side, 2 roof edge, 3 roof.
			var roof = Ring3(1.27f, 1.06f, 1.72f, 1.05f, 1.77f, 1.0f);
			m.Loft(new[]
			{
				new Ring(-2.26f, Ring3(1.27f, 1.06f, 1.28f, 1.05f, 1.31f, 1.0f)),
				new Ring(-0.9f, Ring3(1.27f, 1.06f, 1.67f, 1.05f, 1.72f, 1.0f)),
				new Ring(-0.74f, roof), new Ring(-0.3f, roof), new Ring(-0.18f, roof), new Ring(0.6f, roof),
				new Ring(0.66f, roof),
				new Ring(0.86f, Ring3(1.29f, 1.06f, 1.291f, 1.05f, 1.292f, 1.02f)),
			}, (seg, edge) => edge == 0 ? null : seg switch
			{
				1 or 2 or 4 => edge == 1 ? Sw.Glass : Sw.Paint, // door windows
				6 => edge == 3 ? Sw.Glass : Sw.Paint,           // windshield
				_ => Sw.Paint,
			}, Sw.Paint, null);
			m.Box(Sw.Paint, new Vector3(0, 1.53f, 0.765f), new Vector3(0.08f, 0.52f, 0.03f), Quaternion.Euler(-22.6f, 0, 0));
			m.Box(Sw.Glass, new Vector3(0, 1.485f, -1.75f), new Vector3(1.3f, 0.012f, 0.5f), Quaternion.Euler(-19.4f, 0, 0));
			// Door seams, hinges and handles.
			foreach (float z in new[] { 0.6f, -0.22f, -0.92f })
				m.BoxPair(Sw.Black, new Vector3(1.083f, 0.9f, z), new Vector3(0.008f, 0.66f, 0.015f));
			foreach (float z in new[] { 0.52f, -0.3f })
				foreach (float y in new[] { 0.92f, 1.45f })
					m.BoxPair(Sw.Black, new Vector3(1.087f, y, z), new Vector3(0.02f, 0.08f, 0.06f));
			foreach (float z in new[] { 0.24f, -0.56f })
				m.BoxPair(Sw.Black, new Vector3(1.086f, 1.12f, z), new Vector3(0.012f, 0.04f, 0.12f));
			m.BoxPair(Sw.Black, new Vector3(1.14f, 1.42f, 0.72f), new Vector3(0.12f, 0.025f, 0.025f));
			m.BoxPair(Sw.Black, new Vector3(1.2f, 1.45f, 0.72f), new Vector3(0.03f, 0.24f, 0.18f));

			// Hood: raised centre panel with a vent near the windshield.
			float HoodY(float z) => Mathf.Lerp(1.29f, 1.1f, (z - 0.86f) / 1.3f);
			var hoodTilt = Quaternion.Euler(Mathf.Atan2(0.19f, 1.3f) * Mathf.Rad2Deg, 0, 0);
			m.Box(Sw.Paint, new Vector3(0, HoodY(1.5f) + 0.02f, 1.5f), new Vector3(1.0f, 0.05f, 1.2f), hoodTilt);
			m.Box(Sw.Black, new Vector3(0, HoodY(1.12f) + 0.047f, 1.12f), new Vector3(0.7f, 0.008f, 0.28f), hoodTilt);
			m.BoxPair(Sw.Paint, new Vector3(0.82f, HoodY(1.95f) + 0.01f, 1.95f), new Vector3(0.12f, 0.03f, 0.12f), hoodTilt); // lifting eyes

			// Front: slotted grille between round headlights, turn lamps, heavy bumper with shackles.
			m.Decal("grille_humvee", new Vector3(0, 0.89f, 2.163f), new Vector2(0.62f, 0.24f), Vector3.forward);
			m.DecalPair("head_round", new Vector3(0.42f, 0.9f, 2.163f), new Vector2(0.22f, 0.22f), Vector3.forward);
			m.DecalPair("amber_rect", new Vector3(0.8f, 0.98f, 2.163f), new Vector2(0.14f, 0.07f), Vector3.forward);
			m.BoxMinMax(Sw.Black, new Vector3(-1.04f, 0.56f, 2.14f), new Vector3(1.04f, 0.72f, 2.32f));
			m.BoxPair(Sw.Paint2, new Vector3(0.55f, 0.64f, 2.34f), new Vector3(0.05f, 0.1f, 0.06f));

			// Rear: small light clusters, bumper, tow pintle; whip antenna on the rear corner.
			m.DecalPair("tail_humvee", new Vector3(0.9f, 0.94f, -2.303f), new Vector2(0.14f, 0.18f), Vector3.back);
			m.BoxMinMax(Sw.Black, new Vector3(-1.0f, 0.56f, -2.38f), new Vector3(1.0f, 0.7f, -2.28f));
			m.Box(Sw.Black, new Vector3(0, 0.6f, -2.43f), new Vector3(0.12f, 0.08f, 0.1f));
			m.Box(Sw.Black, new Vector3(-0.92f, 1.4f, -2.05f), new Vector3(0.07f, 0.07f, 0.07f));
			m.Cyl(Sw.Black, null, new Vector3(-0.92f, 1.95f, -2.05f), 0.012f, 1.1f, Vector3.up, 4);

			var mesh = SaveMesh(m, "Humvee");
			vehicles["Humvee_Olive"] = SaveVehicle("Humvee_Olive", mesh, Variant("Humvee_Olive", new()
			{
				[Sw.Paint] = new(0.3f, 0.34f, 0.2f, 0.05f, 0.25f),
				[Sw.Paint2] = new(0.24f, 0.27f, 0.16f, 0.05f, 0.2f),
				[Sw.Rim] = new(0.27f, 0.29f, 0.21f, 0.2f, 0.3f),
				[Sw.Tire] = new(0.08f, 0.08f, 0.075f, 0f, 0.05f),
			}), new Bounds(new Vector3(0, 0.89f, 0), new Vector3(2.18f, 1.78f, 4.66f)));
		}

		// ================================================================== parts

		private static Vector2 V(float z, float y) => new(z, y);

		/// <summary>Greenhouse ring: belt point, roof-edge point, roof point (right half).</summary>
		private static Vector2[] Ring3(float belt, float hwBelt, float rail, float hwRail, float roof, float hwRoof) =>
			new[] { new Vector2(hwBelt, belt), new Vector2(hwRail, rail), new Vector2(hwRoof, roof) };

		/// <summary>Four <see cref="VehicleMesh.Wheel"/>s (tyre with a shoulder, dished rim, hub cap, optional whitewall).</summary>
		private static void Wheels(VehicleMesh m, float r, float w, float x, float zF, float zR, Sw rim, float rimR, Sw hub,
			float hubR, float whitewall = 0f, int seg = 10)
		{
			foreach (float z in new[] { zF, zR })
				foreach (float side in new[] { -1f, 1f })
					m.Wheel(new Vector3(side * x, r, z), r, w, side, Sw.Tire, rim, rimR, hub, hubR, whitewall, seg);
		}

		/// <summary>Dark underbody block (no bottom face), so the gap under the body doesn't show the far side.</summary>
		private static void Chassis(VehicleMesh m, float hw, float y0, float y1, float z0, float z1) =>
			m.Box(Sw.Under, new Vector3(0, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(hw * 2f, y1 - y0, z1 - z0), null, Vector3.down);

		/// <summary>Dark wheel well behind the tyres (inboard of them), up to the arch top.</summary>
		private static void Tub(VehicleMesh m, float inner, Arch a, float y0, float y1) =>
			m.BoxMinMax(Sw.Under, new Vector3(-inner, y0, a.Z - a.Radius), new Vector3(inner, y1, a.Z + a.Radius));

		/// <summary>Pickup bed inside: floor, inner walls, front wall, tailgate inside, wheel humps, rail caps.</summary>
		private static void BedInside(VehicleMesh m, float zBack, float zFront, float inner, float floorY, float railY, Sw floor, Arch rear)
		{
			const float t = 0.04f;
			m.BoxMinMax(floor, new Vector3(-inner, floorY - 0.04f, zBack + t), new Vector3(inner, floorY, zFront - t));
			m.BoxPair(Sw.Bed, new Vector3(inner + t * 0.5f, (floorY + railY) * 0.5f, (zBack + zFront) * 0.5f),
				new Vector3(t, railY - floorY, zFront - zBack - 0.02f));
			m.BoxMinMax(Sw.Bed, new Vector3(-inner, floorY, zFront - t - 0.02f), new Vector3(inner, railY - 0.01f, zFront - 0.02f));
			m.BoxMinMax(Sw.Bed, new Vector3(-inner, floorY, zBack + 0.02f), new Vector3(inner, railY - 0.01f, zBack + 0.02f + t));
			m.BoxPair(Sw.Bed, new Vector3(inner - 0.15f, floorY + 0.11f, rear.Z), new Vector3(0.3f, 0.22f, rear.Radius * 1.9f));
			// Rail caps over the walls (also close the gap to the shell's rounded top edge).
			float outer = inner + 0.08f;
			m.BoxPair(Sw.Paint, new Vector3((inner + outer) * 0.5f - 0.01f, railY + 0.005f, (zBack + zFront) * 0.5f),
				new Vector3(outer - inner + 0.02f, 0.03f, zFront - zBack));
			m.BoxMinMax(Sw.Paint, new Vector3(-outer, railY - 0.01f, zFront - 0.09f), new Vector3(outer, railY + 0.02f, zFront));
			m.BoxMinMax(Sw.Paint, new Vector3(-outer, railY - 0.01f, zBack), new Vector3(outer, railY + 0.02f, zBack + 0.09f));
		}

		// ================================================================== mesh / prefabs

		private static Mesh SaveMesh(VehicleMesh m, string name)
		{
			var mesh = SuburbBuilder.SaveMesh(m.Build(name), $"{MeshFolder}/{name}.asset");
			Debug.Log($"{Log} {name}: {m.Triangles} triangles, 1 material.");
			return mesh;
		}

		private static Dictionary<Sw, Swatch> BasePalette() => new()
		{
			[Sw.Paint] = new(0.5f, 0.5f, 0.5f, 0.2f, 0.6f),
			[Sw.Paint2] = new(0.85f, 0.85f, 0.82f, 0.1f, 0.5f),
			[Sw.Paint3] = new(0.42f, 0.22f, 0.12f, 0f, 0.15f),
			[Sw.Glass] = new(0.07f, 0.09f, 0.12f, 0f, 0.92f),
			[Sw.Tire] = new(0.07f, 0.07f, 0.075f, 0f, 0.1f),
			[Sw.Rim] = new(0.72f, 0.74f, 0.76f, 0.6f, 0.6f),
			[Sw.Hub] = new(0.85f, 0.86f, 0.88f, 0.8f, 0.8f),
			[Sw.Chrome] = new(0.8f, 0.81f, 0.83f, 0.8f, 0.75f),
			[Sw.Black] = new(0.06f, 0.06f, 0.07f, 0f, 0.3f),
			[Sw.Plastic] = new(0.13f, 0.13f, 0.14f, 0f, 0.2f),
			[Sw.Under] = new(0.035f, 0.035f, 0.04f, 0f, 0.05f),
			[Sw.Head] = new(0.95f, 0.95f, 0.88f, 0f, 0.9f),
			[Sw.Tail] = new(0.75f, 0.06f, 0.06f, 0f, 0.7f),
			[Sw.Amber] = new(0.98f, 0.55f, 0.1f, 0f, 0.7f),
			[Sw.Plate] = new(0.92f, 0.92f, 0.88f, 0f, 0.3f),
			[Sw.Bed] = new(0.12f, 0.12f, 0.13f, 0f, 0.05f),
			[Sw.Grille] = new(0.3f, 0.31f, 0.33f, 0.4f, 0.4f),
			[Sw.White] = new(0.95f, 0.95f, 0.94f, 0f, 0.45f),
			[Sw.RimWhite] = new(0.9f, 0.9f, 0.88f, 0.1f, 0.4f),
			[Sw.IceBlue] = new(0.55f, 0.74f, 0.95f, 0f, 0.45f),
			[Sw.PaleBlue] = new(0.76f, 0.87f, 0.98f, 0f, 0.45f),
			[Sw.MailBlue] = new(0.1f, 0.2f, 0.48f, 0f, 0.45f),
			[Sw.MailRed] = new(0.78f, 0.1f, 0.12f, 0f, 0.45f),
			[Sw.AwningPink] = new(0.98f, 0.5f, 0.68f, 0f, 0.3f),
			[Sw.Waffle] = new(0.82f, 0.6f, 0.32f, 0f, 0.2f),
			[Sw.Strawberry] = new(0.98f, 0.62f, 0.74f, 0f, 0.35f),
			[Sw.Vanilla] = new(0.99f, 0.95f, 0.8f, 0f, 0.35f),
			[Sw.Mint] = new(0.6f, 0.92f, 0.75f, 0f, 0.35f),
			[Sw.Lemon] = new(0.98f, 0.9f, 0.4f, 0f, 0.35f),
			[Sw.Choco] = new(0.4f, 0.24f, 0.14f, 0f, 0.35f),
			[Sw.Canvas] = new(0.36f, 0.38f, 0.24f, 0f, 0.1f),
			[Sw.Wood] = new(0.47f, 0.33f, 0.2f, 0f, 0.1f),
		};

		/// <summary>Palette material Veh_{name} (+ its two palette textures): base colours with the overrides on top.</summary>
		private static Material Variant(string name, Dictionary<Sw, Swatch> overrides)
		{
			string matName = $"Veh_{name}";
			BuiltMaterials.Add(matName);
			return VehicleMesh.PaletteMaterial(MatFolder, PaletteFolder, matName, BasePalette(), overrides);
		}

		// The old per-colour materials (Veh_Paint_Teal, Veh_Glass, ...) are unused once every prefab has its palette.
		private static void DeleteObsoleteMaterials()
		{
			foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MatFolder }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);
				if (Path.GetDirectoryName(path)?.Replace('\\', '/') != MatFolder) continue;
				string name = Path.GetFileNameWithoutExtension(path);
				if (!name.StartsWith("Veh_") || BuiltMaterials.Contains(name)) continue;
				AssetDatabase.DeleteAsset(path);
				Debug.Log($"{Log} Deleted obsolete material {name}.");
			}
		}

		// Prefab = mesh + renderer + carving obstacle (impassable) + bullet blocker (stops bullets, indestructible).
		private static VehicleInfo SaveVehicle(string name, Mesh mesh, Material mat, Bounds footprint)
		{
			var go = new GameObject(name);
			try
			{
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				var renderer = go.AddComponent<MeshRenderer>();
				renderer.sharedMaterials = new[] { mat };
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

				// The body must not become walkable navmesh (roof) — the obstacle cuts the hole instead.
				go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var obstacle = go.AddComponent<NavMeshObstacle>();
				obstacle.shape = NavMeshObstacleShape.Box;
				obstacle.center = footprint.center;
				obstacle.size = footprint.size + new Vector3(0.2f, 0f, 0.2f);
				obstacle.carving = true;
				obstacle.carveOnlyStationary = false; // the sector teleports when it recycles — re-carve at once

				var blocker = go.AddComponent<BulletBlocker>();
				SetField(blocker, "_center", footprint.center);
				SetField(blocker, "_size", footprint.size);
				SparkOnHit(blocker);

				string path = $"{PrefabFolder}/{name}.prefab";
				PrefabUtility.SaveAsPrefabAsset(go, path, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {path}");
				return new VehicleInfo { Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path), Footprint = footprint };
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
		}
	}
}
