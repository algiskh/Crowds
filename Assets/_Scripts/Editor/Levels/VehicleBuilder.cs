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
	/// Street vehicles — Tools ▸ Crowds ▸ Levels ▸ Build Street Vehicles (Infinite Scroll) / Build Street Vehicle Models Only.
	/// Primitive-style low-poly models after the 3D references in ArtSource/3dREFS (no brands, no lettering):
	///   Pickup_Teal / Pickup_Red              — '80s square-body pickup (ref Pickup2, C10): long flat hood, quad stacked
	///                                           headlights, flat-topped arches, two-tone band between the body lines;
	///   PickupOld_Teal / PickupOld_Rust       — late-'60s pickup (ref Pickup1, F100): round headlights in a full-width
	///                                           grille, side crease, rounder cab with a white/primer roof, wood bed,
	///                                           whitewalls + dog-dish caps, patina patches;
	///   Sedan_Red / Sedan_Silver / Sedan_Navy — mid-'80s three-box compact (ref 3dREFS/SedanCompact): flat roof, upright
	///                                           glass, rectangular headlights, black wrap-around bumpers;
	///   Truck_Mail                            — postal delivery van (ref MailTruck, LLV): tall box, sloped windshield,
	///                                           short nose module, red + blue side stripes (no eagle/lettering);
	///   Truck_IceCream                        — step van with the serving window, awning and the giant cone;
	///   Humvee_Olive                          — military light utility truck (ref Humvee): wide flat hood with slots,
	///                                           split upright windshield, slant-back hardtop; all olive except glass,
	///                                           lights, tyres and black hardware. Not placed — for other locations.
	///   Sheriff_Cruiser / Sheriff_Cruiser_Lights — County Sheriff patrol car (refs police1-3), VehicleBuilder.Sheriff.cs.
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
	public static partial class VehicleBuilder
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
		[MenuItem("Tools/Crowds/Content/Build Street Vehicle Models Only")]
		public static void BuildModelsOnly() => Build(placeInLevel: false);

		[MenuItem("Tools/Crowds/Levels/Build Street Vehicles (Infinite Scroll)")]
		public static void Build() => Build(placeInLevel: true);

		private static void EnsureVehicleFolders()
		{
			EnsureFolder(PrefabFolder);
			EnsureFolder(MeshFolder);
			EnsureFolder(MatFolder);
			EnsureFolder(PaletteFolder);
			VehicleMesh.ResetDetails();
		}

		private static void Build(bool placeInLevel)
		{
			EnsureVehicleFolders();
			BuiltMaterials.Clear();

			var vehicles = new Dictionary<string, VehicleInfo>();
			BuildSquarePickup(vehicles);
			BuildOldPickup(vehicles);
			BuildSedan(vehicles);
			BuildWagon(vehicles);
			BuildMailVan(vehicles);
			BuildIceCreamVan(vehicles);
			BuildHumvee(vehicles);
			BuildMrap(vehicles);
			BuildSheriff(vehicles);  // County Sheriff cruiser: VehicleBuilder.Sheriff.cs
			BuildCompactPickup(vehicles); // Ray's pickup: VehicleBuilder.Compact.cs
			BuildTrailers(vehicles); // trailer park: VehicleBuilder.Trailers.cs

			if (placeInLevel)
			{
				ApplyToLevel(vehicles);
				TruckCargo.Apply(Level01Path);
			}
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
			Wheels(m, r, w, wx, zF, zR, 0.2f);
			Chassis(m, 0.6f, 0.3f, 0.38f, -1.95f, 2.05f); // kept above the sills' bottom: the reference is open underneath
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.3f, 0.72f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.3f, 0.455f); // under the bed floor; the wheel humps close the arch above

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
				3 => edge == 3 ? null : Sw.Paint, // windshield: the pane below
				_ => (Sw?)Sw.Paint,
			}, Sw.Paint, null);
			Windshield(m, 0.54f, 1.58f, 0.53f, 1.05f, belt + 0.002f, 0.70f);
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
				(edge, z) => edge == 0 ? Mathf.Abs(z - archR.Z) < archR.Radius ? null : Sw.Under // no arch roof across the bed: it stood above the floor
					: edge == 6 ? null : edge == 3 ? Sw.Paint2 : Sw.Paint, Sw.Paint, Sw.Paint,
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

			// Rusty sills / panel bottoms (shown on Pickup_Red only: Rust.Edges).
			RustSide(m, "rust_edge_a", hw + 0.004f, 0.3f, 0.19f, -0.2f, 1.18f);
			RustSide(m, "rust_edge_a", hw + 0.004f, 0.42f, 0.18f, -0.78f, -0.24f);
			RustSide(m, "rust_edge_a", hw + 0.004f, 0.42f, 0.18f, -2.26f, -1.72f);

			// Back to the real width, then the small door mirrors on one short arm, low on the sail like the reference
			// (added after the stretch so they keep their size).
			m.ScaleX(widen);
			m.BoxPair(Sw.Chrome, new Vector3(0.71f * widen + 0.06f, 1.06f, 0.76f), new Vector3(0.12f, 0.025f, 0.025f));
			m.BoxPair(Sw.Black, new Vector3(0.71f * widen + 0.15f, 1.06f, 0.75f), new Vector3(0.1f, 0.12f, 0.06f));

			// Bed ribs, stake pockets and cab stop lamp.
			for (int i = -5; i <= 5; i++)
				m.Box(Sw.Plastic, new(i * .145f, .505f, -1.24f), new(.053f, .022f, 1.86f));
			foreach (float z in new[] { -.34f, -1.22f, -2.13f })
				m.BoxPair(Sw.Black, new(.94f, belt + .004f, z), new(.054f, .014f, .11f));
			m.Box(Sw.Tail, new(0, 1.524f, -.209f), new(.34f, .055f, .034f));
			m.BoxPair(Sw.Chrome, new(1.105f, 1.06f, .717f), new(.084f, .096f, .01f));
			float shift = PickupFrontZ - 2.37f;
			m.Translate(new Vector3(0, 0, shift));
			var mesh = SaveMesh(m, "Pickup");
			var footprint = new Bounds(new Vector3(0, 0.8f, shift), new Vector3(0.78f * widen * 2f, 1.6f, 4.74f));
			vehicles["Pickup_Teal"] = SaveVehicle("Pickup_Teal", mesh, Variant("Pickup_Teal", new()
			{
				[Sw.Paint] = new(0.36f, 0.56f, 0.62f, 0.2f, 0.55f),
				[Sw.Paint2] = new(0.36f, 0.56f, 0.62f, 0.2f, 0.55f), // monotone, like the reference
			}, rim: "steel"), footprint);
			vehicles["Pickup_Red"] = SaveVehicle("Pickup_Red", mesh, Variant("Pickup_Red", new()
			{
				[Sw.Paint] = new(0.58f, 0.08f, 0.07f, 0.25f, 0.55f),
				[Sw.Paint2] = new(0.88f, 0.87f, 0.83f, 0.1f, 0.5f),
			}, Rust.Edges, rim: "steel_white"), footprint);
		}

		/// <summary>
		/// Dusty windscreen (atlas "windshield") on the slope from the roof edge (z0, y0, half width hw0) down to the cowl
		/// (z1, y1, hw1), standing <paramref name="lift"/> proud of it.
		/// </summary>
		private static void Windshield(VehicleMesh m, float z0, float y0, float hw0, float z1, float y1, float hw1, float lift = 0f)
		{
			var n = new Vector3(0, z1 - z0, y0 - y1).normalized;
			var d = n * lift;
			m.GlassPane("windshield", n, new[]
			{
				new Vector3(-hw1, y1, z1) + d, new Vector3(hw1, y1, z1) + d, new Vector3(hw0, y0, z0) + d, new Vector3(-hw0, y0, z0) + d,
			});
		}

		/// <summary>
		/// Flat glass panel on the cab side (both sides), just proud of it: <paramref name="zy"/> is its convex outline
		/// (z, y); the side leans in from (hwBelt, belt) to (hwRail, rail).
		/// </summary>
		private static void SideGlass(VehicleMesh m, float belt, float hwBelt, float rail, float hwRail, Vector2[] zy,
			Sw slot = Sw.Glass, float proud = 0.006f)
		{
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
					m.Tri(slot, cc, new Vector3(side * X(a.y), a.y, a.x), new Vector3(side * X(b.y), b.y, b.x), out_);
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

		// ================================================================== mud (VehicleMud, ArtSource/make_vehicle_mud.py)

		private const string MudLivery = "VehicleDetails_Mud";
		private const float MudHeight = 0.476f, MudT = 0.005f;

		/// <summary>
		/// Mud thrown up behind the wheels: pictures of the side from <paramref name="y"/> up, the foot of the arch
		/// (+ <paramref name="band"/> of its lip) at its place in the picture. The front one carries the rust of the sill too
		/// (rust_edge_b, 0.67 × 0.23 m from its rear end). Needs the variant to have <see cref="MudLivery"/>.
		/// </summary>
		private static void MudBehindArch(VehicleMesh m, bool front, BodyKey[] body, Arch arch, float y, float band = 0f, float lip = 0f,
			float yMax = float.MaxValue)
		{
			string id = front ? "mud_front" : "mud_rear";
			var (z0, z1) = MudSpan(front, arch);
			m.SkinPicture(id, body, z0, z1, y, y + MudHeight, MudT, arch, band, yMax);
			if (band > 0f)
				m.LipPicture(id, body, z0, z1, y, y + MudHeight, lip + 0.002f, arch, band);
		}

		private static (float z0, float z1) MudSpan(bool front, Arch arch)
		{
			float z0 = arch.Z - arch.Radius - (front ? 0.665f : 0.48f);
			return (z0, z0 + (front ? 0.97f : 0.735f));
		}

		/// <summary>The same mud on a moulding of black plastic that crosses the picture 0.281-0.326 m above its bottom.</summary>
		private static void MudOnStrip(VehicleMesh m, bool front, BodyKey[] body, Arch arch, float y0, float y1, float t, float zMax)
		{
			var (z0, z1) = MudSpan(front, arch);
			m.SkinStrip(front ? "mud_front_strip" : "mud_rear_strip", body, z0, z1, zMax, y0, y1, t);
		}

		// ================================================================== late-'60s pickup (ref Pickup1)

		[MenuItem("Tools/Crowds/Content/Build Old Pickups")]
		public static void BuildOldPickupsOnly()
		{
			EnsureVehicleFolders();
			var vehicles = new Dictionary<string, VehicleInfo>();
			BuildOldPickup(vehicles);
			// The pieces it flies apart into (Trailer Park) are cut from this mesh.
			VehicleDebrisBuilder.For(AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshFolder}/PickupOld.asset"));
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Old pickups built.");
		}

		private static void BuildOldPickup(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.35f, w = 0.22f, wx = 0.79f, zF = 1.52f, zR = -1.4f, hw = 0.98f;
			var archF = new Arch(zF, r, 0.45f, 2.3f);
			var archR = new Arch(zR, r, 0.45f, 2.3f);
			Wheels(m, r, w, wx, zF, zR, 0.27f); // the disc reaches the tyre: whitewall (Teal) or rusty rim (Rust) in the picture
			Chassis(m, 0.82f, 0.22f, 0.46f, -2.1f, 2.15f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.15f, 0.8f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.15f, 0.69f); // below the bed floor (0.70-0.74), else they z-fight

			// Front clip + cab and the bed: rounded shoulders, flat sides with the arches cut out (BodyFlatArches: Body
			// would bulge the sides over the arches, and nothing laid on the skin would fit). Edges: 0 bottom, 1-4 sides, 5 top.
			var front = new[]
			{
				new BodyKey(-0.48f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.07f),
				new BodyKey(0.98f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.07f),
				new BodyKey(1.12f, 0.45f, 1.16f, hw, 0.94f, 0.06f, 0.13f),
				new BodyKey(2.1f, 0.45f, 1.12f, hw, 0.93f, 0.06f, 0.14f),
				new BodyKey(2.25f, 0.5f, 1.06f, 0.95f, 0.88f, 0.06f, 0.12f),
			};
			var bed = new[]
			{
				new BodyKey(-2.22f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.03f),
				new BodyKey(-0.56f, 0.45f, 1.16f, hw, 0.95f, 0.06f, 0.03f),
			};
			float wellX = wx - w * 0.5f - 0.01f;
			m.BodyFlatArches(front, new[] { archF }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint, Sw.Under, wellX);
			// The side crease running nose to tail, hugging the skin.
			m.SkinPatchPair(Sw.Paint, front, -0.48f, 2.24f, 0.805f, 0.865f, 0.014f);
			m.SkinPatchPair(Sw.Paint, bed, -2.22f, -0.56f, 0.805f, 0.865f, 0.014f);
			// Hood seams: on the flat of the hood (its rounded edge starts at |x| 0.82-0.84), along its slope.
			foreach (float s in new[] { -1f, 1f })
				m.Box(Sw.Black, new Vector3(s * 0.8f, 1.1405f, 1.61f), new Vector3(0.012f, 0.006f, 0.96f),
					Quaternion.Euler(Mathf.Atan2(0.04f, 0.98f) * Mathf.Rad2Deg, 0, 0));

			// Cab: narrow rounded roof in the second colour, its front cut by one slanted windshield plane, so the A pillars
			// keep one width from the roof to the hood. The sides start inside the body (y 1.10). Points: belt, rail, roof edge.
			const float belt = 1.10f, hwBelt = 0.94f, rail = 1.6f, hwRail = 0.86f, slope = 0.448f;
			var cab = new[]
			{
				new Vector2(hwBelt, belt), new Vector2(hwRail, rail), new Vector2(0.835f, 1.69f), new Vector2(0.78f, 1.75f),
				new Vector2(0.68f, 1.785f),
			};
			float WindZ(float y) => 0.98f - (y - 1.16f) * slope; // the windshield plane
			const float cabMid = 0.6f;
			m.Loft(new[] { new Ring(-0.48f, cab), new Ring(cabMid, cab) },
				(_, edge) => edge == 0 ? null : edge >= 3 ? Sw.Paint2 : Sw.Paint, Sw.Paint, null);
			Vector3 Wind(float x, float y) => new(x, y, WindZ(y));
			var windN = new Vector3(0, slope, 1f).normalized;
			for (int i = 0; i < cab.Length; i++)
			{
				var a = cab[i];
				var b = i + 1 < cab.Length ? cab[i + 1] : new Vector2(-a.x, a.y);
				var slot = i >= 2 ? Sw.Paint2 : Sw.Paint;
				foreach (float s in i + 1 < cab.Length ? new[] { 1f, -1f } : new[] { 1f }) // sides, roof edge, roof
					m.Quad(slot, new Vector3(s * a.x, a.y, cabMid), new Vector3(s * b.x, b.y, cabMid), Wind(s * b.x, b.y), Wind(s * a.x, a.y),
						new Vector3(s * (a.x + b.x), i == 0 ? 0.1f : a.y + b.y - 2.4f, 0));
				if (i + 1 < cab.Length) // the front face: pillars + header, behind the glass
					m.Quad(slot, Wind(a.x, a.y), Wind(b.x, b.y), Wind(-b.x, b.y), Wind(-a.x, a.y), windN);
			}
			// Windshield glass, 8 cm inside the pillars all the way; side glass up to the A pillar (the same width).
			var pane = new[] { new Vector2(0.845f, 1.19f), new Vector2(0.782f, 1.6f), new Vector2(0.755f, 1.655f) };
			Vector3 OnPane(float x, float y) => Wind(x, y) + windN * 0.006f;
			m.GlassPane("windshield", windN, new[]
			{
				OnPane(pane[0].x, pane[0].y), OnPane(pane[1].x, pane[1].y), OnPane(pane[2].x, pane[2].y),
				OnPane(-pane[2].x, pane[2].y), OnPane(-pane[1].x, pane[1].y), OnPane(-pane[0].x, pane[0].y),
			});
			SideGlass(m, belt, hwBelt, rail, hwRail, new[]
			{
				V(-0.3f, 1.19f), V(-0.3f, 1.57f), V(WindZ(1.57f) - 0.08f, 1.57f), V(WindZ(1.19f) - 0.08f, 1.19f),
			});
			m.Box(Sw.Glass, new Vector3(0, 1.46f, -0.486f), new Vector3(0.9f, 0.26f, 0.012f));
			float tumble = Mathf.Atan2(hwBelt - hwRail, rail - belt) * Mathf.Rad2Deg;
			m.BoxPair(Sw.Chrome, new Vector3(Mathf.Lerp(hwBelt, hwRail, (1.38f - belt) / (rail - belt)) + 0.006f, 1.38f, 0.45f),
				new Vector3(0.02f, 0.385f, 0.025f), Quaternion.Euler(0, 0, tumble)); // vent window post
			foreach (float z in new[] { 0.95f, -0.4f }) // door seams
				m.SkinPatchPair(Sw.Black, front, z - 0.009f, z + 0.009f, 0.46f, 1.15f, 0.007f); // over the mud
			m.SkinPatchPair(Sw.Chrome, front, -0.3f, -0.2f, 1.02f, 1.055f, 0.014f); // handle
			m.BoxPair(Sw.Chrome, new Vector3(1.0f, 1.165f, 0.8f), new Vector3(0.2f, 0.025f, 0.025f));
			m.BoxPair(Sw.Chrome, new Vector3(1.1f, 1.25f, 0.8f), new Vector3(0.03f, 0.16f, 0.2f));

			// Bed: shell (open top), wood plank floor with steel strips.
			m.BodyFlatArches(bed, new[] { archR }, (edge, _) => edge == 0 ? Sw.Under : edge == 5 ? null : Sw.Paint, Sw.Paint, Sw.Paint,
				Sw.Under, wellX);
			BedInside(m, -2.22f, -0.56f, 0.88f, 0.74f, 1.16f, Sw.Wood, archR);
			m.BoxPair(Sw.Under, new Vector3(0.884f, 0.73f, zR), new Vector3(0.012f, 0.12f, 0.7f)); // the floor edge, seen through the arch
			for (int i = -3; i <= 3; i++)
				m.Box(Sw.Black, new Vector3(i * 0.24f, 0.742f, -1.39f), new Vector3(0.025f, 0.008f, 1.5f));

			// Front: full-width chrome grille frame, round headlights in bezels, bar grille, slim chrome bumper.
			// (within the nose: 0.95 wide at the bottom, 0.88 at the top)
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.88f, 0.66f, 2.24f), new Vector3(0.88f, 1.03f, 2.27f));
			m.Decal("front_f100", new Vector3(0, 0.845f, 2.273f), new Vector2(1.74f, 0.36f), Vector3.forward);
			m.BoxMinMax(Sw.Chrome, new Vector3(-1.0f, 0.46f, 2.23f), new Vector3(1.0f, 0.62f, 2.36f));

			// Rear: vertical taillights, raised tailgate band, chrome handle + bumper bar, plate.
			m.DecalPair("tail_f100", new Vector3(0.89f, 0.92f, -2.225f), new Vector2(0.1f, 0.24f), Vector3.back);
			m.Box(Sw.Paint, new Vector3(0, 0.98f, -2.23f), new Vector3(1.66f, 0.06f, 0.02f));
			m.Box(Sw.Chrome, new Vector3(0, 1.08f, -2.228f), new Vector3(0.22f, 0.04f, 0.012f));
			m.BoxMinMax(Sw.Chrome, new Vector3(-1.0f, 0.48f, -2.34f), new Vector3(1.0f, 0.6f, -2.21f));
			m.Decal("plate_b", new Vector3(0, 0.69f, -2.225f), new Vector2(0.28f, 0.14f), Vector3.back);

			// Rust (Rust.Edges / Rust.Spots of the variant): rotten sills under the cab doors and the bed sides, rusty
			// fender and tailgate bottoms; patches on the doors, fenders, bed sides and the hood (not mirrored).
			const float rt = 0.004f;
			// Only in places (not the whole bottom edge), different on the two sides, low on the panels. All on the skin.
			// Behind the wheels it goes on under the mud (MudBehindArch).
			RustSide(m, "rust_edge_b", front, rt, 0.452f, 0.23f, -0.265f, 0.405f, 1f);   // cab sill, right
			MudBehindArch(m, true, front, archF, 0.452f, yMax: 0.83f); // up to the side crease
			MudBehindArch(m, false, bed, archR, 0.452f, yMax: 0.83f);
			RustSide(m, "rust_edge_a", front, rt, 0.48f, 0.14f, 1.9f, 2.22f);            // front fender tips
			RustSide(m, "rust_edge_b", bed, rt, 0.46f, 0.18f, -0.94f, -0.6f, 1f);        // bed side ahead of the arch, right
			RustEnd(m, "rust_edge_a", -2.224f, -1f, 0.49f, 0.15f, 0.6f);                 // tailgate bottom
			void Spot(string id, BodyKey[] body, float sx, float z, float y, float len, float h) =>
				m.SkinDecal(id, body, sx, z - len * 0.5f, z + len * 0.5f, y - h * 0.5f, y + h * 0.5f, rt);
			Spot("rust_spot_b", front, 1f, 0.12f, 0.84f, 0.46f, 0.3f);
			Spot("rust_spot_c", front, -1f, 0.16f, 0.62f, 0.36f, 0.3f);
			Spot("rust_spot_a", front, 1f, 1.82f, 0.98f, 0.2f, 0.22f);
			Spot("rust_spot_c", bed, -1f, -1.68f, 1.0f, 0.32f, 0.25f);
			Spot("rust_spot_a", bed, 1f, -2.02f, 1.0f, 0.2f, 0.25f);
			m.DecalOn("rust_spot_b", new Vector3(-0.42f, 1.135f + 0.004f, 1.85f), new Vector2(0.5f, 0.38f),
				new Vector3(0, 1f, 0.04f), Vector3.forward, 25f);                         // hood
			m.Decal("rust_spot_c", new Vector3(-0.55f, 0.85f, -2.226f), new Vector2(0.3f, 0.25f), Vector3.back); // tailgate

			m.DecalOn("rust_spot_a", new Vector3(0.38f, 1.142f + 0.004f, 1.55f), new Vector2(0.3f, 0.38f),
				new Vector3(0, 1f, 0.04f), Vector3.forward, -70f);                        // hood, second patch

			float shift = PickupFrontZ - 2.36f;
			m.Translate(new Vector3(0, 0, shift));
			var mesh = SaveMesh(m, "PickupOld");
			var footprint = new Bounds(new Vector3(0, 0.9f, (2.36f - 2.34f) * 0.5f + shift), new Vector3(2f, 1.8f, 4.7f));
			vehicles["PickupOld_Teal"] = SaveVehicle("PickupOld_Teal", mesh, Variant("PickupOld_Teal", new()
			{
				[Sw.Paint] = new(0.4f, 0.62f, 0.56f, 0.1f, 0.3f),
				[Sw.Paint2] = new(0.88f, 0.86f, 0.78f, 0f, 0.3f),
				[Sw.Paint3] = new(0.45f, 0.24f, 0.13f, 0f, 0.1f),
			}, Rust.All, "dogdish_ww", MudLivery), footprint);
			vehicles["PickupOld_Rust"] = SaveVehicle("PickupOld_Rust", mesh, Variant("PickupOld_Rust", new()
			{
				[Sw.Paint] = new(0.43f, 0.21f, 0.12f, 0.05f, 0.15f),
				[Sw.Paint2] = new(0.52f, 0.52f, 0.49f, 0f, 0.1f),
				[Sw.Paint3] = new(0.62f, 0.3f, 0.09f, 0f, 0.05f),
				[Sw.Chrome] = new(0.62f, 0.62f, 0.6f, 0.6f, 0.4f),
			}, Rust.All, "rust_steel", MudLivery), footprint);
		}

		// Local parking coordinates keep scripted wrecks and loaded pickups out of the rotation.
		[MenuItem("Tools/Crowds/Level Tools/Place Family Wagons")]
		public static void PlaceWagons()
		{
			var spots = new Dictionary<string, Vector2[]>
			{
				["Level_00_Highway"] = new Vector2[] { new(-25,-5), new(-70.7f,-4.6f) },
				["Level_00_Tunnel"] = new Vector2[] { new(-19.6f,-5.3f), new(4.9f,3.9f) },
				["Level_01"] = new Vector2[] { new(-9.9f,-20.5f) },
				["Level_S_NightScroll"] = new Vector2[] { new(-9.9f,-20.5f) },
				["Level_01b_TrailerPark"] = new Vector2[] { new(-79.2f,-20.7f), new(-92,-9) },
				["Level_04_CulDeSac"] = new Vector2[] { new(-3.3f,-12) },
				["Level_08_ColdStorage"] = new Vector2[] { new(-246.7f,24.8f), new(-219.6f,-10.8f), new(-208.9f,-10.8f) },
				["Level_09_MainStreet"] = new Vector2[] { new(-129,18), new(-102.5f,-4.5f) },
				["Level_10_Curfew"] = new Vector2[] { new(-10,6.5f) },
				["Level_S_Dinery"] = new Vector2[] { new(45.9f,-41.3f), new(10.9f,23.3f), new(-35,-12),
					new(-45.8f,-35.7f), new(27,11.5f), new(48.8f,-23.3f), new(-16.1f,41.3f), new(-56.6f,-2.8f) }
			};
			var wagon = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Wagon_Woodland.prefab");
			if (!wagon) throw new FileNotFoundException("Build Roadside Vehicles first.");
			var debris = VehicleDebrisBuilder.For(wagon.GetComponent<MeshFilter>().sharedMesh);
			foreach (var pair in spots)
			{
				string path = $"{VenueKit.LevelFolder}/{pair.Key}.prefab";
				if (!File.Exists(path)) continue;
				var root = PrefabUtility.LoadPrefabContents(path);
				try
				{
					int count = 0;
					foreach (var o in root.GetComponentsInChildren<NavMeshObstacle>(true))
					{
						if (!o || !(o.name.StartsWith("Sedan_") || o.name == "Pickup_Red" || o.name == "Pickup_Teal")) continue;
						var t = o.transform;
						var p = t.localPosition;
						if (t.childCount != 0 || Vector3.Dot(t.up,Vector3.up) < .99f ||
							!System.Array.Exists(pair.Value, q => Vector2.Distance(q,new Vector2(p.x,p.z)) < .18f)) continue;
						var centre = t.TransformPoint(new Vector3(o.center.x,0,o.center.z));
						var replacement = (GameObject)PrefabUtility.InstantiatePrefab(wagon,t.parent);
						replacement.transform.SetPositionAndRotation(centre,t.rotation);
						replacement.transform.SetSiblingIndex(t.GetSiblingIndex());
						if (o.GetComponent<WreckableVehicle>())
							SetField(replacement.AddComponent<WreckableVehicle>(), "_debris", debris);
						Object.DestroyImmediate(o.gameObject);
						count++;
					}
					if (count > 0) PrefabUtility.SaveAsPrefabAsset(root,path);
					Debug.Log($"[Wagons] {pair.Key}: {count}");
				}
				finally { PrefabUtility.UnloadPrefabContents(root); }
			}
			AssetDatabase.SaveAssets();
		}

		private static void Wipers(VehicleMesh m, float y, float z)
		{
			foreach (float x in new[] { -.28f, .28f })
				m.Box(Sw.Black, new(x, y, z), new(.48f, .021f, .024f), Quaternion.Euler(0, 3, 2));
		}

		[MenuItem("Tools/Crowds/Content/Build Roadside Vehicles")]
		public static void RoadsideVehicles()
		{
			EnsureVehicleFolders();
			BuiltMaterials.Clear();
			var vehicles = new Dictionary<string, VehicleInfo>();
			BuildSedan(vehicles);
			BuildSquarePickup(vehicles);
			BuildWagon(vehicles);
			AssetDatabase.SaveAssets();
		}

		// Long-roof family wagon, scaled to the parking bays. Front is +Z.
		private static void BuildWagon(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			var front = new Arch(1.36f, .32f, .365f, 2.35f);
			var rear = new Arch(-1.32f, .32f, .365f, 2.35f);
			Wheels(m, .313f, .202f, .774f, 1.36f, -1.32f, .183f);
			Chassis(m, .75f, .165f, .22f, -2.12f, 2.09f);
			foreach (var arch in new[] { front, rear }) Tub(m, .66f, arch, .15f, .7f);
			var body = new BodyKey[]
			{
				new(-2.22f, .29f, 1.01f, .82f, .776f, .065f, .045f),
				new(-2.10f, .205f, 1.03f, .87f, .81f, .065f, .045f),
				new(.96f, .205f, 1.03f, .87f, .81f, .065f, .045f),
				new(2.07f, .215f, .926f, .87f, .81f, .065f, .045f),
				new(2.21f, .29f, .91f, .82f, .77f, .065f, .045f)
			};
			m.BodyFlatArches(body, new[] { front, rear }, (e, _) => e == 0 ? Sw.Under : Sw.Paint,
				Sw.Paint, Sw.Paint, Sw.Under, .66f);
			var roof = Ring3(1.027f, .81f, 1.49f, .683f, 1.545f, .59f);
			m.Loft(new[]
			{
				new Ring(-2.18f, Ring3(1.015f, .78f, 1.016f, .77f, 1.017f, .69f)),
				new Ring(-1.90f, roof), new Ring(-1.8f, roof), new Ring(-1.09f, roof),
				new Ring(-.99f, roof), new Ring(-.24f, roof), new Ring(-.15f, roof),
				new Ring(.31f, roof), new Ring(.96f, Ring3(1.028f, .81f, 1.029f, .8f, 1.03f, .735f))
			}, (i,e) => e == 0 ? null : e == 1 ? i switch
			{
				1 or 3 => Sw.Paint, 5 => Sw.Black, _ => Sw.Glass
			} : e == 3 && i == 7 ? null : e == 3 && i == 0 ? Sw.Glass : Sw.Paint, null, null);
			Windshield(m, .31f, 1.545f, .59f, .96f, 1.03f, .735f);
			Wipers(m, 1.08f, .905f);
			m.SkinPatchPair(Sw.Wood, body, -2.13f, 2.10f, .706f, .902f, .005f);
			foreach (float y in new[] { .703f, .902f })
				m.SkinPatchPair(Sw.Paint2, body, -2.13f, 2.10f, y, y + .021f, .009f);
			m.SkinPatchPair(Sw.Chrome, body, -.94f, .98f, .28f, .34f, .008f);
			foreach (float z in new[] { -.93f, -.195f, .89f })
				m.SkinPatchPair(Sw.Black, body, z, z + .013f, .31f, .986f, .014f);
			foreach (float z in new[] { -.81f, -.056f })
				m.BoxPair(Sw.Chrome, new(.883f, .866f, z), new(.032f, .038f, .15f));
			m.BoxPair(Sw.Chrome, new(.815f, 1.03f, -.57f), new(.028f, .034f, 3.03f));
			m.BoxPair(Sw.Black, new(.897f, 1.079f, .669f), new(.222f, .119f, .094f));
			m.BoxPair(Sw.Chrome, new(.932f, 1.079f, .62f), new(.136f, .092f, .009f));
			foreach (float z in new[] { -1.66f, -.82f, .035f })
				m.BoxPair(Sw.Black, new(.541f, 1.58f, z), new(.079f, .108f, .129f));
			m.BoxPair(Sw.Chrome, new(.541f, 1.642f, -.82f), new(.046f, .044f, 1.92f));
			foreach (float z in new[] { -1.51f, -.135f })
				m.Box(Sw.Black, new(0, 1.63f, z), new(1.1f, .045f, .072f));
			m.Box(Sw.Chrome, new(0, .731f, 2.218f), new(1.594f, .261f, .035f));
			m.DecalPair("head_e80", new(.575f, .738f, 2.24f), new(.414f, .19f), Vector3.forward);
			m.Box(Sw.Grille, new(0, .73f, 2.24f), new(.702f, .22f, .02f));
			for (int i = -5; i <= 5; i++)
				m.Box(Sw.Chrome, new(i * .061f, .73f, 2.256f), new(.019f, .22f, .016f));
			m.DecalPair("tail_e80", new(.682f, .765f, -2.227f), new(.198f, .343f), Vector3.back);
			m.Box(Sw.Wood, new(0, .758f, -2.226f), new(1.14f, .299f, .02f));
			m.Box(Sw.Chrome, new(0, .931f, -2.239f), new(.35f, .052f, .026f));
			m.Box(Sw.Tail, new(0, 1.51f, -1.93f), new(.36f, .046f, .046f));
			foreach (float s in new[] { -1f, 1f })
			{
				m.Box(Sw.Chrome, new(0, .44f, s * 2.196f), new(1.763f, .24f, .223f));
				m.Box(Sw.Black, new(0, .469f, s * 2.29f), new(1.774f, .103f, .062f));
				m.Decal("plate_c", new(0, s > 0 ? .424f : .756f, s > 0 ? 2.325f : -2.24f), new(.32f, .154f), Vector3.forward * s);
			}
			const string name = "Wagon_Woodland";
			var mesh = SaveMesh(m, name);
			vehicles[name] = SaveVehicle(name, mesh, Variant(name, new()
			{
				[Sw.Paint] = new(.28f, .52f, .63f, .44f, .66f),
				[Sw.Paint2] = new(.94f, .77f, .49f, .12f, .4f),
				[Sw.Wood] = new(.56f, .29f, .135f, .04f, .4f)
			}, rim: "alloy"), new Bounds(new(0, .82f, 0), new(1.8f, 1.64f, 4.65f)));
		}

		// ================================================================== '80s compact sedan (ref 3dREFS/SedanCompact)

		// Measured off ArtSource/3dREFS/SedanCompact (a mid-'80s three-box compact, E80-like; scaled to 4.1 m — its
		// wheelbase then comes out at 2.43 like the real car; see the vehicle-ref skill): wheels r 0.29 at z +1.27 /
		// −1.16, round arches topping at 0.65, sills at 0.18, body half width 0.80, belt 0.97, flat roof 1.385 from
		// the back edge z −1.08 to the windshield top z 0.32, windshield down to the cowl (0.92, 0.95), rear window
		// down to the deck at (−1.50, 1.00), long flat trunk at 0.99, hood 0.95 → 0.77 at the nose, upright nose
		// panel with wide rectangular headlights (0.33 × 0.11 at y 0.655) and a grille between them, black
		// wrap-around bumpers (front y 0.25–0.58 with amber lamps + plate, rear 0.30–0.60; the ref's is 0.28–0.70), wide tail lamps
		// (0.30 × 0.18 at y 0.84) with the plate between them, door seams z 0.74 / −0.20 / −1.20, handles at y 0.87,
		// black mirrors at z 0.58, a crease along the sides at y 0.62, dark sills.
		private static void BuildSedan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.29f, w = 0.19f, wx = 0.725f, zF = 1.27f, zR = -1.16f, hw = 0.80f, hwTop = 0.745f;
			var archF = new Arch(zF, 0.31f, 0.34f, 2.2f);
			var archR = new Arch(zR, 0.31f, 0.34f, 2.2f);
			Wheels(m, r, w, wx, zF, zR, 0.17f);
			Chassis(m, 0.7f, 0.15f, 0.19f, -1.85f, 1.85f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.14f, 0.66f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.14f, 0.66f);

			// Lower body: boxy three-box, upright tail and nose panels (bumpers are separate), flat trunk, hood
			// sloping gently to the nose. Edges: 0 bottom, 1-4 sides, 5 top. Flat fenders: the arches are cut out of one
			// flat side panel each instead of slicing the whole body (BodyFlatArches).
			// Hood: the key tops from the cowl (0.92) to the nose (1.99) lie on one line (0.95 → 0.76), so the hood is a
			// single plane — no creases across it where the keys change the plan width.
			static float Hood(float z) => Mathf.Lerp(0.95f, 0.76f, (z - 0.92f) / (1.99f - 0.92f));
			var body = new[]
				{
					new BodyKey(-1.98f, 0.42f, 0.93f, 0.74f, 0.70f, 0.08f, 0.06f),
					new BodyKey(-1.92f, 0.28f, 0.98f, 0.77f, 0.725f, 0.08f, 0.06f),
					new BodyKey(-1.80f, 0.20f, 0.99f, 0.785f, 0.735f, 0.08f, 0.06f),
					new BodyKey(-1.50f, 0.19f, 1.00f, 0.79f, hwTop, 0.08f, 0.06f),
					new BodyKey(-1.00f, 0.185f, 0.985f, hw, hwTop, 0.08f, 0.06f),
					new BodyKey(0.92f, 0.18f, Hood(0.92f), hw, hwTop, 0.08f, 0.06f),
					new BodyKey(1.20f, 0.18f, Hood(1.20f), hw, 0.745f, 0.08f, 0.06f),
					new BodyKey(1.60f, 0.20f, Hood(1.60f), 0.79f, 0.735f, 0.08f, 0.06f),
					new BodyKey(1.88f, 0.24f, Hood(1.88f), 0.765f, 0.71f, 0.08f, 0.06f),
					new BodyKey(1.99f, 0.30f, Hood(1.99f), 0.74f, 0.69f, 0.08f, 0.06f),
				};
			m.BodyFlatArches(body, new[] { archF, archR }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint,
				Sw.Under, wx - w * 0.5f - 0.01f);

			// Greenhouse: rear window down to the deck with a quarter glass on each side under a slim body-colour C pillar
			// (the rail→roof band), rear door glass, black B pillar, front door glass, windshield framed by wide
			// body-colour A pillars (rings: deck, roof back edge, C pillar, B pillar ×2, roof front edge, cowl).
			// Upright side glass with a little tumblehome; flat roof.
			m.Loft(new[]
			{
				new Ring(-1.50f, Ring3(1.00f, 0.735f, 1.001f, 0.725f, 1.002f, 0.70f)),
				new Ring(-1.08f, Ring3(0.985f, 0.735f, 1.335f, 0.575f, 1.385f, 0.47f)),
				new Ring(-1.035f, Ring3(0.985f, 0.735f, 1.335f, 0.575f, 1.385f, 0.47f)), // slim C pillar (5.5 cm)
				new Ring(-0.24f, Ring3(0.97f, 0.74f, 1.335f, 0.58f, 1.383f, 0.475f)),
				new Ring(-0.15f, Ring3(0.968f, 0.74f, 1.334f, 0.58f, 1.382f, 0.475f)),
				new Ring(0.32f, Ring3(0.96f, 0.745f, 1.31f, 0.61f, 1.35f, 0.47f)),
				new Ring(0.92f, Ring3(0.95f, 0.745f, 0.951f, 0.735f, 0.952f, 0.655f)),
			}, (seg, edge) => edge == 0 ? null : seg switch
			{
				0 => edge == 3 ? Sw.Glass : edge == 1 ? Sw.Glass : Sw.Paint,            // rear window + quarter glass, slim C pillar
				2 or 4 => edge == 1 ? Sw.Glass : Sw.Paint,                              // side glass
				3 => edge == 1 ? Sw.Black : Sw.Paint,                                   // B-pillar
				5 => edge == 2 ? Sw.Paint : edge == 3 ? null : Sw.Glass,                // windshield (the pane below), body-colour A-pillars
				_ => (Sw?)Sw.Paint,
			}, null, null);
			Windshield(m, 0.32f, 1.35f, 0.47f, 0.92f, 0.952f, 0.655f);

			// Nose: headlights and grille on the upright panel; black bumper with amber lamps and the plate.
			const float nose = 1.99f, tail = -1.98f;
			m.DecalPair("head_e80", new Vector3(0.565f, 0.655f, nose + 0.002f), new Vector2(0.33f, 0.11f), Vector3.forward);
			m.Decal("grille_e80", new Vector3(0, 0.648f, nose + 0.002f), new Vector2(0.74f, 0.105f), Vector3.forward);
			Bumper(m, 0.25f, 0.58f, nose - 0.08f, nose + 0.08f, 1.62f);
			m.DecalPair("amber_rect", new Vector3(0.56f, 0.475f, nose + 0.081f), new Vector2(0.22f, 0.06f), Vector3.forward);
			m.Decal("plate_c", new Vector3(0, 0.33f, nose + 0.081f), new Vector2(0.3f, 0.15f), Vector3.forward);
			m.DecalPair("marker_amber", new Vector3(0.801f, 0.47f, 1.78f), new Vector2(0.12f, 0.05f), Vector3.right);

			// Tail: wide lamps with the plate on the panel between them; black bumper.
			// (inside the tail panel: it narrows to ~0.68 under its top chamfer)
			m.DecalPair("tail_e80", new Vector3(0.545f, 0.815f, tail - 0.002f), new Vector2(0.26f, 0.16f), Vector3.back);
			m.Decal("plate_c", new Vector3(0, 0.86f, tail - 0.002f), new Vector2(0.3f, 0.15f), Vector3.back);
			Bumper(m, 0.30f, 0.60f, tail - 0.09f, tail + 0.07f, -1.52f);
			m.DecalPair("marker_red", new Vector3(0.801f, 0.52f, -1.72f), new Vector2(0.12f, 0.05f), Vector3.right);

			// Sides: mirrors on the door corner, door seams (the rear one stops at the arch), crease, handles, sills.
			m.BoxPair(Sw.Black, new Vector3(0.87f, 0.95f, 0.58f), new Vector3(0.14f, 0.11f, 0.07f));
			m.BoxPair(Sw.Black, new Vector3(0.79f, 0.97f, 0.6f), new Vector3(0.06f, 0.03f, 0.05f));
			// All of them hug the skin (SkinPatchPair: tumblehome + chamfers), not boxes at a fixed x.
			foreach (float z in new[] { 0.74f, -0.20f })
				m.SkinPatchPair(Sw.Black, body, z - 0.0075f, z + 0.0075f, 0.195f, 0.99f, 0.003f);
			m.SkinPatchPair(Sw.Black, body, -1.2075f, -1.1925f, 0.65f, 0.99f, 0.003f);
			m.SkinPatchPair(Sw.Paint, body, -0.78f, 0.90f, 0.6075f, 0.6325f, 0.006f); // door moulding, between the arches
			foreach (float z in new[] { -0.08f, -0.9f })
				m.SkinPatchPair(Sw.Black, body, z - 0.07f, z + 0.07f, 0.855f, 0.885f, 0.01f);
			m.SkinPatchPair(Sw.Black, body, -0.80f, 0.90f, 0.185f, 0.275f, 0.005f); // dark sill strip
			// Rusty sills over the dark sill strip, between the arches (Sedan_Silver only: Rust.Edges).
			RustSide(m, "rust_edge_a", body, 0.004f, 0.24f, 0.17f, -0.8f, 0.9f);

			m.BoxPair(Sw.Chrome, new(.87f, .95f, .542f), new(.117f, .085f, .01f));
			m.Box(Sw.Black, new(0, 1.018f, -1.533f), new(.34f, .052f, .105f));
			m.Box(Sw.Tail, new(0, 1.02f, -1.587f), new(.29f, .031f, .01f));
			m.BoxPair(Sw.Black, new(.518f, .855f, 1.47f), new(.013f, .012f, 1.01f), Quaternion.Euler(10.07f, 0, 0));
			Wipers(m, .987f, .875f);
			var mesh = SaveMesh(m, "Sedan");
			var footprint = new Bounds(new Vector3(0, 0.7f, 0), new Vector3(1.76f, 1.4f, 4.15f));
			vehicles["Sedan_Red"] = SaveVehicle("Sedan_Red", mesh,
				Variant("Sedan_Red", new() { [Sw.Paint] = new(0.55f, 0.05f, 0.09f, 0.35f, 0.65f) }, rim: "steel"), footprint);
			vehicles["Sedan_Silver"] = SaveVehicle("Sedan_Silver", mesh,
				Variant("Sedan_Silver", new() { [Sw.Paint] = new(0.66f, 0.68f, 0.7f, 0.6f, 0.55f) }, Rust.Edges, rim: "alloy"), footprint);
			vehicles["Sedan_Navy"] = SaveVehicle("Sedan_Navy", mesh,
				Variant("Sedan_Navy", new() { [Sw.Paint] = new(0.1f, 0.14f, 0.27f, 0.35f, 0.6f) }, rim: "steel_dark"), footprint);
		}

		// ================================================================== postal van (ref MailTruck)

		private static void BuildMailVan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.32f, w = 0.2f, wx = 0.76f, zF = 1.55f, zR = -1.05f, hw = 0.93f;
			var archF = new Arch(zF, r, 0.4f, 2.5f);
			var archR = new Arch(zR, r, 0.4f, 2.5f);
			Wheels(m, r, w, wx, zF, zR, 0.2f);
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
			Windshield(m, 1.11f, 2.06f - 0.03f * 0.88f / 0.52f, 0.84f, 1.575f, 1.18f + 0.025f * 0.88f / 0.52f, 0.84f, 0.005f);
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
			vehicles["Truck_Mail"] = SaveVehicle("Truck_Mail", mesh, Variant("Truck_Mail", null, rim: "steel"), footprint);
			// Hazmat repaint (Truck_Hazmat variant, SuburbLevelsBuilder): yellow body, black band, orange stripe.
			Variant("Truck_Hazmat", new()
			{
				[Sw.White] = new(0.98f, 0.78f, 0.08f, 0f, 0.35f),
				[Sw.MailBlue] = new(0.06f, 0.06f, 0.06f, 0f, 0.3f),
				[Sw.MailRed] = new(0.95f, 0.38f, 0.05f, 0f, 0.4f),
			}, rim: "steel_white");
		}

		// ================================================================== ice-cream step van

		private static void BuildIceCreamVan(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.1f, z0 = -2.6f, z1 = 1.95f, floor = 0.6f, roof = 2.75f;
			Wheels(m, 0.42f, 0.3f, 0.98f, 1.75f, -1.45f, 0.25f);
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
			Vector3[] WindPane(float a, float b) => new Vector3[]
			{
				new(a, 1.79f, z1 + 0.032f), new(b, 1.79f, z1 + 0.032f), new(b, 2.51f, z1 + 0.032f), new(a, 2.51f, z1 + 0.032f),
			};
			m.GlassPane("windshield", Vector3.forward, WindPane(-0.89f, -0.07f), WindPane(0.07f, 0.89f));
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
			vehicles["Truck_IceCream"] = SaveVehicle("Truck_IceCream", mesh, Variant("Truck_IceCream", null, rim: "steel_white"),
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
			Wheels(m, r, w, wx, zF, zR, 0.27f, seg: 12);
			Chassis(m, 0.9f, 0.4f, 0.6f, -2.1f, 2.0f);
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.3f, 0.98f, 2.1f); // inside the nose (2.16): it hid the grille + lamps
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
				6 => edge == 3 ? null : Sw.Paint,               // windshield: the pane below
				_ => (Sw?)Sw.Paint,
			}, Sw.Paint, null);
			Windshield(m, 0.66f, 1.77f, 1.0f, 0.86f, 1.292f, 1.02f);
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

			m.MapPanels(HumveeSkin.Map);
			var mesh = SaveMesh(m, "Humvee");
			vehicles["Humvee_Olive"] = SaveVehicle("Humvee_Olive", mesh, Variant("Humvee_Olive", new()
			{
				[Sw.Paint] = new(0.3f, 0.34f, 0.2f, 0.05f, 0.25f),
				[Sw.Paint2] = new(0.24f, 0.27f, 0.16f, 0.05f, 0.2f),
				[Sw.Rim] = new(0.27f, 0.29f, 0.21f, 0.2f, 0.3f),
				[Sw.Tire] = new(0.08f, 0.08f, 0.075f, 0f, 0.05f),
			}, rim: "military_olive"), new Bounds(new Vector3(0, 0.89f, 0), new Vector3(2.18f, 1.78f, 4.66f)));
		}

		// ================================================================== MRAP (ref ArtSource/3dREFS/Mrap)

		/// <summary>
		/// MaxxPro-like MRAP, measured from the reference (L 6.57, wheelbase 3.90 like the real one, hull ±1.21, wheels
		/// r 0.57 on a ±1.25 track, roof 2.95, hood 2.2 → 2.0, turret to 3.5): tall armoured crew box on a V-ish hull
		/// (bottom 0.8), raked split windshield, long engine hood with side louvres, square arches under flat fenders,
		/// two doors per side, rear door with a window, gunner turret with shields. Two meshes: Mrap_Tan — intact, with
		/// the M2 in the turret; Mrap_Wreck — gun removed, driver door (left front) hanging open, rusty (Rust.All).
		/// Not placed on a level yet.
		/// </summary>
		private static void BuildMrap(Dictionary<string, VehicleInfo> vehicles)
		{
			var tan = new Dictionary<Sw, Swatch>
			{
				[Sw.Paint] = new(0.6f, 0.5f, 0.34f, 0.05f, 0.25f),
				[Sw.Paint2] = new(0.48f, 0.4f, 0.27f, 0.05f, 0.2f),
				[Sw.Paint3] = new(0.42f, 0.17f, 0.11f, 0.05f, 0.3f), // jerry cans
				[Sw.Rim] = new(0.5f, 0.45f, 0.34f, 0.1f, 0.25f),
				[Sw.Tire] = new(0.08f, 0.08f, 0.075f, 0f, 0.05f),
			};
			vehicles["Mrap_Tan"] = SaveVehicle("Mrap_Tan", SaveMesh(MrapMesh(armed: true, wreck: false), "Mrap"),
				Variant("Mrap_Tan", tan, rim: "military_tan"), new Bounds(new Vector3(0, 1.5f, 0.08f), new Vector3(2.92f, 3.0f, 6.62f)));

			var wreck = new Dictionary<Sw, Swatch>
			{
				[Sw.Paint] = new(0.55f, 0.48f, 0.38f, 0f, 0.15f),  // faded, dusty
				[Sw.Paint2] = new(0.42f, 0.36f, 0.28f, 0f, 0.12f),
				[Sw.Paint3] = new(0.38f, 0.2f, 0.12f, 0f, 0.1f),
				[Sw.Rim] = new(0.36f, 0.23f, 0.15f, 0f, 0.1f),    // rusty rims
				[Sw.Tire] = new(0.1f, 0.095f, 0.09f, 0f, 0.02f),
				[Sw.Glass] = new(0.17f, 0.16f, 0.14f, 0f, 0.35f),  // grimy glass
			};
			// The open driver door sticks out to x −2.06: the carving/bullet box covers it.
			vehicles["Mrap_Wreck"] = SaveVehicle("Mrap_Wreck", SaveMesh(MrapMesh(armed: false, wreck: true), "MrapWreck"),
				Variant("Mrap_Wreck", wreck, Rust.All, rim: "military_rust"), new Bounds(new Vector3(-0.29f, 1.5f, 0.08f), new Vector3(3.5f, 3.0f, 6.62f)));
		}

		private static VehicleMesh MrapMesh(bool armed, bool wreck)
		{
			var m = new VehicleMesh();
			const float r = 0.57f, w = 0.42f, wx = 1.25f, zF = 1.95f, zR = -1.95f, hw = 1.2f;
			const float belt = 2.2f, roof = 2.95f, tail = -3.2f, nose = 3.37f;
			var archF = new Arch(zF, 0.82f, 0.7f, 3.5f, flatSide: true); // the louvres and rust sit on the side above
			var archR = new Arch(zR, 0.82f, 0.7f, 3.5f, flatSide: true);
			Wheels(m, r, w, wx, zF, zR, 0.3f, seg: 12);
			Chassis(m, 0.5f, 0.7f, 0.82f, -2.9f, 3.1f); // thin frame rails under the V hull
			foreach (float z in new[] { zF, zR })
				m.Cyl(Sw.Under, Sw.Under, new Vector3(0, r, z), 0.09f, 2.1f, Vector3.right, 8); // axles
			Tub(m, wx - w * 0.5f - 0.01f, archF, 0.8f, 1.5f);
			Tub(m, wx - w * 0.5f - 0.01f, archR, 0.8f, 1.5f);
			m.BoxPair(Sw.Under, new Vector3(0.8f, 1.05f, -2.9f), new Vector3(0.4f, 0.4f, 0.5f)); // rear underside behind the arches

			// Lower hull + hood: deep bottom chamfer (the V hull), square arches. Edges: 0 bottom, 1 chamfer, 2-3 sides, 4 top.
			m.Body(new[]
				{
					new BodyKey(tail, 1.3f, belt, hw, hw, 0.3f, 0.02f),
					new BodyKey(-2.7f, 1.0f, belt, hw, hw, 0.4f, 0.02f),
					new BodyKey(-2.55f, 0.8f, belt, hw, hw, 0.45f, 0.02f),
					new BodyKey(1.7f, 0.8f, belt, hw, hw, 0.45f, 0.02f),
					new BodyKey(2.55f, 0.8f, belt, hw, hw, 0.45f, 0.06f),
					new BodyKey(2.7f, 1.0f, belt, hw, hw, 0.35f, 0.06f),
					new BodyKey(3.2f, 0.95f, 2.05f, hw, 1.15f, 0.3f, 0.12f),
					new BodyKey(nose, 1.0f, 1.95f, 1.18f, 1.1f, 0.25f, 0.12f),
				}, new[] { archF, archR }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint);

			// Crew box: upright sides, flat roof, raked windshield down to the hood. Edges: 1 side, 2 roof edge, 3 roof.
			var box = Ring3(belt, hw, roof - 0.07f, hw, roof, 1.13f);
			m.Loft(new[]
			{
				new Ring(tail, box), new Ring(1.32f, box),
				new Ring(1.7f, Ring3(belt, hw, belt + 0.001f, hw, belt + 0.002f, 1.13f)),
			}, (seg, edge) => edge == 0 ? null : Sw.Paint, Sw.Paint, null);
			// Windshield: two framed panes on the slope (z 1.32 → 1.7).
			float rake = Mathf.Atan2(1.7f - 1.32f, roof - belt) * Mathf.Rad2Deg;
			var rakeQ = Quaternion.Euler(-rake, 0, 0);
			var rakeN = rakeQ * Vector3.forward;
			var windPanes = new List<Vector3[]>();
			foreach (float s in new[] { -1f, 1f })
			{
				var c = new Vector3(s * 0.55f, 2.6f, Mathf.Lerp(1.7f, 1.32f, (2.6f - belt) / (roof - belt)));
				m.Box(Sw.Paint2, c + rakeN * 0.01f, new Vector3(1.0f, 0.66f, 0.02f), rakeQ);
				m.Box(Sw.Glass, c + rakeN * 0.022f, new Vector3(0.9f, 0.56f, 0.01f), rakeQ);
				Vector3 Corner(float x, float y) => c + rakeN * 0.03f + rakeQ * new Vector3(x, y, 0);
				windPanes.Add(new[] { Corner(-0.45f, -0.28f), Corner(0.45f, -0.28f), Corner(0.45f, 0.28f), Corner(-0.45f, 0.28f) });
			}
			m.GlassPane("windshield", rakeN, windPanes.ToArray());

			// Side windows: glass inset in a darker frame (rear cabin window, both doors).
			void Window(float side, float z0, float z1, float y0, float y1)
			{
				m.Box(Sw.Paint2, new Vector3(side * (hw + 0.006f), (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.012f, y1 - y0 + 0.1f, z1 - z0 + 0.1f));
				m.Box(Sw.Glass, new Vector3(side * (hw + 0.014f), (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.01f, y1 - y0, z1 - z0));
			}
			// Door: seams, two hinges at the front edge, handle; the window on it.
			void Door(float side, float z0, float z1)
			{
				float x = side * (hw + 0.008f);
				m.Box(Sw.Black, new Vector3(x, 2.05f, z0), new Vector3(0.012f, 1.6f, 0.015f));
				m.Box(Sw.Black, new Vector3(x, 2.05f, z1), new Vector3(0.012f, 1.6f, 0.015f));
				m.Box(Sw.Black, new Vector3(x, 1.25f, (z0 + z1) * 0.5f), new Vector3(0.012f, 0.015f, z1 - z0));
				m.Box(Sw.Black, new Vector3(x, 2.85f, (z0 + z1) * 0.5f), new Vector3(0.012f, 0.015f, z1 - z0));
				foreach (float y in new[] { 1.55f, 2.45f })
					m.Box(Sw.Paint2, new Vector3(side * (hw + 0.025f), y, z1 - 0.05f), new Vector3(0.04f, 0.14f, 0.08f));
				m.Box(Sw.Black, new Vector3(side * (hw + 0.02f), 2.05f, z0 + 0.12f), new Vector3(0.03f, 0.04f, 0.16f));
				m.Box(Sw.Black, new Vector3(side * (hw + 0.05f), 0.98f, (z0 + z1) * 0.5f), new Vector3(0.14f, 0.04f, z1 - z0 - 0.2f)); // step
				Window(side, z0 + 0.1f, z1 - 0.15f, 2.31f, 2.72f);
			}
			foreach (float s in new[] { -1f, 1f })
			{
				Window(s, -2.14f, -1.25f, 2.39f, 2.77f);
				Door(s, -1.02f, -0.06f);
				if (!(wreck && s < 0f)) Door(s, 0.52f, 1.4f);
			}
			if (wreck)
			{
				// Driver door hanging open on its front hinges: dark doorway with the seat back, door slab swung out 70°.
				m.Box(Sw.Black, new Vector3(-hw - 0.004f, 2.05f, 0.96f), new Vector3(0.008f, 1.58f, 0.86f));
				m.Box(Sw.Plastic, new Vector3(-hw - 0.009f, 1.9f, 0.62f), new Vector3(0.006f, 0.6f, 0.12f));
				var q = Quaternion.Euler(0, 70f, 0);
				var hinge = new Vector3(-hw - 0.04f, 0, 1.4f);
				Vector3 P(float outward, float y, float back) => hinge + q * new Vector3(-outward, 0, -back) + Vector3.up * y;
				var outN = q * Vector3.left;
				m.Box(Sw.Paint, P(0f, 2.05f, 0.44f), new Vector3(0.08f, 1.58f, 0.86f), q);
				m.Box(Sw.Paint2, P(-0.045f, 1.85f, 0.44f), new Vector3(0.01f, 1.0f, 0.7f), q);              // inner trim
				m.Box(Sw.Paint2, P(0.045f, 2.515f, 0.47f), new Vector3(0.012f, 0.51f, 0.73f), q);           // window frame
				m.Box(Sw.Glass, P(0.052f, 2.515f, 0.47f), new Vector3(0.01f, 0.41f, 0.63f), q);
				m.Box(Sw.Black, P(0.05f, 2.05f, 0.76f), new Vector3(0.03f, 0.04f, 0.16f), q);               // handle
				m.Decal("rust_edge_b", P(0.042f, 1.42f, 0.44f), new Vector2(0.84f, 0.32f), outN);
				m.Decal("rust_spot_c", P(0.042f, 1.95f, 0.3f), new Vector2(0.32f, 0.27f), outN);
				m.Box(Sw.Black, new Vector3(-hw - 0.05f, 0.98f, 0.96f), new Vector3(0.14f, 0.04f, 0.66f));  // step
			}

			// Roof: amber beacon, antenna base; turret ring with front and side shields.
			m.Cyl(Sw.Black, Sw.Amber, new Vector3(-1.0f, roof + 0.06f, -1.72f), 0.08f, 0.12f, Vector3.up, 8);
			m.Box(Sw.Black, new Vector3(1.0f, roof + 0.04f, -2.9f), new Vector3(0.08f, 0.08f, 0.08f));
			m.Cyl(Sw.Black, null, new Vector3(1.0f, roof + 0.7f, -2.9f), 0.012f, 1.3f, Vector3.up, 4);
			m.Cyl(Sw.Paint2, Sw.Paint2, new Vector3(0, roof + 0.06f, 0f), 0.62f, 0.12f, Vector3.up, 16);
			var lean = Quaternion.Euler(-12f, 0, 0);
			foreach (float s in new[] { -1f, 1f })
			{
				m.Box(Sw.Paint, new Vector3(s * 0.34f, roof + 0.3f, 0.58f), new Vector3(0.44f, 0.56f, 0.04f), lean); // front shield halves
				m.Box(Sw.Paint, new Vector3(s * 0.58f, roof + 0.3f, -0.05f), new Vector3(0.04f, 0.5f, 1.2f));        // side shields
				m.Box(Sw.Paint, new Vector3(s * 0.5f, roof + 0.3f, -0.72f), new Vector3(0.2f, 0.5f, 0.04f));         // rear corners
			}
			m.Box(Sw.Paint, new Vector3(0, roof + 0.5f, 0.62f), new Vector3(0.24f, 0.16f, 0.04f), lean); // bridge over the gun slot
			if (armed)
			{
				// M2 on a pintle: receiver, ribbed barrel jacket, barrel, spade grips, ammo can.
				m.Cyl(Sw.Black, null, new Vector3(0, roof + 0.2f, 0.25f), 0.04f, 0.3f, Vector3.up, 6);
				m.Box(Sw.Black, new Vector3(0, roof + 0.39f, 0.32f), new Vector3(0.2f, 0.18f, 0.7f));
				m.Cyl(Sw.Black, Sw.Black, new Vector3(0, roof + 0.4f, 0.85f), 0.05f, 0.35f, Vector3.forward, 8);
				m.Cyl(Sw.Black, Sw.Black, new Vector3(0, roof + 0.4f, 1.45f), 0.025f, 0.9f, Vector3.forward, 6);
				m.Box(Sw.Black, new Vector3(0, roof + 0.4f, 1.9f), new Vector3(0.07f, 0.07f, 0.06f));
				m.BoxPair(Sw.Black, new Vector3(0.07f, roof + 0.36f, -0.1f), new Vector3(0.03f, 0.14f, 0.05f));
				m.Box(Sw.Plastic, new Vector3(-0.2f, roof + 0.36f, 0.3f), new Vector3(0.12f, 0.2f, 0.28f));
			}

			// Hood: raised centre panel, louvred sides, lamps on the front corners.
			m.Box(Sw.Paint, new Vector3(0, belt + 0.02f, 2.15f), new Vector3(1.2f, 0.04f, 1.0f));
			for (int i = 0; i < 6; i++)
				m.BoxPair(Sw.Black, new Vector3(hw + 0.006f, 1.68f + i * 0.08f, 2.27f), new Vector3(0.012f, 0.025f, 1.05f));
			foreach (float s in new[] { -1f, 1f })
				m.Cyl(Sw.Black, Sw.Head, new Vector3(s * 0.98f, 2.12f, 3.12f), 0.08f, 0.1f, Vector3.forward, 8);
			// Front: vent panels, bumper with shackles.
			m.DecalPair("grille_humvee", new Vector3(0.8f, 1.6f, nose + 0.003f), new Vector2(0.5f, 0.3f), Vector3.forward);
			m.DecalPair("grille_humvee", new Vector3(0.8f, 1.2f, nose + 0.003f), new Vector2(0.5f, 0.18f), Vector3.forward);
			m.DecalPair("amber_rect", new Vector3(0.35f, 1.6f, nose + 0.003f), new Vector2(0.14f, 0.07f), Vector3.forward);
			m.BoxMinMax(Sw.Black, new Vector3(-1.22f, 0.82f, nose - 0.1f), new Vector3(1.22f, 1.02f, nose + 0.12f));
			m.BoxPair(Sw.Paint2, new Vector3(0.5f, 0.92f, nose + 0.15f), new Vector3(0.06f, 0.1f, 0.08f));

			// Flat fenders over the square arches, mud flaps behind the wheels, mirrors on long arms.
			foreach (float z in new[] { zF, zR })
				m.BoxPair(Sw.Paint, new Vector3(1.215f, 1.55f, z), new Vector3(0.53f, 0.06f, 1.4f));
			m.BoxPair(Sw.Black, new Vector3(1.25f, 1.05f, zR - 0.72f), new Vector3(0.42f, 0.7f, 0.02f));
			m.BoxPair(Sw.Black, new Vector3(1.33f, 2.5f, 1.42f), new Vector3(0.26f, 0.03f, 0.03f));
			m.BoxPair(Sw.Black, new Vector3(1.47f, 2.45f, 1.4f), new Vector3(0.04f, 0.3f, 0.18f));

			// Rear: door with a window, stowage box, lights, step bumper; jerry cans on the left rear corner.
			m.Box(Sw.Black, new Vector3(0.07f, 2.03f, tail - 0.006f), new Vector3(1.28f, 1.64f, 0.004f));
			m.Box(Sw.Paint, new Vector3(0.07f, 2.03f, tail - 0.01f), new Vector3(1.24f, 1.6f, 0.008f));
			m.Box(Sw.Paint2, new Vector3(0.07f, 2.33f, tail - 0.016f), new Vector3(1.1f, 0.6f, 0.008f));
			m.Box(Sw.Glass, new Vector3(0.07f, 2.33f, tail - 0.022f), new Vector3(1.0f, 0.5f, 0.006f));
			m.Box(Sw.Black, new Vector3(0.55f, 1.85f, tail - 0.03f), new Vector3(0.04f, 0.3f, 0.04f));
			m.Box(Sw.Paint, new Vector3(-0.95f, 2.4f, tail - 0.07f), new Vector3(0.36f, 0.6f, 0.14f));
			m.DecalPair("tail_humvee", new Vector3(0.82f, 1.42f, tail - 0.004f), new Vector2(0.18f, 0.14f), Vector3.back);
			m.BoxMinMax(Sw.Black, new Vector3(-1.1f, 1.12f, tail - 0.12f), new Vector3(1.1f, 1.3f, tail));
			foreach (float z in new[] { -2.97f, -2.71f })
			{
				m.Box(Sw.Paint3, new Vector3(-hw - 0.08f, 2.27f, z), new Vector3(0.14f, 0.46f, 0.24f));
				m.Box(Sw.Black, new Vector3(-hw - 0.16f, 2.27f, z), new Vector3(0.02f, 0.5f, 0.04f));
			}

			// Rust (shown on Rust variants only): hull bottoms, rear corners, the rear door; patches on doors, hood, roof.
			const float rx = hw + 0.004f;
			RustSide(m, "rust_edge_b", rx, 1.25f, 0.34f, -1.2f, 0.45f);
			RustSide(m, "rust_edge_a", rx, 1.25f, 0.28f, -3.18f, -2.68f);
			RustSide(m, "rust_edge_a", rx, 1.25f, 0.25f, 2.68f, 3.15f);
			RustEnd(m, "rust_edge_b", tail - 0.016f, -1f, 1.23f, 0.3f, 0.6f);
			m.Decal("rust_spot_b", new Vector3(rx, 1.85f, -0.55f), new Vector2(0.55f, 0.42f), Vector3.right);
			m.Decal("rust_spot_c", new Vector3(rx, 1.45f, 2.4f), new Vector2(0.4f, 0.3f), Vector3.right);
			m.Decal("rust_spot_a", new Vector3(-rx, 1.75f, -1.9f), new Vector2(0.3f, 0.38f), Vector3.left);
			m.Decal("rust_spot_c", new Vector3(-rx, 1.8f, 2.1f), new Vector2(0.38f, 0.32f), Vector3.left);
			m.DecalOn("rust_spot_b", new Vector3(0.86f, belt + 0.004f, 2.3f), new Vector2(0.4f, 0.3f), Vector3.up, Vector3.forward, 30f);
			m.DecalOn("rust_spot_c", new Vector3(-0.6f, roof + 0.004f, -1.5f), new Vector2(0.5f, 0.42f), Vector3.up, Vector3.forward, -40f);
			m.DecalOn("rust_spot_a", new Vector3(0.5f, roof + 0.004f, -2.6f), new Vector2(0.4f, 0.5f), Vector3.up, Vector3.forward, 75f);
			m.Decal("rust_spot_a", new Vector3(rx, 1.75f, -2.45f), new Vector2(0.32f, 0.4f), Vector3.right);
			m.Decal("rust_spot_b", new Vector3(-rx, 1.95f, -0.45f), new Vector2(0.5f, 0.38f), Vector3.left);
			m.Decal("rust_spot_c", new Vector3(rx, 2.0f, 0.9f), new Vector2(0.34f, 0.28f), Vector3.right);
			m.Decal("rust_spot_a", new Vector3(-0.35f, 1.62f, tail - 0.016f), new Vector2(0.3f, 0.36f), Vector3.back);
			foreach (float s in new[] { -1f, 1f })
				m.DecalOn("rust_spot_b", new Vector3(s * 1.2f, 1.584f, zF + 0.3f), new Vector2(0.42f, 0.32f), Vector3.up, Vector3.forward, s * 20f); // fender tops
			return m;
		}

		// ================================================================== parts

		private static Vector2 V(float z, float y) => new(z, y);

		/// <summary>Greenhouse ring: belt point, roof-edge point, roof point (right half).</summary>
		private static Vector2[] Ring3(float belt, float hwBelt, float rail, float hwRail, float roof, float hwRoof) =>
			new[] { new Vector2(hwBelt, belt), new Vector2(hwRail, rail), new Vector2(hwRoof, roof) };

		/// <summary>Four <see cref="VehicleMesh.Wheel"/>s (tyre with a shoulder, dished rim, hub cap, optional whitewall). Always with the
		/// inner face: from low and from the side the empty tyre showed the street through it.</summary>
		private static void Wheels(VehicleMesh m, float r, float w, float x, float zF, float zR, float rimR,
			float whitewall = 0f, int seg = 10, bool back = true)
		{
			foreach (float z in new[] { zF, zR })
				foreach (float side in new[] { -1f, 1f })
					m.Wheel(new Vector3(side * x, r, z), r, w, side, Sw.Tire, rimR, whitewall, seg, back);
		}

		/// <summary>Dark underbody block (no bottom face), so the gap under the body doesn't show the far side.</summary>
		private static void Chassis(VehicleMesh m, float hw, float y0, float y1, float z0, float z1) =>
			m.Box(Sw.Under, new Vector3(0, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(hw * 2f, y1 - y0, z1 - z0), null, Vector3.down);

		/// <summary>
		/// Black wrap-around bumper: a bar across the end (z0..z1, y0..y1, half width 0.78, outer face narrower and
		/// lower-chamfered) and side wings back to
		/// <paramref name="wingEnd"/> (just clear of the arch).
		/// </summary>
		private static void Bumper(VehicleMesh m, float y0, float y1, float z0, float z1, float wingEnd)
		{
			// Bar with a softened outer face: the last 6 cm stand narrower and shorter (chamfered lower edge).
			bool front = wingEnd > 0f;
			float lip = 0.06f, inner = front ? z1 - lip : z0 + lip;
			m.BoxMinMax(Sw.Plastic, new Vector3(-0.78f, y0, front ? z0 : inner), new Vector3(0.78f, y1, front ? inner : z1));
			m.BoxMinMax(Sw.Plastic, new Vector3(-0.72f, y0 + 0.1f, front ? inner : z0), new Vector3(0.72f, y1 - 0.03f, front ? z1 : inner));
			float near = front ? z0 : z1;
			float a = Mathf.Min(near, wingEnd), b = Mathf.Max(near, wingEnd);
			foreach (float side in new[] { -1f, 1f })
				m.BoxMinMax(Sw.Plastic, new Vector3(side > 0 ? 0.70f : -0.815f, y0 + 0.02f, a),
					new Vector3(side > 0 ? 0.815f : -0.70f, y1 - 0.02f, b));
		}

		/// <summary>Dark wheel well behind the tyres (inboard of them), up to the arch top.</summary>
		private static void Tub(VehicleMesh m, float inner, Arch a, float y0, float y1, float zMax = float.MaxValue) =>
			m.BoxMinMax(Sw.Under, new Vector3(-inner, y0, a.Z - a.Radius), new Vector3(inner, y1, Mathf.Min(a.Z + a.Radius, zMax)));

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
		private static Material Variant(string name, Dictionary<Sw, Swatch> overrides, Rust rust = Rust.None,
			string rim = "steel", params string[] liveries)
		{
			string matName = $"Veh_{name}";
			BuiltMaterials.Add(matName);
			return VehicleMesh.PaletteMaterial(MatFolder, PaletteFolder, matName, BasePalette(), overrides, rust, rim, liveries,
				name == "Humvee_Olive" ? HumveeSkin.Paint : null);
		}

		/// <summary>
		/// Rust strip (atlas item rust_edge_a/b, bottom of the picture on <paramref name="y0"/>) chained along a side
		/// face at |x| = <paramref name="x"/> from <paramref name="z0"/> to <paramref name="z1"/>, both sides (or only the
		/// side whose sign is <paramref name="onlySide"/>), in equal
		/// pieces close to the item's aspect (the items wrap along U, so the pieces join without a seam).
		/// Shows only on variants built with Rust.Edges.
		/// </summary>
		private static void RustSide(VehicleMesh m, string id, float x, float y0, float h, float z0, float z1, float onlySide = 0f)
		{
			float aspect = id == "rust_edge_b" ? 3f : 4f;
			int n = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / (h * aspect)));
			float len = (z1 - z0) / n;
			foreach (float side in new[] { -1f, 1f })
				if (onlySide == 0f || Mathf.Sign(onlySide) == side)
				for (int i = 0; i < n; i++)
					m.Decal(id, new Vector3(side * x, y0 + h * 0.5f, z0 + len * (i + 0.5f)), new Vector2(len, h), new Vector3(side, 0, 0));
		}

		/// <summary>
		/// <see cref="RustSide(VehicleMesh,string,float,float,float,float,float,float)"/> wrapped onto a lower body's skin
		/// (<see cref="VehicleMesh.SkinDecal"/>: follows the tumblehome and the bottom chamfer), <paramref name="t"/> off it.
		/// </summary>
		private static void RustSide(VehicleMesh m, string id, BodyKey[] body, float t, float y0, float h, float z0, float z1,
			float onlySide = 0f)
		{
			float aspect = id == "rust_edge_b" ? 3f : 4f;
			int n = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / (h * aspect)));
			float len = (z1 - z0) / n;
			foreach (float side in new[] { -1f, 1f })
				if (onlySide == 0f || Mathf.Sign(onlySide) == side)
				for (int i = 0; i < n; i++)
					m.SkinDecal(id, body, side, z0 + len * i, z0 + len * (i + 1), y0, y0 + h, t);
		}

		/// <summary>Rust strip across an end face (z = <paramref name="z"/>, facing <paramref name="normalZ"/>), x ±halfWidth.</summary>
		private static void RustEnd(VehicleMesh m, string id, float z, float normalZ, float y0, float h, float halfWidth)
		{
			float aspect = id == "rust_edge_b" ? 3f : 4f;
			int n = Mathf.Max(1, Mathf.RoundToInt(halfWidth * 2f / (h * aspect)));
			float len = halfWidth * 2f / n;
			for (int i = 0; i < n; i++)
				m.Decal(id, new Vector3(-halfWidth + len * (i + 0.5f), y0 + h * 0.5f, z), new Vector2(len, h), new Vector3(0, 0, normalZ));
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
		private static VehicleInfo SaveVehicle(string name, Mesh mesh, Material mat, Bounds footprint,
			System.Action<GameObject> extra = null)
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
				extra?.Invoke(go);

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
