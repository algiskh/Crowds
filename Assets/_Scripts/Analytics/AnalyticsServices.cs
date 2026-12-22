using System;
using UnityEngine;

/// <summary>
/// Plugs the analytics services into <see cref="Analytics"/> for the current store (Docs/AnalyticsFeature.md ▸ Services):
/// reads <see cref="AnalyticsSettings"/> from Resources, resolves what this build may run, and adds
/// <see cref="AppMetricaBackend"/> / <see cref="AppsFlyerBackend"/> once <see cref="AnalyticsConsent"/> allows it.
/// Called from <see cref="Analytics"/> boot; the early events (launch, session start) are replayed to a backend added
/// later, so waiting for consent loses nothing. Devices only: the Editor keeps the console backend.
/// No settings asset, no key or no SDK (define not set) = nothing is added and nothing is logged as an error.
/// </summary>
public static class AnalyticsServices
{
	private static AnalyticsPlan _plan;
	private static AppMetricaBackend _appMetrica;
	private static AppsFlyerBackend _appsFlyer;

	/// <summary>The store this build is for (STORE_* define, passed by AndroidBuild to store builds only).</summary>
	public static StoreBuild Store =>
#if STORE_GOOGLEPLAY
		StoreBuild.GooglePlay;
#elif STORE_RUSTORE
		StoreBuild.RuStore;
#else
		StoreBuild.None;
#endif

	/// <summary>User property `store`: googleplay / rustore / none.</summary>
	public static string StoreName => Store switch
	{
		StoreBuild.GooglePlay => "googleplay",
		StoreBuild.RuStore => "rustore",
		_ => "none",
	};

	/// <summary>What this build runs (empty plan before boot, in the Editor or without the settings asset).</summary>
	public static AnalyticsPlan Plan => _plan;

	internal static void Register()
	{
		// Statics survive Enter Play Mode without a domain reload.
		AnalyticsConsent.Changed -= OnConsentChanged;
		_plan = default;
		_appMetrica = null;
		_appsFlyer = null;

		if (Application.isEditor || !Application.isMobilePlatform)
			return;
		var settings = Resources.Load<AnalyticsSettings>(AnalyticsSettings.ResourcePath);
		if (settings == null)
			return;
		_plan = settings.Resolve(Store, Debug.isDebugBuild);
		if (Debug.isDebugBuild)
			Debug.Log($"[Analytics] services ({StoreName}): {_plan.Describe()}, consent state {AnalyticsConsent.State}");
		if (!_plan.Any)
			return;
		AnalyticsConsent.Changed += OnConsentChanged;
		Apply();
	}

	private static void OnConsentChanged(AnalyticsConsentState state) => Apply();

	// Starts the allowed services on the first grant; afterwards consent only pauses / resumes them.
	private static void Apply()
	{
		bool allowed = AnalyticsConsent.Allows(_plan.ConsentRequired);

		if (_plan.AppMetrica && AppMetricaBackend.SdkLinked)
		{
			if (_appMetrica != null)
				_appMetrica.SetEnabled(allowed);
			else if (allowed)
				_appMetrica = Add(new AppMetricaBackend(_plan.AppMetricaKey, _plan.AppMetricaLogs));
		}

		if (_plan.AppsFlyer && AppsFlyerBackend.SdkLinked)
		{
			if (_appsFlyer != null)
				_appsFlyer.SetEnabled(allowed);
			else if (allowed)
				_appsFlyer = Add(new AppsFlyerBackend(_plan.AppsFlyerDevKey, _plan.AppsFlyerAppId, _plan.AppsFlyerDebug,
					tcfConsent: _plan.ConsentRequired));
		}
	}

	private static T Add<T>(T backend) where T : class, IAnalyticsBackend
	{
		try
		{
			Analytics.AddBackend(backend);
			return backend;
		}
		catch (Exception e)
		{
			// A broken SDK must not take the game down; the service just stays off for this launch.
			Analytics.RemoveBackend(backend);
			Debug.LogWarning($"[Analytics] {typeof(T).Name} failed to start: {e.Message}");
			return null;
		}
	}
}
