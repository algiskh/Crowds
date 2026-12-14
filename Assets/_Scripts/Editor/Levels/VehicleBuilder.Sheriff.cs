using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crowds.EditorTools
{
	/// <summary>
	/// County Sheriff cruiser — Tools ▸ Crowds ▸ Content ▸ Build Sheriff Cruiser (also part of the full vehicle build):
	///   Sheriff_Cruiser        — full-size '90s four-door after Assets/REFs/Vehicles/police1-3.jpg: black with white
	///                            doors and roof, COUNTY SHERIFF lettering, gold star, light bar, push bumper, spotlights;
	///   Sheriff_Cruiser_Lights — the same car with the light bar working (one extra draw call, Crowds/Police Lights).
	/// The lettering is a livery laid over the detail atlas of this car's palette only (ArtSource/make_sheriff_livery.py).
	/// The references are photos, so the proportions are by eye, at the scale of the other cars. See Docs/VehiclesFeature.md.
	/// </summary>
	public static partial class VehicleBuilder
	{
		private const string SheriffLivery = "VehicleDetails_Sheriff";
		private const float BarY0 = 1.405f, BarY1 = 1.535f, BarZ = 0.04f, BarHalfW = 0.60f, BarMidHalfW = 0.13f;

		[MenuItem("Tools/Crowds/Content/Build Sheriff Cruiser")]
		public static void BuildSheriffOnly()
		{
			EnsureVehicleFolders();
			BuildSheriff(new Dictionary<string, VehicleInfo>());
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Sheriff cruiser built.");
		}

		private static void BuildSheriff(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.33f, w = 0.22f, wx = 0.82f, zF = 1.58f, zR = -1.14f;
			const float nose = 2.36f, tail = -2.42f;
			const float doorFront = 0.90f, doorMid = -0.10f, doorRear = zR; // the rear door ends over the wheel
			const float inner = wx - w * 0.5f - 0.01f;
			var archF = new Arch(zF, r, 0.39f, 2.2f);
			var archR = new Arch(zR, r, 0.39f, 2.2f);
			Wheels(m, r, w, wx, zF, zR, 0.205f);
			Chassis(m, 0.8f, 0.18f, 0.24f, -1.75f, 1.95f);
			Tub(m, inner, archF, 0.16f, 0.73f);
			Tub(m, inner, archR, 0.16f, 0.73f);

			// Lower body: long hood as one plane, long flat trunk. Black, white between the front and rear door seams.
			static float Hood(float z) => Mathf.Lerp(0.95f, 0.79f, (z - doorFront) / (nose - doorFront));
			var body = new[]
			{
				new BodyKey(tail, 0.46f, 0.93f, 0.82f, 0.76f, 0.08f, 0.06f),
				new BodyKey(-2.34f, 0.30f, 0.97f, 0.86f, 0.80f, 0.08f, 0.07f),
				new BodyKey(-2.10f, 0.25f, 0.985f, 0.90f, 0.83f, 0.08f, 0.07f),
				new BodyKey(-1.55f, 0.21f, 0.99f, 0.93f, 0.845f, 0.08f, 0.07f),
				new BodyKey(doorRear, 0.20f, 0.98f, 0.94f, 0.85f, 0.08f, 0.07f),
				new BodyKey(doorFront, 0.19f, Hood(doorFront), 0.94f, 0.85f, 0.08f, 0.07f),
				new BodyKey(1.50f, 0.19f, Hood(1.50f), 0.935f, 0.84f, 0.08f, 0.06f),
				new BodyKey(2.02f, 0.22f, Hood(2.02f), 0.91f, 0.81f, 0.08f, 0.06f),
				new BodyKey(2.26f, 0.27f, Hood(2.26f), 0.87f, 0.77f, 0.08f, 0.06f),
				new BodyKey(nose, 0.36f, Hood(nose), 0.81f, 0.72f, 0.08f, 0.06f),
			};
			m.BodyFlatArches(body, new[] { archF, archR },
				(edge, z) => edge == 0 ? Sw.Under : z > doorRear && z < doorFront ? Sw.Paint2 : Sw.Paint,
				Sw.Paint, Sw.Paint, Sw.Under, inner);

			// Greenhouse, all white: rear window, broad C pillar, rear door glass, B pillar, front door glass, windshield.
			m.Loft(new[]
			{
				new Ring(-1.60f, Ring3(0.985f, 0.78f, 0.986f, 0.77f, 0.988f, 0.74f)),
				new Ring(-1.00f, Ring3(0.972f, 0.80f, 1.29f, 0.66f, 1.35f, 0.55f)),
				new Ring(-0.86f, Ring3(0.970f, 0.80f, 1.29f, 0.66f, 1.352f, 0.55f)),
				new Ring(-0.14f, Ring3(0.960f, 0.80f, 1.295f, 0.665f, 1.355f, 0.555f)),
				new Ring(-0.06f, Ring3(0.959f, 0.80f, 1.295f, 0.665f, 1.355f, 0.555f)),
				new Ring(0.30f, Ring3(0.952f, 0.80f, 1.285f, 0.67f, 1.335f, 0.55f)),
				new Ring(0.96f, Ring3(0.943f, 0.80f, 0.945f, 0.79f, 0.947f, 0.73f)),
			}, (seg, edge) => edge == 0 ? null : seg switch
			{
				0 => edge == 3 ? Sw.Glass : Sw.Paint2,
				2 or 4 => edge == 1 ? Sw.Glass : Sw.Paint2,
				5 => edge == 2 ? Sw.Paint2 : edge == 3 ? null : Sw.Glass,
				_ => (Sw?)Sw.Paint2,
			}, null, null);
			Windshield(m, 0.30f, 1.335f, 0.55f, 0.96f, 0.947f, 0.73f);

			// Nose: grille between wide headlights, body-colour bumper with a rubber strip, black push bumper.
			m.DecalPair("sheriff_head", new Vector3(0.50f, 0.63f, nose + 0.002f), new Vector2(0.40f, 0.155f), Vector3.forward);
			m.Decal("sheriff_grille", new Vector3(0, 0.63f, nose + 0.003f), new Vector2(0.56f, 0.165f), Vector3.forward);
			CruiserBumper(m, 0.28f, 0.52f, nose - 0.06f, nose + 0.11f, 2.0f);
			m.Decal("plate_c", new Vector3(0, 0.395f, nose + 0.124f), new Vector2(0.3f, 0.15f), Vector3.forward);
			m.BoxPair(Sw.Black, new Vector3(0.27f, 0.56f, nose + 0.175f), new Vector3(0.05f, 0.50f, 0.09f));
			foreach (float y in new[] { 0.56f, 0.76f })
				m.Box(Sw.Black, new Vector3(0, y, nose + 0.175f), new Vector3(0.49f, 0.035f, 0.035f));

			// Tail: wide red lamps with the plate between them, COUNTY SHERIFF across the trunk lid.
			m.DecalPair("tail_e80", new Vector3(0.56f, 0.765f, tail - 0.002f), new Vector2(0.33f, 0.17f), Vector3.back);
			m.Decal("plate_c", new Vector3(0, 0.765f, tail - 0.002f), new Vector2(0.3f, 0.15f), Vector3.back);
			CruiserBumper(m, 0.32f, 0.56f, tail - 0.10f, tail + 0.06f, -1.60f);
			m.DecalOn("sheriff_trunk", new Vector3(0, 0.993f, -1.86f), new Vector2(1.2f, 0.17f), Vector3.up, Vector3.forward);

			// Lettering on both sides; the roof carries it for the top-down camera (like the aerial roof ID of real cars).
			foreach (float side in new[] { 1f, -1f })
			{
				m.SkinDecal("sheriff_door", body, side, -0.72f, 0.46f, 0.47f, 0.812f, 0.004f);
				m.SkinDecal("sheriff_star", body, side, 0.52f, 0.86f, 0.475f, 0.815f, 0.004f);
				m.SkinDecal("sheriff_911", body, side, -2.06f, -1.58f, 0.59f, 0.83f, 0.004f);
				m.SkinDecal("sheriff_unit", body, side, 0.93f, 1.16f, 0.50f, 0.763f, 0.004f);
			}
			m.DecalOn("sheriff_roof", new Vector3(0, 1.359f, -0.53f), new Vector2(0.98f, 0.327f), Vector3.up, Vector3.forward);

			// Door seams, handles, side moulding, mirrors, A-pillar spotlights, trunk antenna.
			foreach (float z in new[] { doorFront, doorMid })
				m.SkinPatchPair(Sw.Black, body, z - 0.0075f, z + 0.0075f, 0.205f, 0.975f, 0.005f);
			m.SkinPatchPair(Sw.Black, body, doorRear - 0.0075f, doorRear + 0.0075f, 0.725f, 0.975f, 0.005f);
			m.SkinPatchPair(Sw.Plastic, body, -0.73f, 1.17f, 0.395f, 0.425f, 0.010f);
			foreach (float z in new[] { 0.02f, -0.98f })
				m.SkinPatchPair(Sw.Black, body, z - 0.075f, z + 0.075f, 0.855f, 0.885f, 0.012f);
			m.BoxPair(Sw.Black, new Vector3(0.96f, 1.0f, 0.62f), new Vector3(0.17f, 0.12f, 0.08f));
			m.BoxPair(Sw.Black, new Vector3(0.86f, 0.975f, 0.64f), new Vector3(0.08f, 0.035f, 0.05f));
			m.CylPair(Sw.Chrome, Sw.Head, new Vector3(0.83f, 1.12f, 0.80f), 0.07f, 0.09f, Vector3.forward, 8);
			m.BoxPair(Sw.Black, new Vector3(0.80f, 1.04f, 0.78f), new Vector3(0.03f, 0.10f, 0.03f));
			m.Box(Sw.Black, new Vector3(0.42f, 1.26f, -1.66f), new Vector3(0.012f, 0.56f, 0.012f));

			// Light bar: blue on the car's right, red on the left, clear in the middle.
			foreach (float side in new[] { -1f, 1f })
			{
				m.Box(Sw.Black, new Vector3(side * 0.44f, 1.375f, BarZ), new Vector3(0.07f, 0.07f, 0.16f));
				m.Extrude(side > 0 ? Sw.MailBlue : Sw.MailRed, BarProfile(1f), side * BarMidHalfW, side * BarHalfW);
			}
			m.Extrude(Sw.White, BarProfile(0.97f), -BarMidHalfW, BarMidHalfW);
			m.BoxMinMax(Sw.Black, new Vector3(-BarHalfW + 0.01f, BarY0 - 0.015f, BarZ - 0.14f), new Vector3(BarHalfW - 0.01f, BarY0 + 0.012f, BarZ + 0.14f));

			var mesh = SaveMesh(m, "Sheriff");
			var material = Variant("Sheriff", new()
			{
				[Sw.Paint] = new(0.035f, 0.037f, 0.045f, 0.2f, 0.7f),
				[Sw.Paint2] = new(0.88f, 0.88f, 0.86f, 0f, 0.5f),
				[Sw.MailBlue] = new(0.05f, 0.2f, 0.75f, 0f, 0.92f),
				[Sw.MailRed] = new(0.78f, 0.05f, 0.06f, 0f, 0.92f),
			}, rust: Rust.None, rim: "steel_dark", SheriffLivery);
			var footprint = new Bounds(new Vector3(0, 0.72f, 0.03f), new Vector3(1.94f, 1.44f, 5.1f));
			vehicles["Sheriff_Cruiser"] = SaveVehicle("Sheriff_Cruiser", mesh, material, footprint);

			var glowMesh = SuburbBuilder.SaveMesh(LightBarGlow(), $"{MeshFolder}/SheriffLights.asset");
			var glowMaterial = PoliceLightsMaterial();
			vehicles["Sheriff_Cruiser_Lights"] = SaveVehicle("Sheriff_Cruiser_Lights", mesh, material, footprint, go =>
			{
				var glow = new GameObject("LightBar");
				glow.transform.SetParent(go.transform, false);
				glow.AddComponent<MeshFilter>().sharedMesh = glowMesh;
				var renderer = glow.AddComponent<MeshRenderer>();
				renderer.sharedMaterial = glowMaterial;
				renderer.shadowCastingMode = ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = LightProbeUsage.Off;
				renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
			});
		}

		/// <summary>Bumper in the body colour with a rubber strip: a bar across the end and wings back to <paramref name="wingEnd"/>.</summary>
		private static void CruiserBumper(VehicleMesh m, float y0, float y1, float z0, float z1, float wingEnd)
		{
			bool front = wingEnd > 0f;
			float face = front ? z1 : z0, mid = front ? z1 - 0.06f : z0 + 0.06f, back = front ? z0 : z1;
			void Bar(Sw s, float hw, float ya, float yb, float za, float zb) => m.BoxMinMax(s,
				new Vector3(-hw, ya, Mathf.Min(za, zb)), new Vector3(hw, yb, Mathf.Max(za, zb)));
			Bar(Sw.Paint, 0.88f, y0, y1, back, mid);
			Bar(Sw.Paint, 0.80f, y0 + 0.05f, y1 - 0.03f, mid, face);
			Bar(Sw.Plastic, 0.81f, y1 - 0.10f, y1 - 0.055f, mid, face + (front ? 0.012f : -0.012f));
			foreach (float side in new[] { -1f, 1f })
				m.BoxMinMax(Sw.Paint, new Vector3(side > 0 ? 0.80f : -0.945f, y0 + 0.01f, Mathf.Min(back, wingEnd)),
					new Vector3(side > 0 ? 0.945f : -0.80f, y1 - 0.02f, Mathf.Max(back, wingEnd)));
		}

		// Light bar section (z, y): flat bottom, chamfered top.
		private static Vector2[] BarProfile(float k)
		{
			float cy = (BarY0 + BarY1) * 0.5f, h = (BarY1 - BarY0) * 0.5f * k, d = 0.15f * k;
			return new[]
			{
				V(BarZ - d, cy - h), V(BarZ + d, cy - h), V(BarZ + d, cy + h * 0.2f),
				V(BarZ + d * 0.6f, cy + h), V(BarZ - d * 0.6f, cy + h), V(BarZ - d, cy + h * 0.2f),
			};
		}

		/// <summary>
		/// Everything of a working light bar in one additive mesh for Crowds/Police Lights: glowing lens segments, halos that
		/// turn to the camera and a pool of light on the ground on each side. Vertex data: colour rgb = lamp colour, a = phase
		/// (0 red, 0.5 blue, plus a small step per segment: the light runs along the bar); uv0 = −1..1 across a glow;
		/// uv1 = (kind: 0 lens, 1 halo, 2 ground; halo half size).
		/// </summary>
		private static Mesh LightBarGlow()
		{
			var v = new List<Vector3>();
			var c = new List<Color>();
			var uv = new List<Vector2>();
			var kind = new List<Vector2>();
			var t = new List<int>();
			void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color col, float k, float size = 0f)
			{
				int i = v.Count;
				v.AddRange(new[] { p0, p1, p2, p3 });
				uv.AddRange(new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) });
				for (int n = 0; n < 4; n++) { c.Add(col); kind.Add(new Vector2(k, size)); }
				t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
			}

			var profile = BarProfile(1.05f);
			const int segments = 3;
			foreach (float side in new[] { -1f, 1f })
			{
				var lamp = side > 0f ? new Color(0.08f, 0.25f, 1f) : new Color(1f, 0.06f, 0.04f);
				float basePhase = side > 0f ? 0.5f : 0f;
				float step = (BarHalfW - BarMidHalfW) / segments;
				for (int s = 0; s < segments; s++)
				{
					lamp.a = basePhase + s * 0.035f;
					float x0 = side * (BarMidHalfW + step * s), x1 = side * (BarMidHalfW + step * (s + 1));
					for (int e = 1; e < profile.Length; e++) // all faces but the bottom; the shader is two-sided
					{
						var a = profile[e];
						var b = profile[(e + 1) % profile.Length];
						Quad(new Vector3(x0, a.y, a.x), new Vector3(x1, a.y, a.x), new Vector3(x1, b.y, b.x), new Vector3(x0, b.y, b.x), lamp, 0f);
					}
				}
				lamp.a = basePhase + 0.035f;
				var centre = new Vector3(side * (BarMidHalfW + BarHalfW) * 0.5f, (BarY0 + BarY1) * 0.5f, BarZ);
				Quad(centre, centre, centre, centre, lamp, 1f, 0.85f);
				const float y = 0.04f;
				float gx = side * 1.9f;
				Quad(new Vector3(gx - 2.6f, y, BarZ - 3.2f), new Vector3(gx + 2.6f, y, BarZ - 3.2f), new Vector3(gx + 2.6f, y, BarZ + 3.2f),
					new Vector3(gx - 2.6f, y, BarZ + 3.2f), lamp, 2f);
			}
			var mesh = new Mesh { name = "SheriffLights" };
			mesh.SetVertices(v);
			mesh.SetColors(c);
			mesh.SetUVs(0, uv);
			mesh.SetUVs(1, kind);
			mesh.SetTriangles(t, 0);
			mesh.bounds = new Bounds(new Vector3(0, 1.2f, BarZ), new Vector3(9f, 2.6f, 6.4f)); // the halos grow in the shader
			return mesh;
		}

		private static Material PoliceLightsMaterial()
		{
			const string matName = "Veh_SheriffLights"; // Veh_: never ground for the footstep bake
			BuiltMaterials.Add(matName);
			string path = $"{MatFolder}/{matName}.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat != null)
				return mat; // tuned by hand
			mat = new Material(Shader.Find("Crowds/Police Lights")) { name = matName };
			AssetDatabase.CreateAsset(mat, path);
			return mat;
		}
	}
}
