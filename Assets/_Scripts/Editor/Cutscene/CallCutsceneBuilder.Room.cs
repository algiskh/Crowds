using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The room in Ray's trailer: shell, kitchen, furniture, takeaway boxes, Ray on his sofa, the television. Its door and windows are
	// those of Trailer_Travel seen from the street (VehicleBuilder.BuildTravelTrailer): the same sides, sizes and distances. Only
	// the width is a stage one (3 m instead of 2.4).
	public static partial class CallCutsceneBuilder
	{
		private const float ScreenY = 0.9875f, ScreenZ = 1.8f, ScreenW = 0.66f, ScreenH = 0.495f;
		private const float HalfX = 1.5f, Back = -3.75f, Front = 2.45f, Height = 2.2f;
		// Trailer → room: z of the trailer's model + ShiftZ, its floor is 0.6 m up.
		private const float ShiftZ = -0.55f, FloorY = 0.6f;
		private static readonly (float side, float z, float y, float length, float height)[] Windows =
		{
			(1f, -2f, 1.9f, 1.3f, 0.65f), (1f, -0.3f, 1.9f, 0.8f, 0.5f), (-1f, -2f, 1.9f, 1.2f, 0.65f), (-1f, 0.9f, 1.9f, 1.6f, 0.65f),
		};
		private const float DoorZ = 1.35f + ShiftZ, DoorW = 0.72f, DoorH = 1.75f;

		private static Material Dark => Lit("Room_Dark", new Color(0.055f, 0.055f, 0.06f), 0.45f);
		private static Material Metal => Lit("Room_Metal", new Color(0.55f, 0.56f, 0.58f), 0.6f, 0.7f);
		private static Material Red => Lit("Room_Red", new Color(0.5f, 0.07f, 0.06f), 0.15f);
		private static Material Wood => Lit("Room_Furniture", new Color(0.5f, 0.46f, 0.5f), 0.35f, 0f, "Furniture_Wood", 1.6f);
		private static Material PhoneSkin => Lit("Phone", Color.white, 0.1f, 0f, "Cell_Phone");
		private const float PhoneTop = SoftMesh.PhoneThickness + 0.0003f, PhoneScreenZ = 0.0195f, PhoneScreen = 0.028f;

		// Everything on the left wall: hidden when the camera looks from that side, like the fourth wall of a stage.
		private static Transform _leftSide;
		private const float TableX = -0.8f, TableZ = 0.02f;
		private const float RayZ = 0.27f; // where he sits

		private static void BuildWalls()
		{
			_leftSide = Child(_room, "LeftSide");
			var wood = Lit("Room_Panelling", new Color(0.82f, 0.95f, 1f), 0.3f, 0f, "Wood_Panelling", 0.8f);
			var floor = Lit("Room_Floor", new Color(0.62f, 0.55f, 0.48f), 0.3f, 0f, "Floor_Wood", 1.1f, 0.74f); // boards 10 cm wide, along the trailer
			var ceiling = Lit("Room_Ceiling", new Color(0.62f, 0.6f, 0.54f), 0.3f, 0f, "Metal_Ceiling", 1.15f, 1.63f);
			var trim = Lit("Room_Trim", new Color(0.24f, 0.15f, 0.09f), 0.3f);
			var root = Child(_room, "Walls");
			const float t = 0.08f;
			const float length = Front - Back, mid = (Front + Back) * 0.5f;
			void Wall(string name, float x0, float x1, float y0, float y1, float z0, float z1) =>
				Soft(name, x1 < 0f ? _leftSide : root, wood, P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), P(x1 - x0, y1 - y0, z1 - z0), 0.002f);
			Soft("Floor", root, floor, P(0f, -0.05f, mid), P(HalfX * 2f + 0.2f, 0.1f, length + 0.2f), 0.002f);
			Soft("Ceiling", root, ceiling, P(0f, Height + 0.05f, mid), P(HalfX * 2f + 0.2f, 0.1f, length + 0.2f), 0.002f);
			Wall("WallFront", -HalfX, HalfX, 0f, Height, Front, Front + t);
			Wall("WallBack", -HalfX, HalfX, 0f, Height, Back - t, Back);
			foreach (float side in new[] { -1f, 1f })
			{
				float x0 = side < 0f ? -HalfX - t : HalfX, x1 = x0 + t, from = Back;
				foreach (var w in System.Linq.Enumerable.OrderBy(System.Linq.Enumerable.Where(Windows, w => w.side == side), w => w.z))
				{
					float wz0 = w.z + ShiftZ - w.length * 0.5f, wz1 = wz0 + w.length, wy0 = w.y - FloorY - w.height * 0.5f, wy1 = wy0 + w.height;
					Wall("Wall", x0, x1, 0f, Height, from, wz0);
					Wall("WallLow", x0, x1, 0f, wy0, wz0, wz1);
					Wall("WallHigh", x0, x1, wy1, Height, wz0, wz1);
					from = wz1;
					Window(side < 0f ? _leftSide : root, side, (wz0 + wz1) * 0.5f, (wy0 + wy1) * 0.5f, w.length, w.height, trim);
				}
				Wall("Wall", x0, x1, 0f, Height, from, Front);
			}
			// The window in the end of the trailer, behind the television: the curtain is drawn.
			var cloth = Lit("Room_Curtain", new Color(0.42f, 0.36f, 0.27f), 0.05f);
			const float ey = 1.7f - FloorY;
			Soft("EndWindowFrame", root, trim, P(0f, ey, Front - 0.008f), P(1.62f, 0.62f, 0.03f), 0.006f);
			for (int i = 0; i < 12; i++)
				Soft("Curtain", root, cloth, P(-0.69f + i * 0.125f, ey - 0.01f, Front - 0.035f), P(0.135f, 0.6f, 0.045f), 0.02f, P(0f, i % 2 == 0 ? 12f : -12f, 0f));
			// The door to the street: a slab with a window, the handle on the side of the kitchen like outside.
			var door = Child(root, "Door");
			door.localPosition = P(HalfX, 0.03f, DoorZ);
			var panel = Lit("Room_Door", new Color(0.5f, 0.47f, 0.4f), 0.3f);
			Soft("Frame", door, trim, P(-0.012f, DoorH * 0.5f, 0f), P(0.035f, DoorH + 0.1f, DoorW + 0.12f), 0.006f);
			Soft("Panel", door, panel, P(-0.025f, DoorH * 0.5f, 0f), P(0.035f, DoorH, DoorW), 0.008f);
			Soft("GlassFrame", door, trim, P(-0.04f, DoorH * 0.5f + 0.4f, 0f), P(0.02f, 0.61f, DoorW - 0.2f), 0.005f);
			Soft("Glass", door, Led("Room_NightGlass", new Color(0.03f, 0.045f, 0.1f)), P(-0.046f, DoorH * 0.5f + 0.4f, 0f), P(0.012f, 0.55f, DoorW - 0.26f), 0.003f);
			Soft("Handle", door, Metal, P(-0.065f, DoorH * 0.5f - 0.08f, -DoorW * 0.5f + 0.09f), P(0.04f, 0.04f, 0.12f), 0.01f);
			Soft("Mat", root, Lit("Room_Mat", new Color(0.1f, 0.11f, 0.1f), 0.02f), P(1.16f, 0.006f, DoorZ), P(0.5f, 0.014f, 0.72f), 0.004f);
			// Skirting and cornice.
			foreach (float x in new[] { -1f, 1f })
			{
				Soft("Skirting", x < 0f ? _leftSide : root, trim, P(x * (HalfX - 0.01f), 0.05f, mid), P(0.025f, 0.1f, length), 0.006f);
				Soft("Cornice", x < 0f ? _leftSide : root, trim, P(x * (HalfX - 0.015f), Height - 0.03f, mid), P(0.04f, 0.06f, length), 0.01f);
			}
			Soft("Skirting", root, trim, P(0f, 0.05f, Front - 0.01f), P(HalfX * 2f, 0.1f, 0.025f), 0.006f);
			Soft("Cornice", root, trim, P(0f, Height - 0.03f, Front - 0.015f), P(HalfX * 2f, 0.06f, 0.04f), 0.01f);
			// Moonlight through the blinds of the kitchen: outside the moon is on this side too.
			var moon = Lamp("Moonlight", _room, LightType.Spot, P(4.2f, 3.4f, -1.6f), new Color(0.42f, 0.52f, 1f), 30f, 9f, true);
			moon.spotAngle = 46f;
			moon.innerSpotAngle = 36f;
			moon.transform.LookAt(_room.TransformPoint(P(0.3f, 0.35f, -1.6f)));
		}

		// Frame and blinds of a side window.
		private static void Window(Transform parent, float side, float z, float y, float length, float height, Material trim)
		{
			var blind = Lit("Room_Blind", new Color(0.72f, 0.68f, 0.58f), 0.25f);
			foreach (float s in new[] { -1f, 1f })
			{
				Soft("Sill", parent, trim, P(side * (HalfX - 0.01f), y + s * height * 0.5f, z), P(0.07f, 0.05f, length + 0.1f), 0.01f);
				Soft("Jamb", parent, trim, P(side * (HalfX - 0.01f), y, z + s * length * 0.5f), P(0.06f, height, 0.05f), 0.01f);
			}
			int slats = Mathf.RoundToInt(height / 0.05f);
			for (int i = 0; i < slats; i++)
				Soft("Slat", parent, blind, P(side * (HalfX - 0.03f), y + Mathf.Lerp(-0.5f, 0.5f, (i + 0.5f) / slats) * height, z), P(0.045f, 0.003f, length - 0.04f), 0.001f,
					P(i % 5 == 3 ? 1.6f : 0f, 0f, side * 38f));
		}

		private static void BuildFurniture()
		{
			var fabric = Lit("Room_Sofa", new Color(0.7f, 0.66f, 0.64f), 0.38f, 0f, "Sofa_Leather", 1.3f);
			var white = Lit("Room_Enamel", new Color(0.7f, 0.69f, 0.64f), 0.55f);
			var cream = Lit("Room_Cream", new Color(0.74f, 0.68f, 0.54f), 0.15f);
			Material wood = Wood, dark = Dark, metal = Metal, red = Red;

			// Sofa: Ray sits at its left end near the front edge (his shins must clear it), the back leans as his does.
			var sofa = Child(_room, "Sofa");
			const float middle = 0.31f, seatX = 0.62f; // between the arms; one seat
			Soft("Base", sofa, fabric, P(middle, 0.17f, 0.08f), P(1.3f, 0.26f, 0.64f), 0.04f);
			for (int i = 0; i < 2; i++)
			{
				Soft("Seat", sofa, fabric, P(i * seatX, 0.325f, 0.15f), P(seatX - 0.01f, 0.16f, 0.56f), 0.05f);
				Soft("Back", sofa, fabric, P(i * seatX, 0.62f, RayZ - 0.505f), P(seatX - 0.01f, 0.7f, 0.2f), 0.07f, P(-25f, 0f, 0f));
			}
			foreach (float x in new[] { -0.41f, middle * 2f + 0.41f })
				Soft("Arm", sofa, fabric, P(x, 0.29f, 0.05f), P(0.19f, 0.5f, 0.74f), 0.07f);

			// TV stand with open shelves: a VCR and tapes.
			var stand = Child(_room, "TvStand");
			const float z = 2.02f;
			Soft("Top", stand, wood, P(0f, 0.62f, z), P(1.24f, 0.04f, 0.52f), 0.008f);
			Soft("Shelf", stand, wood, P(0f, 0.36f, z), P(1.18f, 0.025f, 0.5f), 0.005f);
			Soft("Bottom", stand, wood, P(0f, 0.06f, z), P(1.18f, 0.04f, 0.5f), 0.005f);
			Soft("BackPanel", stand, wood, P(0f, 0.33f, z + 0.24f), P(1.18f, 0.56f, 0.02f), 0.004f);
			foreach (float x in new[] { -0.6f, 0f, 0.6f })
				Soft("Side", stand, wood, P(x, 0.32f, z), P(0.03f, 0.6f, 0.5f), 0.006f);
			Soft("Vcr", stand, dark, P(-0.3f, 0.43f, z - 0.02f), P(0.42f, 0.1f, 0.34f), 0.01f);
			Soft("VcrSlot", stand, metal, P(-0.36f, 0.445f, z - 0.192f), P(0.2f, 0.022f, 0.006f), 0.002f);
			Clock(stand, P(-0.22f, 0.418f, z - 0.194f), 0.026f, Led("Room_LedGreen", new Color(0.15f, 1.6f, 0.75f)));
			var tapeRed = Lit("Room_TapeRed", new Color(0.4f, 0.07f, 0.06f), 0.3f);
			var tapeCream = Lit("Room_TapeCream", new Color(0.6f, 0.55f, 0.42f), 0.3f);
			for (int i = 0; i < 13; i++)
				Soft("Tape", stand, i % 4 == 0 ? tapeRed : i % 4 == 2 ? tapeCream : dark, P(0.07f + i * 0.033f, 0.475f, z - 0.1f), P(0.027f, 0.195f, 0.11f), 0.003f,
					P(0f, 0f, i > 10 ? 9f : 0f));

			// Side table with the phone, on his left: the way to the door stays free.
			var table = Child(_room, "SideTable");
			table.localPosition = P(TableX, 0f, TableZ);
			Soft("Top", table, wood, P(0f, 0.46f, 0f), P(0.44f, 0.03f, 0.44f), 0.01f);
			Soft("Low", table, wood, P(0f, 0.16f, 0f), P(0.38f, 0.02f, 0.38f), 0.006f);
			foreach (float x in new[] { -1f, 1f })
				foreach (float zz in new[] { -1f, 1f })
					Soft("Leg", table, wood, P(x * 0.18f, 0.225f, zz * 0.18f), P(0.035f, 0.45f, 0.035f), 0.006f);
			var phone = Child(table, "Phone");
			phone.SetLocalPositionAndRotation(P(0.08f, 0.475f, -0.08f), Quaternion.Euler(0f, 46f, 0f));
			Put("Body", phone, PhoneSkin, _soft.Phone(), Vector3.zero);

			// Kitchen along the wall of the door, behind the sofa: lockers over the windows, as in a real trailer.
			var kitchen = Child(_room, "Kitchen");
			var front = Lit("Room_Cabinet", new Color(0.85f, 0.78f, 0.8f), 0.35f, 0f, "Furniture_Wood", 1.6f);
			const float z0 = -3f, z1 = -0.92f, length = z1 - z0, side = HalfX - 0.26f;
			Soft("Counter", kitchen, wood, P(side, 0.44f, (z0 + z1) * 0.5f), P(0.5f, 0.86f, length), 0.008f);
			Soft("Worktop", kitchen, white, P(side - 0.01f, 0.89f, (z0 + z1) * 0.5f), P(0.56f, 0.04f, length + 0.03f), 0.008f);
			const float lockerZ0 = -3f, lockerZ1 = -0.4f;
			Soft("Lockers", kitchen, wood, P(HalfX - 0.16f, 1.95f, (lockerZ0 + lockerZ1) * 0.5f), P(0.32f, 0.44f, lockerZ1 - lockerZ0), 0.008f);
			void Doors(float x, float y, float h, float from, float to, int count, float handle)
			{
				float pitch = (to - from) / count;
				for (int i = 0; i < count; i++)
				{
					float at = from + (i + 0.5f) * pitch;
					Soft("Door", kitchen, front, P(x, y, at), P(0.02f, h, pitch - 0.03f), 0.005f);
					Soft("Handle", kitchen, metal, P(x - 0.018f, y + handle, at + (i % 2 == 0 ? 0.5f : -0.5f) * (pitch - 0.14f)), P(0.018f, 0.09f, 0.014f), 0.004f);
				}
			}
			Doors(side - 0.255f, 0.45f, 0.72f, z0, z1, 4, 0.24f);
			Doors(HalfX - 0.325f, 1.95f, 0.38f, lockerZ0, lockerZ1, 5, -0.1f);
			// Sink under the small window, stove, microwave, fridge in the far corner.
			Soft("Sink", kitchen, metal, P(side - 0.02f, 0.905f, -1.2f), P(0.36f, 0.02f, 0.42f), 0.006f);
			Soft("Bowl", kitchen, dark, P(side - 0.02f, 0.913f, -1.2f), P(0.3f, 0.01f, 0.36f), 0.004f);
			Rod("Tap", kitchen, metal, P(side + 0.18f, 0.91f, -1.2f), P(side + 0.18f, 1.12f, -1.2f), 0.022f);
			Rod("Tap", kitchen, metal, P(side + 0.18f, 1.12f, -1.2f), P(side + 0.02f, 1.1f, -1.2f), 0.018f);
			Soft("Stove", kitchen, dark, P(side - 0.02f, 0.915f, -1.85f), P(0.44f, 0.02f, 0.5f), 0.005f);
			foreach (float z2 in new[] { -1.97f, -1.73f })
				Disc("Burner", kitchen, metal, P(side - 0.02f, 0.93f, z2), 0.17f, 0.01f);
			var microwave = Child(kitchen, "Microwave");
			microwave.SetLocalPositionAndRotation(P(side + 0.02f, 1.05f, -2.6f), Quaternion.Euler(0f, 90f, 0f)); // its front looks at −X
			Soft("Body", microwave, dark, Vector3.zero, P(0.48f, 0.28f, 0.36f), 0.015f);
			Clock(microwave, P(0.12f, 0.06f, -0.184f), 0.034f, Led("Room_LedAmber", new Color(1.8f, 0.6f, 0.08f)));
			Soft("Fridge", kitchen, white, P(HalfX - 0.32f, 0.82f, -3.36f), P(0.62f, 1.64f, 0.66f), 0.05f);
			Soft("FridgeSeam", kitchen, dark, P(HalfX - 0.632f, 1.17f, -3.36f), P(0.006f, 0.012f, 0.64f), 0.002f);

			// Walls: a pennant, frames, a dartboard; an army duffel bag in the corner.
			var walls = Child(_room, "OnTheWalls");
			Put("Pennant", _leftSide, red, _soft.Tapered(new Vector2(0.015f, 0.004f), new Vector2(0.26f, 0.004f), 0.62f, true), P(-HalfX + 0.012f, 1.5f, 1.5f),
				P(90f, 0f, 90f));
			Soft("PennantBand", _leftSide, cream, P(-HalfX + 0.013f, 1.5f, 2.12f), P(0.006f, 0.27f, 0.04f), 0.002f);
			foreach (var (fx, fy, w, h) in new[] { (-1.06f, 1.55f, 0.3f, 0.22f), (-1.02f, 1.2f, 0.2f, 0.26f), (1.02f, 1.5f, 0.34f, 0.46f) })
			{
				Soft("Frame", walls, dark, P(fx, fy, Front - 0.015f), P(w, h, 0.025f), 0.004f);
				Soft("Print", walls, fx > 0f ? red : cream, P(fx, fy, Front - 0.029f), P(w - 0.05f, h - 0.05f, 0.004f), 0.001f);
			}
			var board = Child(_leftSide, "Dartboard");
			board.SetLocalPositionAndRotation(P(-HalfX + 0.02f, 1.5f, -1f), Quaternion.Euler(0f, 0f, -90f));
			Disc("Rim", board, dark, P(0f, 0f, 0f), 0.44f, 0.03f);
			Disc("Ring", board, cream, P(0f, 0.016f, 0f), 0.34f, 0.004f);
			Disc("Ring", board, red, P(0f, 0.018f, 0f), 0.22f, 0.004f);
			Disc("Ring", board, cream, P(0f, 0.02f, 0f), 0.14f, 0.004f);
			Disc("Bull", board, dark, P(0f, 0.022f, 0f), 0.04f, 0.004f);
			var bag = Child(_room, "Duffel");
			bag.SetLocalPositionAndRotation(P(-1.2f, 0.2f, 1.62f), Quaternion.Euler(0f, 6f, 0f));
			Soft("Bag", bag, Lit("Room_Army", new Color(0.17f, 0.2f, 0.11f), 0.08f), Vector3.zero, P(0.4f, 0.4f, 0.85f), 0.19f);
			foreach (float o in new[] { -0.2f, 0.2f })
				Soft("Strap", bag, dark, P(0f, 0f, o), P(0.41f, 0.41f, 0.035f), 0.017f);
		}

		// All the clocks in the room go from 1:17 to 1:18 at T.Clock.
		private static void Clock(Transform parent, Vector3 position, float size, Material m)
		{
			Only(Digits(parent, "1:17", position, size, m), -1f, T.Clock);
			Only(Digits(parent, "1:18", position, size, m), T.Clock, 1000f);
		}

		// Seven-segment digits (1, 7 and 8 only), size = the width of one; seen from −Z (or from +Z).
		private static Transform Digits(Transform parent, string text, Vector3 position, float size, Material m, bool fromBehind = false)
		{
			var root = Child(parent, "Clock");
			root.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, fromBehind ? 180f : 0f, 0f));
			float x = 0f;
			void Bar(float bx, float by, float w, float h) =>
				Primitive(PrimitiveType.Cube, "Bar", root, m, P(x + bx * size, by * size, 0f), Quaternion.identity, P(w * size, h * size, 0.001f))
					.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			foreach (char c in text)
			{
				if (c == ':')
				{
					Bar(0.3f, 0.35f, 0.16f, 0.16f);
					Bar(0.3f, -0.35f, 0.16f, 0.16f);
					x += size * 0.4f;
					continue;
				}
				Bar(0.5f, 0.42f, 0.14f, 0.7f);
				Bar(0.5f, -0.42f, 0.14f, 0.7f);
				if (c is '7' or '8')
					Bar(0.2f, 0.82f, 0.6f, 0.14f);
				if (c == '8')
				{
					Bar(0.2f, 0f, 0.6f, 0.14f);
					Bar(0.2f, -0.82f, 0.6f, 0.14f);
					Bar(-0.1f, 0.42f, 0.14f, 0.7f);
					Bar(-0.1f, -0.42f, 0.14f, 0.7f);
				}
				x += size * 1.1f;
			}
			return root;
		}

		private static void BuildClutter()
		{
			var root = Child(_room, "Clutter");
			var card = Lit("Room_Cardboard", new Color(0.62f, 0.5f, 0.36f), 0.08f);
			var print = Lit("Room_PizzaLid", Color.white, 0.12f, 0f, "Pizza_Box");
			var inside = Lit("Room_PizzaInside", Color.white, 0.12f, 0f, "Pizza_Inside");
			var paper = Lit("Room_WokPaper", new Color(0.8f, 0.78f, 0.72f), 0.2f);
			var carton = Lit("Room_WokBox", Color.white, 0.2f, 0f, "Wok_Box");
			var cola = Lit("Room_CanRed", new Color(0.55f, 0.05f, 0.05f), 0.65f, 0.5f);
			var blue = Lit("Room_CanBlue", new Color(0.06f, 0.16f, 0.42f), 0.65f, 0.5f);
			Material metal = Metal;

			void Pizza(float x, float y, float z, float yaw, float size = 0.36f)
			{
				var box = Child(root, "Pizza");
				box.SetLocalPositionAndRotation(P(x, y, z), Quaternion.Euler(0f, yaw, 0f));
				Soft("Box", box, card, P(0f, 0.022f, 0f), P(size, 0.044f, size), 0.004f);
				Plate("Lid", box, print, P(0f, 0.0446f, 0f), P(90f, 0f, 0f), size, size);
			}
			void OpenPizza(float x, float y, float z, float yaw)
			{
				const float size = 0.38f;
				var box = Child(root, "PizzaOpen");
				box.SetLocalPositionAndRotation(P(x, y, z), Quaternion.Euler(0f, yaw, 0f));
				Soft("Bottom", box, card, P(0f, 0.004f, 0f), P(size, 0.006f, size), 0.002f);
				foreach (float s in new[] { -1f, 1f })
				{
					Soft("Side", box, card, P(s * size * 0.5f, 0.022f, 0f), P(0.004f, 0.044f, size), 0.0015f);
					Soft("Side", box, card, P(0f, 0.022f, s * size * 0.5f), P(size, 0.044f, 0.004f), 0.0015f);
				}
				var hinge = Child(box, "Hinge");
				hinge.SetLocalPositionAndRotation(P(0f, 0.044f, size * 0.5f), Quaternion.Euler(-68f, 0f, 0f));
				Soft("Lid", hinge, card, P(0f, 0f, size * 0.5f), P(size, 0.004f, size), 0.0015f);
				Plate("Leftovers", box, inside, P(0f, 0.0076f, 0f), P(90f, 0f, 0f), size - 0.006f, size - 0.006f);
			}
			// A closed carton: flat sides with the print of the unfolded box, nothing that a model of the game wouldn't have.
			void Wok(float x, float y, float z, float yaw, bool fallen = false)
			{
				var wok = Child(root, "Wok");
				wok.SetLocalPositionAndRotation(P(x, y + (fallen ? 0.045f : 0f), z), Quaternion.Euler(fallen ? 80f : 0f, yaw, 0f));
				Put("Carton", wok, carton, _soft.Carton(new Vector2(0.08f, 0.066f), new Vector2(0.112f, 0.096f), 0.11f, 0.02f, 0.035f), Vector3.zero);
			}
			void Can(float x, float y, float z, Material m, bool fallen = false, float yaw = 0f)
			{
				var can = Child(root, "Can");
				can.SetLocalPositionAndRotation(P(x, y + (fallen ? 0.033f : 0f), z), Quaternion.Euler(fallen ? 90f : 0f, yaw, 0f));
				Disc("Body", can, m, P(0f, 0.06f, 0f), 0.066f, 0.105f);
				Disc("Top", can, metal, P(0f, 0.115f, 0f), 0.056f, 0.008f);
				Disc("Bottom", can, metal, P(0f, 0.005f, 0f), 0.056f, 0.008f);
				Disc("Band", can, paper, P(0f, 0.075f, 0f), 0.0665f, 0.014f);
			}

			// Under his heels, by the sofa and on it, in front of the television, on the table and in the kitchen.
			Pizza(0.02f, 0f, RayZ + 0.86f, 8f);
			Pizza(-0.86f, 0f, 0.52f, -14f, 0.4f);
			Pizza(-0.84f, 0.045f, 0.51f, 9f, 0.4f);
			Pizza(-0.87f, 0.09f, 0.53f, -5f);
			Pizza(0.62f, 0.41f, 0.22f, 12f);
			OpenPizza(0.62f, 0f, 1.2f, 24f);
			OpenPizza(-0.5f, 0f, 1.12f, -16f);
			Pizza(1.02f, 0f, 1.75f, 40f);
			Wok(0.3f, 0f, 1.46f, 65f, true);
			Wok(TableX - 0.1f, 0.475f, TableZ + 0.09f, -20f);
			Wok(0.5f, 0.64f, 1.95f, -15f);
			Wok(1.16f, 0.91f, -1.02f, 25f);
			// His mug of the town's diner on the table (DinerProps), the handle toward him.
			DinerProps.Ensure();
			DinerProps.Put(root, DinerProps.MugPrefab, P(TableX + 0.11f, 0.475f, TableZ + 0.12f), P(0f, 125f, 0f), "Mug");
			Can(-0.16f, 0f, 1.5f, cola);
			Can(-0.38f, 0f, 0.8f, blue, true, 62f);
			Can(-0.46f, 0.64f, 1.92f, blue);
			Pizza(1.2f, 0.91f, -2.2f, 6f);
			Pizza(1.21f, 0.955f, -2.19f, -9f);
		}

		private static CutsceneActor BuildRay()
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.RayHomePrefab), _room);
			go.name = "Ray";
			go.transform.localPosition = P(0f, 0.02f, RayZ);
			// The remote lies in the right hand, which is on his knee in the "facepalm" pose.
			CutsceneCharacters.Ray("Ray_SitFacepalm").SampleAnimation(go, 0f);
			var hand = CutsceneCharacters.Bone(go, "RightHand");
			var remote = new GameObject("Remote").transform;
			remote.SetParent(_room, false);
			remote.SetPositionAndRotation(hand.position + hand.up * 0.085f - _room.up * 0.032f, // Mixamo: a bone points along its Y
				Quaternion.LookRotation(_room.TransformDirection(P(-0.1f, 0.22f, 1f))));
			Soft("Body", remote, Dark, P(0f, 0f, 0.03f), P(0.045f, 0.018f, 0.17f), 0.007f);
			Soft("Power", remote, Red, P(0.012f, 0.01f, 0.1f), P(0.009f, 0.004f, 0.009f), 0.0015f);
			Soft("Keys", remote, Metal, P(0f, 0.01f, 0.05f), P(0.03f, 0.003f, 0.06f), 0.001f);
			remote.SetParent(hand, true);
			return go.GetComponent<CutsceneActor>();
		}

		// ================================================================== television

		// Name of the picture and the sound, start, how restless the light is, flashes per second, zoom by the end and what on.
		private static readonly (string name, float time, float flicker, float beat, float zoom, Vector2 at)[] Channels =
		{
			(null, 0f, 0.55f, 0f, 1f, default), ("weather", 6.6f, 0.16f, 0f, 1f, default), ("talkshow", 9f, 0.2f, 0f, 2.1f, new(0.49f, 0.76f)),
			("standby", 11.2f, 0.1f, 0f, 1f, default), ("music", 13.2f, 0.45f, 1.9f, 2.1f, new(0.3f, 0.72f)), ("signoff", 17f, 0.12f, 0f, 1f, default),
		};

		private static CutsceneTv BuildTv(Renderer[] windows, Light windowLight)
		{
			var root = Child(_room, "Television");
			// As plain as the models of the game: a case, a frame, a speaker, two knobs, an antenna. No buttons, no lamp.
			var plastic = Lit("Tv_Case", new Color(0.075f, 0.07f, 0.068f), 0.3f);
			Material dark = Dark, metal = Metal;
			const float side = 0.06f, top = 0.05f, low = 0.1f;
			const float w = ScreenW + side * 2f, front = ScreenZ - 0.03f, y0 = ScreenY - ScreenH * 0.5f - low, y1 = ScreenY + ScreenH * 0.5f + top;
			void Block(string name, Material m, Vector3 position, Vector3 size, float chamfer) => Put(name, root, m, _soft.RoundedBox(size, chamfer, 1), position);
			Block("Case", plastic, P(0f, (y0 + y1) * 0.5f, ScreenZ + 0.14f), P(w, y1 - y0, 0.22f), 0.02f);
			Block("Rear", plastic, P(0f, (y0 + y1) * 0.5f - 0.01f, ScreenZ + 0.32f), P(w * 0.72f, (y1 - y0) * 0.76f, 0.26f), 0.05f);
			Block("FrameTop", plastic, P(0f, y1 - top * 0.5f, front + 0.035f), P(w, top, 0.09f), 0.01f);
			Block("FrameLow", plastic, P(0f, y0 + low * 0.5f, front + 0.035f), P(w, low, 0.09f), 0.01f);
			foreach (float s in new[] { -1f, 1f })
				Block("FrameSide", plastic, P(s * (w - side) * 0.5f, ScreenY, front + 0.035f), P(side, y1 - y0, 0.09f), 0.01f);
			Block("Speaker", dark, P(-0.2f, y0 + 0.048f, front - 0.011f), P(0.3f, 0.05f, 0.008f), 0.003f);
			foreach (float x in new[] { 0.23f, 0.32f })
				Disc("Knob", root, metal, P(x, y0 + 0.048f, front - 0.016f), 0.046f, 0.02f).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			Block("AntennaFoot", dark, P(0.05f, y1 + 0.015f, ScreenZ + 0.14f), P(0.11f, 0.035f, 0.08f), 0.01f);
			Rod("Antenna", root, metal, P(0.03f, y1 + 0.02f, ScreenZ + 0.14f), P(-0.26f, y1 + 0.42f, ScreenZ + 0.2f), 0.008f);
			Rod("Antenna", root, metal, P(0.07f, y1 + 0.02f, ScreenZ + 0.14f), P(0.33f, y1 + 0.36f, ScreenZ + 0.12f), 0.008f);
			var screen = Put("Screen", root, Own("Tv_Screen", "Crowds/Tv Screen"), _soft.Screen(ScreenW + 0.006f, ScreenH + 0.006f, 0.018f), P(0f, ScreenY, ScreenZ));
			screen.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

			var lights = new Light[3];
			for (int i = 0; i < 3; i++)
			{
				var light = Lamp("ScreenLight_" + i, root, LightType.Spot, P((i - 1) * 0.22f, ScreenY, front - 0.03f), Color.white, 3f, 6.5f, true);
				light.spotAngle = 140f;
				light.innerSpotAngle = 60f;
				light.transform.localRotation = Quaternion.Euler(4f, 180f + (i - 1) * 8f, 0f);
				lights[i] = light;
			}
			var bounce = Lamp("Bounce", root, LightType.Point, P(0f, 1.5f, 0.75f), Color.white, 0.35f, 4.5f);

			var tv = root.gameObject.AddComponent<CutsceneTv>();
			var so = new SerializedObject(tv);
			var list = so.FindProperty("_channels");
			list.arraySize = Channels.Length;
			for (int i = 0; i < Channels.Length; i++)
			{
				var (name, time, flicker, beat, zoom, at) = Channels[i];
				var c = list.GetArrayElementAtIndex(i);
				c.FindPropertyRelative("Name").stringValue = name ?? "static";
				c.FindPropertyRelative("Picture").objectReferenceValue = name == null ? null : Picture("tv_" + name);
				c.FindPropertyRelative("Sound").objectReferenceValue = name == null ? null : Sound("tv_" + name);
				c.FindPropertyRelative("Time").floatValue = time;
				c.FindPropertyRelative("Flicker").floatValue = flicker;
				c.FindPropertyRelative("Beat").floatValue = beat;
				c.FindPropertyRelative("Zoom").floatValue = zoom;
				c.FindPropertyRelative("ZoomAt").vector2Value = at;
				var colors = Thirds(name);
				c.FindPropertyRelative("Left").colorValue = colors[0];
				c.FindPropertyRelative("Middle").colorValue = colors[1];
				c.FindPropertyRelative("Right").colorValue = colors[2];
			}
			so.FindProperty("_screen").objectReferenceValue = screen.GetComponent<Renderer>();
			Fill(so.FindProperty("_lights"), lights);
			so.FindProperty("_bounce").objectReferenceValue = bounce;
			Fill(so.FindProperty("_windows"), windows);
			var shares = so.FindProperty("_windowShares");
			shares.arraySize = _windowShares.Count;
			for (int i = 0; i < _windowShares.Count; i++)
				shares.GetArrayElementAtIndex(i).vector2Value = _windowShares[i];
			so.FindProperty("_windowLight").objectReferenceValue = windowLight;
			so.ApplyModifiedPropertiesWithoutUndo();
			return tv;
		}

		// Mean colour of each third of the picture, a bit more saturated: that is what the room gets.
		private static Color[] Thirds(string name)
		{
			var grey = new Color(0.72f, 0.78f, 0.88f);
			var result = new[] { grey, grey, grey };
			if (name == null)
				return result;
			var t = new Texture2D(2, 2);
			t.LoadImage(File.ReadAllBytes(Textures + "tv_" + name + ".jpg"));
			const int steps = 40;
			for (int k = 0; k < 3; k++)
			{
				Vector3 sum = default;
				for (int x = 0; x < steps; x++)
					for (int y = 0; y < steps; y++)
					{
						var c = t.GetPixelBilinear((k + (x + 0.5f) / steps) / 3f, (y + 0.5f) / steps).linear;
						sum += new Vector3(c.r, c.g, c.b);
					}
				sum /= steps * steps;
				float mean = (sum.x + sum.y + sum.z) / 3f;
				var rich = Vector3.Max(Vector3.zero, Vector3.one * mean + (sum - Vector3.one * mean) * 1.5f);
				rich *= 0.5f * Mathf.Pow(Mathf.Max(0.02f, mean) / 0.3f, 0.4f) / Mathf.Max(0.02f, mean); // the channels differ in brightness, but not much
				result[k] = new Color(Mathf.Min(1f, rich.x), Mathf.Min(1f, rich.y), Mathf.Min(1f, rich.z)).gamma;
			}
			Object.DestroyImmediate(t);
			return result;
		}
	}
}
