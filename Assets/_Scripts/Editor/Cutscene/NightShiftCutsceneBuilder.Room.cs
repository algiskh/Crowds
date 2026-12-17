using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The sets of "Ночная смена": the inside of the diner (the front half of the shell in DineryLevelBuilder: door at x = 9, windows
	// from 1.3 to 2.5 m every 1.5 m; the swing doors to the kitchen at x = −1.5), and what is seen beyond the lot: a mountain and the
	// sewage plant.
	public static partial class NightShiftCutsceneBuilder
	{
		private const float X0 = -1.5f, X1 = 9f, HalfZ = 5f, Ceiling = 2.95f, TableY = 0.765f, WallT = 0.12f;
		private const float KitchenZ = -2.2f, KitchenW = 1.5f, KitchenH = 2.15f;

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
			return m;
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
				white = Lit("Diner_TableTop", new Color(0.7f, 0.69f, 0.64f), 0.6f), tile = Lit("Diner_InTile", new Color(0.75f, 0.75f, 0.72f), 0.55f, 0f, LevelTextures.TileWhite, 0.8f),
				plank = Lit("Diner_InPlank", new Color(0.36f, 0.25f, 0.15f), 0.1f), ceiling = Lit("Diner_Ceiling", new Color(0.34f, 0.32f, 0.29f), 0.1f);

			// Still things are baked into single meshes, one submesh per material.
			var shell = new GameObject("ShellTemp").transform;
			shell.position = _room.position;
			const float t = WallT, door0 = KitchenZ - KitchenW * 0.5f, door1 = KitchenZ + KitchenW * 0.5f;
			Between(shell, ceiling, X0 - t, X1 + t, Ceiling, Ceiling + 0.1f, -HalfZ - t, HalfZ + t);
			Material black = Lit("Diner_FloorBlack", new Color(0.045f, 0.045f, 0.05f), 0.6f), light = Lit("Diner_FloorWhite", new Color(0.56f, 0.54f, 0.48f), 0.6f);
			Between(shell, light, X0 - 2f, X1 + t, -0.1f, 0f, -HalfZ - t, HalfZ + t);
			for (int i = 0; i < 21; i++)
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
			LongWall(shell, 1f, cream, red, steel, plank);
			// The front: windows on both sides of the boarded door.
			foreach (float s in new[] { -1f, 1f })
			{
				float z0 = s > 0f ? 1.3f : -HalfZ, z1 = s > 0f ? HalfZ : -1.3f;
				Between(shell, red, X1, X1 + t, 0f, 0.95f, z0, z1);
				Between(shell, cream, X1, X1 + t, 0.95f, 1.3f, z0, z1);
				Between(shell, cream, X1, X1 + t, 2.5f, Ceiling, z0, z1);
				for (int i = 0; i < 3; i++)
					Soft("Board", shell, plank, V3(X1 - 0.02f, 1.5f + i * 0.4f, (z0 + z1) * 0.5f), V3(0.04f, 0.2f, 3.7f), 0.006f, V3((i - 1) * 2.2f * s, 0f, 0f));
				for (int i = 0; i < 4; i++)
				{
					float z = Mathf.Lerp(z0, z1, i / 3f);
					Between(shell, steel, X1 - 0.01f, X1 + t, 1.3f, 2.5f, z - 0.05f, z + 0.05f);
				}
				Between(shell, steel, X1, X1 + t, 0f, 2.2f, s > 0f ? 0.95f : -1.3f, s > 0f ? 1.3f : -0.95f);
			}
			Between(shell, cream, X1, X1 + t, 2.2f, Ceiling, -1.3f, 1.3f);
			for (int i = 0; i < 5; i++)
				Soft("DoorBoard", shell, plank, V3(X1 - 0.03f, 0.45f + i * 0.4f, 0f), V3(0.045f, 0.19f, 2.3f), 0.006f, V3((i * 37 % 11 - 5) * 1.4f, 0f, 0f));
			Soft("Barricade", shell, white, V3(8.35f, 0.55f, 0.05f), V3(0.06f, 1.1f, 1.7f), 0.02f, V3(0f, 0f, 14f)); // a table top against the door
			Counter(shell, red, steel, white, dark);
			Booths(shell, red, steel, white);
			VenueKit.Combine(shell.gameObject, _room, "Cutscene_NightShift_Shell", true);

			_nearSide = Child(_room, "NearSide");
			var near = new GameObject("NearTemp").transform;
			near.position = _room.position;
			LongWall(near, -1f, cream, red, steel, plank);
			VenueKit.Combine(near.gameObject, _nearSide, "Cutscene_NightShift_Near", true);

			KitchenDoors(steel, dark);
			Lights();
		}

		// A long wall with a band of windows behind boards; every third one has its blinds down.
		private static void LongWall(Transform parent, float s, Material cream, Material red, Material steel, Material plank)
		{
			float z0 = s > 0f ? HalfZ : -HalfZ - WallT, z1 = z0 + WallT, inner = s * (HalfZ - 0.02f);
			Between(parent, red, X0, X1, 0f, 0.95f, z0, z1);
			Between(parent, cream, X0, X1, 0.95f, 1.3f, z0, z1);
			Between(parent, cream, X0, X1, 2.5f, Ceiling, z0, z1);
			var blind = Lit("Diner_Blind", new Color(0.62f, 0.58f, 0.48f), 0.2f);
			for (int n = 0; n < 7; n++)
			{
				float x = X0 + n * 1.5f, at = x + 0.75f;
				Between(parent, steel, x - 0.06f, x + 0.06f, 1.3f, 2.5f, z0 - 0.01f, z1 + 0.01f);
				if (n % 3 == 1)
					for (int i = 0; i < 20; i++)
						Soft("Slat", parent, blind, V3(at, 1.34f + i * 0.06f, inner), V3(1.36f, 0.004f, 0.055f), 0.001f, V3(s * 40f, 0f, 0f));
				else
					for (int i = 0; i < 3; i++)
						Soft("Board", parent, plank, V3(at, 1.5f + i * 0.42f + 0.05f * ((n * 5 + i * 3) % 3 - 1), inner), V3(1.62f, 0.21f, 0.04f), 0.006f,
							V3(0f, 0f, ((n * 7 + i * 11) % 9 - 4) * 1.6f));
			}
		}

		private static void Counter(Transform parent, Material red, Material steel, Material white, Material dark)
		{
			const float z0 = -0.7f, z1 = 3.1f, x = 1.2f, mid = (z0 + z1) * 0.5f;
			Soft("Counter", parent, red, V3(x, 0.5f, mid), V3(0.55f, 1f, z1 - z0), 0.02f);
			for (int i = 0; i < 3; i++)
				Soft("Band", parent, steel, V3(x, 0.3f + i * 0.22f, mid), V3(0.57f, 0.03f, z1 - z0 + 0.02f), 0.006f);
			Soft("Top", parent, white, V3(x, 1.03f, mid), V3(0.75f, 0.05f, z1 - z0 + 0.15f), 0.015f);
			Soft("Edge", parent, steel, V3(x, 1.03f, mid), V3(0.77f, 0.03f, z1 - z0 + 0.17f), 0.01f);
			for (int i = 0; i < 5; i++)
			{
				float z = z0 + 0.35f + i * 0.75f;
				Tube(parent, steel, V3(x + 0.75f, 0.36f, z), 0.06f, 0.72f);
				Tube(parent, steel, V3(x + 0.75f, 0.02f, z), 0.36f, 0.04f);
				Tube(parent, red, V3(x + 0.75f, 0.76f, z), 0.36f, 0.09f);
				Tube(parent, steel, V3(x + 0.75f, 0.74f, z), 0.375f, 0.04f);
			}
			// On it: a coffee machine, a till knocked askew, napkins, cups.
			Soft("Coffee", parent, steel, V3(x - 0.1f, 1.28f, 2.6f), V3(0.36f, 0.46f, 0.42f), 0.03f);
			Soft("CoffeeFace", parent, dark, V3(x + 0.09f, 1.2f, 2.6f), V3(0.02f, 0.22f, 0.3f), 0.006f);
			Soft("Till", parent, dark, V3(x - 0.05f, 1.19f, -0.25f), V3(0.36f, 0.26f, 0.38f), 0.03f, V3(0f, 12f, 0f));
			Soft("Napkins", parent, steel, V3(x + 0.15f, 1.12f, 1.1f), V3(0.1f, 0.13f, 0.12f), 0.01f);
			for (int i = 0; i < 3; i++)
				Tube(parent, white, V3(x + 0.05f + 0.1f * (i % 2), 1.1f, 1.7f + i * 0.13f), 0.075f, 0.09f);
			// Back bar: a shelf with glasses, the menu boards.
			Soft("BackBar", parent, steel, V3(X0 + 0.28f, 0.46f, 1.8f), V3(0.5f, 0.92f, 4.6f), 0.015f);
			Material board = Lit("Diner_InMenu", new Color(0.07f, 0.085f, 0.075f), 0.15f), chalk = Glow("Diner_Chalk", new Color(0.5f, 0.48f, 0.42f));
			for (int b = 0; b < 3; b++)
			{
				Soft("Menu", parent, board, V3(X0 + 0.03f, 2.35f, 0.4f + b * 1.35f), V3(0.04f, 0.72f, 1.2f), 0.01f);
				for (int i = 0; i < 5; i++)
					Primitive(PrimitiveType.Cube, "Chalk", parent, chalk, V3(X0 + 0.052f, 2.6f - i * 0.115f, 0.3f + b * 1.35f + 0.05f * (i * 3 % 4)), Quaternion.identity,
						V3(0.002f, 0.022f, 0.45f + 0.1f * ((i * 5 + b) % 4)));
			}
			Soft("Shelf", parent, steel, V3(X0 + 0.16f, 1.5f, 1.8f), V3(0.3f, 0.03f, 4.2f), 0.006f);
			for (int i = 0; i < 14; i++)
				Tube(parent, i % 4 == 0 ? red : white, V3(X0 + 0.17f, 1.585f, -0.1f + i * 0.29f), 0.08f, 0.14f);
		}

		private static void Booths(Transform parent, Material red, Material steel, Material white)
		{
			const float z = 4.1f, depth = 1.6f;
			void Bench(float x, float face) // face: the way one looks from it along X
			{
				Soft("Seat", parent, red, V3(x, 0.335f, z), V3(0.56f, 0.2f, depth), 0.04f);
				Soft("Plinth", parent, steel, V3(x, 0.12f, z), V3(0.5f, 0.24f, depth - 0.04f), 0.01f);
				Soft("Back", parent, red, V3(x - face * 0.3f, 0.78f, z), V3(0.16f, 0.92f, depth), 0.05f, V3(0f, 0f, face * 7f));
				Soft("Rail", parent, steel, V3(x - face * 0.36f, 1.24f, z), V3(0.1f, 0.03f, depth), 0.01f);
			}
			foreach (float x in new[] { 4.2f, 6.7f })
			{
				Soft("Table", parent, white, V3(x, TableY - 0.02f, z - 0.02f), V3(0.94f, 0.04f, depth), 0.012f);
				Soft("TableEdge", parent, steel, V3(x, TableY - 0.02f, z - 0.02f), V3(0.955f, 0.026f, depth + 0.015f), 0.008f);
				Tube(parent, steel, V3(x, 0.37f, z), 0.1f, 0.74f);
				Soft("Shaker", parent, steel, V3(x + 0.1f, TableY + 0.05f, 4.65f), V3(0.05f, 0.1f, 0.05f), 0.01f);
				Soft("Ketchup", parent, red, V3(x - 0.02f, TableY + 0.08f, 4.68f), V3(0.06f, 0.16f, 0.06f), 0.02f);
				Bench(x - 0.79f, 1f);
				Bench(x + 0.79f, -1f);
			}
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
				var m = Glow(sunny ? "Diner_WindowSunrise" : "Diner_WindowBlue", sunny ? new Color(1f, 0.46f, 0.2f) : new Color(0.1f, 0.15f, 0.33f));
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
				Down(Lamp("Light", lamp, LightType.Spot, V3(0f, -0.05f, 0f), new Color(1f, 0.72f, 0.42f), x > 5f ? 26f : 15f, 6f, x > 5f), 135f, 60f);
			}
			// The counter, a tube where Ray and Jody meet, red neon from the street, the cold kitchen.
			Lamp("CounterLight", _room, LightType.Point, V3(0.5f, 2.5f, 1.6f), new Color(1f, 0.74f, 0.46f), 5f, 5f);
			Down(Lamp("MeetLight", _room, LightType.Spot, V3(3.1f, 2.85f, -3.1f), new Color(1f, 0.82f, 0.6f), 30f, 6f, true), 130f, 70f);
			Lamp("NeonRed", _room, LightType.Point, V3(8.2f, 2.3f, -1.8f), new Color(1f, 0.16f, 0.14f), 1.2f, 5f);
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

		// The level without the game in it; a muzzle in a gap of the boarded door.
		private static void Set(GameObject level, Transform outside)
		{
			var set = (GameObject)PrefabUtility.InstantiatePrefab(level, outside);
			set.GetComponent<NightLighting>().enabled = false; // the light is the cutscene's
			foreach (string group in new[] { "Mission", "SpawnPoints", "StageLoot", "AmmoFallbackPoints" })
				set.transform.Find(group).gameObject.SetActive(false);
			foreach (var crate in set.GetComponentsInChildren<Breakable>()) // loot crates in front of the camera
				if ((crate.transform.position - RayOut).sqrMagnitude < 100f)
					crate.gameObject.SetActive(false);
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset");
			var muzzle = (GameObject)PrefabUtility.InstantiatePrefab(gun.Model.gameObject, outside);
			muzzle.name = "Muzzle";
			float length = gun.Model.Muzzle.localPosition.z;
			Vector3 hidden = G(11.2f - length, 1.11f, 0.5f), seen = G(11.85f - length, 1.13f, 0.5f), turn = new(0f, 90f, 0f);
			Move(muzzle, K(0f, hidden, turn), K(T.Muzzle, hidden, turn, stop: true), K(T.Muzzle + 0.28f, seen, turn, stop: true), K(T.Enter - 1.9f, seen, turn, stop: true),
				K(T.Enter - 1.3f, hidden, turn, stop: true));
			Sound("Assets/_Sounds/shotgun_clock.mp3", T.Muzzle + 0.1f, 0.7f);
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
