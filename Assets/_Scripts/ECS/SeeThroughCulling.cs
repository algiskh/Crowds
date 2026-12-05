using System.Collections.Generic;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Performance side of the see-through hole (Docs/SeeThroughFeature.md): the cut makes "Crowds/Lit See-Through"
	/// a discarding shader, and a discarding shader stops tile GPUs (Mali, PowerVR) from rejecting hidden pixels
	/// early — on the Moto G31 that cost ~22 ms of a 61 ms Night frame (Docs/MobilePerf.md). So every frame each
	/// renderer that uses the shader gets either its normal materials or cut-free copies (local keyword
	/// <c>_CROWDS_NO_CUT</c>: same shader, no cut, no discard), depending on whether the cut can reach it now.
	/// The test is conservative and mirrors CrowdsSeeThroughClip: the renderer's bounds top must reach above the
	/// player's feet + offset and the occluder threshold, its nearest point must be in front of the player by the
	/// depth margin, and its screen rectangle must touch the hole. Where it can't, the cut would discard nothing,
	/// so the picture is identical. Floors, low props and everything away from the player run cut-free.
	/// Called by <see cref="SeeThroughSystem"/> after it sets the shader globals.
	/// </summary>
	public sealed class SeeThroughCulling
	{
		public const string NoCutKeyword = "_CROWDS_NO_CUT";
		private const float RescanSeconds = 5f;

		/// <summary>Bench / diagnostics (DevPerfOverrides <c>cut=</c>): null = normal, true = every renderer
		/// cut-free (no hole at all), false = never cut-free (the old behaviour, for A/B).</summary>
		public static bool? Force;

		private struct Entry
		{
			public Renderer Renderer;
			public bool NoCut;
		}

		// Original ↔ cut-free copy, shared by every renderer and level (materials are assets).
		private static readonly Dictionary<Material, Material> NoCutOf = new();
		private static readonly Dictionary<Material, Material> OriginalOf = new();

		private readonly List<Entry> _entries = new(512);
		private readonly HashSet<Renderer> _known = new();
		private readonly List<Material> _materials = new(8);
		private readonly Vector3[] _corners = new Vector3[8];
		private Shader _shader;
		private float _nextScan;

		/// <param name="strength">The hole's current strength (0 = no hole anywhere).</param>
		/// <param name="center">Player focus in viewport space (x, y) and its eye depth (z).</param>
		/// <param name="cutTopY">The lowest bounds top the cut can touch (world Y).</param>
		public void Update(Camera cam, float strength, Vector3 center, float radius, float depthMargin, float cutTopY)
		{
			if (Time.unscaledTime >= _nextScan)
				Scan();

			var view = cam.worldToCameraMatrix;
			var viewProj = cam.projectionMatrix * view;
			float aspect = cam.aspect;
			float reach = radius * 1.05f + 0.01f;
			float maxDepth = center.z - depthMargin + 0.05f;
			bool anyHole = strength > 0f && Force != true;

			for (int i = _entries.Count - 1; i >= 0; i--)
			{
				var entry = _entries[i];
				var renderer = entry.Renderer;
				if (renderer == null)
				{
					_known.Remove(renderer);
					_entries.RemoveAt(i);
					continue;
				}
				if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
					continue;

				bool noCut = Force == false ? false : !anyHole || !CanBeCut(renderer.bounds, view, viewProj, aspect, center, reach, maxDepth, cutTopY);
				if (noCut == entry.NoCut)
					continue;
				Swap(renderer, noCut);
				entry.NoCut = noCut;
				_entries[i] = entry;
			}
		}

		/// <summary>Back to the normal materials (scene end).</summary>
		public void Release()
		{
			foreach (var entry in _entries)
				if (entry.Renderer != null && entry.NoCut)
					Swap(entry.Renderer, false);
			_entries.Clear();
			_known.Clear();
			_nextScan = 0f;
		}

		private bool CanBeCut(Bounds b, Matrix4x4 view, Matrix4x4 viewProj, float aspect, Vector3 center, float reach,
			float maxDepth, float cutTopY)
		{
			if (b.max.y < cutTopY)
				return false;

			Vector3 min = b.min, max = b.max;
			_corners[0] = new Vector3(min.x, min.y, min.z);
			_corners[1] = new Vector3(max.x, min.y, min.z);
			_corners[2] = new Vector3(min.x, max.y, min.z);
			_corners[3] = new Vector3(max.x, max.y, min.z);
			_corners[4] = new Vector3(min.x, min.y, max.z);
			_corners[5] = new Vector3(max.x, min.y, max.z);
			_corners[6] = new Vector3(min.x, max.y, max.z);
			_corners[7] = new Vector3(max.x, max.y, max.z);

			float minDepth = float.MaxValue;
			float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
			for (int c = 0; c < 8; c++)
			{
				var p = _corners[c];
				float depth = -(view.m20 * p.x + view.m21 * p.y + view.m22 * p.z + view.m23);
				if (depth < minDepth)
					minDepth = depth;
				var clip = viewProj * new Vector4(p.x, p.y, p.z, 1f);
				if (clip.w <= 0.01f)
					return true; // a corner behind the camera: no screen rectangle — be safe, keep the cut
				float u = (clip.x / clip.w * 0.5f + 0.5f) * aspect;
				float v = clip.y / clip.w * 0.5f + 0.5f;
				if (u < x0) x0 = u;
				if (u > x1) x1 = u;
				if (v < y0) y0 = v;
				if (v > y1) y1 = v;
			}
			if (minDepth > maxDepth)
				return false; // entirely behind the player (plus margin)

			// Distance from the hole centre to the bounds' screen rectangle, in screen-height units (as the shader).
			float cx = center.x * aspect, cy = center.y;
			float dx = Mathf.Max(0f, Mathf.Max(x0 - cx, cx - x1));
			float dy = Mathf.Max(0f, Mathf.Max(y0 - cy, cy - y1));
			return dx * dx + dy * dy < reach * reach;
		}

		private void Swap(Renderer renderer, bool noCut)
		{
			// Map the renderer's current materials (other code may have swapped some since), not a cached array.
			renderer.GetSharedMaterials(_materials);
			bool changed = false;
			for (int m = 0; m < _materials.Count; m++)
			{
				var material = _materials[m];
				if (material == null)
					continue;
				if (noCut && NoCutOf.TryGetValue(material, out var copy))
				{
					_materials[m] = copy;
					changed = true;
				}
				else if (!noCut && OriginalOf.TryGetValue(material, out var original))
				{
					_materials[m] = original;
					changed = true;
				}
			}
			if (changed)
				renderer.SetSharedMaterials(_materials);
		}

		// Finds renderers with the see-through shader (inactive too: Sliding sectors switch on later) and makes the
		// cut-free copies of their materials. Repeated every few seconds for runtime spawns (breakables).
		private void Scan()
		{
			_nextScan = Time.unscaledTime + RescanSeconds;
			if (_shader == null)
				_shader = Shader.Find(SeeThroughShader.ShaderName);
			if (_shader == null)
				return;

			foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
			{
				if (_known.Contains(renderer))
					continue;
				renderer.GetSharedMaterials(_materials);
				bool uses = false;
				foreach (var material in _materials)
				{
					if (material == null || material.shader != _shader || OriginalOf.ContainsKey(material))
						continue;
					uses = true;
					if (!NoCutOf.ContainsKey(material))
					{
						var copy = new Material(material) { name = material.name + " (no cut)", hideFlags = HideFlags.DontSave };
						copy.EnableKeyword(NoCutKeyword);
						NoCutOf.Add(material, copy);
						OriginalOf.Add(copy, material);
					}
				}
				if (!uses)
					continue;
				_known.Add(renderer);
				_entries.Add(new Entry { Renderer = renderer, NoCut = false });
			}
		}
	}
}
