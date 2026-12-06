using System;
using UnityEngine;

/// <summary>Rewarded video network (Yandex Mobile Ads, etc.) plugged into <see cref="RewardedAds"/>.</summary>
public interface IRewardedAdsProvider
{
	bool IsReady(string placement);
	/// <summary>Shows a rewarded video; <paramref name="onDone"/>(true) only when the reward was earned.</summary>
	void Show(string placement, Action<bool> onDone);
}

/// <summary>
/// Service-agnostic rewarded video facade (first user: the perk reroll, Docs/PerkFeature.md). No SDK yet: the
/// default <see cref="StubRewardedAdsProvider"/> grants the reward at once and logs it, so the flow works in the
/// Editor and in builds; a real network replaces it with <see cref="SetProvider"/> at boot.
/// Callbacks run on the main thread (providers must marshal). Every show is counted locally
/// (<see cref="RewardedViews"/>, PlayerPrefs) and sent to <see cref="Analytics"/>.
/// </summary>
public static class RewardedAds
{
	private const string ViewsKey = "ads.rewarded.views.v1";

	private static IRewardedAdsProvider _provider = new StubRewardedAdsProvider();
	private static bool _showing;

	public static bool IsShowing => _showing;
	public static int RewardedViews => PlayerPrefs.GetInt(ViewsKey, 0);

	public static void SetProvider(IRewardedAdsProvider provider) =>
		_provider = provider ?? new StubRewardedAdsProvider();

	public static bool IsReady(string placement) => !_showing && _provider.IsReady(placement);

	public static void Show(string placement, Action<bool> onDone)
	{
		if (_showing)
		{
			onDone?.Invoke(false);
			return;
		}
		_showing = true;
		Analytics.Track("ad_rewarded_show", new() { ["placement"] = placement });
		_provider.Show(placement, rewarded =>
		{
			_showing = false;
			if (rewarded)
			{
				PlayerPrefs.SetInt(ViewsKey, RewardedViews + 1);
				PlayerPrefs.Save();
			}
			Analytics.Track("ad_rewarded_result", new() { ["placement"] = placement, ["rewarded"] = rewarded });
			onDone?.Invoke(rewarded);
		});
	}
}

/// <summary>No ad network: always ready, the reward is granted immediately.</summary>
public sealed class StubRewardedAdsProvider : IRewardedAdsProvider
{
	public bool IsReady(string placement) => true;

	public void Show(string placement, Action<bool> onDone)
	{
		Debug.Log($"[RewardedAds] stub: '{placement}' rewarded without a video (no ad network plugged in).");
		onDone?.Invoke(true);
	}
}
