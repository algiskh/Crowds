using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Android builds (Docs/tasks/T-002.md). <see cref="ApplySettings"/> pins the player settings a phone build needs
	/// (preloader scene first, landscape only, package id, IL2CPP + ARM64, min API 25, launcher icons) — run by every build, so a stale
	/// ProjectSettings can't slip into an APK. Builds go to Builds/Android (git-ignored).
	///
	/// Command line (no open Editor on the project):
	///   Unity.exe -batchmode -quit -projectPath &lt;repo&gt; -executeMethod Crowds.EditorTools.AndroidBuild.BuildFromCommandLine
	///             [-release] [-aab] [-store googleplay|rustore]
	/// Store: a release AAB is for Google Play, a release APK for RuStore, a development build for none; -store overrides it.
	/// Exit code 0 = built, 1 = failed (details in the Editor log).
	/// </summary>
	internal static class AndroidBuild
	{
		// Package id is permanent once the app is on Google Play — change it here before the first upload.
		private const string PackageId = "com.misharee.crowds";
		private const string CompanyName = "Misharee";
		private const string OutputFolder = "Builds/Android";

		// App icon = the loading-screen badge (Resources/UI/LoadingSpinner.png), made by ArtSource/make_app_icon.py.
		private const string IconFolder = "Assets/Sprites/AppIcon";
		private const string IconLegacy = IconFolder + "/AppIcon_Legacy.png";
		private const string IconRound = IconFolder + "/AppIcon_Round.png";
		private const string IconBackground = IconFolder + "/AppIcon_Adaptive_Background.png";
		private const string IconForeground = IconFolder + "/AppIcon_Adaptive_Foreground.png";

		// Scene 0 is what the app boots into.
		private static readonly string[] Scenes = { PreloaderBuilder.ScenePath, "Assets/Scenes/MainMenu.unity", "Assets/Scenes/SampleScene.unity", CallCutsceneBuilder.ScenePath, DinerCutsceneBuilder.ScenePath, NightShiftCutsceneBuilder.ScenePath,
			CounterCutsceneBuilder.Scene(1), CounterCutsceneBuilder.Scene(2), CounterCutsceneBuilder.Scene(3), CounterCutsceneBuilder.Scene(4), RoofCutsceneBuilder.ScenePath, KeysCutsceneBuilder.ScenePath, DoseCutsceneBuilder.ScenePath };

		[MenuItem("Tools/Crowds/Android/Apply Android Settings", priority = 0)]
		internal static void ApplySettings()
		{
			PlayerSettings.companyName = CompanyName;
			PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
			PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
			PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
			if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel25)
				PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;

			// GPU time in HitchMonitor's [Perf] summary (FrameTimingManager); negligible cost.
			PlayerSettings.enableFrameTimingStats = true;

			// Landscape only, either way up (the twin-stick layout makes no sense in portrait).
			PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
			PlayerSettings.allowedAutorotateToPortrait = false;
			PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
			PlayerSettings.allowedAutorotateToLandscapeLeft = true;
			PlayerSettings.allowedAutorotateToLandscapeRight = true;

			PreloaderBuilder.RefreshReferences();
			ApplyScenes();
			ApplySplash();

			ApplyIcons();

			AssetDatabase.SaveAssets();
			Debug.Log($"[AndroidBuild] Android settings applied: {PackageId}, IL2CPP ARM64, landscape, scene 0 = {Scenes[0]}.");
		}

		/// <summary>Unity's splash in the colour of the loading curtain: no flash between it and the preloader.</summary>
		internal static void ApplySplash() => PlayerSettings.SplashScreen.backgroundColor = NeonPalette.Background;

		/// <summary>Build scenes: the preloader first, then the menu, gameplay, the cutscenes, any other scenes after them in their current order.</summary>
		internal static void ApplyScenes()
		{
			var scenes = new List<EditorBuildSettingsScene>();
			foreach (var path in Scenes)
			{
				if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
					Debug.LogError($"[AndroidBuild] Scene {path} not found.");
				else
					scenes.Add(new EditorBuildSettingsScene(path, true));
			}
			foreach (var scene in EditorBuildSettings.scenes)
				if (Array.IndexOf(Scenes, scene.path) < 0)
					scenes.Add(scene);
			EditorBuildSettings.scenes = scenes.ToArray();
		}

		/// <summary>
		/// Android launcher icons: adaptive (background + foreground layers, Android 8+), round and legacy, every
		/// density slot filled from one source each (Unity scales them down).
		/// </summary>
		private static void ApplyIcons()
		{
			var legacy = LoadIcon(IconLegacy);
			var round = LoadIcon(IconRound);
			var background = LoadIcon(IconBackground);
			var foreground = LoadIcon(IconForeground);
			if (legacy == null || round == null || background == null || foreground == null)
			{
				Debug.LogError($"[AndroidBuild] App icons missing in {IconFolder} — run `py -I ArtSource/make_app_icon.py`.");
				return;
			}
			SetIcons(AndroidPlatformIconKind.Legacy, legacy);
			SetIcons(AndroidPlatformIconKind.Round, round);
			SetIcons(AndroidPlatformIconKind.Adaptive, background, foreground); // layer 0 = background, 1 = foreground
		}

		private static void SetIcons(PlatformIconKind kind, params Texture2D[] layers)
		{
			var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
			foreach (var icon in icons)
				icon.SetTextures(layers);
			PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
		}

		// Icon sources stay lossless (Unity resizes them per density at build time).
		private static Texture2D LoadIcon(string path)
		{
			if (AssetImporter.GetAtPath(path) == null)
				AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
			if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
				return null;
			if (importer.textureType != TextureImporterType.Default || importer.mipmapEnabled ||
			    importer.textureCompression != TextureImporterCompression.Uncompressed ||
			    importer.npotScale != TextureImporterNPOTScale.None || !importer.alphaIsTransparency)
			{
				importer.textureType = TextureImporterType.Default;
				importer.mipmapEnabled = false;
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.npotScale = TextureImporterNPOTScale.None;
				importer.alphaIsTransparency = true;
				importer.maxTextureSize = 512;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		[MenuItem("Tools/Crowds/Build Android", priority = 0)]
		private static void BuildDevelopmentApk() => BuildInteractive(release: false, appBundle: false);

		[MenuItem("Tools/Crowds/Android/Build Release APK", priority = 20)]
		private static void BuildReleaseApk() => BuildInteractive(release: true, appBundle: false);

		/// <summary>Development APK with the contents of the Google Play build (no Yandex Ads), to check it on a phone.</summary>
		[MenuItem("Tools/Crowds/Android/Build Google Play Test APK", priority = 22)]
		private static void BuildGooglePlayTestApk() =>
			BuildInteractive(release: false, appBundle: false, AndroidStore.GooglePlay);

		[MenuItem("Tools/Crowds/Android/Build Release AAB (Google Play)", priority = 21)]
		private static void BuildReleaseAab() => BuildInteractive(release: true, appBundle: true);

		private static void BuildInteractive(bool release, bool appBundle, AndroidStore? store = null)
		{
			if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
			    !EditorUtility.DisplayDialog("Build Android",
				    "The active platform is not Android. Switching reimports the textures for Android (can take a while " +
				    "the first time). Continue?", "Switch and build", "Cancel"))
				return;
			if (appBundle && !PlayerSettings.Android.useCustomKeystore &&
			    !EditorUtility.DisplayDialog("Build Android",
				    "No release keystore is set (Player Settings ▸ Publishing Settings): the AAB will be debug-signed and " +
				    "Google Play will reject it. Build anyway?", "Build", "Cancel"))
				return;

			var report = Build(release, appBundle, store);
			if (report != null && report.summary.result == BuildResult.Succeeded)
				EditorUtility.RevealInFinder(report.summary.outputPath);
		}

		/// <summary>Batch-mode entry point (see the class summary). Flags: -release, -aab, -store googleplay|rustore.</summary>
		public static void BuildFromCommandLine()
		{
			var args = Environment.GetCommandLineArgs();
			bool release = Array.IndexOf(args, "-release") >= 0;
			bool aab = Array.IndexOf(args, "-aab") >= 0;
			BuildReport report = null;
			try
			{
				AndroidStore? store = null;
				int storeArg = Array.IndexOf(args, "-store");
				if (storeArg >= 0)
					store = (AndroidStore)Enum.Parse(typeof(AndroidStore), args[storeArg + 1], ignoreCase: true);
				report = Build(release, aab, store);
			}
			catch (Exception e)
			{
				Debug.LogException(e);
			}
			EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
		}

		internal static BuildReport Build(bool release, bool appBundle, AndroidStore? storeOverride = null)
		{
			var store = storeOverride ?? (!release ? AndroidStore.None : appBundle ? AndroidStore.GooglePlay : AndroidStore.RuStore);
			if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
			    !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
			{
				Debug.LogError("[AndroidBuild] Could not switch to Android — is the Android Build Support module installed?");
				return null;
			}
			ApplySettings();

			EditorUserBuildSettings.buildAppBundle = appBundle;
			EditorUserBuildSettings.development = !release;
			Directory.CreateDirectory(OutputFolder);
			string file = $"Crowds-{PlayerSettings.bundleVersion}-{PlayerSettings.Android.bundleVersionCode}" +
			              $"{(release ? "" : "-dev")}.{(appBundle ? "aab" : "apk")}";

			bool adsTest = !release && !appBundle && Array.IndexOf(Environment.GetCommandLineArgs(), "-adsTest") >= 0;
			if (adsTest)
				file = "Crowds-RSYA-test.apk";
			else if (!release && store != AndroidStore.None)
				file = file.Replace("-dev", "-dev-" + store.ToString().ToLowerInvariant());
			var scenes = new List<string>();
			foreach (var scene in EditorBuildSettings.scenes)
				if (scene.enabled)
					scenes.Add(scene.path);

			var options = new BuildPlayerOptions
			{
				scenes = scenes.ToArray(),
				locationPathName = Path.Combine(OutputFolder, file),
				target = BuildTarget.Android,
				targetGroup = BuildTargetGroup.Android,
				// Development: profiler attachable, readable stack traces; the HitchMonitor log works on device.
				// No ConnectWithProfiler: the player then looks for this PC while starting, and without adb that can hold
				// a black screen for minutes. Attach from the Profiler window instead (its target list).
				options = release ? BuildOptions.None : BuildOptions.Development,
				extraScriptingDefines = AndroidStoreBuild.Defines(store),
			};

			BuildReport report;
			string name = PlayerSettings.productName;
			try
			{
				if (adsTest)
				{
					PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId + ".adtest");
					PlayerSettings.productName = "Crowds RSYA Test";
				}
				AndroidStoreBuild.Current = store;
				report = BuildPipeline.BuildPlayer(options);
			}
			finally
			{
				AndroidStoreBuild.Current = AndroidStore.None;
				if (adsTest)
				{
					PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
					PlayerSettings.productName = name;
					AssetDatabase.SaveAssets();
				}
			}
			var summary = report.summary;
			if (summary.result == BuildResult.Succeeded)
				Debug.Log($"[AndroidBuild] {summary.outputPath} (store: {store}): {summary.totalSize / (1024f * 1024f):0.0} MB in " +
				          $"{summary.totalTime:mm\\:ss}.");
			else
				Debug.LogError($"[AndroidBuild] Build {summary.result}: {summary.totalErrors} error(s), see the Console.");
			return report;
		}
	}
}
