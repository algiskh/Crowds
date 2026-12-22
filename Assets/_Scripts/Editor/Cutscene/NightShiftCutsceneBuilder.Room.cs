using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The sets of "Ночная смена": the inside of the diner (the front half of the shell in DineryLevelBuilder, one window longer than it is outside: door at x = 10.5, windows
	// from 1.3 to 2.5 m every 1.5 m; the swing doors to the kitchen at x = −1.5), and what is seen beyond the lot: a mountain and the
	// sewage plant.
	public static partial class NightShiftCutsceneBuilder
	{
		private const float X0 = -1.5f, X1 = 10.5f, HalfZ = 5f, Ceiling = 2.95f, TableY = 0.765f, WallT = 0.12f;
		private const float KitchenZ = -2.2f, KitchenW = 1.5f, KitchenH = 2.15f;
		private const float NearBoothX = 3.2f; // the middle one of the booths at −Z
		private const float LastBoothX = 9.2f; // behind Hale's, at the front windows
		private const float BrokenTableX = 4.2f; // the booth without Hale: its table hangs from the wall on a broken leg

		private static Transform _nearSide; // the wall at −Z: taken out when the camera looks through it

		private static Material Lit(string name, Color color, float smoothness, float metallic = 0f, string texture = null, float perMetre = 1f)
		{
			var m = Own(name, "Universal Render Pipeline/Lit");
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Smoothness", smoothness);
			m.SetFloat("_Metallic", metallic);
			m.SetTexture("_BaseMap", texture == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(texture));
			m.SetTextureScale("_BaseMap", Vector2.one * perMetre);
			m.SetFloat("_EnvironmentReflections", 0f);
			m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			EditorUtility.SetDirty(m);
			return OrderSurfaces.Dress(m);
		}

		private static Material Glow(string name, Color color)
		{
			var m = Own(name, "Universal Render Pipeline/Unlit");
			m.SetColor("_BaseColor", color);
			EditorUtility.SetDirty(m);
			return m;
		}

		private static Vector3 V3(float x, float y, float z) => new(x, y, z);

		private static GameObject Soft(string name, Transform parent, Material m, Vector3 position, Vector3 size, float radius, Vector3 euler = default)
		{
			var go = Child(parent, name).gameObject;
			go.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(euler));
			go.AddComponent<MeshFilter>().sharedMesh = _soft.RoundedBox(size, radius, 1);
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = m;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			return go;
		}

		private static void Between(Transform parent, Material m, float x0, float x1, float y0, float y1, float z0, float z1) =>
			Soft("Wall", parent, m, V3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), V3(x1 - x0, y1 - y0, z1 - z0), 0.004f);

		private static void Tube(Transform parent, Material m, Vector3 at, float diameter, float height) =>
			Primitive(PrimitiveType.Cylinder, "Tube", parent, m, at, Quaternion.identity, V3(diameter, height, diameter));

		private static void NoShadow(GameObject go) => go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

		// ================================================================== inside

		private static void BuildRoom()
		{
			Material cream = Lit("Diner_WallCream", new Color(0.62f, 0.56f, 0.44f), 0.25f), red = Lit("Diner_Vinyl", new Color(0.46f, 0.035f, 0.04f), 0.55f),
				steel = Lit("Diner_InSteel", new Color(0.5f, 0.52f, 0.55f), 0.62f, 0.6f), dark = Lit("Diner_Dark", new Color(0.05f, 0.05f, 0.055f), 0.4f),
				tile = Lit("Diner_InTile", new Color(0.75f, 0.75f, 0.72f), 0.55f, 0f, LevelTextures.TileWhite, 0.8f),
				ceiling = Lit("Diner_Ceiling", new Color(0.34f, 0.32f, 0.29f), 0.1f);

			// Still things are baked into single meshes, one submesh per material.
			var shell = new GameObject("ShellTemp").transform;
			shell.position = _room.position;
			const float t = WallT, door0 = KitchenZ - KitchenW * 0.5f, door1 = KitchenZ + KitchenW * 0.5f;
			Between(shell, ceiling, X0 - t, X1 + t, Ceiling, Ceiling + 0.1f, -HalfZ - t, HalfZ + t);
			Material black = Lit("Diner_FloorBlack", new Color(0.045f, 0.045f, 0.05f), 0.6f), light = Lit("Diner_FloorWhite", new Color(0.56f, 0.54f, 0.48f), 0.6f);
			Between(shell, light, X0 - 2f, X1 + t, -0.1f, 0f, -HalfZ - t, HalfZ + t);
			for (int i = 0; i < 24; i++)
				for (int k = 0; k < 20; k++)
					if ((i + k) % 2 == 0)
						Primitive(PrimitiveType.Quad, "Tile", shell, black, V3(X0 + (i + 0.5f) * 0.5f, 0.002f, -HalfZ + (k + 0.5f) * 0.5f), Quaternion.Euler(90f, 0f, 0f), V3(0.5f, 0.5f, 1f));
			// The back wall with the opening to the kitchen, the dark of the kitchen behind it.
			Between(shell, tile, X0 - t, X0, 0f, Ceiling, -HalfZ, door0);
			Between(shell, tile, X0 - t, X0, 0f, Ceiling, door1, HalfZ);
			Between(shell, tile, X0 - t, X0, KitchenH, Ceiling, door0, door1);
			foreach (float z in new[] { door0, door1 })
				Between(shell, steel, X0 - t - 0.02f, X0 + 0.03f, 0f, KitchenH + 0.06f, z - 0.05f, z + 0.05f);
			Between(shell, dark, X0 - 2.1f, X0 - 2f, 0f, Ceiling, -HalfZ, 0f);
			Between(shell, dark, X0 - 2f, X0 - t, 0f, Ceiling, door0 - 0.6f, door0 - 0.5f);
			Between(shell, dark, X0 - 2f, X0 - t, 0f, Ceiling, door1 + 0.5f, door1 + 0.6f);
			Between(shell, dark, X0 - 2f, X0 - t, Ceiling - 0.1f, Ceiling, door0 - 0.5f, door1 + 0.5f);
			LongWall(shell, 1f, cream, red, steel);
			// The front: windows on both sides of the door, nothing over them; one pane is shot out (BrokenWindow).
			foreach (float s in new[] { -1f, 1f })
			{
				float z0 = s > 0f ? 1.3f : -HalfZ, z1 = s > 0f ? HalfZ : -1.3f;
				Between(shell, red, X1, X1 + t, 0f, 0.95f, z0, z1);
				Between(shell, cream, X1, X1 + t, 0.95f, 1.3f, z0, z1);
				Between(shell, cream, X1, X1 + t, 2.5f, Ceiling, z0, z1);
				for (int i = 0; i < 4; i++)
				{
					float z = Mathf.Lerp(z0, z1, i / 3f);
					Between(shell, steel, X1 - 0.01f, X1 + t, 1.3f, 2.5f, z - 0.05f, z + 0.05f);
				}
				Between(shell, steel, X1, X1 + t, 0f, 2.2f, s > 0f ? 0.95f : -1.3f, s > 0f ? 1.3f : -0.95f);
			}
			Between(shell, cream, X1, X1 + t, 2.2f, Ceiling, -1.3f, 1.3f);
			Counter(shell, red, steel, DinerProps.TableTop, dark);
			Booths(shell, DinerProps.Vinyl, steel, DinerProps.TableTop);
			FrontDoors(shell, steel, DinerProps.Vinyl);
			VenueKit.Combine(shell.gameObject, _room, "Cutscene_NightShift_Shell", true);

			_nearSide = Child(_room, "NearSide");
			var near = new GameObject("NearTemp").transform;
			near.position = _room.position;
			LongWall(near, -1f, cream, red, steel);
			Booth(near, NearBoothX, -1f, DinerProps.Vinyl, steel, DinerProps.TableTop); // in the way of that camera too
			VenueKit.Combine(near.gameObject, _nearSide, "Cutscene_NightShift_Near", true);

			ShelfBottles(_room);
			TableBottles(_room, _nearSide);
			KitchenDoors(steel, dark);
			Lights();
			Crockery();
			Blood();
			Holes();
			Policeman();
		}

		// Stray shots below the windows.
		private static void Holes()
		{
			BulletMarks.Ensure();
			var root = Child(_room, "BulletHoles");
			int n = 0;
			foreach (var (x, y) in new[] { (1.95f, 1.12f), (2.2f, 0.74f), (2.55f, 1.05f), (2.75f, 0.52f), (5.45f, 1.14f), (8.2f, 0.82f), (8.42f, 1.16f), (8.7f, 0.6f), (10.1f, 1.1f) })
				BulletMarks.Hole(root, V3(x, y, HalfZ), Vector3.back, n++);
			foreach (var (z, y) in new[] { (-2.1f, 1.13f), (-1.75f, 0.78f), (-2.35f, 0.62f), (1.6f, 1.1f), (2.05f, 0.7f), (2.7f, 1.04f), (3.05f, 0.5f) })
				BulletMarks.Hole(root, V3(X1, y, z), Vector3.left, n++);
		}

		// The glass front doors from the inside, shut and jammed with a chair under their push bars (Jody let Ray in at the back).
		private static void FrontDoors(Transform parent, Material steel, Material vinyl)
		{
			const float x = X1 + 0.04f, bar = 0.9f, barX = X1 - 0.045f;
			var glass = Child(_room, "DoorGlass");
			foreach (float s in new[] { -1f, 1f })
			{
				foreach (float z in new[] { 0.035f, 0.915f })
					Soft("Stile", parent, steel, V3(x, 1.1f, s * z), V3(0.05f, 2.2f, 0.07f), 0.006f);
				Soft("TopRail", parent, steel, V3(x, 2.15f, s * 0.475f), V3(0.05f, 0.1f, 0.88f), 0.006f);
				Soft("Kick", parent, steel, V3(x, 0.15f, s * 0.475f), V3(0.05f, 0.3f, 0.88f), 0.006f);
				NoShadow(Primitive(PrimitiveType.Quad, "Glass", glass, DinerProps.DoorGlass, V3(x, 1.2f, s * 0.475f), Quaternion.Euler(0f, 90f, 0f), V3(0.81f, 1.8f, 1f)));
				if (s > 0f) // cracked, on the level too (DineryLevelBuilder.StoryDoors)
					NoShadow(Primitive(PrimitiveType.Quad, "Cracks", glass, DinerProps.CrackedDoor, V3(x - 0.004f, 1.2f, s * 0.475f), Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 90f), V3(1.8f, 0.81f, 1f)));
				// The push bar across the leaf on two brackets.
				Soft("PushBar", parent, steel, V3(barX, bar, s * 0.475f), V3(0.035f, 0.035f, 0.78f), 0.012f);
				foreach (float z in new[] { 0.12f, 0.83f })
					Soft("Bracket", parent, steel, V3((barX + x) * 0.5f, bar, s * z), V3(x - barX, 0.03f, 0.03f), 0.004f);
			}

			// A diner chair turned to the room, tipped back on its back legs: the top of its back under both bars.
			const float tilt = 20f, back = 0.95f;
			var chair = Child(parent, "Chair");
			var turn = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(-tilt, 0f, 0f);
			var pivot = V3(barX - 0.0175f - 0.015f - back * Mathf.Sin(tilt * Mathf.Deg2Rad), 0f, 0f); // the feet of the back legs
			chair.SetLocalPositionAndRotation(pivot - turn * V3(0f, 0f, -0.18f), turn);
			foreach (float sx in new[] { -1f, 1f })
			{
				foreach (float sz in new[] { -1f, 1f })
					Tube(chair, steel, V3(sx * 0.18f, 0.22f, sz * 0.18f), 0.025f, 0.44f);
				Tube(chair, steel, V3(sx * 0.18f, (0.44f + back) * 0.5f, -0.2f), 0.025f, back - 0.44f); // the back posts
			}
			Soft("Seat", chair, vinyl, V3(0f, 0.475f, 0f), V3(0.44f, 0.07f, 0.44f), 0.025f);
			Soft("BackPad", chair, vinyl, V3(0f, 0.75f, -0.2f), V3(0.42f, 0.3f, 0.06f), 0.025f);
			Soft("TopRail", chair, steel, V3(0f, back - 0.015f, -0.2f), V3(0.42f, 0.03f, 0.03f), 0.01f);
		}

		// Blood: under Hale and on his seat, drops of it from the door to his booth, by the broken window and the kitchen.
		// One mesh of quads on the 4 × 4 atlas Sprites/Blood.png.
		private static void Blood()
		{
			var v = new System.Collections.Generic.List<Vector3>();
			var n = new System.Collections.Generic.List<Vector3>();
			var uv = new System.Collections.Generic.List<Vector2>();
			var t = new System.Collections.Generic.List<int>();
			int k = 0;
			void Stain(Vector3 at, Quaternion turn, float size, int cell)
			{
				int first = v.Count, column = cell % 4, row = cell / 4;
				foreach (var (a, b) in new[] { (-.5f, -.5f), (-.5f, .5f), (.5f, .5f), (.5f, -.5f) })
				{
					v.Add(at + turn * V3(a * size, 0f, b * size));
					n.Add(turn * Vector3.up);
					uv.Add(new Vector2(column + .5f + a, 3 - row + .5f + b) * .25f);
				}
				t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
			}
			// On the floor every stain a little above the one before (the tiles stand 2 mm proud, the crockery decals up to 6 mm).
			void Floor(float x, float z, float size, int cell) => Stain(V3(x, 0.0075f + 0.0004f * k++, z), Quaternion.Euler(0f, x * 83f + z * 41f, 0f), size, cell);
			Floor(6.95f, 3.62f, 1.9f, 10); // the pool under him: the table drips into it (Drip)
			Floor(DripX, DripZ - 0.12f, 1.05f, 10);
			Floor(7.35f, 3.55f, 0.55f, 5);
			Floor(6.55f, 2.75f, 0.4f, 1);
			for (int i = 0; i < 11; i++) // drops: he came in from the front, holding his side
				Floor(Mathf.Lerp(9.7f, 6.2f, i / 10f) + 0.12f * Mathf.Sin(i * 2.1f), Mathf.Lerp(0.3f, 2.4f, i / 10f), 0.22f + 0.05f * (i % 3), 12 + i % 4);
			Floor(9.75f, -3.05f, 0.95f, 2);
			Floor(LastBoothX - 0.65f, 3.0f, 0.8f, 10); // under the policeman's hand
			Floor(LastBoothX - 0.1f, 3.75f, 0.6f, 5);
			Floor(2.35f, -1.35f, 0.8f, 7);
			Floor(-0.85f, -2.05f, 0.65f, 9);
			Floor(3.6f, 3.0f, 0.6f, 6);
			// His seat: on the cushion and running down its front.
			Stain(V3(7.42f, 0.437f, 3.75f), Quaternion.Euler(0f, 30f, 0f), 0.42f, 3);
			Stain(V3(7.198f, 0.3f, 3.8f), Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 90f, 0f), 0.3f, 11);
			// On the table, where his hand was: a smear between the case and the plate, a few drops to the edge.
			Stain(V3(6.8f, TableY + 0.0015f, 3.72f), Quaternion.Euler(0f, 70f, 0f), 0.34f, 5);
			Stain(V3(6.98f, TableY + 0.002f, 3.98f), Quaternion.Euler(0f, 200f, 0f), 0.2f, 13);
			// It ran from under his arm to the edge at the aisle and over it: there it drips.
			Stain(V3(DripX, TableY + 0.0025f, DripZ + 0.137f), Quaternion.identity, 0.42f, 5);
			var mesh = new Mesh { name = "Blood" };
			mesh.SetVertices(v);
			mesh.SetNormals(n);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateBounds();
			var go = Child(_room, "Blood").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = _soft.Keep(mesh);
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = TunnelLevelBuilder.BloodMaterial();
			r.shadowCastingMode = ShadowCastingMode.Off;
		}

		// The end of Hale's table at the aisle (Booth: the steel edge), and the spot on it where the blood drips.
		private const float TableEdgeZ = 4.08f - 0.8075f, DripX = 6.77f, DripZ = TableEdgeZ + 0.008f;

		// Blood drips from the lower edge of the table into the pool on the floor, all the time we are inside, slower once he is dead.
		private static CutsceneDrip Drip()
		{
			const float under = TableY - 0.04f, pool = 0.009f, height = under - pool;
			var root = Child(_room, "Drip");
			root.localPosition = V3(DripX, under, DripZ);
			// Unlit: it falls in the shadow of the table, a lit one can't be seen there.
			var blood = Glow("Diner_BloodDrop", new Color(0.36f, 0.012f, 0.014f));
			Transform Ball(string name)
			{
				var ball = Primitive(PrimitiveType.Sphere, name, root, blood, Vector3.zero, Quaternion.identity, Vector3.one * 0.01f);
				NoShadow(ball);
				ball.SetActive(false);
				return ball.transform;
			}
			// Over the steel edge it runs in two threads.
			foreach (var (x, long_) in new[] { (0f, 0.04f), (0.021f, 0.026f) })
				NoShadow(Primitive(PrimitiveType.Sphere, "Run", root, blood, V3(x, 0.042f - long_ * 0.5f, TableEdgeZ - DripZ), Quaternion.identity, V3(0.011f, long_, 0.006f)));
			var drop = Ball("Drop");
			var splash = new Transform[6];
			for (int i = 0; i < splash.Length; i++)
				splash[i] = Ball("Splash");

			// Uneven, but the same in every build. One falls into the silence after his last words.
			float fall = CutsceneDrip.Fall(height), last = T.Dies + 1.25f - fall;
			var times = new System.Collections.Generic.List<float>();
			float[] gaps = { 2.1f, 2.6f, 1.9f, 2.9f, 2.3f };
			for (float t = last; t > T.Enter; t -= gaps[times.Count % gaps.Length])
				times.Add(t);
			times.Reverse();
			for (float t = last + 3.1f; t + fall < T.Dawn - 0.4f; t += 3.4f + 0.3f * (times.Count % 3))
				times.Add(t);
			for (int i = 0; i < times.Count; i++)
			{
				// Louder the nearer the camera is to the table.
				float lands = times[i] + fall;
				float volume = lands < T.Hale ? 0.1f : lands < T.Bite ? 0.34f : lands < T.Plan ? 0.22f : lands < T.Dead ? 0.42f : 0.24f;
				Sound($"{Sounds}blood_drip_{i % 3 + 1}.wav", lands, volume);
			}
			var drip = root.gameObject.AddComponent<CutsceneDrip>();
			drip.Set(drop, splash, times.ToArray(), height);
			return drip;
		}

		// The pane Jody shot out (the same as on the level, DineryLevelBuilder.BrokenWindowZ), the top of a table and a stack of boxes behind it,
		// mugs and plates on the tables and the counter, glass and broken plates on the floor.
		private static void Crockery()
		{
			DinerProps.Ensure();
			DinerProps.BrokenWindow(_room, V3(X1, 1.3f, DineryLevelBuilder.BrokenWindowZ - 0.025f), Vector3.right, 1.13f, 1.2f, 0f, true, 3.5f);
			var things = Child(_room, "Crockery");
			void Mug(float x, float y, float z, float yaw) => DinerProps.Put(things, DinerProps.MugPrefab, V3(x, y, z), V3(0f, yaw, 0f));
			void Dish(float x, float y, float z, float yaw) => DinerProps.Put(things, DinerProps.PlatePrefab, V3(x, y, z), V3(0f, yaw, 0f));
			const float counter = 1.055f;
			for (int i = 0; i < 3; i++) // the counter
				Mug(1.25f + 0.1f * (i % 2), counter, 1.7f + i * 0.14f, 40f + i * 75f);
			Mug(1.05f, counter, -0.05f, 200f);
			Dish(1.2f, counter, 0.45f, 10f);
			Mug(1.22f, counter + 0.017f, 0.42f, 110f);
			// The booths: Hale's coffee by the case, a breakfast nobody finished at the other table.
			Mug(6.95f, TableY, 3.45f, 160f);
			Dish(6.42f, TableY, 3.6f, 30f);
			// The table behind him.
			Mug(LastBoothX + 0.28f, TableY, 3.5f, 75f);
			Dish(LastBoothX + 0.15f, TableY, 4.0f, 120f);
			// The breakfast of the broken table slid off with it.
			Dish(3.92f, 0.003f, 2.95f, 80f);
			DinerProps.Put(things, DinerProps.MugPrefab, V3(4.5f, 0.045f, 3.05f), V3(90f, 25f, 0f), "Mug"); // on its side
			DinerProps.Put(things, DinerProps.MugPrefab, V3(3.75f, 0.002f, 2.6f), V3(0f, 140f, 0f), "Mug");
			// A pane over it cracked round a bullet hole.
			NoShadow(Primitive(PrimitiveType.Quad, "CrackedPane", things, DinerProps.CrackedGlass, V3(3.75f, 1.9f, HalfZ + 0.06f), Quaternion.identity, V3(1.38f, 1.2f, 1f)));

			// The floor: the tiles stand 2 mm proud, every decal a little higher than the one before.
			int n = 0;
			void Floor(DinerProps.Decal kind, float x, float z, float yaw, float size) =>
				DinerProps.PutDecal(things, kind, V3(x, 0.004f + 0.0005f * n++, z), yaw, size);
			Floor(DinerProps.Decal.Plate, 2.45f, 0.65f, 30f, 0.6f);
			Floor(DinerProps.Decal.Plate, 5.45f, 3.05f, 200f, 0.5f);
			Floor(DinerProps.Decal.Plate, 4.3f, 2.75f, 310f, 0.55f);
			Floor(DinerProps.Decal.Plate, 7.85f, 2.85f, 120f, 0.45f);
			Floor(DinerProps.Decal.Glass, 3.35f, -0.6f, 15f, 0.9f);
			Floor(DinerProps.Decal.Glass, 9.2f, -2.5f, 290f, 0.9f); // under the broken window
			Floor(DinerProps.Decal.GlassFine, 8.4f, -2.9f, 40f, 0.8f);
			Floor(DinerProps.Decal.GlassFine, 2.2f, 2.65f, 60f, 0.6f);
			Floor(DinerProps.Decal.GlassFine, 5.6f, -0.9f, 170f, 0.7f);
			DinerProps.Put(things, DinerProps.PlateHalfPrefab, V3(2.7f, 0.002f, 0.35f), V3(0f, 40f, 0f), "PlateHalf");
			DinerProps.Put(things, DinerProps.PlateHalfPrefab, V3(5.2f, 0.0192f, 3.25f), V3(180f, 160f, 0f), "PlateHalf"); // lies face down

			// Across the room: what was left on the tables, the rest on the floor between the booths and before them.
			Dish(6.7f, TableY, -3.55f, 70f);
			Mug(7.05f, TableY, -3.8f, 250f);
			DinerProps.Put(things, DinerProps.PlateHalfPrefab, V3(6.95f, TableY + 0.002f, -4.25f), V3(0f, 200f, 0f), "PlateHalf");
			Mug(-0.45f, TableY, -3.6f, 20f);
			Dish(-0.1f, TableY, -3.9f, 140f);
			Floor(DinerProps.Decal.Plate, 5.2f, -3.15f, 75f, 0.6f);
			Floor(DinerProps.Decal.Glass, 4.95f, -4.0f, 220f, 1f);
			Floor(DinerProps.Decal.Plate, 6.6f, -2.85f, 15f, 0.5f);
			Floor(DinerProps.Decal.GlassFine, 7.1f, -3.0f, 130f, 0.8f);
			Floor(DinerProps.Decal.Plate, 1.45f, -3.7f, 260f, 0.6f);
			Floor(DinerProps.Decal.GlassFine, 1.2f, -3.1f, 35f, 0.8f);
			Floor(DinerProps.Decal.Glass, 3.5f, -2.8f, 100f, 0.9f);
			DinerProps.Put(things, DinerProps.PlateHalfPrefab, V3(4.85f, 0.002f, -3.0f), V3(0f, 300f, 0f), "PlateHalf");
			DinerProps.Put(things, DinerProps.MugPrefab, V3(5.35f, 0.045f, -3.5f), V3(90f, 70f, 0f), "Mug"); // on its side
			// On the middle table: goes with it.
			DinerProps.Put(_nearSide, DinerProps.PlatePrefab, V3(3.0f, TableY, -3.6f), V3(0f, 50f, 0f));
			DinerProps.PutDecal(_nearSide, DinerProps.Decal.Plate, V3(3.3f, TableY + 0.003f, -4.1f), 160f, 0.45f);
			DinerProps.Put(_nearSide, DinerProps.MugPrefab, V3(3.4f, TableY + 0.043f, -3.6f), V3(90f, 115f, 0f), "Mug");
		}

		// A long wall with a band of plain windows.
		private static void LongWall(Transform parent, float s, Material cream, Material red, Material steel)
		{
			float z0 = s > 0f ? HalfZ : -HalfZ - WallT, z1 = z0 + WallT;
			Between(parent, red, X0, X1, 0f, 0.95f, z0, z1);
			Between(parent, cream, X0, X1, 0.95f, 1.3f, z0, z1);
			Between(parent, cream, X0, X1, 2.5f, Ceiling, z0, z1);
			for (int n = 0; n < 8; n++)
			{
				float x = X0 + n * 1.5f;
				Between(parent, steel, x - 0.06f, x + 0.06f, 1.3f, 2.5f, z0 - 0.01f, z1 + 0.01f);
			}
		}

		private static void Counter(Transform parent, Material red, Material steel, Material top, Material dark)
		{
			const float z0 = -0.7f, z1 = 3.1f, x = 1.2f, mid = (z0 + z1) * 0.5f;
			Soft("Counter", parent, red, V3(x, 0.5f, mid), V3(0.55f, 1f, z1 - z0), 0.02f);
			for (int i = 0; i < 3; i++)
				Soft("Band", parent, steel, V3(x, 0.3f + i * 0.22f, mid), V3(0.57f, 0.03f, z1 - z0 + 0.02f), 0.006f);
			Soft("Top", parent, top, V3(x, 1.03f, mid), V3(0.75f, 0.05f, z1 - z0 + 0.15f), 0.015f);
			Soft("Edge", parent, steel, V3(x, 1.03f, mid), V3(0.77f, 0.03f, z1 - z0 + 0.17f), 0.01f);
			for (int i = 0; i < 5; i++)
			{
				var stool = Child(parent, "Stool");
				stool.localPosition = V3(x + 0.75f, 0f, z0 + 0.35f + i * 0.75f);
				if (i == 0) // knocked over: lies on the rims of its seat and its foot
					stool.SetLocalPositionAndRotation(V3(x + 1.3f, 0.212f, z0 + 0.12f), Quaternion.Euler(0f, 24f, -91.8f));
				Tube(stool, steel, V3(0f, 0.36f, 0f), 0.06f, 0.72f);
				Tube(stool, steel, V3(0f, 0.0125f, 0f), 0.42f, 0.025f);
				Tube(stool, steel, V3(0f, 0.045f, 0f), 0.15f, 0.05f);
				Tube(stool, red, V3(0f, 0.77f, 0f), 0.36f, 0.11f);
				Tube(stool, red, V3(0f, 0.835f, 0f), 0.31f, 0.025f);
				Tube(stool, steel, V3(0f, 0.74f, 0f), 0.375f, 0.04f);
			}
			// On it: a coffee machine, a till knocked askew, napkins; the mugs are props of their own (Crockery).
			Soft("Coffee", parent, steel, V3(x - 0.1f, 1.28f, 2.6f), V3(0.36f, 0.46f, 0.42f), 0.03f);
			Soft("CoffeeFace", parent, dark, V3(x + 0.09f, 1.2f, 2.6f), V3(0.02f, 0.22f, 0.3f), 0.006f);
			Soft("Till", parent, dark, V3(x - 0.05f, 1.19f, -0.25f), V3(0.36f, 0.26f, 0.38f), 0.03f, V3(0f, 12f, 0f));
			Soft("Napkins", parent, steel, V3(x + 0.15f, 1.12f, 1.1f), V3(0.1f, 0.13f, 0.12f), 0.01f);
			// Back bar: a shelf with sauces, the menu boards.
			Soft("BackBar", parent, steel, V3(X0 + 0.28f, 0.46f, 1.8f), V3(0.5f, 0.92f, 4.6f), 0.015f);
			// Chalk boards with the dishes and their prices (Assets/Textures/Dinery/Dinery_menu_1..3), in wooden frames.
			Material frame = Lit("Diner_InMenu", new Color(0.16f, 0.1f, 0.06f), 0.2f);
			for (int b = 0; b < 3; b++)
			{
				Soft("Menu", parent, frame, V3(X0 + 0.03f, 2.35f, 0.4f + b * 1.35f), V3(0.04f, 0.72f, 1.2f), 0.01f);
				Primitive(PrimitiveType.Quad, "Board", parent, DinerProps.MenuBoard(b + 1), V3(X0 + 0.052f, 2.35f, 0.4f + b * 1.35f), Quaternion.Euler(0f, -90f, 0f),
					V3(1.12f, 0.656f, 1f));
			}
			Soft("Shelf", parent, steel, V3(X0 + 0.16f, 1.5f, 1.8f), V3(0.3f, 0.03f, 4.2f), 0.006f);
		}

		private const string SauceFolder = "Assets/_Prefabs/Props/Diner/";

		private static void TableBottles(Transform room, Transform nearSide)
		{
			var tables = Child(room, "TableBottles");
			void Pair(Transform parent, float x, float side)
			{
				float yaw = side > 0 ? 0f : 180f;
				DinerProps.Put(parent, SauceFolder + "Ketchup.prefab", V3(x - 0.02f, TableY, side * 4.68f), V3(0, yaw, 0));
				DinerProps.Put(parent, SauceFolder + "Mustard.prefab", V3(x + 0.1f, TableY, side * 4.65f), V3(0, yaw, 0));
			}
			Pair(tables, 6.7f, 1f);
			Pair(tables, LastBoothX, 1f);
			Pair(tables, -0.3f, -1f);
			Pair(tables, 6.85f, -1f);
			Pair(Child(nearSide, "TableBottles"), NearBoothX, -1f);
			// Base pivot, labels up. Keep the fallen pair clear of the tilted tabletop.
			DinerProps.Put(tables, SauceFolder + "Ketchup.prefab", V3(BrokenTableX - 0.38f, 0.033f, 2.97f), V3(90, 40, 0));
			DinerProps.Put(tables, SauceFolder + "Mustard.prefab", V3(BrokenTableX + 0.31f, 0.033f, 3.19f), V3(90, 112, 0));
		}

		private static void ShelfBottles(Transform room)
		{
			var shelf = Child(room, "ShelfBottles");

			for (int i = 0; i < 14; i++)
			{
				string prefab = i % 4 == 0 ? "Ketchup.prefab" : "Mustard.prefab";
				DinerProps.Put(shelf, SauceFolder + prefab, V3(X0 + 0.17f, 1.515f, -0.1f + i * 0.29f), V3(0f, -90f, 0f));
			}
		}

		private static void Booths(Transform parent, Material vinyl, Material steel, Material top)
		{
			Booth(parent, BrokenTableX, 1f, vinyl, steel, top);
			Booth(parent, 6.7f, 1f, vinyl, steel, top);
			Booth(parent, LastBoothX, 1f, vinyl, steel, top);
			// Across the room: these two stay out of the frame of the camera that looks through the taken-out wall.
			Booth(parent, -0.3f, -1f, vinyl, steel, top);
			Booth(parent, 6.85f, -1f, vinyl, steel, top);
		}

		// Two benches and a table, its end at the wall of side s.
		private static void Booth(Transform parent, float x, float s, Material vinyl, Material steel, Material top)
		{
			const float depth = 1.6f;
			float z = s * 4.1f;
			var wood = Lit("Diner_BoothWood", new Color(0.8f, 0.88f, 1f), 0.25f, 0f, "Assets/Textures/Cutscene/Wood_Panelling.jpg", 0.9f);
			void Bench(float x, float face) // face: the way one looks from it along X
			{
				Soft("Seat", parent, DinerProps.Leather, V3(x, 0.335f, z), V3(0.56f, 0.2f, depth), 0.04f);
				Soft("Plinth", parent, steel, V3(x, 0.12f, z), V3(0.5f, 0.24f, depth - 0.04f), 0.01f);
				// The back: a wooden shell (its rear, the end at the aisle, the cap), the vinyl only where one leans on it.
				var back = Child(parent, "Back");
				back.SetLocalPositionAndRotation(V3(x - face * 0.3f, 0.78f, z), Quaternion.Euler(0f, 0f, face * 7f));
				foreach (bool front in new[] { true, false }) // channels only in front, plain leather round the edges; two objects, the merge takes one material each
					Soft("Cushion", back, front ? vinyl : DinerProps.Leather, V3(face * 0.025f, 0f, s * 0.02f), V3(0.12f, 0.88f, depth - 0.06f), 0.045f)
						.GetComponent<MeshFilter>().sharedMesh = _soft.Upholstered(V3(0.12f, 0.88f, depth - 0.06f), 0.045f, front);
				Soft("Rear", back, wood, V3(-face * 0.06f, 0f, 0f), V3(0.045f, 0.95f, depth), 0.008f);
				Soft("End", back, wood, V3(-face * 0.005f, 0f, -s * (depth * 0.5f - 0.01f)), V3(0.155f, 0.95f, 0.035f), 0.008f);
				Soft("Cap", back, wood, V3(-face * 0.005f, 0.485f, 0f), V3(0.175f, 0.035f, depth + 0.03f), 0.012f);
			}
			Bench(x - 0.79f, 1f);
			Bench(x + 0.79f, -1f);
			if (s > 0f && x == BrokenTableX)
			{
				BrokenTable(parent, x, z, depth, top, steel);
				return;
			}
			Soft("Table", parent, top, V3(x, TableY - 0.02f, z - 0.02f * s), V3(0.94f, 0.04f, depth), 0.012f);
			Soft("TableEdge", parent, steel, V3(x, TableY - 0.02f, z - 0.02f * s), V3(0.955f, 0.026f, depth + 0.015f), 0.008f);
			Tube(parent, steel, V3(x, 0.37f, z), 0.1f, 0.74f);


		}

		// In the booth behind Hale sits a dead zombie sheriff (the Gunner of the game) with his back to us: over the bench one sees only
		// the arm on the table and the legs under it. Still, so one baked mesh, sitting as Hale does.
		private static void Policeman()
		{
			const string model = "Assets/Model/Gunner/zombie_soldier_5k@Rifle Idle.fbx", skinned = "Assets/Model/Gunner/GunnerMaterial.mat";
			var from = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.HalePrefab));
			var to = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
			from.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			to.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			Transform A(string bone) => CutsceneCharacters.Bone(from, bone);
			Transform B(string bone) => CutsceneCharacters.Bone(to, bone);
			// The file stands in the first frame of its clip: back to the T-pose it was bound in, parents first.
			var skin = to.GetComponentInChildren<SkinnedMeshRenderer>();
			var bound = skin.bones.Select((bone, i) => (bone, pose: skin.transform.localToWorldMatrix * skin.sharedMesh.bindposes[i].inverse)).ToDictionary(p => p.bone, p => p.pose);
			foreach (var t in to.GetComponentsInChildren<Transform>())
				if (bound.TryGetValue(t, out var pose))
					t.SetPositionAndRotation(pose.GetColumn(3), pose.rotation);
			// That pose comes back turned as the mesh was when it was bound: upright again, facing +Z, as tall as Hale.
			Vector3 right = B("RightArm").position - B("LeftArm").position, up = B("Head").position - B("Hips").position;
			to.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right, up), up)) * to.transform.rotation;
			to.transform.localScale *= Vector3.Distance(A("Head").position, A("Hips").position) / up.magnitude;
			// Both stand in a T-pose, facing +Z: every bone turns as much as Hale's does.
			var bones = new[] { "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm",
				"RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot" };
			var rest = bones.Select(b => Quaternion.Inverse(A(b).rotation) * B(b).rotation).ToArray();
			// "Fingers along +Z, the back of the hand up" of the right hand and forearm, from the T-pose.
			Quaternion flat = Quaternion.Inverse(Quaternion.LookRotation(Vector3.right, Vector3.up)), handFlat = flat * B("RightHand").rotation, armFlat = flat * B("RightForeArm").rotation;
			CutsceneCharacters.Hale("Hale_Sit").SampleAnimation(from, 0f);
			from.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			for (int i = 0; i < bones.Length; i++)
				B(bones[i]).rotation = A(bones[i]).rotation * rest[i];
			B("Hips").position = A("Hips").position;
			void Point(string bone, string next, Vector3 way) => B(bone).rotation = Quaternion.FromToRotation(B(next).position - B(bone).position, way) * B(bone).rotation;
			B("Spine").rotation = Quaternion.Euler(26f, 0f, 10f) * B("Spine").rotation; // slumped over the table, toward the window: hidden by the bench
			Point("RightUpLeg", "RightLeg", V3(0.75f, -0.12f, 0.7f)); // the legs slid out toward the aisle
			Point("RightLeg", "RightFoot", V3(0.4f, -0.75f, 0.4f));
			Point("LeftUpLeg", "LeftLeg", V3(0.4f, -0.12f, 0.95f));
			Point("LeftLeg", "LeftFoot", V3(0.35f, -0.85f, 0.3f));

			// He faces +Z here, the aisle is at his right. That arm lies across the table, the palm flat on it: the heights of the elbow and of
			// the wrist are found from the mesh, so that forearm and hand touch the top.
			const float floor = 0.03f;
			var mesh = new Mesh { name = "Policeman" };
			var weights = skin.sharedMesh.boneWeights;
			bool On(int v, string bone) => skin.bones[weights[v].boneIndex0].name.Contains(bone);
			float top = TableY - floor, elbow = top + 0.07f, wrist = top + 0.06f, upper = Vector3.Distance(B("RightArm").position, B("RightForeArm").position),
				lower = Vector3.Distance(B("RightForeArm").position, B("RightHand").position);
			float Level(float length, float drop) => Mathf.Sqrt(Mathf.Max(0.01f, length * length - drop * drop));
			for (int pass = 0; pass < 6; pass++)
			{
				float drop = elbow - B("RightArm").position.y, level = Level(upper, drop);
				Point("RightArm", "RightForeArm", V3(0.75f * level, drop, 0.66f * level));
				float tilt = wrist - elbow;
				var along = V3(0.975f * Level(lower, tilt), tilt, 0.22f * Level(lower, tilt));
				B("RightForeArm").rotation = Quaternion.LookRotation(along, Vector3.up) * armFlat;
				Point("RightForeArm", "RightHand", along);
				B("RightHand").rotation = Quaternion.LookRotation(V3(0.9f, 0f, 0.42f), Vector3.up) * handFlat;
				foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Pinky" }) // open and flat as well, the tips a touch lower
					for (int joint = 1; joint < 4; joint++)
					{
						Vector3 way = B($"RightHand{finger}{joint + 1}").position - B($"RightHand{finger}{joint}").position;
						way = Vector3.Lerp(new Vector3(way.x, 0f, way.z).normalized, V3(0.9f, 0f, 0.42f).normalized, finger == "Thumb" ? 0.35f : 0.5f);
						Point($"RightHand{finger}{joint}", $"RightHand{finger}{joint + 1}", way.normalized + Vector3.down * 0.1f);
					}
				skin.BakeMesh(mesh, true);
				var spots = mesh.vertices;
				float armLow = float.MaxValue, handLow = float.MaxValue;
				for (int v = 0; v < spots.Length; v++)
				{
					float y = skin.transform.TransformPoint(spots[v]).y;
					if (On(v, "RightHand"))
						handLow = Mathf.Min(handLow, y);
					else if (On(v, "RightForeArm"))
						armLow = Mathf.Min(armLow, y);
				}
				elbow += top - 0.006f - armLow; // a little into it: cloth and flesh give way
				wrist += top - 0.006f - handLow;
				if (pass == 5)
					Debug.Log($"{Log} Policeman: the forearm is {(armLow - top) * 1000f:0} mm, the hand {(handLow - top) * 1000f:0} mm over the table, shoulder {B("RightArm").position:0.00}, hand {B("RightHand").position:0.00}.");
			}

			var root = Child(_room, "Policeman");
			var body = Child(root, "Body");
			body.SetLocalPositionAndRotation(skin.transform.position, skin.transform.rotation);
			body.localScale = skin.transform.lossyScale;
			body.gameObject.AddComponent<MeshFilter>().sharedMesh = _soft.Keep(mesh);
			var r = body.gameObject.AddComponent<MeshRenderer>();
			r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(skinned);
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			root.SetLocalPositionAndRotation(V3(LastBoothX - 0.7f, floor, 3.97f), Quaternion.Euler(0f, 90f, 0f));
			Object.DestroyImmediate(from);
			Object.DestroyImmediate(to);

			// His cap fell into the aisle.
			Material navy = Lit("K2_CapNavy", new Color(0.025f, 0.035f, 0.075f), 0.15f), visor = Lit("K2_CapVisor", new Color(0.012f, 0.012f, 0.014f), 0.7f),
				badge = Lit("K2_CapBadge", new Color(0.8f, 0.58f, 0.2f), 0.6f, 0.5f);
			var cap = Child(_room, "PoliceCap");
			cap.SetLocalPositionAndRotation(V3(LastBoothX - 0.2f, 0.012f, 2.72f), Quaternion.Euler(0f, 215f, 0f));
			Tube(cap, navy, V3(0f, 0.03f, 0f), 0.19f, 0.06f);
			Primitive(PrimitiveType.Sphere, "Crown", cap, navy, V3(0f, 0.078f, -0.005f), Quaternion.Euler(-9f, 0f, 0f), V3(0.285f, 0.06f, 0.275f));
			Tube(cap, visor, V3(0f, 0.018f, 0f), 0.194f, 0.022f);
			Primitive(PrimitiveType.Sphere, "Visor", cap, visor, V3(0f, 0.012f, 0.085f), Quaternion.Euler(14f, 0f, 0f), V3(0.18f, 0.012f, 0.13f));
			Primitive(PrimitiveType.Sphere, "Badge", cap, badge, V3(0f, 0.06f, 0.108f), Quaternion.Euler(-20f, 0f, 0f), V3(0.045f, 0.055f, 0.014f));
		}

		// The leg snapped: the wall end of the top still hangs on its bracket, the other end lies on the floor; the upper half of the
		// leg rolled into the aisle, the bottles fell.
		private static void BrokenTable(Transform parent, float x, float z, float depth, Material top, Material steel)
		{
			const float thick = 0.04f;
			float wall = z - 0.02f + depth * 0.5f, high = TableY - thick * 0.5f;
			float tilt = Mathf.Asin((high - thick * 0.5f - 0.01f) / depth) * Mathf.Rad2Deg; // the far edge just on the floor
			var turn = Quaternion.Euler(-tilt, 0f, 0f);
			var middle = V3(x, high, wall) + turn * V3(0f, 0f, -depth * 0.5f);
			Soft("Table", parent, top, middle, V3(0.94f, thick, depth), 0.012f, turn.eulerAngles);
			Soft("TableEdge", parent, steel, middle, V3(0.955f, 0.026f, depth + 0.015f), 0.008f, turn.eulerAngles);
			Soft("Bracket", parent, steel, V3(x, high - 0.05f, HalfZ - 0.04f), V3(0.5f, 0.06f, 0.08f), 0.01f, V3(-8f, 0f, 0f));
			Tube(parent, steel, V3(x, 0.14f, z), 0.1f, 0.28f); // the stump
			Soft("Break", parent, steel, V3(x, 0.285f, z), V3(0.1f, 0.02f, 0.1f), 0.004f, V3(12f, 30f, -9f));
			Primitive(PrimitiveType.Cylinder, "Leg", parent, steel, V3(x + 0.08f, 0.052f, z - 1.35f), Quaternion.Euler(0f, 64f, 90f), V3(0.1f, 0.23f, 0.1f));


		}

		// Two leaves that swing in before Ray and settle behind him.
		private static void KitchenDoors(Material steel, Material dark)
		{
			float open = T.Enter + 0.75f;
			foreach (float s in new[] { -1f, 1f })
			{
				var hinge = Child(_room, "KitchenDoor");
				Soft("Leaf", hinge, steel, V3(0f, 1.08f, -s * 0.34f), V3(0.04f, 2f, 0.67f), 0.01f);
				Primitive(PrimitiveType.Cylinder, "Window", hinge, dark, V3(0f, 1.55f, -s * 0.34f), Quaternion.Euler(0f, 0f, 90f), V3(0.3f, 0.05f, 0.3f));
				Vector3 at = V3(X0 - 0.05f, 0f, KitchenZ + s * (KitchenW * 0.5f - 0.05f));
				CutsceneMover.Key Turn(float time, float angle) => K(time, at, V3(0f, -s * angle, 0f), stop: true);
				Move(hinge.gameObject, Turn(0f, 0f), Turn(open, 0f), Turn(open + 0.45f, 82f), Turn(open + 1.15f, 78f), Turn(open + 1.75f, -22f), Turn(open + 2.3f, 12f), Turn(open + 2.8f, 0f));
			}
		}

		private static void Lights()
		{
			// The sky behind the windows: blue, and after Hale's death the first sun.
			foreach (bool sunny in new[] { false, true })
			{
				var sky = Child(_room, sunny ? "SkySunrise" : "SkyBlue");
				var m = Glow(sunny ? "Diner_WindowSunrise" : "Diner_WindowBlue", sunny ? new Color(0.66f, 0.37f, 0.3f) : new Color(0.1f, 0.15f, 0.33f));
				// None behind the near wall: the camera looks through there.
				NoShadow(Primitive(PrimitiveType.Quad, "Side", sky, m, V3((X0 + X1) * 0.5f, 1.9f, HalfZ + 0.35f), Quaternion.identity, V3(X1 - X0 + 1f, 1.5f, 1f)));
				NoShadow(Primitive(PrimitiveType.Quad, "Front", sky, m, V3(X1 + 0.35f, 1.3f, 0f), Quaternion.Euler(0f, 90f, 0f), V3(HalfZ * 2f + 1f, 2.7f, 1f)));
				Move(sky.gameObject).Shown = sunny ? new Vector2(T.Dead, 1000f) : new Vector2(0f, T.Dead);
			}

			// Lamps over the tables: the one over Hale throws shadows.
			Material shade = Lit("Diner_LampShade", new Color(0.4f, 0.03f, 0.03f), 0.5f), bulb = Glow("Diner_Bulb", new Color(3f, 2.1f, 1.1f));
			foreach (float x in new[] { 4.2f, 6.7f })
			{
				var lamp = Child(_room, "Pendant");
				lamp.localPosition = V3(x, 1.95f, 3.9f);
				Tube(lamp, shade, V3(0f, 0.55f, 0f), 0.015f, 0.9f);
				NoShadow(Primitive(PrimitiveType.Cylinder, "Shade", lamp, shade, V3(0f, 0.06f, 0f), Quaternion.identity, V3(0.34f, 0.14f, 0.34f)));
				NoShadow(Primitive(PrimitiveType.Sphere, "Bulb", lamp, bulb, V3(0f, -0.02f, 0f), Quaternion.identity, Vector3.one * 0.11f));
				Down(Lamp("Light", lamp, LightType.Spot, V3(0f, -0.05f, 0f), new Color(1f, 0.72f, 0.42f), x > 5f ? 17f : 15f, 6f, x > 5f), 135f, 60f);
			}
			// The table behind him has a lamp too, a tired one.
			var corner = Child(_room, "Pendant");
			corner.localPosition = V3(LastBoothX, 1.95f, 3.7f);
			Tube(corner, shade, V3(0f, 0.52f, 0f), 0.015f, 0.85f);
			NoShadow(Primitive(PrimitiveType.Cylinder, "Shade", corner, shade, V3(0f, 0.06f, 0f), Quaternion.identity, V3(0.28f, 0.12f, 0.28f)));
			NoShadow(Primitive(PrimitiveType.Sphere, "Bulb", corner, Glow("Diner_BulbTired", new Color(1.5f, 0.85f, 0.35f)), V3(0f, -0.02f, 0f), Quaternion.identity, Vector3.one * 0.09f));
			Down(Lamp("Light", corner, LightType.Spot, V3(0f, -0.05f, 0f), new Color(1f, 0.66f, 0.36f), 8f, 5f), 135f, 60f);
			// The counter, a tube where Ray and Jody meet, red neon from the street, the cold kitchen.
			Lamp("CounterLight", _room, LightType.Point, V3(0.5f, 2.5f, 1.6f), new Color(1f, 0.74f, 0.46f), 5f, 5f);
			Down(Lamp("MeetLight", _room, LightType.Spot, V3(3.1f, 2.85f, -3.1f), new Color(1f, 0.82f, 0.6f), 30f, 6f, true), 130f, 70f);
			Lamp("AisleFill", _room, LightType.Point, V3(5.3f, 2.2f, 1.3f), new Color(1f, 0.8f, 0.6f), 0.9f, 4f); // the ends of the booths, Jody by the window
			Lamp("NeonRed", _room, LightType.Point, V3(9.7f, 2.3f, -1.8f), new Color(1f, 0.16f, 0.14f), 1.2f, 5f);
			Lamp("KitchenLight", _room, LightType.Point, V3(X0 - 1.3f, 1.9f, KitchenZ), new Color(0.5f, 0.66f, 1f), 7f, 4f);
			Lamp("WindowBlue", _room, LightType.Point, V3(5.4f, 1.9f, 4.6f), new Color(0.35f, 0.5f, 1f), 1.6f, 3.5f);

			// The first sun through the boards creeps over the table to Hale.
			Vector3 at = V3(9.6f, 3.6f, 9.4f);
			var ray = Lamp("SunRay", _room, LightType.Spot, at, new Color(1f, 0.62f, 0.3f), 420f, 16f, true);
			ray.spotAngle = 26f;
			ray.innerSpotAngle = 22f;
			Vector3 Aim(float x, float y, float z) => Quaternion.LookRotation(V3(x, y, z) - at).eulerAngles;
			Move(ray.gameObject, K(0f, at, Aim(5.2f, 0.3f, 2.6f)), K(T.Dead, at, Aim(5.2f, 0.3f, 2.6f), stop: true), K(T.Dawn, at, Aim(6.9f, 0.9f, 3.7f), stop: true))
				.Shown = new Vector2(T.Dead, T.Dawn);
		}

		private static void Down(Light light, float angle, float inner)
		{
			light.spotAngle = angle;
			light.innerSpotAngle = inner;
			light.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
		}

		// ================================================================== outside

		// The level without the game in it. The −Z leaf of the front door opens a crack, the muzzle comes out of the gap, both go back.
		private static void Set(GameObject level, Transform outside)
		{
			var set = (GameObject)PrefabUtility.InstantiatePrefab(level, outside);
			set.GetComponent<NightLighting>().enabled = false; // the light is the cutscene's
			foreach (string group in new[] { "Mission", "SpawnPoints", "StageLoot", "AmmoFallbackPoints" })
				set.transform.Find(group).gameObject.SetActive(false);
			foreach (var crate in set.GetComponentsInChildren<Breakable>()) // blown up in the night, those in the pickups too
				if (crate.Config != null && crate.Config.Id is ("Crate" or "truck_cargo"))
					crate.gameObject.SetActive(false);

			// Matter glass than the level's in both leaves: the lamp over the door burned a white spot in it.
			foreach (var pane in set.GetComponentsInChildren<DoorLeaf>().Select(l => l.transform.Find("Glass").GetComponent<MeshRenderer>()))
			{
				var matt = Own("Diner_DoorGlassMatt", pane.sharedMaterial.shader.name);
				if (pane.sharedMaterial != matt)
					matt.CopyPropertiesFromMaterial(pane.sharedMaterial);
				matt.SetFloat("_Smoothness", 0.3f);
				EditorUtility.SetDirty(matt);
				pane.sharedMaterial = matt;
				PrefabUtility.RecordPrefabInstancePropertyModifications(pane);
			}

			var leaf = set.GetComponentsInChildren<DoorLeaf>().FirstOrDefault(l => l.name == "Leaf_S");
			if (leaf == null)
				Debug.LogError($"{Log} The level has no door leaf Leaf_S: rebuild it (Levels ▸ Build Diner (Campaign)).");
			else
			{
				Vector3 hinge = leaf.transform.localPosition;
				CutsceneMover.Key Turn(float time, float angle) => K(time, hinge, new Vector3(0f, leaf.Opens * angle, 0f), stop: true);
				Move(leaf.gameObject, Turn(0f, 0f), Turn(T.Muzzle - 0.3f, 0f), Turn(T.Muzzle, Gap), Turn(T.Enter - 1.25f, Gap), Turn(T.Enter - 0.95f, 0f));
			}
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset");
			var muzzle = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(gun), outside);
			muzzle.name = "Muzzle";
			float length = gun.Model.Muzzle.localPosition.z;
			// Through the crack between the two leaves (the door is at x = 11.21, the leaf hangs from z = −0.95 to 0), no wider than the
			// barrel: the gun passes the middle of it, pointing at Ray.
			var along = Quaternion.Euler(0f, 90f - 5f, 0f) * Vector3.forward;
			Vector3 crack = G(11.337f, 1.22f, -0.014f), hidden = crack - along * (length + 0.25f), seen = crack - along * (length - 0.55f), turn = new(0f, 90f - 5f, 0f);
			Move(muzzle, K(0f, hidden, turn), K(T.Muzzle, hidden, turn, stop: true), K(T.Muzzle + 0.28f, seen, turn, stop: true), K(T.Enter - 1.9f, seen, turn, stop: true),
				K(T.Enter - 1.3f, hidden, turn, stop: true));
			Sound("Assets/_Sounds/shotgun_clock.mp3", T.Muzzle + 0.1f, 0.7f);

			// The lamplit room seen through the crack (the level has a black board behind the doors): one even orange, no spot.
			var glow = Child(outside, "DoorGlow");
			glow.position = G(11.206f, 1.2f, -0.11f);
			var room = Glow("Diner_CrackGlow", Color.white);
			room.SetTexture("_BaseMap", DinerProps.Picture("Dinery_Door_Glow"));
			NoShadow(Primitive(PrimitiveType.Quad, "Crack", glow, room, Vector3.zero, Quaternion.Euler(0f, -90f, 0f), V3(0.22f, 2.2f, 1f)));
			Move(glow.gameObject).Shown = new Vector2(T.Muzzle - 0.2f, T.Enter - 1.1f); // while the leaf is off its frame
		}

		private const float Gap = 14f; // degrees

		// Spent casings where they fought, holes in the skirt of the diner below its windows.
		private static void Marks(Transform outside)
		{
			BulletMarks.Ensure();
			var root = Child(outside, "BulletMarks");
			int n = 0;
			void Rifle(Vector3 at) => BulletMarks.Scatter(root, BulletMarks.Rifle, at, 67f * n++);
			void Shotgun(Vector3 at) => BulletMarks.Scatter(root, BulletMarks.Shotgun, at, 67f * n++);
			// The ground is layers of paint a few mm apart: the apron before the door is the highest.
			foreach (var (x, z) in new[] { (15.1f, 0.7f), (14.4f, 1.9f), (16.4f, -0.9f), (13.1f, 2.1f) })
				Rifle(G(x, x < 13.6f ? 0.034f : 0.014f, z));
			Shotgun(G(13.2f, 0.034f, -1.3f));
			Shotgun(G(14.2f, 0.014f, 0.8f));
			Vector3 R(float x, float z) => RayOut + new Vector3(x, 0.014f, z);
			foreach (var at in new[] { R(-0.9f, 1.3f), R(1.1f, -0.6f), R(-3.6f, 0.9f), R(-5.6f, -0.9f), R(-5.2f, 2.4f), R(-8.5f, 0.8f) })
				Rifle(at);
			foreach (var at in new[] { R(-0.4f, -0.9f), R(-2.6f, -0.2f), R(-4.6f, 1.6f) })
				Shotgun(at);

			n = 0;
			// The red stripe (0.81..1.09 m) stands 2 cm proud of the skirt.
			void Hole(Vector3 wall, Vector3 outward, float y) => BulletMarks.Hole(root, G(wall.x, y, wall.z) + outward * (y is > 0.81f and < 1.09f ? 0.02f : 0f), outward, n++);
			foreach (var (z, y) in new[] { (-1.95f, 0.72f), (-2.3f, 1.2f), (-2.7f, 0.95f), (-3.4f, 0.6f), (-3.8f, 1.19f), (-4.3f, 0.7f), (1.95f, 0.66f), (3.5f, 1.2f), (3.75f, 0.7f), (4.2f, 0.95f), (4.6f, 0.55f) })
				Hole(new Vector3(9f, 0f, z), Vector3.right, y);
			foreach (var (z, y) in new[] { (-4.75f, 0.7f), (-4.35f, 1.2f), (-4.05f, 0.6f) })
				Hole(new Vector3(-9f, 0f, z), Vector3.left, y);
			foreach (var (x, y) in new[] { (-8.6f, 1.19f), (-8.1f, 0.66f), (-7.3f, 0.95f), (-6.6f, 0.6f) })
				Hole(new Vector3(x, 0f, -5f), Vector3.back, y);
		}

		private const float BodyScale = 1f / 1.15f; // of the size they have in the game

		// Zombies shot during the night: two at the door, two where Ray and Jody stand at dawn. Bodies of the mobs' own prefabs,
		// in the last frame of their death.
		private static void Bodies(Transform outside)
		{
			var root = Child(outside, "Bodies");
			int i = 0;
			// sink: how much lower than the lowest point of the skin (the far one's raised arm kept it off the ground).
			foreach (var (id, at, yaw, sink) in new[]
			         {
				         ("Slow", G(14.35f, 0f, -1.9f), 60f, 0f), ("SlowStrong", G(16.3f, 0f, 2.3f), 200f, 0f),
				         ("Slow", G(-19.2f, 0f, -7.9f), 140f, 0f), ("Slow", G(-31.6f, 0f, -2.6f), -40f, 0.15f),
			         })
			{
				var config = AssetDatabase.LoadAssetAtPath<MobConfig>($"Assets/_Data/Mobs/{id}.asset");
				var actor = DinerCutsceneBuilder.Zombie(root, config, $"Body_{id}_{i++}", out var clips);
				var body = actor.transform.parent == root ? actor.transform : actor.transform.parent;
				body.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
				body.localScale *= BodyScale;
				if (!clips.TryGetValue("die", out var die))
				{
					Debug.LogError($"{Log} {id} has no die clip.");
					continue;
				}
				actor.Cues = new[] { new CutsceneActor.Cue { Clip = die, From = die.length - 0.02f } };
				Actors.Add(actor);
				// The last frame of the clip lies higher than the ground: down onto it by the lowest point of the skin.
				die.SampleAnimation(actor.gameObject, die.length - 0.02f);
				float low = float.MaxValue;
				foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
				{
					var baked = new Mesh();
					skin.BakeMesh(baked, true);
					foreach (var v in baked.vertices)
						low = Mathf.Min(low, (skin.transform.position + skin.transform.rotation * v).y);
					Object.DestroyImmediate(baked);
				}
				if (low < float.MaxValue)
					body.position += Vector3.up * (FloorY + 0.04f - sink - low); // the lot's paint and decals lie a few cm up
			}
		}

		// Beyond the fence of the lot: one mesh for the mountain, one for the plant. Nobody goes there.
		private static void Landscape(Transform outside)
		{
			const int nx = 26, nz = 90;
			var v = new Vector3[(nx + 1) * (nz + 1)];
			for (int i = 0; i <= nx; i++)
				for (int k = 0; k <= nz; k++)
				{
					float x = -66f - i / (float)nx * 170f, z = Mathf.Lerp(-260f, 260f, k / (float)nz);
					v[i * (nz + 1) + k] = new Vector3(x, Height(x, z), z);
				}
			var tris = new int[nx * nz * 6];
			int n = 0;
			for (int i = 0; i < nx; i++)
				for (int k = 0; k < nz; k++)
				{
					int a = i * (nz + 1) + k, b = a + nz + 1; // b is farther, toward −X: seen from above this order is clockwise
					foreach (int at in new[] { a, b, a + 1, a + 1, b, b + 1 })
						tris[n++] = at;
				}
			var mesh = new Mesh { name = "Mountain", vertices = v, uv = new Vector2[v.Length], triangles = tris };
			mesh.RecalculateNormals();
			var mountain = Child(outside, "Mountain").gameObject;
			mountain.AddComponent<MeshFilter>().sharedMesh = _soft.Keep(mesh);
			mountain.AddComponent<MeshRenderer>().sharedMaterial = Lit("Dawn_Mountain", new Color(0.13f, 0.17f, 0.16f), 0.05f);
			NoShadow(mountain);
			if (mesh.normals[nz / 2].y < 0f)
				Debug.LogError($"{Log} The mountain is inside out.");

			Material wall = Lit("Dawn_PlantConcrete", new Color(0.3f, 0.3f, 0.3f), 0.1f), steel = Lit("Dawn_PlantSteel", new Color(0.36f, 0.42f, 0.44f), 0.35f),
				red = Lit("Dawn_PlantRed", new Color(0.5f, 0.07f, 0.05f), 0.2f), lamp = Glow("Dawn_PlantLamp", new Color(5f, 0.35f, 0.2f)), window = Glow("Dawn_PlantWindow", new Color(1.8f, 1.2f, 0.5f));
			var plant = new GameObject("PlantTemp").transform;
			void Box(Material m, float x, float y, float z, float sx, float sy, float sz) => Primitive(PrimitiveType.Cube, "Box", plant, m, V3(x, y, z), Quaternion.identity, V3(sx, sy, sz));
			Box(wall, 0f, -2f, 0f, 26f, 5f, 62f); // the terrace it stands on
			Box(wall, -4f, 4f, -18f, 10f, 8f, 20f);
			Box(steel, -4f, 8.3f, -18f, 10.8f, 0.6f, 20.8f);
			for (int i = 0; i < 3; i++) // somebody is on the night shift after all
				Box(window, 1.05f, 5f, -24f + i * 3.4f, 0.1f, 1f, 1.6f);
			foreach (float z in new[] { -1f, 15f })
			{
				Tube(plant, wall, V3(3f, 2.8f, z), 13f, 4.6f);
				Tube(plant, steel, V3(3f, 5.2f, z), 13.4f, 0.4f);
				Box(steel, 3f, 5.9f, z, 0.8f, 0.5f, 13.4f);
			}
			Tube(plant, steel, V3(-7f, 5f, 25f), 11f, 9f);
			Primitive(PrimitiveType.Sphere, "Dome", plant, steel, V3(-7f, 9.5f, 25f), Quaternion.identity, V3(11f, 8f, 11f));
			for (int i = 0; i < 6; i++)
				Tube(plant, i % 2 == 0 ? wall : red, V3(-7f, 2.5f + i * 4.4f, -4.5f), 2.9f - i * 0.18f, 4.4f);
			Primitive(PrimitiveType.Sphere, "Lamp", plant, lamp, V3(-7f, 27.2f, -4.5f), Quaternion.identity, Vector3.one * 0.9f);
			Primitive(PrimitiveType.Cylinder, "Pipe", plant, steel, V3(1f, 8.2f, 8f), Quaternion.Euler(90f, 0f, 0f), V3(1.2f, 34f, 1.2f));
			plant.position = new Vector3(-112f, Height(-112f, 0f) + 6f, -6f);
			plant.localScale = Vector3.one * 1.4f;
			VenueKit.Combine(plant.gameObject, outside, "Cutscene_NightShift_Plant", false);
		}

		// A foot of the hill beyond the fence, then the ridge with its teeth.
		private static float Height(float x, float z)
		{
			float d = Mathf.InverseLerp(-66f, -236f, x), up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.95f, d));
			float ridge = 46f + 26f * Mathf.PerlinNoise(z * 0.011f + 3.1f, 0.4f) - Mathf.Abs(z + 25f) * 0.1f;
			float rough = (Mathf.PerlinNoise(x * 0.06f + 9f, z * 0.06f + 5f) - 0.5f) * 16f * Mathf.Clamp01(up * 2f);
			return -1.5f + d * 12f + up * ridge + rough;
		}
	}
}
