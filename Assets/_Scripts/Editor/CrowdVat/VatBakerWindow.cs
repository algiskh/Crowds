using System.Collections.Generic;
using Scene.Animation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Bakes a mob's SkinnedMeshRenderer + Animator clips into a Vertex Animation Texture (VAT)
	/// and produces a <see cref="CrowdAnimationLibrary"/> (render mesh + position/normal maps + material).
	/// Window: Tools ▸ Crowds ▸ Content ▸ VAT Baker.
	///
	/// It enumerates the Animator controller's states, maps each state name to an
	/// <see cref="AnimationType"/> (via <see cref="AnimationTypes.TryFromStateName"/>), and bakes each
	/// distinct clip once. Data is stored in the mob-root local space so the runtime crowd renderer can
	/// draw it with the mob's world transform via Graphics.DrawMeshInstanced.
	/// </summary>
	public class VatBakerWindow : EditorWindow
	{
		private const int MaxTextureSize = 16384; // GPU texture dimension limit

		private GameObject _prefab;
		private float _fps = 30f;
		private bool _bakeNormals = true;
		private int _textureWidth = 8192; // data is flat-wrapped into this width; decouples from vertex count
		private string _outputFolder = "Assets/_Data/Crowd";

		[MenuItem("Tools/Crowds/Content/VAT Baker")]
		private static void Open() => GetWindow<VatBakerWindow>("VAT Baker");

		private void OnGUI()
		{
			EditorGUILayout.LabelField("Vertex Animation Texture Baker", EditorStyles.boldLabel);
			// Micro-instruction (full docs: Docs/CrowdRenderingFeature.md).
			EditorGUILayout.HelpBox(
				"Convert a rigged FBX mob → GPU-instanced crowd:\n" +
				"1. Assign the spawned mob PREFAB (e.g. Mob.prefab) — NOT the raw FBX. The bake is stored in\n" +
				"   the prefab-root space, so this is what keeps it aligned with the collider/health bar/ground.\n" +
				"2. Bake. Assets go to _Data/Crowd/<prefab>/ (pos/normal maps, mesh, material, _CrowdLibrary).\n" +
				"   It bakes every Animator-controller state whose name matches an AnimationType\n" +
				"   (idle/walk/run/attack/die/throw/throw_cooldown); states sharing a clip share its rows.\n" +
				"3. Assign the baked <Mob>_CrowdLibrary to that mob's MobConfig.CrowdLibrary field (opt-in).\n" +
				"   The mob then renders via CrowdRenderSystem; its Animator + SkinnedMeshRenderer switch off.\n" +
				"Tip: for the real crowd win, bake a DECIMATED low-poly skinned mesh (no code change).\n" +
				"Note: mobs needing a live bone socket (e.g. Grenadier throw origin) must stay classic — no VAT.",
				MessageType.Info);

			_prefab = (GameObject)EditorGUILayout.ObjectField("Mob Prefab", _prefab, typeof(GameObject), false);
			_fps = EditorGUILayout.FloatField("Sample FPS", _fps);
			_bakeNormals = EditorGUILayout.Toggle("Bake Normals", _bakeNormals);
			_textureWidth = EditorGUILayout.IntField("Texture Width", _textureWidth);
			_outputFolder = EditorGUILayout.TextField("Output Folder", _outputFolder);

			using (new EditorGUI.DisabledScope(_prefab == null))
			{
				if (GUILayout.Button("Bake", GUILayout.Height(32)))
					Bake();
			}
		}

		private void Bake() => Bake(_prefab, _fps, _bakeNormals, _textureWidth, _outputFolder);

		/// <summary>
		/// Bakes <paramref name="prefab"/> into VAT assets under <paramref name="outputFolder"/>/&lt;prefab&gt;/.
		/// Returns the created <see cref="CrowdAnimationLibrary"/>, or null on failure (errors are logged).
		/// Usable from other editor tools (e.g. one-click mob setup scripts).
		/// <paramref name="headwear"/>: a helmet fitted to the Head bone like at runtime (<see cref="Headwear.AttachTo"/>)
		/// and baked rigidly into the same mesh — its material colours go to vertex colours (alpha 0 = "use the colour,
		/// not the texture", keyword _VERTEX_TINT), so the variant stays one submesh / one draw call.
		/// <paramref name="assetName"/>: output folder/asset prefix (default = prefab name).
		/// </summary>
		public static CrowdAnimationLibrary Bake(GameObject prefab, float fps = 30f, bool bakeNormals = true,
			int textureWidth = 8192, string outputFolder = "Assets/_Data/Crowd",
			ICollection<AnimationType> skipTypes = null, Headwear headwear = null, string assetName = null)
		{
			if (prefab == null) { Debug.LogError("[VAT] Prefab is null."); return null; }
			if (fps < 1f) { Debug.LogError("[VAT] FPS must be >= 1."); return null; }

			GameObject instance = Instantiate(prefab);
			instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

			try
			{
				// Search includes inactive children, and picks the Animator that actually has a controller
				// (a prefab may nest an FBX with its own controller-less Animator, found first otherwise).
				var smr = FindSkinnedMesh(instance);
				var animator = FindAnimatorWithController(instance);
				if (smr == null || smr.sharedMesh == null) { Debug.LogError("[VAT] No SkinnedMeshRenderer with a mesh found."); return null; }
				if (animator == null) { Debug.LogError("[VAT] No Animator with an assigned controller found in the prefab."); return null; }

				// Rigid parts (helmet) — attached in the fresh instance's bind pose, exactly like MobSpawnSystem does.
				var rigid = new List<RigidPart>();
				if (headwear != null)
				{
					var hw = Headwear.AttachTo(instance.transform, headwear);
					if (hw == null) { Debug.LogError("[VAT] Headwear could not be attached."); return null; }
					foreach (var mf in hw.GetComponentsInChildren<MeshFilter>(true))
					{
						var mr = mf.GetComponent<MeshRenderer>();
						if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
						if (!mf.sharedMesh.isReadable) { Debug.LogError($"[VAT] Headwear mesh '{mf.sharedMesh.name}' is not readable."); return null; }
						rigid.Add(new RigidPart(mf, mr));
					}
					if (rigid.Count == 0) { Debug.LogError($"[VAT] Headwear '{headwear.name}' has no mesh renderers."); return null; }
				}

				var controller = animator.runtimeAnimatorController as AnimatorController;
				if (controller == null) { Debug.LogError("[VAT] Animator controller is not an AnimatorController asset."); return null; }

				// Gather states that map to a known AnimationType, in declaration order.
				var entries = new List<(AnimationType type, AnimationClip clip)>();
				foreach (var layer in controller.layers)
				{
					foreach (var child in layer.stateMachine.states)
					{
						var clip = child.state.motion as AnimationClip;
						if (clip == null) continue;
						if (AnimationTypes.TryFromStateName(child.state.name, out var type) && (skipTypes == null || !skipTypes.Contains(type)))
							entries.Add((type, clip));
					}
				}

				if (entries.Count == 0) { Debug.LogError("[VAT] No states matched an AnimationType."); return null; }

				// Assign a frame range per distinct clip (throw/throw_cooldown reuse the run clip -> same rows).
				var clipRanges = new Dictionary<AnimationClip, (int start, int count)>();
				int totalFrames = 0;
				foreach (var (_, clip) in entries)
				{
					if (clipRanges.ContainsKey(clip)) continue;
					int count = Mathf.Max(1, Mathf.CeilToInt(clip.length * fps));
					clipRanges[clip] = (totalFrames, count);
					totalFrames += count;
				}

				int bodyVertexCount = smr.sharedMesh.vertexCount;
				int vertexCount = bodyVertexCount;
				foreach (var part in rigid) vertexCount += part.Vertices.Length;

				// Pack (frame*vertexCount + vertexId) as a flat array wrapped into a fixed-width texture,
				// so texture width no longer depends on vertex count (which can exceed the 16384 limit).
				int width = Mathf.Clamp(textureWidth, 1, MaxTextureSize);
				long totalTexels = (long)vertexCount * totalFrames;
				int height = Mathf.CeilToInt((float)totalTexels / width);
				if (height > MaxTextureSize)
				{
					Debug.LogError($"[VAT] Baked data needs {width}x{height}; height exceeds {MaxTextureSize}. Increase Texture Width or reduce FPS/clips.");
					return null;
				}

				var posColors = new Color[width * height];
				var nrmColors = new Color[width * height];
				Vector3[] meshVerts = null;     // captured at row 0 for the static render mesh
				Vector3[] meshNormals = null;
				Vector3 boundsMin = Vector3.positiveInfinity;
				Vector3 boundsMax = Vector3.negativeInfinity;

				var bake = new Mesh();
				var vbuf = new List<Vector3>(vertexCount);
				var nbuf = new List<Vector3>(vertexCount);

				AnimationMode.StartAnimationMode();
				try
				{
					foreach (var kv in clipRanges)
					{
						AnimationClip clip = kv.Key;
						(int start, int count) = kv.Value;

						for (int f = 0; f < count; f++)
						{
							float t = count > 1 ? (float)f / count * clip.length : 0f;

							AnimationMode.BeginSampling();
							// Sample on the Animator's GameObject so the clip's curve paths resolve; the mesh is
							// still baked into the prefab-root local space below (toRoot), which is what runtime draws at.
							AnimationMode.SampleAnimationClip(animator.gameObject, clip, t);
							AnimationMode.EndSampling();

							// BakeMesh gives verts in the SMR's local space; move them into mob-root local space.
							smr.BakeMesh(bake, true);
							Matrix4x4 toRoot = instance.transform.worldToLocalMatrix * smr.transform.localToWorldMatrix;

							bake.GetVertices(vbuf);
							bake.GetNormals(nbuf);
							if (nbuf.Count != vbuf.Count) { nbuf.Clear(); for (int v = 0; v < vbuf.Count; v++) nbuf.Add(Vector3.up); }
							for (int i = 0; i < vbuf.Count; i++)
							{
								vbuf[i] = toRoot.MultiplyPoint3x4(vbuf[i]);
								nbuf[i] = toRoot.MultiplyVector(nbuf[i]).normalized;
							}
							foreach (var part in rigid)
							{
								Matrix4x4 partToRoot = instance.transform.worldToLocalMatrix * part.Transform.localToWorldMatrix;
								for (int i = 0; i < part.Vertices.Length; i++)
								{
									vbuf.Add(partToRoot.MultiplyPoint3x4(part.Vertices[i]));
									nbuf.Add(partToRoot.MultiplyVector(part.Normals[i]).normalized);
								}
							}

							int row = start + f;
							for (int v = 0; v < vertexCount; v++)
							{
								Vector3 p = vbuf[v];
								Vector3 n = nbuf[v];

								int idx = row * vertexCount + v;
								posColors[idx] = new Color(p.x, p.y, p.z, 1f);
								nrmColors[idx] = new Color(n.x, n.y, n.z, 0f);

								boundsMin = Vector3.Min(boundsMin, p);
								boundsMax = Vector3.Max(boundsMax, p);
							}

							if (row == 0)
							{
								meshVerts = new Vector3[vertexCount];
								meshNormals = new Vector3[vertexCount];
								for (int v = 0; v < vertexCount; v++)
								{
									meshVerts[v] = vbuf[v];
									meshNormals[v] = nbuf[v];
								}
							}
						}
					}
				}
				finally
				{
					AnimationMode.StopAnimationMode();
				}

				// --- Write output assets ---
				string mobName = string.IsNullOrEmpty(assetName) ? prefab.name : assetName;
				string folder = EnsureFolder(outputFolder, mobName);

				Texture2D posMap = CreateVatTexture(posColors, width, height, $"{mobName}_VAT_Pos");
				Texture2D nrmMap = bakeNormals ? CreateVatTexture(nrmColors, width, height, $"{mobName}_VAT_Nrm") : null;
				AssetDatabase.CreateAsset(posMap, $"{folder}/{mobName}_VAT_Pos.asset");
				if (nrmMap != null) AssetDatabase.CreateAsset(nrmMap, $"{folder}/{mobName}_VAT_Nrm.asset");

				Mesh renderMesh = BuildRenderMesh(smr.sharedMesh, rigid, meshVerts, meshNormals, vertexCount, boundsMin, boundsMax);
				renderMesh.name = $"{mobName}_VAT_Mesh";
				AssetDatabase.CreateAsset(renderMesh, $"{folder}/{mobName}_VAT_Mesh.asset");

				Material material = BuildMaterial(smr, posMap, nrmMap, bakeNormals, width, height, vertexCount);
				material.name = $"{mobName}_VAT_Mat";
				if (rigid.Count > 0) material.EnableKeyword("_VERTEX_TINT"); else material.DisableKeyword("_VERTEX_TINT");
				AssetDatabase.CreateAsset(material, $"{folder}/{mobName}_VAT_Mat.mat");

				var clips = new List<CrowdClip>();
				foreach (var (type, clip) in entries)
				{
					(int start, int count) = clipRanges[clip];
					clips.Add(new CrowdClip { Type = type, StartFrame = start, FrameCount = count, Loop = IsLooping(type) });
				}

				var library = CreateInstance<CrowdAnimationLibrary>();
				library.EditorAssign(renderMesh, posMap, nrmMap, material, vertexCount, totalFrames, width, height, fps, clips);
				library.EditorSetBakedHeadwear(rigid.Count > 0 ? headwear : null);
				AssetDatabase.CreateAsset(library, $"{folder}/{mobName}_CrowdLibrary.asset");

				AssetDatabase.SaveAssets();
				AssetDatabase.Refresh();
				Debug.Log($"[VAT] Baked '{mobName}': {vertexCount} verts ({bodyVertexCount} skinned + {vertexCount - bodyVertexCount} rigid) x {totalFrames} frames, {clips.Count} clips, {width}x{height} -> {folder}", library);
				Selection.activeObject = library;
				return library;
			}
			finally
			{
				DestroyImmediate(instance);
			}
		}

		private static SkinnedMeshRenderer FindSkinnedMesh(GameObject root)
		{
			foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				if (s.sharedMesh != null)
					return s;
			return null;
		}

		private static Animator FindAnimatorWithController(GameObject root)
		{
			foreach (var a in root.GetComponentsInChildren<Animator>(true))
				if (a.runtimeAnimatorController != null)
					return a;
			return null;
		}

		private static bool IsLooping(AnimationType type)
		{
			switch (type)
			{
				case AnimationType.Idle:
				case AnimationType.Walk:
				case AnimationType.Run:
				case AnimationType.Aim:
				case AnimationType.Skid:
				case AnimationType.Victory:
				case AnimationType.Eat:
				case AnimationType.Sprint:
					return true;
				default:
					return false; // attack/run_attack/die/throw/throw_cooldown/shoot/charge play once
			}
		}

		private static Texture2D CreateVatTexture(Color[] colors, int width, int height, string name)
		{
			var tex = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true)
			{
				name = name,
				filterMode = FilterMode.Point,
				wrapMode = TextureWrapMode.Clamp,
				anisoLevel = 0
			};
			tex.SetPixels(colors);
			tex.Apply(false, false);
			return tex;
		}

		private static Mesh BuildRenderMesh(Mesh source, List<RigidPart> rigid, Vector3[] verts, Vector3[] normals, int vertexCount,
			Vector3 boundsMin, Vector3 boundsMax)
		{
			var mesh = new Mesh { indexFormat = vertexCount > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : source.indexFormat };
			mesh.SetVertices(verts);
			mesh.SetNormals(normals);

			int body = source.vertexCount;
			var uv = new List<Vector2>(vertexCount);
			if (source.uv != null && source.uv.Length == body) uv.AddRange(source.uv);
			else for (int v = 0; v < body; v++) uv.Add(Vector2.zero);
			for (int v = body; v < vertexCount; v++) uv.Add(Vector2.zero);
			mesh.SetUVs(0, uv);

			// uv2.x = raw vertex index; the shader turns it into a texel via linear = frame*vertexCount + index.
			var vertexColumns = new Vector2[vertexCount];
			for (int v = 0; v < vertexCount; v++)
				vertexColumns[v] = new Vector2(v, 0f);
			mesh.SetUVs(1, new List<Vector2>(vertexColumns));

			if (rigid.Count == 0)
			{
				mesh.subMeshCount = source.subMeshCount;
				for (int s = 0; s < source.subMeshCount; s++)
					mesh.SetTriangles(source.GetTriangles(s), s);
			}
			else
			{
				// One submesh (the crowd draws submesh 0 only): body + rigid parts. Body vertices: white, alpha 1
				// (texture); rigid: their material colour, alpha 0 (colour instead of texture, see CrowdVat _VERTEX_TINT).
				var colors = new Color[vertexCount];
				var tris = new List<int>();
				for (int v = 0; v < body; v++) colors[v] = Color.white;
				for (int s = 0; s < source.subMeshCount; s++) tris.AddRange(source.GetTriangles(s));
				int offset = body;
				foreach (var part in rigid)
				{
					for (int s = 0; s < part.Mesh.subMeshCount; s++)
					{
						Color c = part.SubmeshColor(s);
						c.a = 0f;
						foreach (int i in part.Mesh.GetTriangles(s))
						{
							colors[offset + i] = c;
							tris.Add(offset + i);
						}
					}
					offset += part.Vertices.Length;
				}
				mesh.SetColors(colors);
				mesh.subMeshCount = 1;
				mesh.SetTriangles(tris, 0);
			}

			Vector3 center = (boundsMin + boundsMax) * 0.5f;
			Vector3 size = boundsMax - boundsMin;
			mesh.bounds = new Bounds(center, size);
			return mesh;
		}

		/// <summary>A rigid (non-skinned) mesh baked along with the body — e.g. a helmet parented to the Head bone.</summary>
		private sealed class RigidPart
		{
			public readonly Transform Transform;
			public readonly Mesh Mesh;
			public readonly Vector3[] Vertices;
			public readonly Vector3[] Normals;
			private readonly Material[] _materials;

			public RigidPart(MeshFilter filter, MeshRenderer renderer)
			{
				Transform = filter.transform;
				Mesh = filter.sharedMesh;
				Vertices = Mesh.vertices;
				Normals = Mesh.normals;
				if (Normals == null || Normals.Length != Vertices.Length)
				{
					Normals = new Vector3[Vertices.Length];
					for (int i = 0; i < Normals.Length; i++) Normals[i] = Vector3.up;
				}
				_materials = renderer.sharedMaterials;
			}

			public Color SubmeshColor(int submesh)
			{
				var m = _materials.Length == 0 ? null : _materials[Mathf.Min(submesh, _materials.Length - 1)];
				if (m == null) return Color.gray;
				if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
				return m.HasProperty("_Color") ? m.GetColor("_Color") : Color.gray;
			}
		}

		private static Material BuildMaterial(SkinnedMeshRenderer smr, Texture2D posMap, Texture2D nrmMap, bool bakeNormals,
			int width, int height, int vertexCount)
		{
			var shader = Shader.Find("Crowds/CrowdVat");
			var mat = new Material(shader);
			mat.SetTexture("_PositionMap", posMap);
			if (nrmMap != null) mat.SetTexture("_NormalMap", nrmMap);
			mat.SetFloat("_UseNormalMap", bakeNormals ? 1f : 0f);
			if (bakeNormals) mat.EnableKeyword("_NORMALMAP_ON"); else mat.DisableKeyword("_NORMALMAP_ON");

			// VAT layout uniforms the shader uses to unwrap the flat data.
			mat.SetFloat("_VatWidth", width);
			mat.SetFloat("_VatHeight", height);
			mat.SetFloat("_VatVertexCount", vertexCount);

			// Reuse the source albedo so the crowd looks like the skinned mob.
			var src = smr.sharedMaterial;
			if (src != null)
			{
				Texture baseTex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.mainTexture;
				if (baseTex != null) mat.SetTexture("_BaseMap", baseTex);
				if (src.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", src.GetColor("_BaseColor"));
			}
			mat.enableInstancing = true;
			return mat;
		}

		private static string EnsureFolder(string root, string mobName)
		{
			if (!AssetDatabase.IsValidFolder(root))
			{
				string parent = System.IO.Path.GetDirectoryName(root).Replace('\\', '/');
				string leaf = System.IO.Path.GetFileName(root);
				if (!AssetDatabase.IsValidFolder(parent)) AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(parent).Replace('\\', '/'), System.IO.Path.GetFileName(parent));
				AssetDatabase.CreateFolder(parent, leaf);
			}
			string target = $"{root}/{mobName}";
			if (!AssetDatabase.IsValidFolder(target))
				AssetDatabase.CreateFolder(root, mobName);
			return target;
		}
	}
}
