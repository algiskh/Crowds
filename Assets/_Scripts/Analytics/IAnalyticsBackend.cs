using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// One analytics service (Firebase, GameAnalytics, Unity Analytics, AppMetrica, own backend…). Implement it as an
/// adapter and register it with <see cref="Analytics.AddBackend"/> — the game code only talks to
/// <see cref="Analytics"/>. Calls come on the main thread. Parameter values are string / int / long / float /
/// double / bool. See Docs/AnalyticsFeature.md for the event list.
/// </summary>
public interface IAnalyticsBackend
{
	/// <summary>Once, when the backend is added. <paramref name="installId"/> is a stable anonymous id per install.</summary>
	void Initialize(string installId);

	void Track(string eventName, IReadOnlyDictionary<string, object> parameters);

	/// <summary>A property of the player (latest value wins): launches, furthest campaign level…</summary>
	void SetUserProperty(string name, string value);

	/// <summary>The app goes to the background or quits: send what is buffered.</summary>
	void Flush();
}

/// <summary>
/// Optional: a backend with a dedicated ad revenue API (AppMetrica AdRevenue, AppsFlyer logAdRevenue). Backends without
/// it get <see cref="Analytics.ReportAdRevenue"/> as a plain `ad_revenue` event.
/// </summary>
public interface IAdRevenueBackend
{
	void TrackAdRevenue(AdRevenueEvent revenue);
}

/// <summary>One paid ad impression (Docs/AnalyticsFeature.md ▸ Ad revenue).</summary>
public readonly struct AdRevenueEvent
{
	/// <summary>Where the ad was shown: perk_reroll, checkpoint_respawn…</summary>
	public readonly string Placement;
	/// <summary>Ad format: rewarded.</summary>
	public readonly string Format;
	/// <summary>Revenue in currency units (not micros).</summary>
	public readonly double Value;
	/// <summary>ISO 4217 code: USD, RUB…</summary>
	public readonly string Currency;
	/// <summary>How exact the value is, as the network reports it (AdMob: estimated / publisher_provided / precise).</summary>
	public readonly string Precision;
	public readonly string Network;
	public readonly string AdUnitId;

	public AdRevenueEvent(string placement, string format, double value, string currency, string precision = null,
		string network = null, string adUnitId = null)
	{
		Placement = placement ?? string.Empty;
		Format = format ?? string.Empty;
		Value = value;
		Currency = currency;
		Precision = precision;
		Network = network;
		AdUnitId = adUnitId;
	}

	/// <summary>The `ad_revenue` event parameters for backends without an ad revenue API.</summary>
	public Dictionary<string, object> ToParameters() => new()
	{
		["placement"] = Placement,
		["format"] = Format,
		["value"] = Value,
		["currency"] = Currency ?? string.Empty,
		["precision"] = Precision ?? string.Empty,
		["network"] = Network ?? string.Empty,
		["ad_unit"] = AdUnitId ?? string.Empty,
	};
}

/// <summary>Prints every event to the Console — the default in the Editor and development builds.</summary>
public sealed class ConsoleAnalyticsBackend : IAnalyticsBackend
{
	private readonly StringBuilder _sb = new();

	public void Initialize(string installId) => Debug.Log($"[Analytics] console backend, install {installId}");

	public void Track(string eventName, IReadOnlyDictionary<string, object> parameters)
	{
		_sb.Clear().Append("[Analytics] ").Append(eventName);
		if (parameters != null)
			foreach (var p in parameters)
				_sb.Append(' ').Append(p.Key).Append('=').Append(p.Value);
		Debug.Log(_sb.ToString());
	}

	public void SetUserProperty(string name, string value) => Debug.Log($"[Analytics] user {name}={value}");

	public void Flush() { }
}
