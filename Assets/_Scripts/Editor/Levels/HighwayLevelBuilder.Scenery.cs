using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using static Crowds.EditorTools.TunnelLevelBuilder;
using D = DifficultyLevel;

namespace Crowds.EditorTools
{
	public static partial class HighwayLevelBuilder
	{
		// Drawn far past the walkable floor: the camera sees ~55 m ahead of the player, the fog hides the rest.
		const float RoadDrawnTo = -165, ExitDrawnTo = -200;
		const float HillTop = 4.3f;
		const float FenceH = 2.3f;
		const string Smoke = "Environment/Smoke/Dark/SmokeDarkSoft";

		static readonly (Vector2 a, Vector2 b, Vector2 inward)[] YardHoles =
		{
			Hole(new(-58, YardZ0), Vector2.up), Hole(new(YardX0, 52), Vector2.right), Hole(new(YardX1, 60), Vector2.left), Hole(new(-46.5f, YardZ1), Vector2.down),
		};

		static (Vector2, Vector2, Vector2) Hole(Vector2 centre, Vector2 inward)
		{
			var along = new Vector2(Mathf.Abs(inward.y), Mathf.Abs(inward.x)) * YardHoleHalf;
			return (centre - along, centre + along, inward);
		}

		// ================================================================== floors and ground

