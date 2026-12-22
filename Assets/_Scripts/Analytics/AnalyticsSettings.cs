using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>Which store the build is for. Set by the STORE_* define that AndroidBuild passes to store builds only.</summary>
public enum StoreBuild
{
	/// <summary>No store: development / test builds, the Editor, builds from the Build Profiles window.</summary>
	None,
	RuStore,
	GooglePlay,
}

/// <summary>
/// Keys and per-store switches of the analytics services (Docs/AnalyticsFeature.md ▸ Services). One asset at
/// Assets/Resources/AnalyticsSettings.asset (Tools ▸ Crowds ▸ Debug ▸ Analytics ▸ Settings Asset). No asset or an empty
/// key = that service is off, the game runs as before. The keys end up in the APK anyway (the SDKs need them on the
/// device), so they are not secrets — but they are never hard-coded in scripts.
/// </summary>
[CreateAssetMenu(fileName = "AnalyticsSettings", menuName = "Crowds/Analytics Settings")]
public sealed class AnalyticsSettings : ScriptableObject
{
	public const string ResourcePath = "AnalyticsSettings";
	public const string AssetPath = "Assets/Resources/AnalyticsSettings.asset";

	[Title("AppMetrica", "Needs the AppMetrica Unity plugin + the CROWDS_APPMETRICA define")]
	[SerializeField, Tooltip("API key of the AppMetrica app for release builds. Empty = no AppMetrica in release builds.")]
	private string _appMetricaApiKey = "";
	[SerializeField, Tooltip("API key for development builds (a separate test app keeps the release data clean; may be the same key). Empty = no AppMetrica in development builds.")]
	private string _appMetricaDevelopmentApiKey = "";
	[SerializeField] private bool _appMetricaGooglePlay = true;
	[SerializeField] private bool _appMetricaRuStore = true;
	[SerializeField, Tooltip("Native SDK logs (logcat) in development builds.")]
	private bool _appMetricaLogs = true;

	[Title("AppsFlyer", "Attribution for paid installs. Needs the AppsFlyer Unity plugin + the CROWDS_APPSFLYER define. Never in the RuStore build")]
	[SerializeField] private string _appsFlyerDevKey = "";
	[SerializeField, Tooltip("iOS App Store id; empty on Android.")]
	private string _appsFlyerAppId = "";
	[SerializeField, Tooltip("Turn on when paid acquisition starts (T-020, open question 1).")]
	private bool _appsFlyerGooglePlay;
	[SerializeField, Tooltip("Also start AppsFlyer (with debug logs) in development builds: the no-store dev APK and the Google Play test APK.")]
	private bool _appsFlyerDevelopmentBuilds;

	[Title("Consent", "Store whose SDKs wait for AnalyticsConsent.Set(true) (the UMP form, T-018)")]
	[SerializeField] private bool _consentRequiredGooglePlay = true;
	[SerializeField] private bool _consentRequiredRuStore;
	[SerializeField] private bool _consentRequiredNoStore;

	/// <summary>What runs in a build for <paramref name="store"/>. Pure: the Android build logs it too.</summary>
	public AnalyticsPlan Resolve(StoreBuild store, bool development)
	{
		string metricaKey = development ? _appMetricaDevelopmentApiKey : _appMetricaApiKey;
		bool metricaStore = store switch
		{
			StoreBuild.GooglePlay => _appMetricaGooglePlay,
			StoreBuild.RuStore => _appMetricaRuStore,
			_ => true,
		};
		bool appsFlyer = store == StoreBuild.GooglePlay
			? _appsFlyerGooglePlay && (!development || _appsFlyerDevelopmentBuilds)
			: store == StoreBuild.None && development && _appsFlyerDevelopmentBuilds;
		appsFlyer &= !string.IsNullOrWhiteSpace(_appsFlyerDevKey);
		bool consent = store switch
		{
			StoreBuild.GooglePlay => _consentRequiredGooglePlay,
			StoreBuild.RuStore => _consentRequiredRuStore,
			_ => _consentRequiredNoStore,
		};
		return new AnalyticsPlan(
			metricaStore && !string.IsNullOrWhiteSpace(metricaKey) ? metricaKey.Trim() : null,
			development && _appMetricaLogs,
			appsFlyer ? _appsFlyerDevKey.Trim() : null,
			(_appsFlyerAppId ?? string.Empty).Trim(),
			development,
			consent);
	}
}

/// <summary>Services of one build, from <see cref="AnalyticsSettings.Resolve"/>.</summary>
public readonly struct AnalyticsPlan
{
	/// <summary>Null = AppMetrica off.</summary>
	public readonly string AppMetricaKey;
	public readonly bool AppMetricaLogs;
	/// <summary>Null = AppsFlyer off.</summary>
	public readonly string AppsFlyerDevKey;
	public readonly string AppsFlyerAppId;
	public readonly bool AppsFlyerDebug;
	/// <summary>The SDKs wait for <see cref="AnalyticsConsent"/> to be granted.</summary>
	public readonly bool ConsentRequired;

	public AnalyticsPlan(string appMetricaKey, bool appMetricaLogs, string appsFlyerDevKey, string appsFlyerAppId,
		bool appsFlyerDebug, bool consentRequired)
	{
		AppMetricaKey = appMetricaKey;
		AppMetricaLogs = appMetricaLogs;
		AppsFlyerDevKey = appsFlyerDevKey;
		AppsFlyerAppId = appsFlyerAppId;
		AppsFlyerDebug = appsFlyerDebug;
		ConsentRequired = consentRequired;
	}

	public bool AppMetrica => AppMetricaKey != null;
	public bool AppsFlyer => AppsFlyerDevKey != null;
	public bool Any => AppMetrica || AppsFlyer;

	public string Describe() =>
		$"AppMetrica {(AppMetrica ? "on" : "off")}{(AppMetrica && !AppMetricaBackend.SdkLinked ? " (no SDK: CROWDS_APPMETRICA not set)" : "")}, " +
		$"AppsFlyer {(AppsFlyer ? "on" : "off")}{(AppsFlyer && !AppsFlyerBackend.SdkLinked ? " (no SDK: CROWDS_APPSFLYER not set or RuStore)" : "")}, " +
		$"consent {(ConsentRequired ? "required" : "not required")}";
}
