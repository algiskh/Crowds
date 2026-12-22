using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	public static partial class NightShiftCutsceneBuilder
	{
		// All lamps of the lot are dark by then (T-010).
		private const float LampsOutBy = 97.4f;

		private sealed class Pole
		{
			public readonly List<Bounds> Heads = new();
			public Light Light;
			public Vector3 At => Heads.Aggregate(Vector3.zero, (sum, h) => sum + h.center) / Heads.Count;
		}

		/// <summary>
		/// At dawn the lamps of the lot go out by themselves, one by one at uneven moments, each with the click of its relay; the one
		/// best seen in the first dawn shot flickers first and throws sparks. The lamp heads of the level are baked into its merged
		/// meshes: they are found by their material, dimmed there and covered by a glowing copy per head that CutsceneLamps drives.
		/// Sounds only between the lines.
		/// </summary>
		private static CutsceneLamps DawnLamps(Transform outside, (Vector3 at, Vector3 look, float fov) dawn, (Vector3 at, Vector3 look, float fov) tiptoe)
		{
			var off = Lit("Diner_LampOff", new Color(0.2f, 0.2f, 0.19f), 0.5f);
			Material glow = null;
			var heads = new List<Bounds>();
			foreach (var r in outside.GetComponentsInChildren<MeshRenderer>(true))
			{
				var materials = r.sharedMaterials;
				int slot = Array.FindIndex(materials, m => m != null && m.name == "Diner_LampGlow");
				var mesh = r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
				if (slot < 0 || mesh == null || slot >= mesh.subMeshCount)
					continue;
				glow = materials[slot];
				var vertices = mesh.vertices;
				foreach (int index in mesh.GetTriangles(slot).Distinct())
				{
					var p = r.transform.TransformPoint(vertices[index]);
					int head = heads.FindIndex(h => Flat(h.center - p) < 0.6f && Mathf.Abs(h.center.y - p.y) < 0.3f);
					if (head < 0)
						heads.Add(new Bounds(p, Vector3.zero));
					else
					{
						var b = heads[head];
						b.Encapsulate(p);
						heads[head] = b;
					}
				}
				materials[slot] = off;
				r.sharedMaterials = materials;
				PrefabUtility.RecordPrefabInstancePropertyModifications(r);
			}
			if (glow == null)
			{
				Debug.LogError($"{Log} No lamp heads (Diner_LampGlow) in the level: no lamps go out at dawn.");
				return null;
			}

			var poles = new List<Pole>();
			foreach (var h in heads)
			{
				var pole = poles.FirstOrDefault(p => Flat(p.At - h.center) < 3.2f);
				if (pole == null)
					poles.Add(pole = new Pole());
				pole.Heads.Add(h);
			}
			foreach (var light in outside.GetComponentsInChildren<Light>(true).Where(l => l.name == "LampLight"))
			{
				var pole = poles.OrderBy(p => Flat(p.At - light.transform.position)).First();
				if (Flat(pole.At - light.transform.position) < 2f)
					pole.Light = light;
			}

			// Moments: the picture is back after the black; sounds go into the gaps between the lines.
			float visible = T.Dawn + Black + 0.3f;
			var gaps = new List<Vector2>();
			float from = visible;
			foreach (var line in Lines.Where(l => l.To > visible && l.From < LampsOutBy).OrderBy(l => l.From))
			{
				if (line.From - 0.08f > from + 0.1f)
					gaps.Add(new Vector2(from, line.From - 0.08f));
				from = Mathf.Max(from, line.To + 0.05f);
			}
			if (LampsOutBy > from + 0.1f)
				gaps.Add(new Vector2(from, LampsOutBy));
			if (gaps.Count < 2)
			{
				Debug.LogError($"{Log} No room between the lines for the lamps at dawn ({gaps.Count} gaps).");
				return null;
			}

			float Seen((Vector3 at, Vector3 look, float fov) cam, Vector3 p)
			{
				Vector3 f = (cam.look - cam.at).normalized, d = p - cam.at;
				float z = Vector3.Dot(d, f);
				if (z < 1f)
					return 0f;
				Vector3 right = Vector3.Cross(Vector3.up, f).normalized, up = Vector3.Cross(f, right);
				float tan = Mathf.Tan(cam.fov * 0.5f * Mathf.Deg2Rad), x = Vector3.Dot(d, right) / z / (tan * 16f / 9f), y = Vector3.Dot(d, up) / z / tan;
				return Mathf.Abs(x) < 0.9f && Mathf.Abs(y) < 0.9f ? 1f / z : 0f;
			}
			var offAt = new Dictionary<Pole, float>();
			var byDawn = poles.OrderByDescending(p => Seen(dawn, p.At)).ToList();
			var flicker = byDawn[0];
			// It flickers from the first frame of the dawn, sparks once in the first gap, dies with a shower of them in the next.
			float flickerFrom = T.Dawn + Black - 0.2f, dies = gaps[1].x + 0.03f, firstSparks = gaps[0].x + 0.3f;
			offAt[flicker] = dies;
			if (byDawn.Count > 1 && Seen(dawn, byDawn[1].At) > 0f)
				offAt[byDawn[1]] = gaps.Last(g => g.x < T.Tiptoe).x + 0.12f;
			var tiptoePole = poles.Where(p => !offAt.ContainsKey(p)).OrderByDescending(p => Seen(tiptoe, p.At)).FirstOrDefault();
			var lastGap = gaps[^1];
			if (tiptoePole != null && Seen(tiptoe, tiptoePole.At) > 0f && T.Tiptoe + 0.3f < lastGap.y - 0.05f)
				offAt[tiptoePole] = Mathf.Max(T.Tiptoe + 0.3f, lastGap.x + 0.05f);

			// The rest: uneven steps through the gaps, never close to a lamp already put down; a few may share a relay.
			var slots = new List<float>();
			int n = 0;
			foreach (var g in gaps)
				for (float t = g.x + 0.06f + 0.2f * Noise(n++); t < g.y - 0.04f; t += 0.17f + 0.38f * Noise(n++))
					if (offAt.Values.All(v => Mathf.Abs(v - t) > 0.12f))
						slots.Add(t);
			// Those in a dawn shot take the slots between the lines; the others, out of the frame, go out at uneven moments all
			// through the shot, their relays too far to be heard over a line.
			var rest = poles.Where(p => !offAt.ContainsKey(p)).OrderByDescending(p => Mathf.Max(Seen(dawn, p.At), Seen(tiptoe, p.At))).ToList();
			var unseen = rest.Where(p => Seen(dawn, p.At) <= 0f && Seen(tiptoe, p.At) <= 0f).ToList();
			int next = 0;
			foreach (var pole in rest.Except(unseen))
				if (next < slots.Count)
					offAt[pole] = slots[next++ * 2 % slots.Count];
				else
					unseen.Add(pole);
			unseen = unseen.OrderBy(p => Noise(Mathf.RoundToInt(p.At.x * 7f + p.At.z * 13f))).ToList();
			for (int i = 0; i < unseen.Count; i++)
				offAt[unseen[i]] = Mathf.Lerp(visible, LampsOutBy - 0.05f, (i + 0.5f + (Noise(i + 50) - 0.5f) * 0.8f) / unseen.Count);

			var root = new GameObject("DawnLamps").transform;
			root.SetParent(outside, false);
			var lamps = new List<CutsceneLamps.Lamp>();
			foreach (var pole in poles)
			{
				var glows = new List<Renderer>();
				foreach (var h in pole.Heads)
				{
					var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
					UnityEngine.Object.DestroyImmediate(cube.GetComponent<Collider>());
					cube.name = "LampGlow";
					cube.transform.SetParent(root, false);
					cube.transform.position = h.center;
					cube.transform.localScale = h.size + new Vector3(0.012f, 0.006f, 0.012f);
					var r = cube.GetComponent<MeshRenderer>();
					r.sharedMaterial = glow;
					r.shadowCastingMode = ShadowCastingMode.Off;
					glows.Add(r);
				}
				lamps.Add(new CutsceneLamps.Lamp
				{
					Light = pole.Light, Intensity = pole.Light != null ? pole.Light.intensity : 0f, Glows = glows.ToArray(),
					Off = offAt[pole], FlickerFrom = pole == flicker ? flickerFrom : 0f,
				});
			}

			var sparks = new GameObject("Lamp sparks", typeof(MeshFilter), typeof(MeshRenderer));
			sparks.transform.SetParent(outside, false);
			var material = Own("Diner_Sparks", "Universal Render Pipeline/Particles/Unlit");
			material.SetTexture("_BaseMap", null);
			material.SetColor("_BaseColor", Color.white);
			material.SetFloat("_Surface", 1f);
			material.SetFloat("_Blend", 2f); // additive
			BaseShaderGUI.SetupMaterialBlendMode(material);
			EditorUtility.SetDirty(material);
			var sparksRenderer = sparks.GetComponent<MeshRenderer>();
			sparksRenderer.sharedMaterial = material;
			sparksRenderer.shadowCastingMode = ShadowCastingMode.Off;
			var near = flicker.Heads.OrderBy(h => Vector3.Distance(h.center, dawn.at)).First();
			var component = sparks.AddComponent<CutsceneLamps>();
			component.Set(lamps.ToArray(), new[]
			{
				new CutsceneLamps.Burst { Time = firstSparks, Count = 16, Power = 0.7f },
				new CutsceneLamps.Burst { Time = dies - 0.04f, Count = 44, Power = 1.1f },
			}, near.center - new Vector3(0f, near.extents.y + 0.01f, 0f), FloorY + 0.03f);

			Sound(Sounds + "lamp_sparks.wav", firstSparks, 0.4f);
			Sound(Sounds + "lamp_sparks.wav", dies - 0.04f, 0.6f);
			var ray = RayOut;
			foreach (var group in offAt.GroupBy(p => p.Value).Where(g => gaps.Any(gap => g.Key >= gap.x && g.Key + 0.3f <= gap.y + 0.25f)))
			{
				float closest = group.Min(p => Flat(p.Key.At - ray));
				Sound(Sounds + "lamp_relay.wav", group.Key, Mathf.Clamp(7f / closest, 0.12f, 0.6f));
			}
			Debug.Log($"{Log} Dawn lamps: {poles.Count} poles ({poles.Count(p => p.Light != null)} with light), flickers at {flicker.At}, sparks at {firstSparks:0.00}, dies at {dies:0.00}; " +
			          $"gaps {string.Join(" ", gaps.Select(g => $"{g.x:0.00}-{g.y:0.00}"))}; off {string.Join(" ", offAt.Values.OrderBy(v => v).Select(v => v.ToString("0.00")))}.");
			return component;
		}

		private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
		private static float Noise(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f + 4.1f) * 43758.547f, 1f);
	}
}
