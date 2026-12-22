using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The trailer park at night, half a year before: no fence, no signs, a forest with the glow of the crash behind it.
	public static partial class CallCutsceneBuilder
	{
		private static readonly Vector2 LampAt = new(7.5f, 12.4f);

		private static Material Park(string name) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Materials/Level/{name}.mat");

		// Ground at y = −0.5, like the levels (the shared helpers expect it). Ray's trailer stands at the origin, door and
		// windows to +X; the camera looks at them from the drive; Bob's trailer is across the grass to the north.
		private static (Renderer[] windows, Light light) BuildPark(Transform root)
		{
			var random = new System.Random(21);
			float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
			Vector2 V2(float x, float z) => new(x, z);
			var field = Park("Trailer_Grass");
			var lawn = Own("Park_Lawn", field.shader.name);
			lawn.CopyPropertiesFromMaterial(field);
			lawn.SetColor("_BaseColor", field.GetColor("_BaseColor") * 1.35f); // Bob waters it
			Material soil = Park("Trailer_Soil"), darkGrass = Park("Trailer_GrassDark");
			var paint = new VenueKit.GroundPainter();
			paint.Rect(Park("Trailer_Grass"), 0f, -110f, 60f, -90f, 110f);
			paint.Trail(Park("Trailer_Gravel"), 0.024f, new[] { V2(9f, -60f), V2(7.5f, -30f), V2(6.2f, -12f), V2(6f, 2f), V2(3.4f, 14f), V2(-3f, 27f), V2(-10f, 42f), V2(-20f, 70f) },
				4.6f, 0.3f, random);
			paint.Trail(soil, 0.012f, new[] { V2(1.6f, 1.4f), V2(3f, 0.6f), V2(4.6f, -1f) }, 1.1f, 0.16f, random);
			foreach (var (x, z, r) in new[] { (0f, 0f, 4.6f), (BobTrailerAt.x, BobTrailerAt.z, 3.6f), (-15f, -5f, 4.8f) })
			{
				var rim = new Vector2[18];
				for (int i = 0; i < rim.Length; i++)
					rim[i] = V2(x, z) + VenueKit.Dir(i * 20f) * (r * R(0.8f, 1f));
				paint.Poly(soil, 0.036f, rim);
			}
			for (int i = 0; i < 40; i++)
			{
				var c = V2(R(-24f, 18f), R(-16f, 30f));
				var rim = new Vector2[14];
				float r = R(0.8f, 2.4f);
				for (int k = 0; k < rim.Length; k++)
					rim[k] = c + VenueKit.Dir(k * 360f / rim.Length) * (r * R(0.75f, 1.2f));
				paint.Poly(darkGrass, 0.008f, rim);
			}
			// Bob's lawn: an uneven patch that ends before the drive (its middle is at x = 3.4 − (z − 14) · 0.49).
			var middle = V2(-3f, 14.6f);
			var edge = new Vector2[41];
			for (int i = 0; i < 40; i++)
			{
				var d = VenueKit.Dir(i * 9f);
				float r = 1f / Mathf.Sqrt(d.x * d.x / (3.9f * 3.9f) + d.y * d.y / (4.1f * 4.1f)) * R(0.94f, 1.05f);
				var p = middle + d * r;
				p.x = Mathf.Min(p.x, 3.4f - (p.y - 14f) * 0.49f - 2.95f + R(-0.12f, 0.12f));
				edge[i] = p;
			}
			edge[40] = edge[0];
			bool OnLawn(Vector2 p)
			{
				bool inside = false;
				for (int i = 0; i < 40; i++)
				{
					Vector2 a = edge[i], b = edge[i + 1];
					if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
						inside = !inside;
				}
				return inside;
			}
			var fan = new List<Vector2> { middle };
			fan.AddRange(edge);
			paint.Poly(lawn, 0.018f, fan);
			paint.Build(root, "Cutscene_Park_Ground");
			var blades = new List<Vector3>();
			for (int i = 0; i < 2600; i++)
			{
				var p = V2(R(-16f, 13f), R(-12f, 24f));
				float left = 3.5f - Mathf.Max(0f, p.y - 8f) * 0.45f;
				if ((p.x < left || p.x > left + 5.2f) && p.magnitude > 4f && !OnLawn(p) && (p - V2(MendAt.x, MendAt.z)).magnitude > 2.2f && (p - V2(-9f, 14f)).magnitude > 4f)
					GrassTufts.Add(blades, p, random);
			}
			for (int i = 0; i < 40; i++) // the grass grows over the edge of the lawn, except on the side of the drive
				for (int k = 0; k < 3; k++)
				{
					var p = Vector2.Lerp(edge[i], edge[i + 1], R(0f, 1f)) + V2(R(-0.15f, 0.15f), R(-0.15f, 0.15f));
					if ((edge[i] - middle).x < 1.5f || k == 0)
						GrassTufts.Add(blades, p, random);
				}
			for (int i = 0; i < 90; i++) // round the trailer
				GrassTufts.Add(blades, VenueKit.Dir(R(0f, 360f)) * R(3.7f, 4.6f), random);
			GrassTufts.Build(root, "Cutscene_Park_Tufts", blades, Park("Trailer_Tuft"));

			var props = Child(root, "Trailers");
			var own = TunnelLevelBuilder.Car(props, "Trailer_Travel", 0f, 0f, 0f);
			var bobTrailer = TunnelLevelBuilder.Car(props, "Trailer_Retro_Red", 0f, 0f, 0f);
			bobTrailer.name = "Bob's trailer";
			bobTrailer.transform.SetPositionAndRotation(BobTrailerAt, Quaternion.Euler(0f, BobTrailerYaw, 0f));
			TunnelLevelBuilder.Car(props, "Trailer_Silver", -15.5f, -5f, 12f);
			TunnelLevelBuilder.Car(props, "Motorhome_Cream", -21f, 23f, 70f);
			var pickup = TunnelLevelBuilder.Car(props, "Pickup_Ray", PickupAt.x, PickupAt.z, PickupYaw);
			pickup.name = "Ray's pickup on Bob's lawn";
			void Prop(string name, float x, float z, float yaw)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Prefabs/Suburb/Prop_{name}.prefab");
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, props);
				go.transform.SetPositionAndRotation(VenueKit.V(x, z), Quaternion.Euler(0f, yaw, 0f));
			}
			Prop("PicnicTable", 1.6f, 6.4f, 22f);
			Prop("Grill", 2.9f, 4.2f, -30f);
			Prop("TrashCans", -1.4f, -4.9f, 90f);
			Prop("StreetLamp", LampAt.x, LampAt.y, -90f); // on the grass beyond the drive, its arm over it
			Lamp("StreetLampLight", root, LightType.Point, P(LampAt.x - SuburbLevelsBuilder.LampHeadZ, SuburbLevelsBuilder.LampHeadY - 0.8f, LampAt.y), new Color(1f, 0.72f, 0.42f), 9f, 14f);
			Lamp("BobPorch", root, LightType.Point, P(-7.2f, 1.75f, 13.6f), new Color(1f, 0.6f, 0.3f), 4f, 7f);
			BuildLawn(root, pickup.transform, bobTrailer.transform);

			// The forest, dense and dark.
			var needles = Lit("Park_Pine", new Color(0.055f, 0.09f, 0.06f), 0.05f);
			needles.enableInstancing = true;
			var pines = new[] { _soft.Pine(1), _soft.Pine(2), _soft.Pine(3) };
			var forest = Child(root, "Forest");
			for (int i = 0; i < 330; i++)
			{
				var p = VenueKit.Dir(R(60f, 290f)) * Mathf.Lerp(30f, 72f, Mathf.Sqrt(R(0f, 1f)));
				if (p.y > 0f && Mathf.Abs(p.x + 3f + Mathf.Max(0f, p.y - 27f) * 0.42f) < 3.4f)
					continue; // the drive goes on through it
				var tree = Put("Pine", forest, needles, pines[i % 3], P(p.x, -0.6f, p.y), P(R(-3f, 3f), R(0f, 360f), R(-3f, 3f)));
				float h = R(9f, 15f);
				tree.transform.localScale = P(h * R(0.85f, 1.2f), h, h * R(0.85f, 1.2f));
				tree.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			}

			// Undergrowth along the far edge: no bare horizon under the glow.
			for (int i = 0; i < 260; i++)
			{
				var p = VenueKit.Dir(R(55f, 300f)) * R(62f, 82f);
				var tree = Put("Young pine", forest, needles, pines[i % 3], P(p.x, -1.4f, p.y), P(0f, R(0f, 360f), 0f));
				float h = R(4f, 8f);
				tree.transform.localScale = P(h * 2.2f, h, h * 2.2f);
				tree.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			}

			// The windows of Ray's trailer glow with the television (glass: VehicleBuilder.BuildTravelTrailer).
			var glow = Own("Park_WindowGlow", "Universal Render Pipeline/Unlit");
			var windows = new List<Renderer>();
			// The television stands by the door: the door and the window next to it blink bright, the far window only glimmers.
			_windowShares.Clear();
			Vector2 near = new(1.15f, 2.6f), far = new(0.4f, 0.8f); // brightness, blinking
			foreach (var (z, length, height, share) in new[] { (-2f, 1.3f, 0.65f, far), (-0.3f, 0.8f, 0.5f, near) })
				foreach (float s in new[] { -1f, 1f }) // two panes between the curtains and the mullion
				{
					_windowShares.Add(share);
					windows.Add(Plate("WindowGlow", own.transform, glow, P(1.252f, 1.9f, z + s * (length * 0.25f - 0.03f)), P(0f, -90f, 0f), length * 0.5f - 0.09f, height)
						.GetComponent<Renderer>());
				}
			_windowShares.Add(near);
			windows.Add(Plate("WindowGlow", own.transform, glow, P(1.265f, 1.905f, 1.35f), P(0f, -90f, 0f), 0.44f, 0.53f).GetComponent<Renderer>()); // the door
			// From the window down onto the grass, not onto the trailer's own wall.
			var light = Lamp("WindowLight", own.transform, LightType.Spot, P(1.3f, 1.95f, 0.4f), Color.white, 20f, 9f);
			light.spotAngle = 118f;
			light.innerSpotAngle = 30f;
			light.transform.localRotation = Quaternion.Euler(38f, 90f, 0f);
			return (windows.ToArray(), light);
		}
	}
}
