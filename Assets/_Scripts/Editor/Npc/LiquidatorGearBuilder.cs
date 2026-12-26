using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Accessories that tell the liquidators apart (order M-02, Docs/ModelOrders.html, Docs/LiquidatorFeature.md): rifleman = plate vest with
	/// pouches + a bottle on the back; gunner = thick vest with a collar, pauldrons, an ammo box with a belt; sniper = a closed helmet with one
	/// long lens. Shells are laid over the body mesh itself (rays from inside + clearance), so they don't cut into it in the bind pose; each piece
	/// is one mesh, all with one palette material. The vests are skinned with the weights of the nearest points of the trunk (the waist twists against the
	/// chest, a rigid vest stood off at the side), pouches and packs stay rigid, the gunner's arm and thigh plates hang on their bones in the same mesh; the helmet is a plain mesh on the head. Called by LiquidatorBuilder for every prefab.
	/// Model space: metres, 1.8 m tall, +Z forward, feet at 0.
	/// </summary>
	internal static class LiquidatorGearBuilder
	{
		private const string Folder = "Assets/Model/Liquidator/Gear";
		private const string Head = "Head";

		internal const string LensName = "Lens";

		private enum Slot { Black, Dark, Edge, Pouch, Metal, Brass, Lens, Bottle }

		private static readonly (Color color, Color glow)[] Palette =
		{
			(new Color(0.055f, 0.06f, 0.07f), Color.black), (new Color(0.1f, 0.108f, 0.12f), Color.black),
			(new Color(0.27f, 0.29f, 0.32f), Color.black), (new Color(0.17f, 0.18f, 0.2f), Color.black),
			(new Color(0.42f, 0.43f, 0.45f), Color.black), (new Color(0.72f, 0.5f, 0.16f), Color.black),
			(new Color(0.1f, 0.6f, 0.7f), new Color(0.12f, 0.85f, 1f)), (new Color(0.13f, 0.14f, 0.16f), Color.black),
		};

		// ------------------------------------------------------------------ entry

		/// <summary>Puts the role's accessories on the bones of <paramref name="body"/> (an instance of the model, any pose or scale).</summary>
		public static void Dress(Transform body, string modelPath, LiquidatorRole role)
		{
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder(Path.GetDirectoryName(Folder)!.Replace('\\', '/'), Path.GetFileName(Folder));
			var bind = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath)); // the bind pose
			try
			{
				bind.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				bind.transform.localScale = Vector3.one;
				var shape = new Shape(bind);
				var material = Material();
				foreach (var (name, bone, mesh) in Build(role, shape))
				{
					if (bone == null)
					{
						Wear(body, bind, shape, name, mesh, material);
						continue;
					}
					var from = Find(bind.transform, bone);
					var to = Find(body, bone);
					if (from == null || to == null)
					{
						Debug.LogError($"[LiquidatorGear] Bone {bone} not found.");
						continue;
					}
					var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
					if (mesh.Lens is { } lens) // where Liquidator lights the halo on dark levels
					{
						var point = new GameObject(LensName).transform;
						point.SetParent(go.transform, false);
						point.localPosition = lens;
					}
					go.transform.SetParent(from, true); // world = model space in the bind pose; the same offset on the prefab's bone
					var (position, rotation, scale) = (go.transform.localPosition, go.transform.localRotation, go.transform.localScale);
					go.transform.SetParent(to, false);
					go.transform.SetLocalPositionAndRotation(position, rotation);
					go.transform.localScale = scale;
					go.GetComponent<MeshFilter>().sharedMesh = Save(mesh.ToMesh(name));
					var renderer = go.GetComponent<MeshRenderer>();
					renderer.sharedMaterial = material;
					renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // mobs have blob shadows
					renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
					renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				}
			}
			finally
			{
				Object.DestroyImmediate(bind);
			}
		}

		/// <summary>
		/// The mesh of the glow (Crowds/Visor Glow) on the head: a band bent round the visor the emission map marks, or a round one on the
		/// sniper's lens. uv0 = metres from the middle, uv1 = half of the size, so one material serves all.
		/// </summary>
		internal static Renderer Visor(Transform body, string modelPath, Material material, bool lens)
		{
			const float margin = 0.17f;
			var bind = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
			try
			{
				bind.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				bind.transform.localScale = Vector3.one;
				var target = Find(body, Head);
				var go = new GameObject("VisorGlow", typeof(MeshFilter), typeof(MeshRenderer));
				Vector2 half;
				Func<float, float> depth;
				if (lens && Find(body, LensName) is { } point)
				{
					half = new Vector2(0.034f, 0.034f);
					depth = _ => 0.01f;
					go.transform.SetParent(point, false);
				}
				else
				{
					var (middle, size, bend) = VisorShape(bind);
					half = size;
					// The bend of the visor, straight on beyond it.
					depth = x => 0.012f + (Mathf.Abs(x) < size.x ? bend * x * x : bend * size.x * (2f * Mathf.Abs(x) - size.x));
					var from = Find(bind.transform, Head);
					go.transform.position = middle;
					go.transform.SetParent(from, true); // the same offset on the prefab's bone
					var (position, rotation, scale) = (go.transform.localPosition, go.transform.localRotation, go.transform.localScale);
					go.transform.SetParent(target, false);
					go.transform.SetLocalPositionAndRotation(position, rotation);
					go.transform.localScale = scale;
				}

				int columns = lens ? 1 : 12;
				var (vertices, uv, sizes, triangles) = (new List<Vector3>(), new List<Vector2>(), new List<Vector2>(), new List<int>());
				for (int i = 0; i <= columns; i++)
					foreach (float s in new[] { -1f, 1f })
					{
						var p = new Vector2(Mathf.Lerp(-1f, 1f, (float)i / columns) * (half.x + margin), s * (half.y + margin));
						vertices.Add(new Vector3(p.x, p.y, depth(p.x)));
						uv.Add(p);
						sizes.Add(half);
						if (i < columns && s < 0f)
						{
							int a = i * 2;
							triangles.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
						}
					}
				var mesh = new Mesh { name = lens ? "Gear_LensGlow" : "Gear_VisorGlow" };
				mesh.SetVertices(vertices);
				mesh.SetNormals(vertices.Select(_ => Vector3.forward).ToList());
				mesh.SetUVs(0, uv);
				mesh.SetUVs(1, sizes);
				mesh.SetTriangles(triangles, 0);
				mesh.RecalculateBounds();
				go.GetComponent<MeshFilter>().sharedMesh = Save(mesh);
				var renderer = go.GetComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				renderer.enabled = false; // dark levels turn it on
				return renderer;
			}
			finally
			{
				Object.DestroyImmediate(bind);
			}
		}

		// The part of the face the emission map lights: its middle, half size and bend (z = bend · x²).
		private static (Vector3 middle, Vector2 half, float bend) VisorShape(GameObject bind)
		{
			var map = new Texture2D(2, 2);
			map.LoadImage(File.ReadAllBytes("Assets/Model/Liquidator/Liquidator_Emission.png"));
			var skin = bind.GetComponentInChildren<SkinnedMeshRenderer>();
			var baked = new Mesh();
			skin.BakeMesh(baked, true);
			var v = baked.vertices.Select(p => skin.transform.TransformPoint(p)).ToArray();
			Object.DestroyImmediate(baked);
			var uv = skin.sharedMesh.uv;
			var triangles = skin.sharedMesh.triangles;
			var head = Find(bind.transform, Head).position;
			var lit = new List<Vector3>();
			const int steps = 14;
			for (int t = 0; t < triangles.Length; t += 3)
			{
				int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
				if (v[a].y < head.y - 0.1f || (v[a].z + v[b].z + v[c].z) / 3f < head.z)
					continue; // the face only: the map has a few stray pixels
				for (int i = 0; i <= steps; i++)
					for (int j = 0; i + j <= steps; j++)
					{
						float s = (float)i / steps, r = (float)j / steps, q = 1f - s - r;
						var at = uv[a] * q + uv[b] * s + uv[c] * r;
						if (map.GetPixelBilinear(at.x, at.y).maxColorComponent > 0.4f)
							lit.Add(v[a] * q + v[b] * s + v[c] * r);
					}
			}
			Object.DestroyImmediate(map);
			if (lit.Count < 20)
				throw new Exception("[LiquidatorGear] No visor found by the emission map.");
			float Part(IEnumerable<float> values, float share)
			{
				var sorted = values.OrderBy(x => x).ToArray();
				return sorted[Mathf.RoundToInt(share * (sorted.Length - 1))];
			}
			float x0 = Part(lit.Select(p => p.x), 0.01f), x1 = Part(lit.Select(p => p.x), 0.99f);
			float y0 = Part(lit.Select(p => p.y), 0.04f), y1 = Part(lit.Select(p => p.y), 0.96f);
			var half = new Vector2(x1 - x0, y1 - y0) * 0.5f;
			float mx = (x0 + x1) * 0.5f;
			float front = lit.Where(p => Mathf.Abs(p.x - mx) < half.x * 0.25f).Average(p => p.z);
			float side = lit.Where(p => Mathf.Abs(p.x - mx) > half.x * 0.8f).Average(p => p.z);
			float bend = (side - front) / (0.81f * half.x * half.x);
			Debug.Log($"[LiquidatorGear] Visor {half.x * 2f:0.000} × {half.y * 2f:0.000} m, bend {bend:0.0}, {lit.Count} points.");
			return (new Vector3(mx, (y0 + y1) * 0.5f, front), half, bend);
		}

		// Skinned over the body's own bones.
		private static void Wear(Transform body, GameObject bind, Shape shape, string name, Gear gear, Material material)
		{
			var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
			var bindSkin = bind.GetComponentInChildren<SkinnedMeshRenderer>();
			var mesh = gear.ToMesh(name);
			mesh.bindposes = bindSkin.bones.Select(b => b.worldToLocalMatrix).ToArray();
			var names = bindSkin.bones.Select(b => b.name).ToList();
			mesh.boneWeights = gear.Anchors.Select((point, i) => gear.Bones[i] == null ? shape.Weights(point)
				: new BoneWeight { boneIndex0 = names.FindIndex(n => n.EndsWith(gear.Bones[i], StringComparison.Ordinal)), weight0 = 1f }).ToArray();
			var go = new GameObject(name);
			go.transform.SetParent(body, false);
			go.transform.SetAsLastSibling(); // the first skin found under the body stays the body
			var worn = go.AddComponent<SkinnedMeshRenderer>();
			worn.sharedMesh = Save(mesh);
			worn.bones = skin.bones;
			worn.rootBone = skin.rootBone;
			worn.localBounds = skin.localBounds;
			worn.sharedMaterial = material;
			worn.quality = SkinQuality.Bone2;
			worn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			worn.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			worn.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
		}

		// Bone null = skinned (Wear).
		private static IEnumerable<(string name, string bone, Gear mesh)> Build(LiquidatorRole role, Shape shape)
		{
			switch (role)
			{
				case LiquidatorRole.Rifleman:
					yield return ("Gear_Vest", null, Vest(shape));
					break;
				case LiquidatorRole.Gunner:
					yield return ("Gear_HeavyVest", null, HeavyVest(shape));
					break;
				default:
					yield return ("Gear_SniperHelmet", Head, Helmet(shape));
					break;
			}
		}

		// ------------------------------------------------------------------ pieces

		private static Gear Vest(Shape shape)
		{
			var g = new Gear();
			const float clear = 0.016f, thick = 0.03f, low = 1.115f;
			float Front(float a) => 1.4f - 0.045f * Mathf.Cos(a * 1.9f * Mathf.Deg2Rad); // a neckline
			g.Shell(a => low, Front, (a, y) => shape.Torso(a, y) + clear, thick, -50f, 50f, 10, 6, Slot.Black);
			g.Shell(a => low, a => 1.43f, (a, y) => shape.Torso(a, y) + clear, thick, 130f, 230f, 10, 6, Slot.Black);
			foreach (float side in new[] { 1f, -1f })
			{
				g.Shell(a => low + 0.01f, a => 1.235f, (a, y) => shape.Torso(a, y) + clear - 0.002f, thick * 0.6f, side > 0f ? 46f : 226f, side > 0f ? 134f : 314f, 8, 2, Slot.Dark);
				Strap(g, shape, side * 0.105f, 0.032f, 0.02f, Front(35f) - 0.03f, 1.4f);
			}
			foreach (float a in new[] { -36f, -12f, 12f, 36f })
			{
				float r = shape.Torso(a, 1.19f) + clear + thick;
				g.Box(Polar(a, 1.185f, r + 0.018f), new Vector3(0.062f, 0.115f, 0.04f), Quaternion.Euler(0f, a, 0f), Slot.Pouch);
				g.Box(Polar(a, 1.232f, r + 0.022f), new Vector3(0.066f, 0.03f, 0.044f), Quaternion.Euler(0f, a, 0f), Slot.Edge);
			}
			// The bottle on the back with its valve and two bands.
			float back = -(shape.Torso(180f, 1.3f) + clear + thick + 0.028f);
			g.Rigid(new Vector3(0f, 1.32f, back + 0.08f));
			g.Tube(new Vector3(0f, 1.215f, back), new Vector3(0f, 1.4f, back), 0.058f, 0.058f, 10, Slot.Bottle, Slot.Bottle);
			g.Tube(new Vector3(0f, 1.4f, back), new Vector3(0f, 1.425f, back), 0.058f, 0.03f, 10, Slot.Bottle, Slot.Bottle);
			g.Tube(new Vector3(0f, 1.425f, back), new Vector3(0f, 1.455f, back), 0.018f, 0.018f, 6, Slot.Metal, Slot.Metal);
			g.Tube(new Vector3(0f, 1.25f, back), new Vector3(0f, 1.27f, back), 0.062f, 0.062f, 10, Slot.Edge, Slot.Edge);
			g.Tube(new Vector3(0f, 1.34f, back), new Vector3(0f, 1.362f, back), 0.062f, 0.062f, 10, Slot.Edge, Slot.Edge);
			return g;
		}

		private static Gear HeavyVest(Shape shape)
		{
			var g = new Gear();
			const float clear = 0.02f, thick = 0.055f, low = 1.085f;
			float R(float a, float y) => shape.Torso(a, y) + clear;
			float Front(float a) => 1.415f - 0.03f * Mathf.Cos(a * 1.7f * Mathf.Deg2Rad);
			g.Shell(a => low, Front, R, thick, -56f, 56f, 10, 6, Slot.Black);
			g.Shell(a => low, a => 1.45f, R, thick, 124f, 236f, 10, 6, Slot.Black);
			foreach (float y in new[] { 1.2f, 1.3f }) // seams of the plates
				g.Shell(a => y - 0.008f, a => y + 0.008f, (a, h) => R(a, y) + thick * 0.8f, 0.018f, -48f, 48f, 8, 1, Slot.Edge);
			foreach (float side in new[] { 1f, -1f })
			{
				g.Shell(a => low, a => 1.25f, R, thick * 0.8f, side > 0f ? 52f : 232f, side > 0f ? 128f : 308f, 8, 2, Slot.Dark);
				Strap(g, shape, side * 0.13f, 0.068f, 0.035f, Front(40f) - 0.03f, 1.42f);
			}
			// The collar round the nape.
			g.Shell(a => 1.43f, a => 1.535f, (a, y) => 0.232f, 0.024f, 116f, 244f, 8, 2, Slot.Dark);
			// The ammo box and the belt that comes round the right side to the front.
			float back = -(R(180f, 1.3f) + thick + 0.045f);
			g.Rigid(new Vector3(0f, 1.32f, back + 0.1f));
			g.Box(new Vector3(0f, 1.275f, back), new Vector3(0.27f, 0.27f, 0.14f), Quaternion.identity, Slot.Pouch);
			g.Box(new Vector3(0f, 1.42f, back), new Vector3(0.285f, 0.03f, 0.155f), Quaternion.identity, Slot.Edge);
			g.Box(new Vector3(0f, 1.27f, back - 0.073f), new Vector3(0.2f, 0.17f, 0.01f), Quaternion.identity, Slot.Bottle);
			g.Rigid(null);
			g.Rigid(null);
			Limbs(g, shape, -1f);
			Limbs(g, shape, 1f);
			const int rounds = 14;
			for (int i = 0; i < rounds; i++)
			{
				float t = i / (rounds - 1f), a = Mathf.Lerp(142f, 38f, t), y = 1.19f - 0.04f * Mathf.Sin(t * Mathf.PI);
				float r = R(a, y) + thick + 0.012f;
				g.Box(Polar(a, y, r), new Vector3(0.018f, 0.062f, 0.018f), Quaternion.Euler(0f, a, 0f), Slot.Brass);
			}
			return g;
		}

		// Two overlapping plates over the upper arm, a bracer round the forearm (the arm lies along X in the bind pose) and a thigh plate: from
		// the front the arms and the gun hide the vest, these are what is seen black.
		private static void Limbs(Gear g, Shape shape, float side)
		{
			string prefix = side < 0f ? "Left" : "Right";
			Vector3 centre = shape.ArmCentre(side, 0.25f, 0.4f);
			g.Bone = prefix + "Arm";
			foreach (var (from, to, extra) in new[] { (0.2f, 0.32f, 0.026f), (0.29f, 0.41f, 0.01f) })
				g.Arc(centre, side, from, to, x => shape.Arm(centre, side, x) + 0.008f + extra, 0.026f, 125f, 8, Slot.Black);
			g.Bone = prefix + "ForeArm";
			Vector3 fore = shape.ArmCentre(side, 0.5f, 0.6f);
			g.Arc(fore, side, 0.495f, 0.63f, x => shape.Arm(fore, side, Mathf.Min(x, 0.6f)) + 0.003f, 0.018f, 180f, 8, Slot.Black);
			g.Bone = prefix + "UpLeg";
			var leg = new Vector3(side * 0.135f, 0f, 0f);
			g.Shell(a => 0.68f, a => 0.9f, (a, y) => shape.Thigh(leg, a, y) + 0.004f, 0.022f, side > 0f ? -50f : -95f, side > 0f ? 95f : 50f, 7, 5, Slot.Black, leg);
			g.Bone = null;
		}

		private static Gear Helmet(Shape shape)
		{
			var g = new Gear();
			var centre = shape.HeadCentre;
			const float clear = 0.014f, thick = 0.014f;
			float Cut(float a) => 116f; // below the chin and the ears, the neck stays free
			g.Dome(centre, (a, p) => shape.HeadRadius(a, p) + clear + thick, Cut, 16, 7, p => p > 96f ? Slot.Dark : Slot.Black, thick + 0.012f);
			// The seam between the shell and the face part.
			g.Ring(centre, (a, p) => shape.HeadRadius(a, p) + clear + thick + 0.005f, 92f, 97f, 16, Slot.Edge);
			// One long lens in front of the left eye.
			var eye = new Vector3(-0.036f, centre.y + 0.012f, 0f);
			float front = centre.z + shape.HeadRadius(-15f, 86f) + clear;
			Vector3 At(float z) => new(eye.x, eye.y, z);
			g.Tube(At(front - 0.03f), At(front + 0.03f), 0.052f, 0.048f, 12, Slot.Edge, Slot.Edge);
			g.Tube(At(front + 0.03f), At(front + 0.15f), 0.036f, 0.036f, 12, Slot.Black, Slot.Black);
			g.Tube(At(front + 0.15f), At(front + 0.18f), 0.043f, 0.043f, 12, Slot.Edge, Slot.Edge);
			g.Tube(At(front + 0.176f), At(front + 0.186f), 0.034f, 0.03f, 12, Slot.Lens, Slot.Lens);
			g.Lens = At(front + 0.19f);
			g.Tube(At(front + 0.085f), At(front + 0.1f), 0.0385f, 0.0385f, 12, Slot.Lens, Slot.Lens); // seen from above and from behind
			return g;
		}

		// A band over the shoulder from the front plate to the back one, laid on the body.
		private static void Strap(Gear g, Shape shape, float x, float half, float thick, float yFront, float yBack)
		{
			float a = Mathf.Abs(Mathf.Asin(Mathf.Clamp(x / 0.17f, -1f, 1f)) * Mathf.Rad2Deg);
			float zFront = Mathf.Cos(a * Mathf.Deg2Rad) * (shape.Torso(a, yFront) + 0.02f), zBack = -Mathf.Cos(a * Mathf.Deg2Rad) * (shape.Torso(180f - a, yBack) + 0.02f);
			var path = new List<Vector3> { new(x, yFront, zFront + 0.01f) };
			const int n = 7;
			for (int i = 0; i <= n; i++)
			{
				float z = Mathf.Lerp(zFront, zBack, i / (float)n);
				path.Add(new Vector3(x, Mathf.Max(shape.Top(x, z, half), Mathf.Lerp(yFront, yBack, i / (float)n)) + 0.008f, z));
			}
			path.Add(new Vector3(x, yBack, zBack - 0.01f));
			g.Band(path, half, thick, Slot.Dark);
		}

		private static Vector3 Polar(float degrees, float y, float r) =>
			new(Mathf.Sin(degrees * Mathf.Deg2Rad) * r, y, Mathf.Cos(degrees * Mathf.Deg2Rad) * r);

		// ------------------------------------------------------------------ the body to dress

		private sealed class Shape
		{
			private readonly List<Vector3> _torso = new(), _head = new(), _arms = new(), _legs = new(); // triangles, three points each
			public readonly Vector3 HeadCentre;
			private readonly List<(Vector3 at, BoneWeight weight)> _trunk = new();
			private readonly HashSet<int> _trunkBones = new();

			/// <summary>Weights of a point near the trunk: the four nearest body vertices, trunk bones only.</summary>
			public BoneWeight Weights(Vector3 point)
			{
				var sum = new Dictionary<int, float>();
				foreach (var (at, weight) in _trunk.OrderBy(t => (t.at - point).sqrMagnitude).Take(6))
				{
					float near = 1f / (0.02f + (at - point).magnitude);
					foreach (var (bone, w) in new[] { (weight.boneIndex0, weight.weight0), (weight.boneIndex1, weight.weight1), (weight.boneIndex2, weight.weight2), (weight.boneIndex3, weight.weight3) })
						if (w > 0f && _trunkBones.Contains(bone))
							sum[bone] = sum.GetValueOrDefault(bone) + w * near;
				}
				var top = sum.OrderByDescending(p => p.Value).Take(2).ToArray();
				float total = top.Sum(p => p.Value);
				return new BoneWeight
				{
					boneIndex0 = top[0].Key, weight0 = top[0].Value / total,
					boneIndex1 = top.Length > 1 ? top[1].Key : 0, weight1 = top.Length > 1 ? top[1].Value / total : 0f,
				};
			}

			public Shape(GameObject bind)
			{
				var skin = bind.GetComponentInChildren<SkinnedMeshRenderer>();
				var baked = new Mesh();
				skin.BakeMesh(baked, true);
				var v = baked.vertices.Select(p => skin.transform.TransformPoint(p)).ToArray();
				Object.DestroyImmediate(baked);
				var weights = skin.sharedMesh.boneWeights;
				var bones = skin.bones.Select(b => b.name).ToArray();
				string Bone(int i) => bones[weights[i].boneIndex0];
				bool Is(int i, string bone) => Bone(i).EndsWith(bone, StringComparison.Ordinal);
				for (int i = 0; i < bones.Length; i++)
					if (new[] { "Hips", "Spine", "Spine1", "Spine2" }.Any(b => bones[i] == b || bones[i].EndsWith(":" + b, StringComparison.Ordinal)))
						_trunkBones.Add(i);
				for (int i = 0; i < v.Length; i++)
					if (_trunkBones.Contains(weights[i].boneIndex0) && v[i].y > 1.02f)
						_trunk.Add((v[i], weights[i]));
				var tris = skin.sharedMesh.triangles;
				for (int t = 0; t < tris.Length; t += 3)
				{
					int a = tris[t], b = tris[t + 1], c = tris[t + 2];
					void Add(List<Vector3> list) => list.AddRange(new[] { v[a], v[b], v[c] });
					bool All(Func<int, bool> f) => f(a) && f(b) && f(c);
					if (All(i => Is(i, Head)))
						Add(_head);
					else if (All(i => !Is(i, Head) && Mathf.Abs(v[i].x) < 0.22f && v[i].y > 0.98f))
						Add(_torso);
					if (All(i => Is(i, "Arm"))) // the upper arms and the forearms
						Add(_arms);
					if (All(i => Is(i, "UpLeg")))
						Add(_legs);
				}
				var min = Vector3.positiveInfinity;
				var max = Vector3.negativeInfinity;
				foreach (var p in _head)
				{
					min = Vector3.Min(min, p);
					max = Vector3.Max(max, p);
				}
				HeadCentre = new Vector3(0f, min.y + (max.y - min.y) * 0.52f, (min.z + max.z) * 0.5f);
				Debug.Log($"[LiquidatorGear] body {v.Max(p => p.y):0.00} m, head {min:F3}–{max:F3}, triangles torso {_torso.Count / 3}, head {_head.Count / 3}, arms {_arms.Count / 3}");
			}

			// The farthest surface along the ray, 0 = none.
			private static float Ray(List<Vector3> tris, Vector3 o, Vector3 d)
			{
				float best = 0f;
				for (int i = 0; i < tris.Count; i += 3)
				{
					Vector3 a = tris[i], e1 = tris[i + 1] - a, e2 = tris[i + 2] - a, p = Vector3.Cross(d, e2);
					float det = Vector3.Dot(e1, p);
					if (Mathf.Abs(det) < 1e-12f)
						continue;
					float inv = 1f / det;
					Vector3 s = o - a;
					float u = Vector3.Dot(s, p) * inv;
					if (u < -1e-4f || u > 1.0001f)
						continue;
					Vector3 q = Vector3.Cross(s, e1);
					float w = Vector3.Dot(d, q) * inv;
					if (w < -1e-4f || u + w > 1.0001f)
						continue;
					best = Mathf.Max(best, Vector3.Dot(e2, q) * inv);
				}
				return best;
			}

			/// <summary>Radius of the trunk round the vertical axis, 0° = front, + = the right hand; the widest of the neighbourhood.</summary>
			public float Torso(float degrees, float y)
			{
				float best = 0f;
				for (int i = -1; i <= 1; i++)
					for (int j = -1; j <= 1; j++)
						best = Mathf.Max(best, Ray(_torso, new Vector3(0f, y + j * 0.025f, 0f), Polar(degrees + i * 7f, 0f, 1f)));
				return Mathf.Clamp(best, 0.12f, 0.215f);
			}

			/// <summary>Height of the shoulder at x, z.</summary>
			public float Top(float x, float z, float half)
			{
				float best = 0f;
				for (int i = -1; i <= 1; i++)
					best = Mathf.Max(best, Ray(_torso, new Vector3(x + i * half, 1f, z), Vector3.up));
				return best + (best > 0f ? 1f : 0f);
			}

			/// <summary>Middle of the sleeve between two distances from the body.</summary>
			public Vector3 ArmCentre(float side, float x0, float x1)
			{
				var near = _arms.Where(p => p.x * side > x0 && p.x * side < x1).ToArray();
				return new Vector3(0f, (near.Min(p => p.y) + near.Max(p => p.y)) * 0.5f, (near.Min(p => p.z) + near.Max(p => p.z)) * 0.5f);
			}

			/// <summary>Radius of the thigh round a vertical axis; the widest of the neighbourhood.</summary>
			public float Thigh(Vector3 axis, float degrees, float y)
			{
				float best = 0f;
				for (int i = -1; i <= 1; i++)
					for (int j = -1; j <= 1; j++)
						best = Mathf.Max(best, Ray(_legs, new Vector3(axis.x, y + j * 0.03f, axis.z), Polar(degrees + i * 10f, 0f, 1f)));
				return Mathf.Clamp(best, 0.08f, 0.14f);
			}

			public float Arm(Vector3 centre, float side, float x)
			{
				float best = 0f;
				for (float a = -110f; a <= 110f; a += 20f)
					best = Mathf.Max(best, Ray(_arms, new Vector3(side * (x > 0.45f ? x : Mathf.Clamp(x, 0.27f, 0.36f)), centre.y, centre.z),
						new Vector3(0f, Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad))));
				return Mathf.Clamp(best, 0.045f, 0.115f);
			}

			public float HeadRadius(float azimuth, float polar)
			{
				float best = 0f;
				for (int i = -1; i <= 1; i++)
					for (int j = -1; j <= 1; j++)
						best = Mathf.Max(best, Ray(_head, HeadCentre, Direction(azimuth + i * 9f, polar + j * 9f)));
				// Not under a smooth egg: the opening of the hood would leave a dent in the helmet's face.
				Vector3 d = Direction(azimuth, polar), egg = new(d.x / 0.15f, d.y / 0.165f, d.z / 0.185f);
				return Mathf.Clamp(best, 1f / egg.magnitude, 0.24f);
			}
		}

		private static Vector3 Direction(float azimuth, float polar)
		{
			float a = azimuth * Mathf.Deg2Rad, p = polar * Mathf.Deg2Rad;
			return new Vector3(Mathf.Sin(p) * Mathf.Sin(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Cos(a));
		}

		// ------------------------------------------------------------------ flat-shaded mesh with palette UVs

		private sealed class Gear
		{
			private readonly List<Vector3> _verts = new();
			private readonly List<Vector2> _uvs = new();
			private readonly List<int> _tris = new();
			/// <summary>Per vertex: the point whose body weights it takes; one for all of a box or a tube.</summary>
			public readonly List<Vector3> Anchors = new();
			private Vector3? _anchor;
			public Vector3? Lens;

			/// <summary>Per vertex: the bone it hangs on, null = the trunk's weights at the anchor.</summary>
			public readonly List<string> Bones = new();
			/// <summary>What is added now hangs on this bone alone.</summary>
			public string Bone;

			/// <summary>What is added until the next call moves as one rigid thing with this point.</summary>
			public Gear Rigid(Vector3? anchor)
			{
				_anchor = anchor;
				return this;
			}

			// Corners in order round the face; it looks away from <paramref name="inside"/>.
			private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Slot slot)
			{
				Vector3 normal = Vector3.Cross(c - a, d - b);
				if (normal.sqrMagnitude < 1e-14f)
					return;
				if (Vector3.Dot(normal, (a + b + c + d) * 0.25f - inside) < 0f)
					(b, d) = (d, b);
				int i = _verts.Count;
				_verts.AddRange(new[] { a, b, c, d });
				foreach (var p in new[] { a, b, c, d })
				{
					Anchors.Add(_anchor ?? p);
					Bones.Add(Bone);
				}
				var uv = new Vector2(((int)slot + 0.5f) / Palette.Length, 0.5f);
				_uvs.AddRange(new[] { uv, uv, uv, uv });
				if ((b - a).sqrMagnitude > 1e-12f && (c - b).sqrMagnitude > 1e-12f)
					_tris.AddRange(new[] { i, i + 1, i + 2 });
				if ((d - c).sqrMagnitude > 1e-12f && (a - d).sqrMagnitude > 1e-12f)
					_tris.AddRange(new[] { i, i + 2, i + 3 });
			}

			// A plate over a grid of inner points: outer face, a light bevel along the border, the rim. No inner face.
			private void Plate(Vector3[,] inner, Func<Vector3, Vector3> outward, float thick, Slot slot, Slot edge)
			{
				int n = inner.GetLength(0) - 1, m = inner.GetLength(1) - 1;
				var outer = new Vector3[n + 1, m + 1];
				for (int i = 0; i <= n; i++)
					for (int j = 0; j <= m; j++)
						outer[i, j] = inner[i, j] + outward(inner[i, j]) * thick * (i == 0 || j == 0 || i == n || j == m ? 0.6f : 1f);
				Vector3 In(int i, int j) => inner[i, j] - outward(inner[i, j]) * 0.2f;
				for (int i = 0; i < n; i++)
					for (int j = 0; j < m; j++)
					{
						bool border = i == 0 || j == 0 || i == n - 1 || j == m - 1;
						Quad(outer[i, j], outer[i + 1, j], outer[i + 1, j + 1], outer[i, j + 1], In(i, j), border && n > 2 && m > 2 ? edge : slot);
					}
				Vector3 middle = inner[n / 2, m / 2];
				for (int i = 0; i < n; i++)
				{
					Quad(inner[i, 0], inner[i + 1, 0], outer[i + 1, 0], outer[i, 0], inner[i, Mathf.Min(1, m)], slot);
					Quad(inner[i, m], inner[i + 1, m], outer[i + 1, m], outer[i, m], inner[i, Mathf.Max(0, m - 1)], slot);
				}
				for (int j = 0; j < m; j++)
				{
					Quad(inner[0, j], inner[0, j + 1], outer[0, j + 1], outer[0, j], inner[Mathf.Min(1, n), j], slot);
					Quad(inner[n, j], inner[n, j + 1], outer[n, j + 1], outer[n, j], inner[Mathf.Max(0, n - 1), j], slot);
				}
			}

			// 0..1 with a narrow first and last cell: the bevel.
			private static float Cell(int i, int n, float margin) =>
				n <= 2 ? i / (float)n : i == 0 ? 0f : i == n ? 1f : Mathf.Lerp(margin, 1f - margin, (i - 1f) / (n - 2f));

			/// <summary>Part of a sleeve round the vertical axis.</summary>
			public void Shell(Func<float, float> y0, Func<float, float> y1, Func<float, float, float> radius, float thick, float a0, float a1, int n, int m, Slot slot, Vector3 axis = default)
			{
				var grid = new Vector3[n + 1, m + 1];
				for (int i = 0; i <= n; i++)
					for (int j = 0; j <= m; j++)
					{
						float a = Mathf.Lerp(a0, a1, Cell(i, n, 0.05f)), y = Mathf.Lerp(y0(a), y1(a), Cell(j, m, 0.05f));
						grid[i, j] = axis + Polar(a, y, radius(a, y));
					}
				Plate(grid, p => new Vector3(p.x - axis.x, 0f, p.z - axis.z).normalized, thick, slot, Slot.Edge);
			}

			/// <summary>Part of a sleeve round the arm (axis X), open below.</summary>
			public void Arc(Vector3 centre, float side, float x0, float x1, Func<float, float> radius, float thick, float half, int n, Slot slot)
			{
				const int m = 4;
				var grid = new Vector3[n + 1, m + 1];
				for (int i = 0; i <= n; i++)
					for (int j = 0; j <= m; j++)
					{
						float a = Mathf.Lerp(-half, half, Cell(i, n, 0.05f)) * Mathf.Deg2Rad, x = Mathf.Lerp(x0, x1, Cell(j, m, 0.12f));
						grid[i, j] = new Vector3(side * x, centre.y, centre.z) + new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)) * radius(x);
					}
				Plate(grid, p => new Vector3(0f, p.y - centre.y, p.z - centre.z).normalized, thick, slot, Slot.Edge);
			}

			/// <summary>A closed shell over the head, down to the polar angle <paramref name="cut"/>.</summary>
			public void Dome(Vector3 centre, Func<float, float, float> radius, Func<float, float> cut, int n, int m, Func<float, Slot> slot, float rim)
			{
				Vector3 P(int i, int j, float less = 0f)
				{
					float a = 360f * (i % n) / n, p = cut(a) * j / m;
					return centre + Direction(a, p) * (radius(j == 0 ? 0f : a, p) - less);
				}
				for (int i = 0; i < n; i++)
				{
					for (int j = 0; j < m; j++)
						Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), centre, slot(cut(0f) * (j + 0.5f) / m));
					Quad(P(i, m), P(i + 1, m), P(i + 1, m, rim), P(i, m, rim), centre, Slot.Edge);
				}
			}

			public void Ring(Vector3 centre, Func<float, float, float> radius, float p0, float p1, int n, Slot slot)
			{
				Vector3 P(int i, float p, float less = 0f) => centre + Direction(360f * (i % n) / n, p) * (radius(360f * (i % n) / n, p) - less);
				for (int i = 0; i < n; i++)
				{
					Quad(P(i, p0), P(i + 1, p0), P(i + 1, p1), P(i, p1), centre, slot);
					Quad(P(i, p0), P(i + 1, p0), P(i + 1, p0, 0.012f), P(i, p0, 0.012f), centre + Vector3.down * 0.3f, slot);
					Quad(P(i, p1), P(i + 1, p1), P(i + 1, p1, 0.012f), P(i, p1, 0.012f), centre + Vector3.up * 0.3f, slot);
				}
			}

			public void Tube(Vector3 from, Vector3 to, float r0, float r1, int n, Slot side, Slot cap)
			{
				var axis = Quaternion.FromToRotation(Vector3.up, to - from);
				Vector3 P(Vector3 at, float r, int i) => at + axis * new Vector3(Mathf.Cos(i * Mathf.PI * 2f / n), 0f, Mathf.Sin(i * Mathf.PI * 2f / n)) * r;
				Vector3 middle = (from + to) * 0.5f;
				for (int i = 0; i < n; i++)
				{
					Quad(P(from, r0, i), P(from, r0, i + 1), P(to, r1, i + 1), P(to, r1, i), middle, side);
					Quad(from, P(from, r0, i), P(from, r0, i + 1), from, middle, cap);
					Quad(to, P(to, r1, i), P(to, r1, i + 1), to, middle, cap);
				}
			}

			public void Box(Vector3 centre, Vector3 size, Quaternion rotation, Slot slot)
			{
				bool own = _anchor == null;
				if (own)
					_anchor = centre;
				Vector3 C(int x, int y, int z) => centre + rotation * Vector3.Scale(size * 0.5f, new Vector3(x, y, z));
				Quad(C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1), centre, slot);
				Quad(C(-1, -1, -1), C(1, -1, -1), C(1, 1, -1), C(-1, 1, -1), centre, slot);
				Quad(C(-1, 1, -1), C(1, 1, -1), C(1, 1, 1), C(-1, 1, 1), centre, slot);
				Quad(C(-1, -1, -1), C(1, -1, -1), C(1, -1, 1), C(-1, -1, 1), centre, slot);
				Quad(C(1, -1, -1), C(1, 1, -1), C(1, 1, 1), C(1, -1, 1), centre, slot);
				Quad(C(-1, -1, -1), C(-1, 1, -1), C(-1, 1, 1), C(-1, -1, 1), centre, slot);
				if (own)
					_anchor = null;
			}

			/// <summary>A flat band along a path in the YZ plane.</summary>
			public void Band(List<Vector3> path, float half, float thick, Slot slot)
			{
				var across = Vector3.right * half;
				Vector3 Normal(int i)
				{
					Vector3 along = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
					return Vector3.Cross(along, Vector3.right).normalized * (Vector3.Cross(along, Vector3.right).y < -1e-4f ? -1f : 1f);
				}
				for (int i = 0; i + 1 < path.Count; i++)
				{
					Vector3 a = path[i], b = path[i + 1], ua = a + Normal(i) * thick, ub = b + Normal(i + 1) * thick, middle = (a + b) * 0.5f;
					Quad(ua - across, ua + across, ub + across, ub - across, middle, slot);
					Quad(a + across, b + across, ub + across, ua + across, middle, slot);
					Quad(a - across, b - across, ub - across, ua - across, middle, slot);
				}
			}

			public Mesh ToMesh(string name)
			{
				var mesh = new Mesh { name = name };
				mesh.SetVertices(_verts);
				mesh.SetUVs(0, _uvs);
				mesh.SetTriangles(_tris, 0);
				mesh.RecalculateNormals();
				mesh.RecalculateBounds();
				Debug.Log($"[LiquidatorGear] {name}: {_tris.Count / 3} triangles");
				return mesh;
			}
		}

		// ------------------------------------------------------------------ assets

		private static Transform Find(Transform root, string bone) =>
			root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == bone || t.name.EndsWith(":" + bone, StringComparison.Ordinal));

		// In place: the guid stays.
		private static Mesh Save(Mesh mesh)
		{
			string path = $"{Folder}/{mesh.name}.asset";
			var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
			if (old == null)
			{
				AssetDatabase.CreateAsset(mesh, path);
				return mesh;
			}
			// Not CopySerialized: it leaves the old vertices on the GPU.
			old.Clear();
			old.vertices = mesh.vertices;
			old.normals = mesh.normals;
			old.uv = mesh.uv;
			old.triangles = mesh.triangles;
			old.boneWeights = mesh.boneWeights;
			old.bindposes = mesh.bindposes;
			old.RecalculateBounds();
			old.UploadMeshData(false);
			Object.DestroyImmediate(mesh);
			EditorUtility.SetDirty(old);
			return old;
		}

		internal static Material Material()
		{
			const string path = Folder + "/Liquidator_Gear.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat == null)
			{
				mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(mat, path);
			}
			mat.SetTexture("_BaseMap", Swatches("Liquidator_Gear", p => p.color));
			mat.SetTexture("_EmissionMap", Swatches("Liquidator_Gear_Emission", p => p.glow));
			mat.SetColor("_BaseColor", Color.white);
			mat.SetColor("_EmissionColor", new Color(1.6f, 1.6f, 1.6f, 1f));
			mat.EnableKeyword("_EMISSION");
			mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
			mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off); // the plates have no inner side
			mat.doubleSidedGI = false;
			mat.SetFloat("_Smoothness", 0.35f);
			mat.SetFloat("_Metallic", 0f);
			EditorUtility.SetDirty(mat);
			return mat;
		}

		private static Texture2D Swatches(string name, Func<(Color color, Color glow), Color> pick)
		{
			string path = $"{Folder}/{name}.png";
			const int cell = 4;
			var t = new Texture2D(Palette.Length * cell, cell, TextureFormat.RGBA32, false);
			for (int x = 0; x < t.width; x++)
				for (int y = 0; y < cell; y++)
					t.SetPixel(x, y, pick(Palette[x / cell]));
			byte[] png = t.EncodeToPNG();
			Object.DestroyImmediate(t);
			if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(png))
			{
				File.WriteAllBytes(path, png);
				AssetDatabase.ImportAsset(path);
			}
			var importer = (TextureImporter)AssetImporter.GetAtPath(path);
			if (importer.filterMode != FilterMode.Point || importer.mipmapEnabled)
			{
				importer.filterMode = FilterMode.Point;
				importer.mipmapEnabled = false;
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.wrapMode = TextureWrapMode.Clamp;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		// ------------------------------------------------------------------ preview

		/// <summary>The dressed prefabs: a row per role and clip, from the front, the side, the back and the game camera's angle.</summary>
		internal static void Sheet(string[] prefabs, AnimationClip[] clips, string path)
		{
			const int w = 420, h = 480, layer = 31;
			var views = new[] { Quaternion.Euler(8f, 180f, 0f), Quaternion.Euler(8f, 90f, 0f), Quaternion.Euler(8f, 0f, 0f), Quaternion.Euler(60f, 160f, 0f) };
			var sheet = new Texture2D(w * views.Length * clips.Length, h * prefabs.Length, TextureFormat.RGB24, false);
			var rt = new RenderTexture(w, h, 24);
			var cam = new GameObject("Cam").AddComponent<Camera>();
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.4f, 0.42f, 0.45f);
			cam.orthographic = true;
			cam.orthographicSize = 1.12f;
			cam.targetTexture = rt;
			cam.cullingMask = 1 << layer;
			var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
			data.renderPostProcessing = true; // without it there is no intermediate texture and the decal pass throws
			data.volumeLayerMask = 0;
			var sun = new GameObject("Sun").AddComponent<Light>();
			sun.type = LightType.Directional;
			sun.cullingMask = 1 << layer;
			sun.transform.rotation = Quaternion.Euler(45f, 215f, 0f);
			for (int row = 0; row < prefabs.Length; row++)
				for (int c = 0; c < clips.Length; c++)
				{
					var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[row]));
					go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
					var body = go.GetComponentInChildren<Animator>().gameObject;
					clips[c].SampleAnimation(body, clips[c].length * 0.4f);
					var copies = new GameObject("Copies");
					void Copy(Mesh mesh, Renderer from)
					{
						var copy = new GameObject(from.name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
						copy.GetComponent<MeshFilter>().sharedMesh = mesh;
						copy.GetComponent<MeshRenderer>().sharedMaterials = from.sharedMaterials;
						copy.transform.SetPositionAndRotation(from.transform.position, from.transform.rotation);
						copy.transform.localScale = from.transform.lossyScale;
						copy.transform.SetParent(copies.transform, true);
					}
					foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
					{
						var baked = new Mesh();
						skin.BakeMesh(baked, true);
						Copy(baked, skin);
					}
					foreach (var filter in body.GetComponentsInChildren<MeshFilter>())
						if (filter.name.StartsWith("Gear_", StringComparison.Ordinal))
							Copy(filter.sharedMesh, filter.GetComponent<MeshRenderer>());
					Vector3 hips = Find(body.transform, "Hips").position;
					go.SetActive(false);
					for (int i = 0; i < views.Length; i++)
					{
						cam.transform.SetPositionAndRotation(new Vector3(hips.x, 1f, hips.z) - views[i] * Vector3.forward * 6f, views[i]);
						cam.Render();
						RenderTexture.active = rt;
						sheet.ReadPixels(new Rect(0, 0, w, h), (c * views.Length + i) * w, (prefabs.Length - 1 - row) * h);
						RenderTexture.active = null;
					}
					Object.DestroyImmediate(copies);
					Object.DestroyImmediate(go);
				}
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllBytes(path, sheet.EncodeToPNG());
			cam.targetTexture = null;
			Object.DestroyImmediate(cam.gameObject);
			Object.DestroyImmediate(sun.gameObject);
			Object.DestroyImmediate(rt);
			Object.DestroyImmediate(sheet);
			Debug.Log($"[LiquidatorGear] {path}");
		}
	}
}
