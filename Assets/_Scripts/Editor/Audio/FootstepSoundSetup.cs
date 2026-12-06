using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Footstep / crowd-run sounds (Docs/FootstepsFeature.md).
	/// Import: step_*.wav (Assets/_Sounds/Footsteps) → mono ADPCM, decompressed on load (short, many, played often:
	/// no decoding cost at play time); crowd loops (Assets/_Sounds/Crowd) → mono Vorbis compressed in memory.
	/// Tools ▸ Crowds ▸ Setup Footstep Sounds: fills SoundHolder.Footsteps (one set per surface from the step_&lt;surface&gt;_NN
	/// names, loudness-matched volumes) and SoundHolder.CrowdRun (the two loops). Clips come from
	/// ArtSource/make_footstep_sounds.py.
	/// </summary>
	public sealed class FootstepSoundSetup : AssetPostprocessor
	{
		private const string StepsFolder = "Assets/_Sounds/Footsteps";
		private const string CrowdFolder = "Assets/_Sounds/Crowd";
		private const string SoundHolderPath = "Assets/_Data/SoundHolder.asset";

		// Per-surface volume: evens out the recordings' loudness (RMS -23..-31 dB) plus a little character.
		private static readonly Dictionary<FootstepSurface, (float volume, float pitch)> Mix = new()
		{
			[FootstepSurface.Concrete] = (1f, 1f),
			[FootstepSurface.Tile] = (1.1f, 1f),
			[FootstepSurface.Grass] = (0.55f, 1f),
			[FootstepSurface.Gravel] = (0.5f, 1.05f),
			[FootstepSurface.Wood] = (0.5f, 0.95f),
			[FootstepSurface.Water] = (0.85f, 1f),
			[FootstepSurface.Ice] = (0.85f, 1f),
		};

		private void OnPreprocessAudio()
		{
			bool step = assetPath.StartsWith(StepsFolder + "/", StringComparison.Ordinal);
			bool loop = assetPath.StartsWith(CrowdFolder + "/", StringComparison.Ordinal);
			if (!step && !loop)
				return;
			var importer = (AudioImporter)assetImporter;
			importer.forceToMono = true;
			importer.loadInBackground = false;
			var settings = importer.defaultSampleSettings;
			if (step)
			{
				settings.loadType = AudioClipLoadType.DecompressOnLoad;
				settings.compressionFormat = AudioCompressionFormat.ADPCM;
			}
			else
			{
				settings.loadType = AudioClipLoadType.CompressedInMemory;
				settings.compressionFormat = AudioCompressionFormat.Vorbis;
				settings.quality = 0.5f;
			}
			settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
			importer.defaultSampleSettings = settings;
		}

		[MenuItem("Tools/Crowds/Setup Footstep Sounds")]
		public static void Setup()
		{
			var holder = AssetDatabase.LoadAssetAtPath<SoundHolder>(SoundHolderPath);
			if (holder == null)
			{
				Debug.LogError($"[Footsteps] {SoundHolderPath} not found.");
				return;
			}

			var bySurface = new SortedDictionary<FootstepSurface, List<AudioClip>>();
			foreach (var guid in AssetDatabase.FindAssets("t:AudioClip step_", new[] { StepsFolder }))
			{
				var path = AssetDatabase.GUIDToAssetPath(guid);
				var name = System.IO.Path.GetFileNameWithoutExtension(path); // step_concrete_01
				var parts = name.Split('_');
				if (parts.Length < 3 || !Enum.TryParse(parts[1], true, out FootstepSurface surface))
					continue;
				if (!bySurface.TryGetValue(surface, out var list))
					bySurface[surface] = list = new List<AudioClip>();
				list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
			}

			var so = new SerializedObject(holder);
			var surfaces = so.FindProperty("_footsteps.Surfaces");
			surfaces.arraySize = bySurface.Count;
			int i = 0;
			foreach (var pair in bySurface)
			{
				var clips = pair.Value.OrderBy(c => c.name).ToList();
				var element = surfaces.GetArrayElementAtIndex(i++);
				element.FindPropertyRelative("Surface").enumValueIndex = Array.IndexOf(Enum.GetValues(typeof(FootstepSurface)), pair.Key);
				var mix = Mix.TryGetValue(pair.Key, out var m) ? m : (1f, 1f);
				element.FindPropertyRelative("Volume").floatValue = mix.Item1;
				element.FindPropertyRelative("Pitch").floatValue = mix.Item2;
				var array = element.FindPropertyRelative("Clips");
				array.arraySize = clips.Count;
				for (int c = 0; c < clips.Count; c++)
					array.GetArrayElementAtIndex(c).objectReferenceValue = clips[c];
			}
			so.FindProperty("_crowdRun.RunnerLoop").objectReferenceValue =
				AssetDatabase.LoadAssetAtPath<AudioClip>(CrowdFolder + "/zombie_run_loop.wav");
			so.FindProperty("_crowdRun.CrowdLoop").objectReferenceValue =
				AssetDatabase.LoadAssetAtPath<AudioClip>(CrowdFolder + "/crowd_run_loop.wav");
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(holder);
			AssetDatabase.SaveAssets();
			Debug.Log("[Footsteps] " + string.Join(", ", bySurface.Select(p => $"{p.Key} {p.Value.Count}")) +
			          $" → {SoundHolderPath}");
		}

		/// <summary>Batch mode: -executeMethod Crowds.EditorTools.FootstepSoundSetup.SetupFromCommandLine</summary>
		public static void SetupFromCommandLine()
		{
			AssetDatabase.ImportAsset(StepsFolder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
			AssetDatabase.ImportAsset(CrowdFolder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
			Setup();
			FootstepSurfaceBaker.BakeAll();
			PerkConfigBuilder.Build();
		}
	}
}
