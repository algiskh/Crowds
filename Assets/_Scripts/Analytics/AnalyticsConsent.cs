using System;
using UnityEngine;

public enum AnalyticsConsentState
{
	/// <summary>Not asked yet (or the form wasn't shown).</summary>
	Unknown,
	Granted,
	Denied,
}

/// <summary>
/// Consent gate for the analytics SDKs (Docs/AnalyticsFeature.md ▸ Consent). The game has no consent UI yet: the
/// future UMP form (T-018) calls <see cref="Set"/> — true when the player agreed or consent isn't required where they
/// live, false when they refused. Stored in PlayerPrefs, so the next launch starts the SDKs at once; the form updates it
/// on every launch and <see cref="Changed"/> starts / stops the SDKs (<see cref="AnalyticsServices"/>).
/// Where a store needs consent is set in <see cref="AnalyticsSettings"/> (by default only Google Play).
/// Local stats (<see cref="AnalyticsLocalStats"/>) never leave the device and don't depend on this.
/// </summary>
public static class AnalyticsConsent
{
	private const string PrefsKey = "analytics.consent";

	/// <summary>Raised on the main thread when <see cref="State"/> changes.</summary>
	public static event Action<AnalyticsConsentState> Changed;

	public static AnalyticsConsentState State
	{
		get
		{
			int value = PlayerPrefs.GetInt(PrefsKey, 0);
			return value is >= 0 and <= 2 ? (AnalyticsConsentState)value : AnalyticsConsentState.Unknown;
		}
	}

	/// <summary>
	/// May the SDKs send: an explicit refusal always stops them; where consent is required they also wait for a grant.
	/// </summary>
	public static bool Allows(bool required)
	{
		var state = State;
		return state != AnalyticsConsentState.Denied && (!required || state == AnalyticsConsentState.Granted);
	}

	/// <summary>The consent form's answer (call on the main thread).</summary>
	public static void Set(bool granted) => SetState(granted ? AnalyticsConsentState.Granted : AnalyticsConsentState.Denied);

	/// <summary>Forget the answer (debug, or the "privacy settings" button before showing the form again).</summary>
	public static void Reset() => SetState(AnalyticsConsentState.Unknown);

	private static void SetState(AnalyticsConsentState state)
	{
		if (state == State)
			return;
		if (state == AnalyticsConsentState.Unknown)
			PlayerPrefs.DeleteKey(PrefsKey);
		else
			PlayerPrefs.SetInt(PrefsKey, (int)state);
		PlayerPrefs.Save();
		Changed?.Invoke(state);
	}
}
