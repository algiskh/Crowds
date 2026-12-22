using System;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>Where an Android build goes; decides which ad SDK is inside (Docs/YandexAds.md, Docs/tasks/T-018.md).</summary>
	internal enum AndroidStore
	{
		/// <summary>No store: development and test builds, builds from the Build Profiles window. No store define, Yandex Ads inside.</summary>
		None,
		RuStore,
		GooglePlay,
	}

	/// <summary>
	/// Keeps Yandex Ads out of the Google Play build. The C# side goes by the STORE_GOOGLEPLAY define (only passed to that
	/// build, never saved in the player settings), the Android plugins by an include delegate, the Gradle dependencies by a
	/// marker file that Assets/Plugins/Android/mainTemplate.gradle checks. Every other build is left as it is.
	/// Analytics (Docs/AnalyticsFeature.md ▸ Services): AppsFlyer is kept out of the RuStore build the same way (its
	/// plugins, if imported, and the crowds-no-appsflyer marker); the AppMetrica native library goes into any build whose
	/// project has the CROWDS_APPMETRICA define (crowds-appmetrica marker); the services a build will run are logged.
	/// </summary>
	internal sealed class AndroidStoreBuild : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
	{
		// Checked by mainTemplate.gradle.
		private const string NoYandexMarker = "crowds-no-yandex";
		private const string NoAppsFlyerMarker = "crowds-no-appsflyer";
		private const string AppMetricaMarker = "crowds-appmetrica";

		private static readonly string[] YandexPlugins =
		{
			"Assets/Plugins/Android/yandex-ads-unity-plugin.aar",
			"Assets/AdRevenue/Runtime/Plugins/Android/AdRevenueAdapterProxy.java",
			"Assets/AdRevenue/Runtime/Plugins/Android/AdRevenueDeserializer.java",
		};

		/// <summary>The store of the build that runs now; set by <see cref="AndroidBuild.Build"/>, None otherwise.</summary>
		internal static AndroidStore Current { get; set; }

		public int callbackOrder => 0;

		internal static string[] Defines(AndroidStore store) => store switch
		{
			AndroidStore.GooglePlay => new[] { "STORE_GOOGLEPLAY" },
			AndroidStore.RuStore => new[] { "STORE_RUSTORE" },
			_ => Array.Empty<string>(),
		};

		internal static StoreBuild ToStoreBuild(AndroidStore store) => store switch
		{
			AndroidStore.GooglePlay => StoreBuild.GooglePlay,
			AndroidStore.RuStore => StoreBuild.RuStore,
			_ => StoreBuild.None,
		};

		public void OnPreprocessBuild(BuildReport report)
		{
			if (report.summary.platform != BuildTarget.Android)
				return;
			LogAnalytics(report);
			KeepAppsFlyerOutOfRuStore();
			if (Current != AndroidStore.GooglePlay)
				return;
			foreach (var path in YandexPlugins)
			{
				if (AssetImporter.GetAtPath(path) is not PluginImporter plugin)
					throw new BuildFailedException($"[AndroidBuild] {path} not found: the Yandex SDK has moved, update AndroidStoreBuild.");
				// Reads Current when asked, so a delegate left over from this build lets the plugin into the next one.
				plugin.SetIncludeInBuildDelegate(_ => Current != AndroidStore.GooglePlay);
			}
		}

		// Runs for every Android build: the Gradle project is reused, so a marker from an earlier build must go.
		public void OnPostGenerateGradleAndroidProject(string path)
		{
			SetMarker(path, NoYandexMarker, Current == AndroidStore.GooglePlay);
			SetMarker(path, NoAppsFlyerMarker, Current == AndroidStore.RuStore);
			SetMarker(path, AppMetricaMarker, AppMetricaBackend.SdkLinked);
		}

		private static void SetMarker(string gradleProject, string name, bool present)
		{
			string marker = Path.Combine(gradleProject, name);
			if (present)
				File.WriteAllText(marker, "");
			else if (File.Exists(marker))
				File.Delete(marker);
		}

		// AppsFlyer plugin files (Assets/AppsFlyer, or its .aar/.jar resolved elsewhere): none yet, then a no-op.
		// The delegate reads Current when asked, like the Yandex one, so the next build decides for itself.
		private static void KeepAppsFlyerOutOfRuStore()
		{
			foreach (var plugin in PluginImporter.GetAllImporters())
			{
				string path = plugin.assetPath;
				if (path.StartsWith("Assets/AppsFlyer/", StringComparison.OrdinalIgnoreCase) ||
				    Path.GetFileName(path).IndexOf("appsflyer", StringComparison.OrdinalIgnoreCase) >= 0 ||
				    Path.GetFileName(path).StartsWith("af-android-sdk", StringComparison.OrdinalIgnoreCase))
					plugin.SetIncludeInBuildDelegate(_ => Current != AndroidStore.RuStore);
			}
		}

		// Which analytics services this build will run (keys from Resources/AnalyticsSettings.asset).
		private static void LogAnalytics(BuildReport report)
		{
			var settings = AssetDatabase.LoadAssetAtPath<AnalyticsSettings>(AnalyticsSettings.AssetPath);
			if (settings == null)
			{
				Debug.Log($"[AndroidBuild] Analytics ({Current}): no {AnalyticsSettings.AssetPath}, services off.");
				return;
			}
			bool development = (report.summary.options & BuildOptions.Development) != 0;
			var plan = settings.Resolve(ToStoreBuild(Current), development);
			string message = $"[AndroidBuild] Analytics ({Current}, {(development ? "development" : "release")}): {plan.Describe()}.";
			if ((plan.AppMetrica && !AppMetricaBackend.SdkLinked) || (plan.AppsFlyer && !AppsFlyerSdkDefined))
				Debug.LogWarning(message + " A key is set but its SDK define is missing — that service stays off.");
			else
				Debug.Log(message);
		}

		// The editor assembly never has STORE_RUSTORE, so AppsFlyerBackend.SdkLinked = the define alone.
		private static bool AppsFlyerSdkDefined => AppsFlyerBackend.SdkLinked;
	}
}
