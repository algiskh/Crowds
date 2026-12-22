// AppsFlyer is never in the RuStore build (AndroidStoreBuild strips its plugins there).
#if CROWDS_APPSFLYER && !STORE_RUSTORE
#define CROWDS_AF_LINKED
#endif
#if CROWDS_AF_LINKED && CROWDS_APPSFLYER_V6
#define CROWDS_AF_V6
#endif
#if CROWDS_AF_LINKED
using System;
using AppsFlyerSDK;
#endif
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AppsFlyer attribution adapter: only the key events for ad campaigns, not the whole stream — first progress through
/// the campaign (af_level_achieved), watched rewarded videos (af_ad_view) and ad revenue (logAdRevenue). The install
/// itself is counted by the SDK on start. SDK calls are behind the CROWDS_APPSFLYER define, set by hand after importing
/// the AppsFlyer Unity plugin: the current 7.x API (init / start / logEvent, async Awaitable); add CROWDS_APPSFLYER_V6
/// as well for a 6.x plugin (initSDK / startSDK / sendEvent). Without the define the class compiles to no-ops and
/// <see cref="AnalyticsServices"/> never creates it. Docs/AnalyticsFeature.md ▸ Services.
/// </summary>
public sealed class AppsFlyerBackend : IAnalyticsBackend, IAdRevenueBackend
{
	private const int MaxPending = 32;

	/// <summary>The SDK is compiled in (CROWDS_APPSFLYER, not the RuStore build).</summary>
	public static bool SdkLinked =>
#if CROWDS_AF_LINKED
		true;
#else
		false;
#endif

	public string DevKey { get; }
	public string AppId { get; }
	public bool DebugLogs { get; }
	/// <summary>Consent comes from the UMP form: let the SDK read its TCF string (DMA) before start.</summary>
	public bool TcfConsent { get; }
	public bool Enabled { get; private set; } = true;
	public bool Started { get; private set; }

	// Events that came before start finished (v7 starts asynchronously).
	private readonly List<(string name, Dictionary<string, string> values, AdRevenueEvent? revenue)> _pending = new();

	public AppsFlyerBackend(string devKey, string appId, bool debugLogs, bool tcfConsent)
	{
		DevKey = devKey;
		AppId = appId ?? string.Empty;
		DebugLogs = debugLogs;
		TcfConsent = tcfConsent;
	}

	public void Initialize(string installId)
	{
#if CROWDS_AF_V6
		AppsFlyer.setIsDebug(DebugLogs);
		AppsFlyer.initSDK(DevKey, AppId);
		if (TcfConsent)
			AppsFlyer.enableTCFDataCollection(true);
		AppsFlyer.setCustomerUserId(installId);
		AppsFlyer.startSDK();
		OnStarted();
#elif CROWDS_AF_LINKED
		StartAsync(installId);
#endif
	}

#if CROWDS_AF_LINKED && !CROWDS_AF_V6
	private async void StartAsync(string installId)
	{
		try
		{
			await AppsFlyer.init(DevKey, AppId);
			if (DebugLogs)
				await AppsFlyer.enableDebug(true);
			if (TcfConsent)
				await AppsFlyer.enableTCFDataCollection(true);
			await AppsFlyer.setCustomerUserId(installId);
			await AppsFlyer.start();
			OnStarted();
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[Analytics] AppsFlyer start failed: {e.Message}");
		}
	}
#endif

	private void OnStarted()
	{
		Started = true;
		if (!Enabled)
			StopSdk(true);
		foreach (var p in _pending)
		{
			if (p.revenue.HasValue)
				SendRevenue(p.revenue.Value);
			else
				Send(p.name, p.values);
		}
		_pending.Clear();
	}

	public void Track(string eventName, IReadOnlyDictionary<string, object> parameters)
	{
		if (!Enabled || !TryMap(eventName, parameters, out string name, out var values))
			return;
		if (Started)
			Send(name, values);
		else if (_pending.Count < MaxPending)
			_pending.Add((name, values, null));
	}

