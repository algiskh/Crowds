using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scene.Animation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Runs a <see cref="MobModelSetupPreset"/>: texture import → URP Lit material (BaseColor + Normal) remapped onto
	/// the FBX → generic clips (looping, in-place copy if the hips drift) → AnimatorController → swap the visual
	/// child of the mob prefab (scaled to the previous height) → VAT bake → assign the CrowdLibrary to the configs.
	/// Idempotent. Every step logs with the "[MobModel]" prefix (grep Editor.log to verify a run).
	/// </summary>
	public static class MobModelPipeline
	{
		private const string Log = "[MobModel]";
		private const string HipsBone = "mixamorig:Hips";
		private const string ControllerFolder = "Assets/_Animations/Mob";

		/// <summary>
		/// Batchmode entry (Editor closed): Unity.exe -batchmode -projectPath . -executeMethod
		/// Crowds.EditorTools.MobModelPipeline.RunFromCommandLine -mobPreset Assets/_Data/Crowd/Setup/X.asset -quit
		/// Exits with code 1 if the preset is missing or the run failed.
		/// </summary>
		public static void RunFromCommandLine()
		{
			var args = System.Environment.GetCommandLineArgs();
			int i = System.Array.IndexOf(args, "-mobPreset");
			var preset = i >= 0 && i + 1 < args.Length ? AssetDatabase.LoadAssetAtPath<MobModelSetupPreset>(args[i + 1]) : null;
			if (preset == null) { Debug.LogError($"{Log} -mobPreset <asset path> missing or not a MobModelSetupPreset."); EditorApplication.Exit(1); return; }
			if (!Run(preset)) EditorApplication.Exit(1);
		}

		/// <summary>With the Editor open: runs the presets listed in Temp/AgentBridge/mobpresets.txt (one asset path per line).</summary>
		[MenuItem("Tools/Crowds/Content/Run Mob Presets (Job File)")]
		public static void RunJobFile()
		{
			const string file = "Temp/AgentBridge/mobpresets.txt";
			if (!File.Exists(file)) { Debug.LogError($"{Log} {file} not found."); return; }
			foreach (var line in File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0))
			{
				var preset = AssetDatabase.LoadAssetAtPath<MobModelSetupPreset>(line);
				if (preset == null || !Run(preset)) { Debug.LogError($"{Log} FAILED: {line}"); return; }
			}
		}

		public static bool Run(MobModelSetupPreset p)
		{
			NormalizeReferences(p);
			if (p.Model == null || p.Prefab == null) { Debug.LogError($"{Log} Preset '{p.name}' needs Model and Prefab.", p); return false; }
			string modelPath = AssetDatabase.GetAssetPath(p.Model);
			string folder = Path.GetDirectoryName(modelPath).Replace('\\', '/');
			string visual = string.IsNullOrEmpty(p.VisualName) ? p.Model.name : p.VisualName;
			Debug.Log($"{Log} ===== Preset '{p.name}': {modelPath} → {AssetDatabase.GetAssetPath(p.Prefab)} =====", p);

			try
			{
				Progress(p, "Textures", 0.05f);
				ResolveTextures(p, folder);
				SetupTextures(p);

				Progress(p, "Material", 0.15f);
				string matName = string.IsNullOrEmpty(p.MaterialName) ? visual + "Material" : p.MaterialName;
				Material material = SetupMaterial(p, $"{folder}/{matName}.mat");

				Progress(p, "Model import", 0.25f);
				SetupModel(modelPath, material);
				var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

				Progress(p, "Animation clips", 0.4f);
				var states = new List<(string state, AnimationClip clip)>();
				// One FBX may back several states (e.g. a placeholder until a dedicated clip exists): import it once.
				var clipsByFbx = new Dictionary<string, AnimationClip>();
				foreach (var src in p.Clips)
				{
					if (src.Fbx == null || string.IsNullOrEmpty(src.State)) { Debug.LogWarning($"{Log} Skipping an empty clip entry.", p); continue; }
					if (!AnimationTypes.TryFromStateName(src.State, out _))
						Debug.LogWarning($"{Log} State '{src.State}' doesn't match an AnimationType — the game and the VAT baker will ignore it.", p);
					string fbxPath = AssetDatabase.GetAssetPath(src.Fbx);
					if (!clipsByFbx.TryGetValue(fbxPath, out var clip))
					{
						clip = SetupClip(fbxPath, $"{visual}_{src.State}", src.Loop, src.Fbx == p.Model, modelPath);
						if (clip == null) return false;
						if (src.RemoveRootDrift) clip = MakeInPlaceIfDrifting(clip, $"{folder}/{visual}_{src.State}_InPlace.anim");
						if (src.GroundFeet || src.LoopBlendFrames > 0)
							clip = ApplyClipFixes(clip, modelAsset, src.GroundFeet, src.GroundFeet && src.FlattenFeet, src.Loop ? src.LoopBlendFrames : 0,
								$"{folder}/{visual}_{src.State}_Fixed.anim");
						ValidateBindings(modelAsset, clip);
						clipsByFbx[fbxPath] = clip;
					}
					else
					{
						Debug.Log($"{Log} State '{src.State}' reuses clip '{clip.name}'.");
					}
					if (!string.IsNullOrEmpty(src.LegsFromState))
					{
						var legs = states.Find(s => s.state == src.LegsFromState).clip;
						if (legs == null) { Debug.LogError($"{Log} '{src.State}': LegsFromState '{src.LegsFromState}' must be an earlier state of the list.", p); return false; }
						clip = ComposeUpperBody(modelAsset, legs, clip, $"{folder}/{visual}_{src.State}_Composed.anim");
						if (clip == null) return false;
					}
					states.Add((src.State, clip));
				}
				if (states.Count == 0) { Debug.LogError($"{Log} No clips configured.", p); return false; }

				Progress(p, "Animator controller", 0.5f);
				var controller = SetupController($"{ControllerFolder}/{visual}.controller", states);

				Progress(p, "Prefab", 0.6f);
				if (!SetupPrefab(p, modelAsset, visual, controller, states)) return false;

				CrowdAnimationLibrary library = null;
				var helmeted = new Dictionary<Headwear, CrowdAnimationLibrary>();
				if (p.BakeVat)
				{
					Progress(p, "VAT bake", 0.75f);
					var skip = new HashSet<AnimationType>();
					foreach (var name in p.VatSkipStates)
						if (AnimationTypes.TryFromStateName(name, out var t)) skip.Add(t);
					if (skip.Count > 0) Debug.Log($"{Log} VAT skips states: {string.Join(", ", skip)} (skinned controller keeps them).");
					library = VatBakerWindow.Bake(p.Prefab.gameObject, p.BakeFps, skipTypes: skip);
					if (library == null) { Debug.LogError($"{Log} VAT bake failed, see [VAT] errors above.", p); return false; }

					// Configs with a helmet: VAT bones don't move, so the helmet is baked into its own library
					// (<Prefab>_<Headwear>), one per distinct helmet.
					foreach (var hw in p.Configs.Where(c => c != null && c.Headwear != null).Select(c => c.Headwear).Distinct())
					{
						Progress(p, $"VAT bake + {hw.name}", 0.85f);
						var variant = VatBakerWindow.Bake(p.Prefab.gameObject, p.BakeFps, skipTypes: skip, headwear: hw,
							assetName: $"{p.Prefab.name}_{hw.name}");
						if (variant == null) { Debug.LogError($"{Log} VAT bake with '{hw.name}' failed, see [VAT] errors above.", p); return false; }
						helmeted[hw] = variant;
					}
				}

				Progress(p, "Mob configs", 0.95f);
				AssignConfigs(p, library, helmeted);

				AssetDatabase.SaveAssets();
				Debug.Log($"{Log} Done '{p.name}'.", p);
				return true;
			}
			finally
			{
				EditorUtility.ClearProgressBar();
			}
		}

		private static void Progress(MobModelSetupPreset p, string step, float t) =>
			EditorUtility.DisplayProgressBar($"Mob model setup: {p.name}", step, t);

		// --- Textures / material ----------------------------------------------------------------------

		/// <summary>
		/// Hand-written preset YAML may point at an FBX's legacy "Prefab" object (fileID 100100000) instead of its root
		/// GameObject — reload every model/clip reference by path so it's a real GameObject, and write it back.
		/// A reference with a wrong fileID (an FBX root's fileID differs per file) reads as missing: it is recovered
		/// from the guid written in the preset's YAML.
		/// </summary>
		private static void NormalizeReferences(MobModelSetupPreset p)
		{
			var yaml = ReadReferenceGuids(p);

			GameObject Fix(GameObject go, string key)
			{
				if (go == null)
				{
					if (!yaml.TryGetValue(key, out var guid)) return null;
					string guidPath = AssetDatabase.GUIDToAssetPath(guid);
					var recovered = string.IsNullOrEmpty(guidPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(guidPath);
					if (recovered != null) Debug.Log($"{Log} Recovered reference '{key}' by guid → {guidPath}.", p);
					return recovered;
				}
				string path = AssetDatabase.GetAssetPath(go);
				return string.IsNullOrEmpty(path) ? go : AssetDatabase.LoadAssetAtPath<GameObject>(path);
			}

			p.Model = Fix(p.Model, "Model");
			p.HeightReference = Fix(p.HeightReference, "HeightReference");
			for (int i = 0; i < p.Clips.Count; i++) p.Clips[i].Fbx = Fix(p.Clips[i].Fbx, $"Clips[{i}]");
			EditorUtility.SetDirty(p);
			AssetDatabase.SaveAssetIfDirty(p);
		}

		/// <summary>
		/// Guids of the preset's GameObject references as written in its .asset YAML: "Model", "HeightReference",
		/// "Clips[i]" (the i-th "Fbx:" line under "Clips:").
		/// </summary>
		private static Dictionary<string, string> ReadReferenceGuids(MobModelSetupPreset p)
		{
			var result = new Dictionary<string, string>();
			string assetPath = AssetDatabase.GetAssetPath(p);
			if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return result;

			var guidRx = new System.Text.RegularExpressions.Regex(@"guid:\s*([0-9a-fA-F]{32})");
			int clip = 0;
			foreach (var raw in File.ReadAllLines(assetPath))
			{
				string line = raw.Trim();
				var m = guidRx.Match(line);
				if (!m.Success) continue;
				if (line.StartsWith("Model:")) result["Model"] = m.Groups[1].Value;
				else if (line.StartsWith("HeightReference:")) result["HeightReference"] = m.Groups[1].Value;
				else if (line.StartsWith("Fbx:")) result[$"Clips[{clip++}]"] = m.Groups[1].Value;
			}
			return result;
		}

		/// <summary>Empty texture slots are filled from the model folder by name (BaseColor/Albedo/Diffuse, Normal).</summary>
		private static void ResolveTextures(MobModelSetupPreset p, string folder)
		{
			var files = Directory.GetFiles(folder)
				.Where(f => !f.EndsWith(".meta"))
				.Select(f => f.Replace('\\', '/'))
				.Where(f => new[] { ".png", ".jpg", ".jpeg", ".tga", ".psd", ".tif", ".tiff", ".exr" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
				.ToArray();

			foreach (var f in files)
			{
				// Bare hand-written metas (guid only) can import as a Cubemap — a Texture2D slot then reads null.
				if (AssetImporter.GetAtPath(f) is TextureImporter ti && ti.textureShape != TextureImporterShape.Texture2D)
				{
					Debug.Log($"{Log} {f}: texture shape {ti.textureShape} → Texture2D.");
					ti.textureShape = TextureImporterShape.Texture2D;
					ti.SaveAndReimport();
				}
				var main = AssetDatabase.LoadMainAssetAtPath(f);
				Debug.Log($"{Log} Texture candidate {f}: main asset = {(main != null ? main.GetType().Name : "null (import failed?)")}, importer = {AssetImporter.GetAtPath(f)?.GetType().Name ?? "none"}.");
			}

			Texture2D Find(params string[] keys) => files
				.Where(path => keys.Any(k => Path.GetFileNameWithoutExtension(path).IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0))
				.Select(AssetDatabase.LoadAssetAtPath<Texture2D>)
				.FirstOrDefault(t => t != null);

			bool changed = false;
			if (p.Normal == null && (p.Normal = Find("normal", "_nrm")) != null) changed = true;
			if (p.BaseColor == null && (p.BaseColor = Find("basecolor", "albedo", "diffuse", "base_color", "color")) != null) changed = true;
			if (changed)
			{
				EditorUtility.SetDirty(p);
				AssetDatabase.SaveAssetIfDirty(p);
				Debug.Log($"{Log} Textures auto-assigned from {folder}: base={(p.BaseColor ? p.BaseColor.name : "none")}, normal={(p.Normal ? p.Normal.name : "none")}.", p);
			}
			if (p.BaseColor == null) Debug.LogWarning($"{Log} No BaseColor texture — the material will be untextured. See 'Texture candidate' lines above.", p);
		}

		/// <summary>
		/// LoadPrefabContents refuses a prefab whose nested prefab source was deleted (e.g. the old FBX). Remove such
		/// PrefabInstances (+ their stripped objects and components added onto them) straight from the YAML, null out
		/// references to them and reimport. Returns true if the file changed.
		/// </summary>
		private static bool StripMissingNestedPrefabs(string prefabPath)
		{
			string text = File.ReadAllText(prefabPath);
			var header = new System.Text.RegularExpressions.Regex(@"^--- !u!(\d+) &(-?\d+)(?: stripped)?\r?$",
				System.Text.RegularExpressions.RegexOptions.Multiline);
			var matches = header.Matches(text);
			if (matches.Count == 0) return false;

			var docs = new List<(string id, int cls, string body)>();
			for (int i = 0; i < matches.Count; i++)
			{
				int start = matches[i].Index;
				int end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
				docs.Add((matches[i].Groups[2].Value, int.Parse(matches[i].Groups[1].Value), text.Substring(start, end - start)));
			}
			string preamble = text.Substring(0, matches[0].Index);

			var removed = new HashSet<string>();
			var sourceRx = new System.Text.RegularExpressions.Regex(@"m_SourcePrefab: \{fileID: -?\d+, guid: ([0-9a-f]{32})");
			foreach (var d in docs.Where(d => d.cls == 1001))
			{
				var m = sourceRx.Match(d.body);
				if (!m.Success) continue;
				string path = AssetDatabase.GUIDToAssetPath(m.Groups[1].Value);
				if (string.IsNullOrEmpty(path) || !File.Exists(path))
				{
					removed.Add(d.id);
					Debug.Log($"{Log} {prefabPath}: removing nested prefab instance {d.id} with missing source {m.Groups[1].Value}.");
				}
			}
			if (removed.Count == 0) return false;

			// Stripped objects of the removed instances, then anything attached to removed GameObjects.
			foreach (var d in docs)
				foreach (var inst in removed.ToArray())
					if (d.body.Contains($"m_PrefabInstance: {{fileID: {inst}}}")) removed.Add(d.id);
			bool grew = true;
			while (grew)
			{
				grew = false;
				foreach (var d in docs)
					if (!removed.Contains(d.id) && removed.Any(r => d.body.Contains($"m_GameObject: {{fileID: {r}}}")))
						grew |= removed.Add(d.id);
			}

			var sb = new System.Text.StringBuilder(preamble);
			foreach (var d in docs.Where(d => !removed.Contains(d.id)))
			{
				string body = d.body;
				foreach (var r in removed)
				{
					// Drop from children lists, null every other local reference.
					body = System.Text.RegularExpressions.Regex.Replace(body, $@"^[ \t]*- \{{fileID: {r}\}}\r?\n", "",
						System.Text.RegularExpressions.RegexOptions.Multiline);
					body = body.Replace($"{{fileID: {r}}}", "{fileID: 0}");
				}
				sb.Append(body);
			}

			File.WriteAllText(prefabPath, sb.ToString());
			AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
			Debug.Log($"{Log} {prefabPath}: stripped {removed.Count} YAML objects of missing nested prefabs.");
			return true;
		}

		private static void SetupTextures(MobModelSetupPreset p)
		{
			if (p.BaseColor != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(p.BaseColor)) is TextureImporter bi
			    && (bi.textureType != TextureImporterType.Default || !bi.sRGBTexture))
			{
				bi.textureType = TextureImporterType.Default;
				bi.sRGBTexture = true;
				bi.SaveAndReimport();
			}

			if (p.Normal != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(p.Normal)) is TextureImporter ni
			    && ni.textureType != TextureImporterType.NormalMap)
			{
				ni.textureType = TextureImporterType.NormalMap;
				ni.SaveAndReimport();
			}
		}

		private static Material SetupMaterial(MobModelSetupPreset p, string path)
		{
			var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (mat == null)
			{
				mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Path.GetFileNameWithoutExtension(path) };
				AssetDatabase.CreateAsset(mat, path);
			}

			if (p.BaseColor != null)
			{
				mat.SetTexture("_BaseMap", p.BaseColor);
				mat.SetTexture("_MainTex", p.BaseColor);
			}
			mat.SetColor("_BaseColor", Color.white);
			if (p.Normal != null)
			{
				mat.SetTexture("_BumpMap", p.Normal);
				mat.SetFloat("_BumpScale", 1f);
				mat.EnableKeyword("_NORMALMAP");
			}
			mat.SetFloat("_Smoothness", 0.15f);
			mat.SetFloat("_Metallic", 0f);
			mat.enableInstancing = true;
			EditorUtility.SetDirty(mat);
			AssetDatabase.SaveAssetIfDirty(mat);
			Debug.Log($"{Log} Material {path}: base={(p.BaseColor ? p.BaseColor.name : "none")}, normal={(p.Normal ? p.Normal.name : "none")}.", mat);
			return mat;
		}

		// --- Model / clips ----------------------------------------------------------------------------

		internal static void SetupModel(string modelPath, Material material)
		{
			var imp = (ModelImporter)AssetImporter.GetAtPath(modelPath);
			imp.animationType = ModelImporterAnimationType.Generic;
			imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
			imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
			imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
			imp.SaveAndReimport();

			// Embedded texture paths usually point to the exporter's machine and don't resolve: remap every
			// material the FBX defines onto our URP material.
			var names = new HashSet<string>();
			foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(modelPath))
				if (obj is Material m && m != material) names.Add(m.name);
			foreach (var r in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Renderer>())
				foreach (var m in r.sharedMaterials)
					if (m != null && m != material) names.Add(m.name);

			if (names.Count > 0)
			{
				foreach (var n in names)
					imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), material);
				imp.SaveAndReimport();
			}

			foreach (var r in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Renderer>())
				foreach (var m in r.sharedMaterials)
					if (m != material)
						Debug.LogWarning($"{Log} Renderer '{r.name}' still uses '{(m != null ? m.name : "null")}' — remap it in the FBX Materials tab.", r);

			Debug.Log($"{Log} Model {modelPath}: Generic, {names.Count} material(s) remapped → {material.name}.");
		}

		internal static AnimationClip SetupClip(string path, string clipName, bool loop, bool isModel, string modelPath)
		{
			var imp = (ModelImporter)AssetImporter.GetAtPath(path);
			imp.animationType = ModelImporterAnimationType.Generic;
			imp.importAnimation = true;
			if (!isModel)
			{
				imp.materialImportMode = ModelImporterMaterialImportMode.None; // animation-only file

				// Generic clips carry absolute bone positions: the animation FBX must be scaled exactly like the model,
				// otherwise the hips land 100x off (cm vs m — e.g. a fresh Unity meta has useFileScale=1, an older one 0)
				// and the body sinks into the floor / flies away.
				var modelImp = (ModelImporter)AssetImporter.GetAtPath(modelPath);
				if (imp.useFileScale != modelImp.useFileScale || !Mathf.Approximately(imp.globalScale, modelImp.globalScale))
				{
					Debug.Log($"{Log} {Path.GetFileName(path)}: scale settings aligned with the model " +
					          $"(useFileScale {imp.useFileScale}→{modelImp.useFileScale}, globalScale {imp.globalScale}→{modelImp.globalScale}).");
					imp.useFileScale = modelImp.useFileScale;
					imp.globalScale = modelImp.globalScale;
				}
			}

			var clips = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
			if (clips.Length == 0) { Debug.LogError($"{Log} No animation take in {path}."); return null; }
			clips = new[] { clips[0] };
			clips[0].name = clipName;
			clips[0].loopTime = loop;
			clips[0].loopPose = false;
			imp.clipAnimations = clips;
			imp.SaveAndReimport();

			var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
			if (clip == null) Debug.LogError($"{Log} Clip '{clipName}' not found in {path} after import.");
			return clip;
		}

		/// <summary>
		/// Mobs are moved by the NavMeshAgent, so a clip whose hips travel on XZ would drift and snap back each loop.
		/// If drift is detected, writes a copy with the linear drift removed (the per-step sway is kept).
		/// </summary>
		internal static AnimationClip MakeInPlaceIfDrifting(AnimationClip clip, string outPath)
		{
			var bindings = AnimationUtility.GetCurveBindings(clip)
				.Where(b => b.type == typeof(Transform) && LastSegment(b.path) == HipsBone)
				.ToArray();
			var xz = bindings.Where(b => b.propertyName == "m_LocalPosition.x" || b.propertyName == "m_LocalPosition.z").ToArray();

			var hipsY = bindings.FirstOrDefault(b => b.propertyName == "m_LocalPosition.y");
			float hipHeight = hipsY.path != null ? Mathf.Abs(AnimationUtility.GetEditorCurve(clip, hipsY)?.Evaluate(0f) ?? 1f) : 1f;

			float maxDrift = 0f;
			foreach (var binding in xz)
			{
				var c = AnimationUtility.GetEditorCurve(clip, binding);
				if (c == null || c.length < 2) continue;
				maxDrift = Mathf.Max(maxDrift, Mathf.Abs(c.keys[c.length - 1].value - c.keys[0].value));
			}

			if (maxDrift < hipHeight * 0.1f)
			{
				Debug.Log($"{Log} Clip '{clip.name}' is in-place (hips XZ drift {maxDrift:0.###}, hip height {hipHeight:0.###}), length {clip.length:0.##}s.");
				return clip;
			}

			var copy = Object.Instantiate(clip);
			foreach (var binding in xz)
			{
				var c = AnimationUtility.GetEditorCurve(clip, binding);
				if (c == null || c.length < 2) continue;
				float t0 = c.keys[0].time, t1 = c.keys[c.length - 1].time;
				float v0 = c.keys[0].value, v1 = c.keys[c.length - 1].value;
				float slope = t1 > t0 ? (v1 - v0) / (t1 - t0) : 0f;
				var keys = c.keys;
				for (int i = 0; i < keys.Length; i++)
				{
					keys[i].value -= slope * (keys[i].time - t0);
					keys[i].inTangent -= slope;
					keys[i].outTangent -= slope;
				}
				AnimationUtility.SetEditorCurve(copy, binding, new AnimationCurve(keys) { preWrapMode = c.preWrapMode, postWrapMode = c.postWrapMode });
			}

			var settings = AnimationUtility.GetAnimationClipSettings(copy);
			settings.loopTime = AnimationUtility.GetAnimationClipSettings(clip).loopTime;
			AnimationUtility.SetAnimationClipSettings(copy, settings);
			copy.name = Path.GetFileNameWithoutExtension(outPath);

			var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
			if (existing != null)
			{
				EditorUtility.CopySerialized(copy, existing);
				existing.name = copy.name;
				EditorUtility.SetDirty(existing);
				Object.DestroyImmediate(copy);
				copy = existing;
			}
			else
			{
				AssetDatabase.CreateAsset(copy, outPath);
			}

			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Clip '{clip.name}' travelled {maxDrift:0.###} on XZ — wrote in-place copy {outPath}.", copy);
			return copy;
		}

		/// <summary>
		/// Writes an edited copy of the clip: <paramref name="groundFeet"/> re-bakes the hips position per frame so the
		/// lowest foot/toe bone stays at its bind-pose height (offset lightly smoothed, applied in the hips' parent space);
		/// <paramref name="loopBlendFrames"/> appends N eased in-between frames from the last pose to the first one plus a
		/// closing frame equal to the first, so a looping clip has no snap at the seam (clip gets (N+1) frames longer).
		/// </summary>
		internal static AnimationClip ApplyClipFixes(AnimationClip clip, GameObject model, bool groundFeet, bool flattenFeet,
			int loopBlendFrames, string outPath)
		{
			var copy = Object.Instantiate(clip);
			float fps = clip.frameRate > 0f ? clip.frameRate : 30f;
			float dt = 1f / fps;
			var notes = new List<string>();

			if (groundFeet)
				notes.Add(GroundFeet(copy, model, fps, flattenFeet));

			if (loopBlendFrames > 0)
				notes.Add(BlendLoopSeam(copy, loopBlendFrames, dt));

			var settings = AnimationUtility.GetAnimationClipSettings(copy);
			settings.loopTime = AnimationUtility.GetAnimationClipSettings(clip).loopTime;
			// The clip's play range is stored in the settings, not derived from the curves: extend it to the last key.
			settings.stopTime = AnimationUtility.GetCurveBindings(copy)
				.Select(b => AnimationUtility.GetEditorCurve(copy, b))
				.Where(c => c != null && c.length > 0)
				.Select(c => c.keys[c.length - 1].time)
				.DefaultIfEmpty(copy.length).Max();
			AnimationUtility.SetAnimationClipSettings(copy, settings);
			copy.name = Path.GetFileNameWithoutExtension(outPath);
			copy = SaveClipAsset(copy, outPath);
			Debug.Log($"{Log} Clip '{clip.name}' → {outPath}: {string.Join("; ", notes)}, length {copy.length:0.##}s.", copy);
			return copy;
		}

		/// <summary>
		/// Re-bakes the hips position per frame so the lowest point of the skinned mesh (foot/toe bones if there is no
		/// skin) sits at its bind-pose height: soles on the floor, never through it. With <paramref name="flatten"/> a
		/// planted foot (its skin near the frame's lowest point; the weight fades out as it lifts) is first rotated so its
		/// sole is level as in the bind pose, and the foot rotation curves are re-baked as well.
		/// </summary>
		private static string GroundFeet(AnimationClip clip, GameObject model, float fps, bool flatten)
		{
			var instance = Object.Instantiate(model);
			instance.hideFlags = HideFlags.HideAndDontSave;
			var baked = new Mesh();
			try
			{
				instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				var all = instance.GetComponentsInChildren<Transform>(true);
				var feet = all.Where(t => t.name.Contains("Foot") || t.name.Contains("Toe")).ToArray();
				var hips = all.FirstOrDefault(t => t.name == HipsBone);
				if (feet.Length == 0 || hips == null) return "GroundFeet skipped (no foot/hips bones)";
				var smr = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh != null);

				// Per side: the foot bone, the vertices it (or its toes) mostly drives, its bind-pose world rotation.
				var sides = new[] { "Left", "Right" }.Select(side =>
				{
					var foot = all.FirstOrDefault(t => t.name.EndsWith(side + "Foot"));
					var verts = new List<int>();
					if (smr != null && foot != null)
					{
						var bones = smr.bones;
						var weights = smr.sharedMesh.boneWeights;
						for (int v = 0; v < weights.Length; v++)
						{
							int bi = weights[v].boneIndex0;
							if (bi >= 0 && bi < bones.Length && bones[bi] != null && bones[bi].IsChildOf(foot)) verts.Add(v);
						}
					}
					return (foot, verts: verts.ToArray(), bindRot: foot != null ? foot.rotation : Quaternion.identity);
				}).Where(s => s.foot != null && s.verts.Length > 0).ToArray();

				Vector3[] world = null;
				void BakeWorld()
				{
					smr.BakeMesh(baked, true);
					var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
					world = baked.vertices;
					for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(world[i]);
				}
				float MinY(int[] idx = null)
				{
					float low = float.MaxValue;
					if (idx == null) { foreach (var p in world) low = Mathf.Min(low, p.y); }
					else foreach (int i in idx) low = Mathf.Min(low, world[i].y);
					return low;
				}
				float Lowest()
				{
					if (smr == null) return feet.Min(t => t.position.y);
					BakeWorld();
					return MinY();
				}

				float floor = Lowest(); // bind pose: soles on the floor
				float height = smr != null ? world.Max(p => p.y) - floor : 1.8f;
				flatten &= smr != null && sides.Length > 0;

				var hipsBindings = AnimationUtility.GetCurveBindings(clip)
					.Where(b => b.type == typeof(Transform) && LastSegment(b.path) == HipsBone && b.propertyName.StartsWith("m_LocalPosition."))
					.ToDictionary(b => b.propertyName[^1]);
				if (!hipsBindings.ContainsKey('y')) return "GroundFeet skipped (no hips position curve)";
				var src = hipsBindings.ToDictionary(kv => kv.Key, kv => AnimationUtility.GetEditorCurve(clip, kv.Value));

				int frames = Mathf.Max(1, Mathf.RoundToInt(clip.length * fps));
				var lows = new float[frames + 1];
				var footRots = sides.Select(_ => new Quaternion[frames + 1]).ToArray();
				float maxFix = 0f;
				for (int f = 0; f <= frames; f++)
				{
					clip.SampleAnimation(instance, f / fps);
					if (flatten)
					{
						BakeWorld();
						float frameLow = MinY();
						for (int s = 0; s < sides.Length; s++)
						{
							var (foot, verts, bindRot) = sides[s];
							// Planted = this foot's skin within ~1.5% of the height of the lowest point; free by ~6.5%.
							float d = (MinY(verts) - frameLow) / height;
							float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.015f, 0.065f, d));
							if (w > 0f)
							{
								var r = foot.rotation;
								var fix = Quaternion.FromToRotation(r * Quaternion.Inverse(bindRot) * Vector3.up, Vector3.up);
								maxFix = Mathf.Max(maxFix, Quaternion.Angle(Quaternion.identity, fix) * w);
								foot.rotation = Quaternion.Slerp(r, fix * r, w);
							}
							footRots[s][f] = foot.localRotation;
						}
					}
					lows[f] = Lowest();
				}

				var parent = hips.parent != null ? hips.parent : instance.transform;
				var offsets = new Vector3[frames + 1];
				for (int f = 0; f <= frames; f++)
				{
					// 3-tap smoothing so switching the lowest point doesn't jitter the body; never above the raw
					// lowest point, so nothing sinks through the floor.
					float smooth = (lows[Mathf.Max(0, f - 1)] + 2f * lows[f] + lows[Mathf.Min(frames, f + 1)]) * 0.25f;
					offsets[f] = parent.InverseTransformVector(new Vector3(0f, floor - Mathf.Min(smooth, lows[f]), 0f));
				}

				foreach (var (axis, binding) in hipsBindings.Select(kv => (kv.Key, kv.Value)))
				{
					int ax = axis - 'x';
					var values = new float[frames + 1];
					for (int f = 0; f <= frames; f++) values[f] = (src[axis]?.Evaluate(f / fps) ?? 0f) + offsets[f][ax];
					AnimationUtility.SetEditorCurve(clip, binding, BakedCurve(values, fps));
				}

				if (flatten)
				{
					for (int s = 0; s < sides.Length; s++)
					{
						var rots = footRots[s];
						for (int f = 1; f <= frames; f++)
							if (Quaternion.Dot(rots[f - 1], rots[f]) < 0f) rots[f] = new Quaternion(-rots[f].x, -rots[f].y, -rots[f].z, -rots[f].w);
						string path = AnimationUtility.CalculateTransformPath(sides[s].foot, instance.transform);
						foreach (var b in AnimationUtility.GetCurveBindings(clip).Where(b => b.path == path && b.propertyName.StartsWith("localEulerAngles")))
							AnimationUtility.SetEditorCurve(clip, b, null); // replaced by the quaternion curves below
						for (int i = 0; i < 4; i++)
						{
							var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[i]);
							int component = i;
							AnimationUtility.SetEditorCurve(clip, binding, BakedCurve(rots.Select(q => q[component]).ToArray(), fps));
						}
					}
				}

				string note = $"GroundFeet lowest point {lows.Min() - floor:0.###}..{lows.Max() - floor:0.###} above floor → 0 ({frames + 1} frames, {(smr != null ? "skin" : "bones")})";
				if (flatten) note += $", feet flattened (max correction {maxFix:0.#}°)";
				return note;
			}
			finally
			{
				Object.DestroyImmediate(instance);
				Object.DestroyImmediate(baked);
			}
		}

		private static AnimationCurve BakedCurve(float[] values, float fps)
		{
			var curve = new AnimationCurve(values.Select((v, f) => new Keyframe(f / fps, v)).ToArray());
			for (int k = 0; k < curve.length; k++)
			{
				AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
				AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
			}
			return curve;
		}

		private static string BlendLoopSeam(AnimationClip clip, int n, float dt)
		{
			float end = clip.length;
			var bindings = AnimationUtility.GetCurveBindings(clip);
			var curves = bindings.ToDictionary(b => b, b => AnimationUtility.GetEditorCurve(clip, b));
			float Ease(int k) { float s = k / (float)(n + 1); return s * s * (3f - 2f * s); }

			// Rotations are blended as quaternions (slerp along the short arc), everything else per curve.
			var quatGroups = bindings.Where(b => b.propertyName.StartsWith("m_LocalRotation."))
				.GroupBy(b => (b.path, b.type))
				.Where(g => g.Count() == 4)
				.ToList();
			var handled = new HashSet<EditorCurveBinding>(quatGroups.SelectMany(g => g));
			var added = bindings.ToDictionary(b => b, _ => new List<Keyframe>());

			foreach (var g in quatGroups)
			{
				var c = "xyzw".Select(ch => g.First(b => b.propertyName[^1] == ch)).ToArray();
				Quaternion Q(float t) => new(curves[c[0]].Evaluate(t), curves[c[1]].Evaluate(t), curves[c[2]].Evaluate(t), curves[c[3]].Evaluate(t));
				Quaternion qa = Q(end), qb = Q(0f);
				if (Quaternion.Dot(qa, qb) < 0f) qb = new Quaternion(-qb.x, -qb.y, -qb.z, -qb.w);
				for (int k = 1; k <= n + 1; k++)
				{
					var q = k == n + 1 ? Q(0f) : Quaternion.Slerp(qa, qb, Ease(k));
					// Keep the sign continuous with the previous key so the curve doesn't flip through zero.
					var prev = k == 1 ? qa : new Quaternion(added[c[0]][^1].value, added[c[1]][^1].value, added[c[2]][^1].value, added[c[3]][^1].value);
					if (Quaternion.Dot(prev, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
					for (int i = 0; i < 4; i++) added[c[i]].Add(new Keyframe(end + k * dt, q[i]));
				}
			}

			foreach (var b in bindings.Where(b => !handled.Contains(b)))
			{
				var curve = curves[b];
				float va = curve.Evaluate(end), vb = curve.Evaluate(0f);
				bool angle = b.propertyName.StartsWith("localEulerAngles");
				for (int k = 1; k <= n + 1; k++)
					added[b].Add(new Keyframe(end + k * dt, angle ? Mathf.LerpAngle(va, vb, Ease(k)) : Mathf.Lerp(va, vb, Ease(k))));
			}

			float maxJump = 0f;
			foreach (var b in bindings)
			{
				var curve = curves[b];
				if (b.propertyName.StartsWith("m_LocalPosition."))
					maxJump = Mathf.Max(maxJump, Mathf.Abs(curve.Evaluate(end) - curve.Evaluate(0f)));
				int first = curve.length;
				foreach (var key in added[b]) curve.AddKey(key);
				for (int k = Mathf.Max(0, first - 1); k < curve.length; k++)
				{
					AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
					AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
				}
				AnimationUtility.SetEditorCurve(clip, b, curve);
			}
			return $"loop seam blended over {n} in-between frames + closing frame (max local position jump was {maxJump:0.###})";
		}

		/// <summary>
		/// A clip with the legs and hips of <paramref name="legs"/> (looping) and everything above mixamorig:Spine from
		/// <paramref name="upper"/>, e.g. a swing on the run. It lasts the number of leg cycles closest to the upper clip, which is
		/// stretched to fit, so it can start and end on a cycle's border without a snap. The torso keeps its orientation
		/// in the character's space (not relative to the swaying hips) and eases in and out of the legs clip.
		/// </summary>
		private static AnimationClip ComposeUpperBody(GameObject model, AnimationClip legs, AnimationClip upper, string outPath)
		{
			const float fps = 30f, ease = 0.16f;
			var instance = Object.Instantiate(model);
			instance.hideFlags = HideFlags.HideAndDontSave;
			try
			{
				instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				var bones = instance.GetComponentsInChildren<Transform>(true).Where(t => t != instance.transform).ToArray();
				var hips = bones.FirstOrDefault(t => t.name == HipsBone);
				var spine = bones.FirstOrDefault(t => t.name == "mixamorig:Spine");
				if (hips == null || spine == null) { Debug.LogError($"{Log} {model.name}: no {HipsBone} / mixamorig:Spine bones."); return null; }

				int cycles = Mathf.Max(1, Mathf.RoundToInt(upper.length / legs.length));
				float length = cycles * legs.length;
				int frames = Mathf.Max(2, Mathf.RoundToInt(length * fps));
				var rotations = bones.Select(_ => new Quaternion[frames + 1]).ToArray();
				var hipsPos = new Vector3[frames + 1];
				for (int f = 0; f <= frames; f++)
				{
					float t = length * f / frames;
					float edge = Mathf.Min(t, length - t);
					float weight = Mathf.SmoothStep(0f, 1f, edge / ease);

					upper.SampleAnimation(instance, upper.length * f / frames);
					var upperLocal = bones.Select(b => b.localRotation).ToArray();
					Quaternion upperSpine = spine.rotation;
					legs.SampleAnimation(instance, f == frames ? 0f : Mathf.Repeat(t, legs.length));
					hipsPos[f] = hips.localPosition;
					Quaternion spineLocal = Quaternion.Inverse(spine.parent.rotation) * Quaternion.Slerp(spine.rotation, upperSpine, weight);
					for (int i = 0; i < bones.Length; i++)
					{
						var q = bones[i] == spine ? spineLocal
							: bones[i].IsChildOf(spine) ? Quaternion.Slerp(bones[i].localRotation, upperLocal[i], weight)
							: bones[i].localRotation;
						if (f > 0 && Quaternion.Dot(rotations[i][f - 1], q) < 0f) // no sign flips inside the curves
							q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
						rotations[i][f] = q;
					}
				}

				var clip = new AnimationClip { frameRate = fps, name = Path.GetFileNameWithoutExtension(outPath) };
				var animated = new HashSet<string>(AnimationUtility.GetCurveBindings(legs).Concat(AnimationUtility.GetCurveBindings(upper))
					.Where(b => b.type == typeof(Transform)).Select(b => b.path));
				float rate = frames / length;
				for (int i = 0; i < bones.Length; i++)
				{
					string path = AnimationUtility.CalculateTransformPath(bones[i], instance.transform);
					if (!animated.Contains(path)) continue;
					for (int c = 0; c < 4; c++)
					{
						int axis = c, bone = i;
						AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[c]),
							BakedCurve(Enumerable.Range(0, frames + 1).Select(f => rotations[bone][f][axis]).ToArray(), rate));
					}
					if (bones[i] != hips) continue;
					for (int c = 0; c < 3; c++)
					{
						int axis = c;
						AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + "xyz"[c]),
							BakedCurve(hipsPos.Select(v => v[axis]).ToArray(), rate));
					}
				}
				clip = SaveClipAsset(clip, outPath);
				Debug.Log($"{Log} {outPath}: upper body of '{upper.name}' ({upper.length:0.##}s) over {cycles} cycle(s) of '{legs.name}' " +
				          $"({legs.length:0.##}s), length {clip.length:0.##}s.", clip);
				return clip;
			}
			finally
			{
				Object.DestroyImmediate(instance);
			}
		}

		private static AnimationClip SaveClipAsset(AnimationClip copy, string outPath)
		{
			var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
			if (existing != null)
			{
				EditorUtility.CopySerialized(copy, existing);
				existing.name = copy.name;
				EditorUtility.SetDirty(existing);
				Object.DestroyImmediate(copy);
				copy = existing;
			}
			else
			{
				AssetDatabase.CreateAsset(copy, outPath);
			}
			AssetDatabase.SaveAssets();
			return copy;
		}

		private static string LastSegment(string path)
		{
			int i = path.LastIndexOf('/');
			return i >= 0 ? path.Substring(i + 1) : path;
		}

		/// <summary>Generic clips bind by transform path — warn if the animation FBX hierarchy doesn't match the model.</summary>
		internal static void ValidateBindings(GameObject model, AnimationClip clip)
		{
			int missing = 0, total = 0;
			string example = null;
			foreach (var path in AnimationUtility.GetCurveBindings(clip).Select(x => x.path).Distinct())
			{
				total++;
				if (path.Length > 0 && model.transform.Find(path) == null) { missing++; example ??= path; }
			}
			// Hips height must match the model's bind pose (same units) — a 10x+ mismatch means a scale problem.
			var hips = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == HipsBone);
			var hipsBinding = AnimationUtility.GetCurveBindings(clip)
				.FirstOrDefault(b => b.type == typeof(Transform) && LastSegment(b.path) == HipsBone && b.propertyName == "m_LocalPosition.y");
			if (hips != null && hipsBinding.path != null)
			{
				float clipY = Mathf.Abs(AnimationUtility.GetEditorCurve(clip, hipsBinding)?.Evaluate(0f) ?? 0f);
				float modelY = Mathf.Abs(hips.localPosition.y);
				if (clipY > 0.0001f && modelY > 0.0001f && (clipY / modelY > 3f || modelY / clipY > 3f))
					Debug.LogWarning($"{Log} Clip '{clip.name}': hips height {clipY:0.###} vs model {modelY:0.###} — unit/scale mismatch, the body will sink or float.", clip);
			}

			if (missing > 0)
				Debug.LogWarning($"{Log} Clip '{clip.name}': {missing}/{total} bone paths missing on the model (e.g. '{example}') — those bones won't animate.", clip);
			else
				Debug.Log($"{Log} Clip '{clip.name}' binds all {total} paths.");
		}

		internal static AnimatorController SetupController(string path, List<(string state, AnimationClip clip)> states)
		{
			var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path)
			                 ?? AnimatorController.CreateAnimatorControllerAtPath(path);

			var sm = controller.layers[0].stateMachine;
			foreach (var s in sm.states.ToArray())
				sm.RemoveState(s.state);

			AnimatorState first = null, idle = null;
			for (int i = 0; i < states.Count; i++)
			{
				// State names must match AnimationType names — used by SimpleAnimator and the VAT baker.
				var st = sm.AddState(states[i].state, new Vector3(300, i * 80, 0));
				st.motion = states[i].clip;
				first ??= st;
				if (states[i].state == "idle") idle = st;
			}
			sm.defaultState = idle ?? first;

			EditorUtility.SetDirty(controller);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Controller {path}: {string.Join(", ", states.Select(s => s.state))}.", controller);
			return controller;
		}

		// --- Prefab -----------------------------------------------------------------------------------

		private static bool SetupPrefab(MobModelSetupPreset p, GameObject modelAsset, string visualName, AnimatorController controller,
			List<(string state, AnimationClip clip)> states)
		{
			string prefabPath = AssetDatabase.GetAssetPath(p.Prefab);
			StripMissingNestedPrefabs(prefabPath);
			GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
			try
			{
				var mob = root.GetComponent<Mob>();
				if (mob == null) { Debug.LogError($"{Log} {prefabPath} has no Mob component."); return false; }

				// Old visuals: the child owning the SimpleAnimator, a child with our visual name, or a nested
				// prefab whose source asset is gone (e.g. the FBX was replaced).
				var old = new List<GameObject>();
				var oldAnimator = root.GetComponentInChildren<SimpleAnimator>(true);
				if (oldAnimator != null && oldAnimator.gameObject != root) old.Add(oldAnimator.gameObject);
				foreach (Transform child in root.transform)
					if (child.name == visualName || PrefabUtility.IsPrefabAssetMissing(child.gameObject))
						if (!old.Contains(child.gameObject)) old.Add(child.gameObject);

				float targetHeight = p.TargetHeight;
				int siblingIndex = -1;
				foreach (var go in old)
				{
					if (targetHeight <= 0f) targetHeight = MeasureHeight(go);
					if (siblingIndex < 0 && go.transform.parent == root.transform) siblingIndex = go.transform.GetSiblingIndex();
				}
				if (targetHeight <= 0.01f && p.HeightReference != null)
				{
					var tmp = Object.Instantiate(p.HeightReference);
					tmp.hideFlags = HideFlags.HideAndDontSave;
					targetHeight = MeasureHeight(tmp);
					Object.DestroyImmediate(tmp);
					Debug.Log($"{Log} Height taken from reference '{p.HeightReference.name}': {targetHeight:0.###}.");
				}

				// Keep a hand-tuned weapon pose across re-runs (the weapon lives under the old visual's hand bone).
				(Vector3 pos, Quaternion rot, Vector3 scale)? weaponPose = null;
				foreach (var go in old)
				{
					var w = go.GetComponentInChildren<WeaponModel>(true);
					if (w != null) { weaponPose = (w.transform.localPosition, w.transform.localRotation, w.transform.localScale); break; }
				}

				foreach (var go in old)
				{
					Debug.Log($"{Log} Removing old visual '{go.name}'.");
					Object.DestroyImmediate(go);
				}

				foreach (var name in p.RemoveObjects.Where(n => !string.IsNullOrEmpty(n)))
				{
					var t = root.transform.Find(name);
					if (t == null) continue;
					Debug.Log($"{Log} Removing '{name}' (RemoveObjects).");
					Object.DestroyImmediate(t.gameObject);
				}
				foreach (var name in p.HideRenderers.Where(n => !string.IsNullOrEmpty(n)))
				{
					var t = root.transform.Find(name);
					if (t == null) continue;
					foreach (var r in t.GetComponents<Renderer>()) r.enabled = false;
					Debug.Log($"{Log} Renderers on '{name}' disabled (HideRenderers); its collider stays.");
				}

				var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
				visual.name = visualName;
				if (siblingIndex >= 0) visual.transform.SetSiblingIndex(siblingIndex);
				visual.transform.localPosition = Vector3.zero;
				visual.transform.localRotation = Quaternion.identity;
				visual.transform.localScale = Vector3.one;

				// Match the previous height so the collider, health bar and HitRadius stay valid.
				float nativeHeight = MeasureHeight(visual);
				float scale = targetHeight > 0.01f && nativeHeight > 0.0001f ? targetHeight / nativeHeight : 1f;
				if (targetHeight <= 0.01f)
					Debug.LogWarning($"{Log} No target height (no old visual, no TargetHeight/HeightReference) — scale left at 1.");
				visual.transform.localScale = Vector3.one * scale;
				Debug.Log($"{Log} Native height {nativeHeight:0.###}, target {targetHeight:0.###} → visual scale {scale:0.####}.");

				var b = ComputeBounds(visual);
				if (b.size.y < b.size.z || b.size.y < b.size.x)
					Debug.LogWarning($"{Log} Bounds look lying down ({b.size}); check FBX axis conversion.");

				if (p.MaterialOverride != null)
				{
					foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
						r.sharedMaterials = Enumerable.Repeat(p.MaterialOverride, r.sharedMaterials.Length).ToArray();
					Debug.Log($"{Log} Visual renderers use MaterialOverride '{p.MaterialOverride.name}'.");
				}

				var animator = visual.GetComponent<Animator>();
				if (animator == null) animator = visual.AddComponent<Animator>();
				animator.runtimeAnimatorController = controller;
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

				var simple = visual.GetComponent<SimpleAnimator>();
				if (simple == null) simple = visual.AddComponent<SimpleAnimator>();
				var so = new SerializedObject(simple);
				so.FindProperty("_animator").objectReferenceValue = animator;
				so.FindProperty("_defaultAnimationName").stringValue = controller.layers[0].stateMachine.defaultState.name;
				so.ApplyModifiedPropertiesWithoutUndo();

				var mso = new SerializedObject(mob);
				mso.FindProperty("_animator").objectReferenceValue = simple;
				var alignClip = states.FirstOrDefault(s => s.state == p.WeaponAlignState).clip;
				mso.FindProperty("_weapon").objectReferenceValue = AttachWeapon(p, visual, weaponPose, alignClip);
				mso.ApplyModifiedPropertiesWithoutUndo();

				var skinned = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
				int verts = skinned.Sum(s => s.sharedMesh != null ? s.sharedMesh.vertexCount : 0);
				int tris = skinned.Sum(s => s.sharedMesh != null ? (int)(s.sharedMesh.GetIndexCount(0) / 3) : 0);
				if (skinned.Length != 1)
					Debug.LogWarning($"{Log} Model has {skinned.Length} SkinnedMeshRenderers; the VAT baker only bakes the first one.");
				Debug.Log($"{Log} Mesh: {verts} verts, ~{tris} tris (VAT budget for mass mobs: ≤ ~5k tris).");

				PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
				Debug.Log($"{Log} Prefab {prefabPath} saved with visual '{visualName}'.");
				return true;
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		/// <summary>
		/// Instantiates the preset's weapon under the hand bone. The bone sits under the import-scaled visual, so the
		/// local scale is divided by the bone's lossy scale to get WeaponScale in world units. A pose captured from
		/// the previous run (hand-tuned in the prefab) wins over the preset's initial offsets.
		/// </summary>
		private static WeaponModel AttachWeapon(MobModelSetupPreset p, GameObject visual, (Vector3 pos, Quaternion rot, Vector3 scale)? keptPose,
			AnimationClip alignClip)
		{
			if (p.WeaponPrefab == null) return null;

			var bone = visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == p.WeaponBone);
			if (bone == null)
			{
				Debug.LogError($"{Log} Weapon bone '{p.WeaponBone}' not found on the model — weapon not attached.");
				return null;
			}

			var weapon = (WeaponModel)PrefabUtility.InstantiatePrefab(p.WeaponPrefab, bone);
			if (keptPose.HasValue)
			{
				weapon.transform.localPosition = keptPose.Value.pos;
				weapon.transform.localRotation = keptPose.Value.rot;
				weapon.transform.localScale = keptPose.Value.scale;
				Debug.Log($"{Log} Weapon '{weapon.name}' re-attached to '{bone.name}' with the previous (tuned) pose.");
			}
			else
			{
				float boneScale = Mathf.Max(bone.lossyScale.x, 0.0001f);
				weapon.transform.localScale = Vector3.one * (p.WeaponScale / boneScale);

				if (alignClip != null)
				{
					// Pose the body in the align clip's first frame, then point the barrel along the character's
					// forward (prefab root +Z), level with the ground, grip at the bone + offset. The local pose under
					// the bone is what's stored, so it follows the hand in every other clip.
					var root = visual.transform.parent;
					AnimationMode.StartAnimationMode();
					try
					{
						AnimationMode.BeginSampling();
						AnimationMode.SampleAnimationClip(visual, alignClip, 0f);
						AnimationMode.EndSampling();

						Vector3 fwd = root != null ? root.forward : Vector3.forward;
						Quaternion worldRot = Quaternion.LookRotation(fwd, Vector3.up);
						Vector3 worldPos = bone.position + worldRot * p.WeaponLocalPosition;
						weapon.transform.localRotation = Quaternion.Inverse(bone.rotation) * worldRot;
						weapon.transform.localPosition = bone.InverseTransformPoint(worldPos);
					}
					finally
					{
						AnimationMode.StopAnimationMode();
					}
					Debug.Log($"{Log} Weapon '{weapon.name}' attached to '{bone.name}', aligned to '{alignClip.name}' frame 0 (tune in the prefab if needed, re-runs keep it).");
				}
				else
				{
					weapon.transform.localPosition = p.WeaponLocalPosition / boneScale;
					weapon.transform.localRotation = Quaternion.Euler(p.WeaponLocalEuler);
					Debug.Log($"{Log} Weapon '{weapon.name}' attached to '{bone.name}' with WeaponLocalEuler (no align clip) — tune it in the prefab.");
				}
			}

			if (weapon.Muzzle == null)
				Debug.LogWarning($"{Log} Weapon '{weapon.name}' has no Muzzle — shots fall back to the config offsets.", weapon);
			return weapon;
		}

		private static float MeasureHeight(GameObject go) => ComputeBounds(go).size.y;

		private static Bounds ComputeBounds(GameObject go)
		{
			// Body only: a held weapon must not change the measured height between re-runs.
			var renderers = go.GetComponentsInChildren<Renderer>(true)
				.Where(r => r.GetComponentInParent<WeaponModel>(true) == null)
				.ToArray();
			if (renderers.Length == 0) return default;
			var b = renderers[0].bounds;
			for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
			return b;
		}

		// --- Configs ----------------------------------------------------------------------------------

		private static void AssignConfigs(MobModelSetupPreset p, CrowdAnimationLibrary baseLibrary,
			Dictionary<Headwear, CrowdAnimationLibrary> helmeted)
		{
			foreach (var config in p.Configs.Where(c => c != null))
			{
				if (config.Prefab != p.Prefab)
					Debug.LogWarning($"{Log} Config '{config.name}' uses prefab '{(config.Prefab ? config.Prefab.name : "none")}', not '{p.Prefab.name}' — the VAT won't match its colliders.", config);

				if (baseLibrary == null) continue;
				var library = config.Headwear != null && helmeted.TryGetValue(config.Headwear, out var h) ? h : baseLibrary;
				var so = new SerializedObject(config);
				so.FindProperty("_crowdLibrary").objectReferenceValue = library;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(config);
				Debug.Log($"{Log} {config.name}.CrowdLibrary = {library.name}.", config);
			}
		}
	}
}
