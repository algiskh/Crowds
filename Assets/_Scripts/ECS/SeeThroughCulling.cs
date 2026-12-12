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
	/// Renderers the hole does reach are split (<see cref="Split"/>): a mask disc marks the hole's circle in the stencil,
	/// outside it the renderer draws with a non-discarding copy, inside it the cutting one is drawn on top through
	/// Graphics.RenderMesh. A building over the whole screen used to make the GPU shade everything under it too: 25 of the
	/// 48 ms on Main Street.
	/// Called by <see cref="SeeThroughSystem"/> after it sets the shader globals.
	/// </summary>
	public sealed class SeeThroughCulling
	{
		public const string NoCutKeyword = "_CROWDS_NO_CUT";
		private const string NoCutForwardKeyword = "_CROWDS_NO_CUT_FORWARD";
		private const float RescanSeconds = 5f;
		// Asking a renderer for its state and bounds is a native call; for the many hundreds on a level that was 2 ms a frame
		// on the Moto G31. They hardly ever move, so away from the hole each is asked once in this many frames.
		private const int RefreshFrames = 16;
		private static readonly int HoleCompId = Shader.PropertyToID("_CrowdsHoleComp");

		/// <summary>Bench / diagnostics (DevPerfOverrides <c>cut=</c>): null = normal, true = every renderer
		/// cut-free (no hole at all), false = never cut-free (the old behaviour, for A/B).</summary>
		public static bool? Force;

		/// <summary>False = the cutting material on the whole renderer (bench key <c>split=0</c>).</summary>
		public static bool Split = true;

		private enum Mode { Cut, NoCut, Split }

		private struct Entry
		{
			public Renderer Renderer;
			public MeshFilter Filter;
			public Mode Mode;
			public Bounds Bounds; // as of the last refresh
			public bool Shown;    // enabled and active, as of the last refresh
			public bool Fresh;    // refreshed at least once
			public Material[] Inside; // Split: the cutting material of each submesh
		}

		// Original ↔ copies, shared by every renderer and level (materials are assets).
		private static readonly Dictionary<Material, Material> NoCutOf = new();
		private static readonly Dictionary<Material, Material> OutsideOf = new();
		private static readonly Dictionary<Material, Material> InsideOf = new();
		private static readonly Dictionary<Material, Material> OriginalOf = new();
		private static Material s_mask;
		private static Mesh s_disc;

		private readonly List<Entry> _entries = new(512);
		private readonly HashSet<Renderer> _known = new();
		private readonly List<Material> _materials = new(8);
		private readonly Vector3[] _corners = new Vector3[8];
		private Shader _shader;
		private float _nextScan;
		private int _refresh;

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
			bool split = Split && Force == null && EnsureMask();
			bool maskNeeded = false;

			_refresh = (_refresh + 1) % RefreshFrames;

			for (int i = _entries.Count - 1; i >= 0; i--)
			{
				var entry = _entries[i];
				// At the hole every frame, elsewhere in turns.
				bool refresh = !entry.Fresh || entry.Mode != Mode.NoCut || i % RefreshFrames == _refresh;
				if (!refresh && (!entry.Shown || !anyHole && Force != false ||
				                 Force != false && !CanBeCut(entry.Bounds, view, viewProj, aspect, center, reach, maxDepth, cutTopY)))
					continue;

				var renderer = entry.Renderer;
				if (renderer == null)
				{
					_known.Remove(renderer);
					_entries.RemoveAt(i);
					continue;
				}
				entry.Fresh = true;
				entry.Shown = renderer.enabled && renderer.gameObject.activeInHierarchy;
				if (entry.Shown)
					entry.Bounds = renderer.bounds;
				_entries[i] = entry;
				if (!entry.Shown)
					continue;

				bool noCut = Force == false ? false : !anyHole || !CanBeCut(entry.Bounds, view, viewProj, aspect, center, reach, maxDepth, cutTopY);
				var mode = noCut ? Mode.NoCut : split && entry.Filter != null && !renderer.HasPropertyBlock() ? Mode.Split : Mode.Cut;
				if (mode != entry.Mode)
				{
					entry.Inside = Swap(renderer, mode);
					entry.Mode = mode;
					_entries[i] = entry;
				}
				if (mode == Mode.Split)
				{
					DrawInside(entry, cam);
					maskNeeded = true;
				}
			}
			if (maskNeeded)
				DrawMask(cam, center, reach);
		}

		// The part of an occluder inside the circle, with the cut. Same bounds: the shader tells tall occluders by them.
		private static void DrawInside(in Entry entry, Camera cam)
		{
			var mesh = entry.Filter.sharedMesh;
			if (mesh == null || entry.Inside == null)
				return;
			var renderer = entry.Renderer;
			var matrix = renderer.localToWorldMatrix;
			int count = Mathf.Min(mesh.subMeshCount, entry.Inside.Length);
			for (int s = 0; s < count; s++)
			{
				if (entry.Inside[s] == null)
					continue;
				var rp = new RenderParams(entry.Inside[s])
				{
					camera = cam,
					layer = renderer.gameObject.layer,
					renderingLayerMask = renderer.renderingLayerMask,
					worldBounds = renderer.bounds,
					shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
					receiveShadows = renderer.receiveShadows,
					lightProbeUsage = renderer.lightProbeUsage,
					reflectionProbeUsage = renderer.reflectionProbeUsage,
				};
				Graphics.RenderMesh(rp, mesh, s, matrix);
			}
		}

		// The hole's circle (radius in shares of the screen height) as a disc in front of the camera.
		private static void DrawMask(Camera cam, Vector3 center, float radius)
		{
			float depth = cam.nearClipPlane * 2f + 0.1f;
			float halfHeight = cam.orthographic ? cam.orthographicSize : depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
			var position = cam.ViewportToWorldPoint(new Vector3(center.x, center.y, depth));
			float size = radius * 2f * halfHeight;
			var rp = new RenderParams(s_mask)
			{
				camera = cam,
				worldBounds = new Bounds(position, Vector3.one * (size * 2f + 0.1f)),
				shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
				receiveShadows = false,
			};
			Graphics.RenderMesh(rp, s_disc, 0, Matrix4x4.TRS(position, cam.transform.rotation, new Vector3(size, size, 1f)));
		}

		private static bool EnsureMask()
		{
			if (s_mask != null && s_disc != null)
				return true;
			var shader = Resources.Load<Shader>("SeeThroughMask");
			if (shader == null)
				return false;
			s_mask = new Material(shader) { name = "SeeThroughMask", hideFlags = HideFlags.HideAndDontSave };
			const int segments = 40;
			float outer = 1f / Mathf.Cos(Mathf.PI / segments); // around the circle, not inside it
			var vertices = new Vector3[segments];
			var triangles = new int[(segments - 2) * 3];
			for (int i = 0; i < segments; i++)
			{
				float a = i * Mathf.PI * 2f / segments;
				vertices[i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * outer;
				if (i < 2)
					continue;
				int t = (i - 2) * 3;
				triangles[t] = 0;
				triangles[t + 1] = i - 1;
				triangles[t + 2] = i;
			}
			s_disc = new Mesh { name = "SeeThroughMask", hideFlags = HideFlags.HideAndDontSave, vertices = vertices, triangles = triangles };
			s_disc.UploadMeshData(true);
			return true;
		}

		/// <summary>Back to the normal materials (scene end).</summary>
		public void Release()
		{
			foreach (var entry in _entries)
				if (entry.Renderer != null && entry.Mode != Mode.Cut)
					Swap(entry.Renderer, Mode.Cut);
			_entries.Clear();
			_known.Clear();
			_nextScan = 0f;
		}

		private bool CanBeCut(Bounds b, Matrix4x4 view, Matrix4x4 viewProj, float aspect, Vector3 center, float reach,
			float maxDepth, float cutTopY)
		{
			if (b.max.y < cutTopY)
				return false;

			// Nearest point along the view first: most of the level is behind the player.
			Vector3 c0 = b.center, e = b.extents;
			float nearest = -(view.m20 * c0.x + view.m21 * c0.y + view.m22 * c0.z + view.m23)
			                - Mathf.Abs(view.m20) * e.x - Mathf.Abs(view.m21) * e.y - Mathf.Abs(view.m22) * e.z;
			if (nearest > maxDepth)
				return false; // entirely behind the player (plus margin)

			Vector3 min = b.min, max = b.max;
			_corners[0] = new Vector3(min.x, min.y, min.z);
			_corners[1] = new Vector3(max.x, min.y, min.z);
			_corners[2] = new Vector3(min.x, max.y, min.z);
			_corners[3] = new Vector3(max.x, max.y, min.z);
			_corners[4] = new Vector3(min.x, min.y, max.z);
			_corners[5] = new Vector3(max.x, min.y, max.z);
			_corners[6] = new Vector3(min.x, max.y, max.z);
			_corners[7] = new Vector3(max.x, max.y, max.z);

			float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
			for (int c = 0; c < 8; c++)
			{
				var p = _corners[c];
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

			// Distance from the hole centre to the bounds' screen rectangle, in screen-height units (as the shader).
			float cx = center.x * aspect, cy = center.y;
			float dx = Mathf.Max(0f, Mathf.Max(x0 - cx, cx - x1));
			float dy = Mathf.Max(0f, Mathf.Max(y0 - cy, cy - y1));
			return dx * dx + dy * dy < reach * reach;
		}

		/// <returns>Split: the cutting materials for the inside of the circle, one per submesh.</returns>
		private Material[] Swap(Renderer renderer, Mode mode)
		{
			// Map the renderer's current materials (other code may have swapped some since), not a cached array.
			renderer.GetSharedMaterials(_materials);
			bool changed = false;
			var inside = mode == Mode.Split ? new Material[_materials.Count] : null;
			for (int m = 0; m < _materials.Count; m++)
			{
				var material = _materials[m];
				if (material == null)
					continue;
				var original = OriginalOf.TryGetValue(material, out var source) ? source : material;
				if (!NoCutOf.TryGetValue(original, out var noCut))
					continue; // another shader
				_materials[m] = mode switch
				{
					Mode.NoCut => noCut,
					Mode.Split => OutsideOf[original],
					_ => original,
				};
				if (inside != null)
					inside[m] = InsideOf[original];
				changed = true;
			}
			if (changed)
				renderer.SetSharedMaterials(_materials);
			return inside;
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
						copy.EnableKeyword(NoCutForwardKeyword);
						NoCutOf.Add(material, copy);
						OriginalOf.Add(copy, material);

						var outside = new Material(material) { name = material.name + " (outside)", hideFlags = HideFlags.DontSave };
						outside.EnableKeyword(NoCutForwardKeyword);
						outside.SetFloat(HoleCompId, (float)UnityEngine.Rendering.CompareFunction.NotEqual);
						OutsideOf.Add(material, outside);
						OriginalOf.Add(outside, material);

						// Forward pass only: the renderer itself is still in the depth passes, with the cut.
						var inside = new Material(material) { name = material.name + " (hole)", hideFlags = HideFlags.DontSave };
						inside.SetFloat(HoleCompId, (float)UnityEngine.Rendering.CompareFunction.Equal);
						foreach (var pass in new[] { "ShadowCaster", "DepthOnly", "DepthNormals", "MotionVectors" })
							inside.SetShaderPassEnabled(pass, false);
						InsideOf.Add(material, inside);
					}
				}
				if (!uses)
					continue;
				_known.Add(renderer);
				_entries.Add(new Entry { Renderer = renderer, Filter = renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>() : null });
			}
		}
	}
}
