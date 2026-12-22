#if CROWDS_APPMETRICA
using Io.AppMetrica;
using Io.AppMetrica.Profile;
#endif
using System.Collections.Generic;

/// <summary>
/// AppMetrica (Yandex) adapter: the whole event stream with parameters as JSON, user properties as custom profile
/// attributes, ad revenue as AppMetrica AdRevenue, buffer sent on going to the background. All SDK calls are behind the
/// CROWDS_APPMETRICA define, set by hand after importing the AppMetrica Unity plugin (io.appmetrica.analytics,
/// namespace Io.AppMetrica); without it the class compiles to no-ops and <see cref="AnalyticsServices"/> never creates it.
/// Docs/AnalyticsFeature.md ▸ Services.
/// </summary>
public sealed class AppMetricaBackend : IAnalyticsBackend, IAdRevenueBackend
{
	/// <summary>The SDK is compiled in (CROWDS_APPMETRICA).</summary>
	public static bool SdkLinked =>
#if CROWDS_APPMETRICA
		true;
#else
		false;
#endif

	public string ApiKey { get; }
	public bool Logs { get; }
	public bool Enabled { get; private set; } = true;

	public AppMetricaBackend(string apiKey, bool logs)
	{
		ApiKey = apiKey;
		Logs = logs;
	}

	public void Initialize(string installId)
	{
#if CROWDS_APPMETRICA
		if (AppMetrica.IsActivated())
		{
			AppMetrica.SetDataSendingEnabled(true);
			return;
		}
		AppMetrica.Activate(new AppMetricaConfig(ApiKey)
		{
			UserProfileID = installId,
			// Same rule as the facade: background ≥ 30 s = a new session.
			SessionTimeout = (int)Analytics.NewSessionAfterBackgroundSeconds,
			LocationTracking = false,
			FirstActivationAsUpdate = false,
			Logs = Logs,
		});
#endif
	}

	public void Track(string eventName, IReadOnlyDictionary<string, object> parameters)
	{
		if (!Enabled)
			return;
#if CROWDS_APPMETRICA
		string json = AnalyticsJson.Serialize(parameters);
		if (json == null)
			AppMetrica.ReportEvent(eventName);
		else
			AppMetrica.ReportEvent(eventName, json);
#endif
	}

	public void SetUserProperty(string name, string value)
	{
		if (!Enabled || string.IsNullOrEmpty(name))
			return;
#if CROWDS_APPMETRICA
		var attribute = Io.AppMetrica.Profile.Attribute.CustomString(name);
		AppMetrica.ReportUserProfile(new UserProfile().Apply(
			value == null ? attribute.WithValueReset() : attribute.WithValue(value)));
#endif
	}

	public void TrackAdRevenue(AdRevenueEvent revenue)
	{
		if (!Enabled)
			return;
#if CROWDS_APPMETRICA
		AppMetrica.ReportAdRevenue(new AdRevenue(revenue.Value, revenue.Currency)
		{
			AdNetwork = revenue.Network,
			AdPlacementName = revenue.Placement,
			AdUnitId = revenue.AdUnitId,
			Precision = revenue.Precision,
			Payload = new Dictionary<string, string> { ["format"] = revenue.Format ?? string.Empty },
		});
#endif
	}

	public void Flush()
	{
		if (!Enabled)
			return;
#if CROWDS_APPMETRICA
		AppMetrica.SendEventsBuffer();
#endif
	}

	/// <summary>Consent withdrawn (false) / given again (true): the SDK stops / resumes sending.</summary>
	public void SetEnabled(bool enabled)
	{
		if (Enabled == enabled)
			return;
		Enabled = enabled;
#if CROWDS_APPMETRICA
		AppMetrica.SetDataSendingEnabled(enabled);
#endif
	}
}