		// Lowers the yard and adds the path as the second submesh (grass; the gravel is painted on it).
		static void Floor(Level l)
		{
			var filter = l.Sector.GetComponentInChildren<MeshFilter>();
			var mesh = filter.sharedMesh;
			var v = mesh.vertices.ToList();
			for (int i = 0; i < v.Count; i++)
				v[i] -= Vector3.up * Dip(v[i].z);
			var uv = mesh.uv.ToList();
			var t = new List<int>();
			const int across = 6;
			for (int i = 0; i < trail.Count; i++)
			{
				var side = Side(i);
				for (int k = 0; k <= across; k++)
				{
					var p = trail[i] + side * Mathf.Lerp(-TrailHalf, TrailHalf, k / (float)across);
					v.Add(Ground(p.x, p.y));
					uv.Add(p);
					if (i == 0 || k == 0)
						continue;
					int c = v.Count - 1, row = across + 1;
					t.AddRange(new[] { c - 1 - row, c - 1, c, c - 1 - row, c, c - row });
				}
			}
			if (Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]).y < 0)
				t.Reverse();
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.subMeshCount = 2;
			mesh.SetTriangles(t, 1);
			mesh.RecalculateNormals();
			mesh.RecalculateTangents();
			mesh.RecalculateBounds();
			EditorUtility.SetDirty(mesh);
			filter.GetComponent<MeshRenderer>().sharedMaterials = new[] { asphalt, grass };
		}

		static Vector2 Side(int i)
		{
			if (i == 0 || i == trail.Count - 1)
				return Vector2.right;
			var d = (trail[i + 1] - trail[i - 1]).normalized;
			return new Vector2(d.y, -d.x);
		}

		static float FromTrail(Vector2 p) => trail.Min(q => (q - p).magnitude);

		// The hill the tunnel goes through, beside and above its mouth.
		static float Hill(float x, float z) =>
			Mathf.Abs(z) < 9.2f ? (x > .93f ? HillTop : 0) : HillTop * Mathf.SmoothStep(0, 1, (x - .3f) / 6);

		static float Height(float x, float z) => Hill(x, z) - Dip(z);

		// Moves a flat mesh of ours onto the ground.
		static void Drape(Transform parent, string name)
		{
			var mesh = parent.Find(name).GetComponent<MeshFilter>().sharedMesh;
			var v = mesh.vertices;
			for (int i = 0; i < v.Length; i++)
				v[i].y += Height(v[i].x, v[i].z);
			mesh.vertices = v;
			mesh.RecalculateBounds();
			EditorUtility.SetDirty(mesh);
		}

		// Grid lines, closer together where the ground bends.
		static List<float> Lines(float from, float to, float step, float bend0, float bend1, float fine, params float[] extra)
		{
			var lines = new List<float>(extra) { to };
			for (float v = from; v < bend0; v += step)
				lines.Add(v);
			for (float v = bend0; v < bend1; v += fine)
				lines.Add(v);
			for (float v = bend1; v < to; v += step)
				lines.Add(v);
			return lines.Distinct().OrderBy(v => v).ToList();
		}

		static void Landscape(Level l)
		{
			// Grass a little below the floors.
			var xs = Lines(-220, 50, 10, 0, 8, .8f, .92f, .95f);
			var zs = Lines(-100, 150, 10, SlopeZ, SlopeZ + SlopeLength + 1, .75f, -9.25f, -9.15f, 9.15f, 9.25f);
			var vertices = new List<Vector3>();
			var tris = new List<int>();
			foreach (float x in xs)
				foreach (float z in zs)
					vertices.Add(V(x, z) + Vector3.up * (Height(x, z) - .05f));
			for (int i = 1; i < xs.Count; i++)
				for (int k = 1; k < zs.Count; k++)
				{
					int c = i * zs.Count + k, b = c - zs.Count;
					tris.AddRange(new[] { b - 1, b, c, b - 1, c, c - 1 });
				}
			var ground = new Mesh { name = Name + "_Ground" };
			ground.SetVertices(vertices);
			ground.SetUVs(0, vertices.Select(p => new Vector2(p.x, p.z) * .25f).ToList());
			ground.SetTriangles(tris, 0);
			ground.RecalculateNormals();
			ground.RecalculateBounds();
			var go = Child(l.Props, "Ground").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(ground, $"{MeshFolder}/{Name}_Ground.asset");
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = grass;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.renderingLayerMask = FloorRenderingLayers;

			var random = new System.Random(5);
			var paint = new GroundPainter();
			paint.Rect(asphalt, 0, RoadDrawnTo, RoadEnd, -RoadHalf, RoadHalf);
			paint.Rect(asphalt, 0, ExitDrawnTo, ExitEnd, ExitZ - ExitHalf, ExitZ + ExitHalf);
			foreach (float side in new[] { -1f, 1 })
			{
				paint.Rect(gravel, .012f, RoadDrawnTo, .3f, Mathf.Min(side * 7.4f, side * 8.4f), Mathf.Max(side * 7.4f, side * 8.4f));
				paint.Rect(yellow, .022f, RoadDrawnTo, 0, side * 6.9f - .06f, side * 6.9f + .06f);
				for (float x = -1; x > RoadDrawnTo; x -= 5)
					paint.Rect(white, .022f, x - 2, x, side * 2.35f - .07f, side * 2.35f + .07f);
				paint.Rect(white, .022f, ExitDrawnTo, YardX0 - 1, ExitZ + side * 3.6f - .07f, ExitZ + side * 3.6f + .07f);
				float z = ExitZ + side * 4.4f;
				for (float x = YardX0 - 1; x > ExitDrawnTo; x -= 8) // a ragged shoulder
					paint.Trail(gravel, .012f, new[] { new Vector2(x, z), new Vector2(x - 8, z) }, .9f, .2f, random);
			}
			for (float x = YardX0 - 2; x > ExitDrawnTo; x -= 4)
				paint.Rect(yellow, .022f, x - 2, x, ExitZ - .07f, ExitZ + .07f);
			for (int x = -70; x < -22; x += 4)
				foreach (var (z0, z1) in new[] { (YardZ0 + .7f, YardZ0 + 5.5f), (YardZ1 - 5.5f, YardZ1 - .7f) })
					if (z0 > 60 || x < -42 || x > -32)
						paint.Rect(white, .022f, x - .05f, x + .05f, z0, z1);
			// The path: gravel with ruts, spilling onto the asphalt at both ends.
			var dirt = Mat("Highway_Dirt", new Color(.3f, .23f, .16f), 0, .05f);
			LevelSurfaces.Tex(dirt, LevelTextures.Asphalt, new Color(.3f, .23f, .16f), 2.5f);
			var way = new List<Vector2>(TrailPoints);
			way.Insert(0, new Vector2(BreachX, RoadHalf - 1.1f));
			way.Add(new Vector2(HoleX, YardZ0 + 2.2f));
			paint.Trail(dirt, .05f, way, 4.3f, .24f, random);
			paint.Build(l.Props, Name + "_Paint");
			Drape(l.Props, Name + "_Paint");

			// Where the pickup went: off the road, straight on at the bend, into the trees.
			var ruts = new GroundPainter();
			var soil = Mat("Highway_Ruts", new Color(.085f, .068f, .055f), 0, .1f);
			foreach (float s in new[] { -.75f, .75f })
			{
				ruts.Trail(soil, .075f, new[] { new Vector2(-33.5f + s, 1.5f), new(-35 + s, 5), new(-36.6f + s, 10), new(-38 + s, 16), new(-41.5f + s, 23.2f) }, .26f, .04f, random);
				ruts.Trail(soil, .07f, way.Select((p, i) => p + new Vector2(s + (i % 2 == 0 ? .1f : -.1f), 0)).ToArray(), .24f, .05f, random);
			}
			ruts.Build(l.Props, Name + "_Ruts");
			Drape(l.Props, Name + "_Ruts");

			var blades = new List<Vector3>();
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			float Sign(float share) => R(0, 1) < share ? -1 : 1;
			for (int i = 0; i < 900; i++)
			{
				var p = trail[random.Next(trail.Count)] + new Vector2(Sign(.5f) * (2 + R(0, 1) * R(0, 1) * 4.5f), R(-.5f, .5f));
				if (p.y > SlopeZ + .6f && p.y < YardZ0 - .5f && FromTrail(p) > 1.95f)
					GrassTufts.Add(blades, p, random);
			}
			for (int i = 0; i < 420; i++)
				GrassTufts.Add(blades, new Vector2(R(-72, -1), Sign(.6f) * (8.7f + R(0, 1) * R(0, 1) * 8)), random);
			for (int i = 0; i < 260; i++)
				GrassTufts.Add(blades, new Vector2(R(-125, YardX0 - 1), ExitZ + Sign(.5f) * (5 + R(0, 1) * R(0, 1) * 7)), random);
			GrassTufts.Build(l.Props, Name + "_Tufts", blades, MaterialAt("Tunnel_Tuft"));
			Drape(l.Props, Name + "_Tufts");
		}

		// ================================================================== the wood

		static bool InPlay(Vector2 p) =>
			p.x > -56 && p.x < 0 && Mathf.Abs(p.y) < RoadHalf ||
			p.x > YardX0 && p.x < YardX1 && p.y > YardZ0 && p.y < YardZ1 ||
			p.x > ExitEnd && p.x <= YardX0 && Mathf.Abs(p.y - ExitZ) < ExitHalf ||
			p.y > 5 && p.y < YardZ0 + 2 && FromTrail(p) < TrailHalf;

		static bool Clear(Vector2 p)
		{
			if (p.x < 4 && Mathf.Abs(p.y) < RoadHalf + 2.6f)
				return false;
			if (p.x > YardX0 - 1.8f && p.x < YardX1 + 1.8f && p.y > YardZ0 - 1.8f && p.y < YardZ1 + 1.8f)
				return false;
			if (p.x <= YardX0 && Mathf.Abs(p.y - ExitZ) < ExitHalf + 2.2f || FromTrail(p) < TrailHalf + 1.1f)
				return false;
			if ((p - new Vector2(-42.4f, 25)).magnitude < 3.6f || OnWreckWay(p)) // the pickup, the burning car
				return false;
			foreach (float x in RoadHoles)
				if (Mathf.Abs(p.x - x) < 3 && p.y < 0 && p.y > -15.5f)
					return false;
			foreach (var hole in YardHoles)
				for (float s = 0; s < 7; s++)
					if (((hole.a + hole.b) * .5f - hole.inward * s - p).magnitude < 2.9f)
						return false;
			return true;
		}

		// Pines up to the road, the path and the fence. The camera looks from +X +Z: a tree on that side of the play area is kept lower
		// than the line of sight to the player.
		static void Forest(Level l)
		{
			var pine = MaterialAt("Tunnel_Pine");
			var pines = AssetDatabase.LoadAllAssetsAtPath($"{MeshFolder}/Level_00_Tunnel_Street.asset").OfType<Mesh>()
				.Where(m => !m.name.Contains("Tail")).OrderBy(m => m.name).ToArray();
			var toCamera = new Vector2(10.13f, 8.07f).normalized;
			var random = new System.Random(721);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			var cells = new Dictionary<Vector2Int, GameObject>();
			for (float x = -175; x < 24; x += 3.1f)
				for (float z = -50; z < 100; z += 3.1f)
				{
					var p = new Vector2(x + R(-1.3f, 1.3f), z + R(-1.3f, 1.3f));
					if (!Clear(p))
						continue;
					// Thinner away from what the player passes.
					float far = Mathf.Min(Mathf.Abs(p.y) + Mathf.Max(0, -p.x - 120), Mathf.Min(FromTrail(p),
						Mathf.Max(Mathf.Abs(p.y - ExitZ) - 10, p.x - YardX1)));
					if (R(0, 1) < Mathf.InverseLerp(12, 34, far) * .86f)
						continue;
					float ground = Height(p.x, p.y), top = 8.4f;
					for (float s = .5f; s < 16; s += .5f)
					{
						var q = p - toCamera * s;
						if (!InPlay(q))
							continue;
						top = Mathf.Min(top, Mathf.Min(s * .8f + 1.1f, 5.6f) - Dip(q.y)); // also stays well under the camera
						break;
					}
					float height = Mathf.Min(R(4.3f, 8.2f), top - ground);
					if (height < 1.7f)
						continue;
					var cell = new Vector2Int(Mathf.FloorToInt(p.x / 45), Mathf.FloorToInt(p.y / 45));
					if (!cells.TryGetValue(cell, out var root))
						cells[cell] = root = new GameObject("Wood");
					var tree = Child(root.transform, "Pine");
					tree.position = V(p.x, p.y) + Vector3.up * (ground - .08f);
					tree.localScale = new Vector3(Mathf.Max(height, 3.2f), height, Mathf.Max(height, 3.2f));
					tree.rotation = Quaternion.Euler(R(-3, 3), R(0, 360), R(-3, 3));
					tree.gameObject.AddComponent<MeshFilter>().sharedMesh = pines[random.Next(pines.Length)];
					tree.gameObject.AddComponent<MeshRenderer>().sharedMaterial = pine;
				}
			// The one that stopped the pickup.
			var last = Child(cells[new Vector2Int(-1, 0)].transform, "Pine");
			last.position = Ground(-44.1f, 28.6f);
			last.localScale = Vector3.one * 7;
			last.rotation = Quaternion.Euler(0, 0, 7);
			last.gameObject.AddComponent<MeshFilter>().sharedMesh = pines[0];
			last.gameObject.AddComponent<MeshRenderer>().sharedMaterial = pine;
			// And the one that stops the burning car.
			var (stop, nose) = WreckAt(WreckWay);
			var trunk = stop + nose * 2.75f;
			var stopper = Child(cells[new Vector2Int(-1, 0)].transform, "Pine");
			stopper.position = Ground(trunk.x, trunk.y) - Vector3.up * .08f;
			stopper.localScale = Vector3.one * 6.5f;
			stopper.rotation = Quaternion.Euler(-4, 40, 3);
			stopper.gameObject.AddComponent<MeshFilter>().sharedMesh = pines[0];
			stopper.gameObject.AddComponent<MeshRenderer>().sharedMaterial = pine;
			var wood = Child(l.Props, "Wood");
			foreach (var pair in cells)
			{
				// One flat colour: the normals are all it needs.
				var mesh = Combine(pair.Value, wood, $"{Name}_Wood_{pair.Key.x}_{pair.Key.y}", false).GetComponent<MeshFilter>().sharedMesh;
				mesh.uv = mesh.uv2 = null;
				mesh.tangents = null;
				mesh.colors = null;
				EditorUtility.SetDirty(mesh);
			}
		}

		// ================================================================== highway

		static void Box(Transform root, Material mat, Vector3 position, Vector3 size, float yaw = 0) =>
			Primitive(PrimitiveType.Cube, "Panel", root, mat, position, Quaternion.Euler(0, yaw, 0), size);

		// Floor that only the mobs may use.
		static void Apron(Transform parent, Material material, Vector3 centre, Vector2 size)
		{
			var go = Primitive(PrimitiveType.Cube, "Apron", parent, material, centre - Vector3.up * .06f, Quaternion.identity, new Vector3(size.x, .1f, size.y));
			var modifier = go.AddComponent<NavMeshModifier>();
			modifier.overrideArea = true;
			modifier.area = HockeyLevelBuilder.MobOnlyAreaIndex;
			go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
		}

		static ParticleSystem Fx(Transform parent, string path, Vector3 at, float scale, bool loop)
		{
			var fx = Object.Instantiate(Prefab("Assets/Epic Toon FX/Prefabs/" + path + ".prefab"), parent);
			fx.transform.position = at;
			fx.transform.localScale *= scale;
			foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
			{
				var main = ps.main;
				main.playOnAwake = loop;
				main.loop = loop;
				main.scalingMode = ParticleSystemScalingMode.Hierarchy;
			}
			return fx.GetComponentInChildren<ParticleSystem>();
		}

		// A piece of guardrail (two ribs) from a to b, twisted around its length.
		static void Rail(Transform root, Vector3 a, Vector3 b, float twist)
		{
			var d = b - a;
			var q = Quaternion.LookRotation(d, Vector3.up) * Quaternion.Euler(0, -90, 0) * Quaternion.AngleAxis(twist, Vector3.right);
			foreach (float y in new[] { -.09f, .09f })
				Primitive(PrimitiveType.Cube, "Beam", root, steel, (a + b) * .5f + q * Vector3.up * y, q, new Vector3(d.magnitude + .05f, .13f, .07f));
		}

		static void RailPost(Transform root, Vector3 at, Quaternion tilt, float height) =>
			Primitive(PrimitiveType.Cube, "Post", root, MaterialAt("Tutorial_LampHousing"), at + tilt * Vector3.up * (height * .5f), tilt, new Vector3(.12f, height, .12f));

		// The end of a rail torn open: it runs on along X and bends off the road, sagging and twisting.
		static void TornRail(Transform root, float x, float z, float along, float length, float bend)
		{
			float off = Mathf.Sign(z);
			var p = new Vector3(x, FloorY + .59f, z);
			const int pieces = 7;
			for (int i = 0; i < pieces; i++)
			{
				float k = (i + 1f) / pieces, heading = bend * k * k * Mathf.Deg2Rad;
				var next = p + new Vector3(Mathf.Cos(heading) * along, 0, Mathf.Sin(heading) * off) * (length / pieces);
				next.y = FloorY + Height(next.x, next.z) + Mathf.Lerp(.59f, .2f, k * k);
				Rail(root, p, next, 55 * k * k);
				p = next;
			}
			RailPost(root, V(x, z + off * .1f), Quaternion.Euler(off * 16, 0, -along * 9), .74f);
			float bx = x + along * length * .45f, bz = z + off * .45f;
			RailPost(root, V(bx, bz) + Vector3.up * Height(bx, bz), Quaternion.Euler(off * 52, along * 25, 0), .6f);
		}

		static void Road(Level l)
		{
			var decor = new GameObject("Highway").transform;
			// Guardrails, in pieces between the holes.
			void Rails(float z, float from, float to)
			{
				Rail(decor, V(from, z) + Vector3.up * .59f, V(to, z) + Vector3.up * .59f, 0);
				for (float x = from - .3f; x > to; x -= 2.6f)
					RailPost(decor, V(x, z + Mathf.Sign(z) * .1f), Quaternion.identity, .72f);
			}
			const float rail = 7.9f;
			Rails(rail, -.4f, BreachX + BreachHalf + .2f);
			Rails(rail, BreachX - BreachHalf - .6f, RoadDrawnTo);
			TornRail(decor, BreachX + BreachHalf + .2f, rail, -1, 2.3f, 118);
			TornRail(decor, BreachX - BreachHalf - .6f, rail, 1, 3.4f, 96);
			// A length of it went down the slope with the car.
			var torn = new[] { new Vector2(-43.4f, 11.2f), new(-42.9f, 12.3f), new(-42.8f, 13.5f), new(-43.3f, 14.6f), new(-44.2f, 15.4f) };
			for (int i = 1; i < torn.Length; i++)
				Rail(decor, Ground(torn[i - 1].x, torn[i - 1].y) + Vector3.up * (.1f + .06f * i), Ground(torn[i].x, torn[i].y) + Vector3.up * (.16f + .06f * i), 70 - i * 12);
			float start = -.4f;
			foreach (float x in RoadHoles)
			{
				Rails(-rail, start, x + RoadHoleHalf + .5f);
				TornRail(decor, x + RoadHoleHalf + .5f, -rail, -1, 1.5f, 80);
				TornRail(decor, x - RoadHoleHalf - .4f, -rail, 1, 1.3f, 105);
				start = x - RoadHoleHalf - .4f;
				Apron(l.Props, grass, V(x, -12), new Vector2(RoadHoleHalf * 2, 8));
			}
			Rails(-rail, start, RoadDrawnTo);

			// The far end of the tunnel he has just left.
			var concrete = MaterialAt("Tunnel_Portal");
			var cap = MaterialAt("Tunnel_Cap");
			const float opening = 6.9f, mouth = 3.7f, top = 4.6f;
			WallSeg(l.Walls, "PortalFar", new Vector2(.6f, -26), new Vector2(.6f, -opening), top, concrete, cap);
			WallSeg(l.Walls, "PortalNear", new Vector2(.6f, opening), new Vector2(.6f, 26), top, concrete, cap);
			Box(decor, concrete, new Vector3(.6f, FloorY + (mouth + top) * .5f, 0), new Vector3(.7f, top - mouth, opening * 2));
			Box(decor, cap, new Vector3(.6f, FloorY + top + .05f, 0), new Vector3(.8f, .1f, opening * 2));
			Box(decor, MaterialAt("Tunnel_Band"), new Vector3(.22f, FloorY + mouth + .2f, 0), new Vector3(.08f, .3f, opening * 2));
			Box(decor, MaterialAt("Tunnel_RoofDark"), new Vector3(.85f, FloorY + 2.1f, 0), new Vector3(.1f, 4.2f, opening * 2));
			Apron(l.Props, asphalt, V(3, 0), new Vector2(6, 10));
			Combine(decor.gameObject, l.Props, Name + "_Road", true);

			// The road goes on behind the jam.
			Apron(l.Props, asphalt, V(RoadEnd - 10, 0), new Vector2(20, RoadHalf * 2 - .2f));
			var cars = Child(l.Props, "Cars");
			foreach (var (name, x, z, yaw, hazard) in new[]
			         {
				         ("Sedan_Navy", -8.5f, 5f, 268f, 0), ("Pickup_Teal", -14, -5, 282, 0), ("Sedan_Silver", -17, 5, 258, 1), ("Sedan_Red", -25, -5, 273, 0),
				         ("PickupOld_Rust", -45, 5, 231, 0), ("Truck_Mail", -46, -1, 167, 1), ("Sedan_Navy", -44, -6, 261, 0), ("Sedan_Silver", -42, 1, 198, 0),
				         ("Truck_Mail", -50, 3, 161, 0), ("Pickup_Red", -50, -4, 297, 0), ("Sedan_Silver", -55, -1, 237, 2), ("PickupOld_Teal", -55, 5, 279, 0),
				         ("Sedan_Navy", -57, -5, 267, 0), ("Sedan_Red", -61, 3, 260, 0),
				         // only seen from afar
				         ("Pickup_Teal", -70, -4.6f, 268, 0), ("Sedan_Navy", -72, .4f, 274, 2), ("Truck_Mail", -73, 5, 270, 0), ("Sedan_Red", -79, -4.8f, 271, 0),
				         ("Sedan_Silver", -81, .2f, 266, 0), ("PickupOld_Rust", -83, 4.9f, 272, 0), ("Sedan_Silver", -89, -4.6f, 269, 2), ("Sedan_Navy", -93, 4.7f, 270, 0),
			         })
			{
				var car = Car(cars, name, x, z, yaw);
				if (hazard > 0) // 1 = with the engine running
					CarDressing.Hazards(car, Mathf.Repeat(x * .37f, 1),
						hazard == 1 ? AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Level/car_idle_2.ogg") : null);
				if (name == "Sedan_Red" && x == -25)
					Tape(l, car);
			}
			Fx(cars, Smoke, V(-43, -6) + Vector3.up, .6f, true);
			Fx(cars, Smoke, V(-45, 4) + Vector3.up, .8f, true);

			// The pickup that broke through: nose in the trees, the lights still on.
			var pickup = Car(l.Props, "PickupOld_Teal", -42.4f, 25, -20).transform;
			pickup.position -= Vector3.up * Drop;
			pickup.Rotate(3, 0, 8);
			var box = pickup.GetComponent<NavMeshObstacle>();
			float nose = box.center.z + box.size.z * .5f - .1f;
			foreach (float s in new[] { -.62f, .62f })
			{
				Glow(pickup, MaterialAt("Tunnel_HeadlightOn"), new Vector3(s, .8f, nose + .02f), 180, .19f, .19f);
				MeshChild(pickup, "Beam", WinterLevelBuilder.BeamMesh(), MaterialAt("Tunnel_LightBeam"), new Vector3(s, .8f, nose + .04f), Quaternion.Euler(3, 0, 0));
			}
			var lights = PointLight(pickup, "Headlights", default, new Color(1, .88f, .66f), 40, 17);
			lights.type = LightType.Spot;
			lights.spotAngle = 66;
			lights.transform.SetLocalPositionAndRotation(new Vector3(0, .9f, nose + .2f), Quaternion.Euler(6, 0, 0));
		}

		const float WreckRollTime = 2.8f, WreckWay = 12.6f;

		// The way of the burning car: from the hole of the guardrail down the slope into the trees, left of the path. Centre and heading (from +Z to −X).
		static (Vector2 at, Vector2 ahead) WreckAt(float way)
		{
			var at = new Vector2(BreachX + .4f, RoadHalf + .3f);
			Vector2 Ahead(float s)
			{
				float yaw = Mathf.Lerp(33, 40, s / WreckWay) * Mathf.Deg2Rad;
				return new Vector2(-Mathf.Sin(yaw), Mathf.Cos(yaw));
			}
			const float step = .1f;
			float gone = 0;
			for (; gone < way - step * .5f; gone += step)
				at += Ahead(gone) * step;
			return (at, Ahead(gone));
		}

		static bool OnWreckWay(Vector2 p)
		{
			for (float s = 0; s <= WreckWay; s += 1.5f)
				if ((WreckAt(s).at - p).magnitude < 2.7f)
					return true;
			return false;
		}

		// The car on fire in the hole of the guardrail, its nose out of the road. When the player comes near, the fire flares up and the
		// car rolls down the slope to a pine (LevelGate._rollPath), where it burns on.
		static void Wreck(Level l)
		{
			var wreck = Child(l.Mission, "Wreck");
			wreck.position = V(BreachX, RoadHalf + .2f);
			Solid(wreck.gameObject, Vector3.up, new Vector3(BreachHalf * 2 + 1, 2, 2), false);
			// The bent ends of the rail are in the way for good.
			foreach (float side in new[] { -1f, 1f })
			{
				var bent = Child(l.Mission, "BentRail");
				bent.position = V(BreachX + side * 2.8f, RoadHalf + .9f);
				Solid(bent.gameObject, Vector3.up * .5f, new Vector3(2.6f, 1, 1.6f), false);
			}
			const int poses = 13;
			const float axles = 1.35f;
			var path = new Transform[poses];
			var way = Child(wreck, "Way");
			for (int i = 0; i < poses; i++)
			{
				var (at, ahead) = WreckAt(WreckWay * i / (poses - 1));
				Vector2 f = at + ahead * axles, r = at - ahead * axles;
				Vector3 front = Ground(f.x, f.y), rear = Ground(r.x, r.y);
				path[i] = Child(way, $"Pose_{i}");
				path[i].SetPositionAndRotation((front + rear) * .5f, Quaternion.LookRotation(front - rear));
			}
			var panel = Child(wreck, "BurningCar");
			panel.SetPositionAndRotation(path[0].position, path[0].rotation);
			var start = WreckAt(0).at;
			Car(panel, "Sedan_Red", start.x, start.y, path[0].eulerAngles.y); // its own obstacle goes with it
			Vector3 On(float x, float y, float z) => panel.TransformPoint(new Vector3(x, y, z));
			const string flame = "Environment/Fire/Cartoon/Tall/ToonTallFireRed";
			Fx(panel, Smoke, On(0, 1, 1.2f), .9f, true);
			Fx(panel, flame, On(0, .95f, 1.5f), .7f, true);
			PointLight(panel, "FireLight", On(0, 2.2f, .8f), new Color(1, .45f, .13f), 12, 10);
			var flare = Child(panel, "Flare");
			foreach (var (x, y, z, size) in new[] { (-.4f, 1f, 1.3f, 1.05f), (.35f, 1.25f, .2f, 1.25f), (-.15f, 1.15f, -1.1f, 1f) })
				Fx(flare, flame, On(x, y, z), size, true);
			Fx(flare, Smoke, On(0, 1.8f, -.4f), 1.2f, true);
			PointLight(flare, "FlareLight", On(0, 2.6f, 0), new Color(1, .5f, .16f), 16, 13);
			flare.gameObject.SetActive(false);
			var gate = wreck.gameObject.AddComponent<LevelGate>();
			SetField(gate, "_id", "hw_breach");
			SetField(gate, "_openOnStage", D.level3);
			SetField(gate, "_panel", panel);
			SetField(gate, "_obstacle", wreck.GetComponent<NavMeshObstacle>());
			SetField(gate, "_openMessage", "");
			SetField(gate, "_openTime", WreckRollTime);
			SetField(gate, "_rollPath", path);
			SetField(gate, "_flare", flare.gameObject);
			SetField(gate, "_openSound", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Level/wreck_roll.wav"));
		}

		// ================================================================== container yard

		// A sheet of chain-link bent by at(s, t): s along the fence 0..1, t up 0..1.
		static void Sheet(Transform root, float width, float height, System.Func<float, float, Vector3> at)
		{
			const int nx = 8, ny = 6;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			for (int i = 0; i <= nx; i++)
				for (int k = 0; k <= ny; k++)
				{
					float s = i / (float)nx, h = k / (float)ny;
					v.Add(at(s, h));
					uv.Add(new Vector2(s * width, h * height) / 1.2f);
					if (i == 0 || k == 0)
						continue;
					int c = v.Count - 1, b = c - ny - 1;
					t.AddRange(new[] { b - 1, b, c, b - 1, c, c - 1 });
				}
			var mesh = new Mesh { name = "Sheet", hideFlags = HideFlags.DontSave }; // only fed to Combine
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			var go = Child(root, "Sheet").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = TownLevelBuilder._chainLink;
		}

		static void Pole(Transform root, Vector3 a, Vector3 b, float thickness = .08f) =>
			Primitive(PrimitiveType.Cylinder, "Post", root, TownLevelBuilder._postMetal, (a + b) * .5f, Quaternion.FromToRotation(Vector3.up, b - a),
				new Vector3(thickness, (b - a).magnitude, thickness));

		const float Bent = 1.5f; // the fence beside a hole that is bent, not straight

		// A hole pushed through the fence: the posts on both sides lean in, the mesh beside them hangs off in folds, and the middle
		// piece lies trampled on the ground behind.
		static void TornFence(Transform root, Transform solids, Vector2 a, Vector2 b, Vector2 inward, System.Random random)
		{
			float R(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
			Vector3 W(Vector2 p, float y) => V(p.x, p.y) + Vector3.up * y;
			var along = (b - a).normalized;
			foreach (var (end, into) in new[] { (a, along), (b, -along) })
			{
				var foot = end - into * Bent;
				float lean = R(.75f, 1.15f), pull = R(.15f, .5f), sag = R(.25f, .5f);
				var top = W(end + inward * lean + into * pull, FenceH - sag);
				Pole(root, W(end, 0), top);
				Pole(root, W(foot, FenceH - .05f), top, .05f);
				Sheet(root, Bent, FenceH, (s, t) =>
					Vector3.Lerp(W(foot, t * FenceH), Vector3.Lerp(W(end, 0), top, t), s) - Vector3.up * (.16f * t * Mathf.Sin(s * Mathf.PI)));
				// The loose edge curls on from the leaning post and droops.
				float width = R(.7f, 1.2f), curl = R(50, 95), ragged = R(0, 6);
				Sheet(root, width, FenceH, (s, t) =>
				{
					float w = s * width * (.75f + .35f * Mathf.Sin(t * 7 + ragged)), angle = curl * s * Mathf.Deg2Rad;
					var d = into * Mathf.Cos(angle) + inward * Mathf.Sin(angle);
					var p = Vector3.Lerp(W(end, 0), top, t) + new Vector3(d.x, 0, d.y) * w;
					p.y = Mathf.Max(FloorY + .03f, p.y - s * s * t * .9f);
					return p;
				});
				var solid = Child(solids, "BentFence");
				var mid = (foot + end) * .5f;
				solid.SetPositionAndRotation(V(mid.x, mid.y), Quaternion.LookRotation(new Vector3(along.x, 0, along.y)));
				Solid(solid.gameObject, Vector3.up, new Vector3(.2f, 2, Bent), false);
			}
			// Trampled flat.
			float length = (b - a).magnitude * .72f, phase = R(0, 6);
			var turn = Quaternion.Euler(0, R(-14, 14), 0);
			Vector3 right = turn * new Vector3(along.x, 0, along.y), forward = turn * new Vector3(inward.x, 0, inward.y);
			var corner = W((a + b) * .5f + inward * R(.35f, .6f) + along * R(-.2f, .2f), .07f) - right * (length * .5f);
			Vector3 Flat(float s, float t) => corner + right * (s * length) + forward * (t * FenceH * .92f) +
			                                  Vector3.up * (.05f * Mathf.Sin(s * 9 + phase) * Mathf.Sin(t * 5 + phase) + .22f * Mathf.Pow(Mathf.Abs(s * 2 - 1), 5) * t);
			Sheet(root, length, FenceH, Flat);
			Pole(root, Flat(.5f, 0) + Vector3.up * .05f, Flat(.56f, 1) + Vector3.up * .06f);
			Pole(root, Flat(.04f, .97f), Flat(.93f, .99f), .05f);
		}

		static void Yard(Level l)
		{
			var yard = Child(l.Props, "LoadingDock");
			var fence = new GameObject("MeshFence").transform;
			var solids = Child(l.Walls, "Fence");
			var random = new System.Random(44);
			// A side of the fence from a to b with the holes on it, in this order.
			void SideOf(Vector2 a, Vector2 b, params (Vector2 a, Vector2 b, Vector2 inward)[] holes)
			{
				var d = (b - a).normalized;
				foreach (var hole in holes)
				{
					TownLevelBuilder.ChainFence(fence, solids, a, hole.a - d * Bent, FenceH);
					TornFence(fence, solids, hole.a, hole.b, hole.inward, random);
					a = hole.b + d * Bent;
				}
				TownLevelBuilder.ChainFence(fence, solids, a, b, FenceH);
			}
			Vector2 c00 = new(YardX0, YardZ0), c10 = new(YardX1, YardZ0), c11 = new(YardX1, YardZ1), c01 = new(YardX0, YardZ1);
			SideOf(c00, c10, YardHoles[0], (new Vector2(HoleX - HoleHalf, YardZ0), new Vector2(HoleX + HoleHalf, YardZ0), Vector2.up));
			SideOf(c00, new Vector2(YardX0, ExitZ - ExitHalf), YardHoles[1]);
			SideOf(new Vector2(YardX0, ExitZ + ExitHalf), c01);
			SideOf(c10, c11, YardHoles[2]);
			SideOf(c01, c11, YardHoles[3]);
			Combine(fence.gameObject, yard, Name + "_Fence", true).transform.position -= Vector3.up * Drop;
			solids.position -= Vector3.up * Drop;
			foreach (var hole in YardHoles)
			{
				var p = (hole.a + hole.b) * .5f - hole.inward * 3.4f;
				const float w = YardHoleHalf * 2;
				Apron(yard, grass, Ground(p.x, p.y), hole.inward.x == 0 ? new Vector2(w, 6.9f) : new Vector2(6.9f, w));
			}
			Gate(Prefab(TownLevelBuilder.ChainGatePath), l.Mission, "DepotGate", Ground(YardX0, ExitZ), 90, "hw_gate",
				LevelGate.OpenMode.OnStage, D.level7, "", "Ворота открыты", "", "");

			var red = Mat("Highway_Rust", new Color(.65f, .14f, .075f), .35f, .38f);
			var blue = Mat("Highway_Blue", new Color(.06f, .34f, .52f), .35f, .38f);
			var cargo = new GameObject("Cargo").transform;
			void Container(float x, float z, float yaw, Material color)
			{
				var t = Child(cargo, "ISO");
				t.SetPositionAndRotation(Ground(x, z), Quaternion.Euler(0, yaw, 0));
				Box(t, color, new Vector3(0, 1.3f, 0), new Vector3(8, 2.6f, 2.5f));
				for (int i = -10; i <= 10; i++)
					Box(t, color, new Vector3(i * .36f, 1.35f, 0), new Vector3(.16f, 2.64f, 2.61f));
				foreach (float s in new[] { -1f, 1f })
				{
					foreach (float h in new[] { .12f, 2.52f })
						Box(t, color, new Vector3(0, h, s * 1.27f), new Vector3(8.15f, .17f, .17f));
					foreach (float offset in new[] { -.85f, -.35f, .35f, .85f })
						Box(t, steel, new Vector3(4.05f * s, 1.3f, offset), new Vector3(.09f, 2.5f, .07f));
					Box(t, white, new Vector3(s * 3, 2, s * 1.33f), new Vector3(1, .4f, .04f));
				}
				var obstacle = Child(yard, "Container");
				obstacle.SetPositionAndRotation(t.position, t.rotation);
				Solid(obstacle.gameObject, new Vector3(0, 1.3f, 0), new Vector3(8.2f, 2.7f, 2.7f), true);
			}
			Container(-27, 52, 0, red);
			Container(-27, 67, 90, blue);
			Container(-39, 68, 0, yellow);
			Container(-49, 53, 0, blue);
			Container(-64, 57, 0, red);
			Container(-61, 70, 0, blue);
			Container(-70, 71, 90, yellow);
			Container(-54, 73, 0, red);
			Container(-26, 74, 0, blue);
			Combine(cargo.gameObject, yard, Name + "_Freight", true);
			foreach (var (x, z, yaw) in new[] { (-54f, 58f, 272f), (-35, 73, 91) })
				Car(yard, "Truck_Mail", x, z, yaw).transform.position -= Vector3.up * Drop;
			foreach (var (x, z) in new[]
			         {
				         (-48, 56), (-50, 56), (-32, 68), (-65, 67), (-25, 55), (-42, 71), (-44, 71), (-58, 55), (-59, 60), (-23, 70), (-23, 68), (-69, 53),
			         })
			{
				var boxes = (GameObject)PrefabUtility.InstantiatePrefab(Prefab("Assets/_Prefabs/Breakables/PalletBoxes.prefab"), yard);
				boxes.transform.position = Ground(x, z);
			}
		}

		static void Guard(Level l)
		{
			const string gunner = "Assets/Model/Gunner/zombie_soldier_5k@";
			var skin = Prefab("Assets/_Prefabs/Mobs/Gunner.prefab").GetComponentInChildren<SkinnedMeshRenderer>(true);
			var (body, _) = FallenBody(gunner + "Rifle Idle.fbx", gunner + "Fall Over.fbx", skin.transform.lossyScale.x, Name + "_Guard");
			var guard = Child(l.Props, "Guard").gameObject;
			// The Gunner FBX is authored in centimetres. Center the baked pose in metres.
			float scale = 1.85f / Mathf.Max(body.bounds.size.x, body.bounds.size.z);
			guard.transform.localScale = Vector3.one * scale;
			var center = body.bounds.center;
			guard.transform.position = Ground(SmgX, SmgZ) - new Vector3(center.x, 0, center.z) * scale;
			guard.AddComponent<MeshFilter>().sharedMesh = body;
			guard.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
			guard.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}

		// Dried blood as in the tunnel: quads with cells of the game's stain atlas (4 × 4) in one mesh.
		static void Blood(Level l)
		{
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			void Stain(float x, float z, float size, int column, int row, float yaw, float length = 1)
			{
				var turn = Quaternion.Euler(0, yaw, 0);
				int first = v.Count;
				foreach (var (a, b) in new[] { (-.5f, -.5f), (-.5f, .5f), (.5f, .5f), (.5f, -.5f) })
				{
					var p = V(x, z) + turn * new Vector3(a * size, 0, b * size * length);
					v.Add(Ground(p.x, p.z) + Vector3.up * (.036f + first * .0001f));
					uv.Add(new Vector2(column + .5f + a, 3 - row + .5f + b) * .25f);
				}
				t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
			}
			// The guard bled out where he lies, after dragging himself from the van.
			Stain(SmgX, SmgZ + .1f, 3.2f, 3, 2, 70);
			Stain(SmgX + .35f, SmgZ - .2f, 2.5f, 2, 0, 200);
			Stain(SmgX - .5f, SmgZ + .5f, 1.9f, 1, 3, 20);
			Stain(SmgX - 1.6f, SmgZ - .5f, 1.1f, 1, 1, 75, 1.9f);
			Stain(SmgX - 2.9f, SmgZ - .8f, .9f, 2, 1, 82, 1.9f);
			foreach (var (x, z, size, column, row) in new[]
			         {
				         (-11.5f, -1.8f, 1.8f, 0, 3), (-20.5f, 2.6f, 2.1f, 1, 0), (-29.4f, -1.2f, 2.2f, 2, 2), (-34.2f, 4.4f, 1.9f, 0, 0), (-39.4f, -3.2f, 2.1f, 3, 0),
				         (-40.6f, 57.4f, 2f, 2, 0), (-44.8f, 63.6f, 2.2f, 1, 2), (-66.5f, 62.6f, 2.3f, 0, 2), (-34.6f, 63.2f, 1.8f, 1, 3),
			         })
				Stain(x, z, size, column, row, x * 57);
			var mesh = new Mesh { name = Name + "_Blood" };
			mesh.SetVertices(v);
			mesh.SetNormals(v.Select(_ => Vector3.up).ToList());
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateBounds();
			var go = Child(l.Props, "Blood").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{Name}_Blood.asset");
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = BloodMaterial();
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}
	}
}