	// Player properties stay in AppMetrica: attribution doesn't need them.
	public void SetUserProperty(string name, string value) { }

	public void TrackAdRevenue(AdRevenueEvent revenue)
	{
		if (!Enabled)
			return;
		if (Started)
			SendRevenue(revenue);
		else if (_pending.Count < MaxPending)
			_pending.Add((null, null, revenue));
	}

	// The SDK batches and sends by itself.
	public void Flush() { }

	/// <summary>Consent withdrawn (false) / given again (true): the SDK stops / resumes.</summary>
	public void SetEnabled(bool enabled)
	{
		if (Enabled == enabled)
			return;
		Enabled = enabled;
		if (!enabled)
			_pending.Clear();
		if (Started)
			StopSdk(!enabled);
	}

	/// <summary>
	/// The few facade events that matter for attribution, under AppsFlyer's predefined names
	/// (af_level_achieved, af_ad_view); everything else is dropped.
	/// </summary>
	internal static bool TryMap(string eventName, IReadOnlyDictionary<string, object> p, out string name,
		out Dictionary<string, string> values)
	{
		switch (eventName)
		{
			// First win of a campaign level further than before (Analytics.LevelEnded).
			case "campaign_progress":
				name = "af_level_achieved";
				values = new Dictionary<string, string>
				{
					["af_level"] = AnalyticsJson.ToText(Get(p, "levels_completed")),
					["level_id"] = AnalyticsJson.ToText(Get(p, "level_id")),
				};
				return true;
			// A rewarded video watched to the reward (RewardedAds.Show).
			case "ad_rewarded_result" when Get(p, "rewarded") is true:
				name = "af_ad_view";
				values = new Dictionary<string, string>
				{
					["af_adrev_ad_type"] = "rewarded",
					["placement"] = AnalyticsJson.ToText(Get(p, "placement")),
				};
				return true;
			default:
				name = null;
				values = null;
				return false;
		}
	}

	private static object Get(IReadOnlyDictionary<string, object> p, string key) =>
		p != null && p.TryGetValue(key, out var value) ? value : null;

	private static void Send(string name, Dictionary<string, string> values)
	{
#if CROWDS_AF_V6
		AppsFlyer.sendEvent(name, values);
#elif CROWDS_AF_LINKED
		_ = AppsFlyer.logEvent(name, values);
#endif
	}

	private static void SendRevenue(AdRevenueEvent revenue)
	{
#if CROWDS_AF_LINKED
		var data = new AFAdRevenueData(string.IsNullOrEmpty(revenue.Network) ? "unknown" : revenue.Network,
			Mediation(revenue.Network), revenue.Currency, revenue.Value);
		var extra = new Dictionary<string, string>
		{
			["placement"] = revenue.Placement ?? string.Empty,
			["format"] = revenue.Format ?? string.Empty,
			["precision"] = revenue.Precision ?? string.Empty,
			["ad_unit"] = revenue.AdUnitId ?? string.Empty,
		};
#if CROWDS_AF_V6
		AppsFlyer.logAdRevenue(data, extra);
#else
		_ = AppsFlyer.logAdRevenue(data, extra);
#endif
#endif
	}

#if CROWDS_AF_LINKED
	// No mediation yet: the network itself (AdMob first, T-018).
	private static MediationNetwork Mediation(string network)
	{
		string n = network?.ToLowerInvariant() ?? string.Empty;
		if (n.Contains("admob") || n.Contains("google"))
			return MediationNetwork.GoogleAdMob;
		if (n.Contains("yandex"))
			return MediationNetwork.Yandex;
		return MediationNetwork.Custom;
	}
#endif

	private static void StopSdk(bool stop)
	{
#if CROWDS_AF_V6
		AppsFlyer.stopSDK(stop);
#elif CROWDS_AF_LINKED
		_ = AppsFlyer.stop(stop);
#endif
	}
}
