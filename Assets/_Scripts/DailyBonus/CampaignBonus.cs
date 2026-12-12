using System;
using UnityEngine;

/// <summary>
/// The campaign's own bonus of the day (Docs/DailyBonusFeature.md ▸ Campaign bonus): the first death of the day on a
/// campaign level, the story intro aside, gives a little less incoming damage (<see cref="CampaignBonusSettings"/>) on
/// every campaign level until the day turns over. Survival never gets it. Granted and applied by
/// <see cref="ECS.CampaignBonusSystem"/>; the fail window shows the card.
/// </summary>
public static class CampaignBonus
{
	public const string Title = "Закалка";
	private const string DayKey = "daily.campaignBonus.day.v1";

	private static readonly IDailyBonusClock Clock = new LocalDailyBonusClock(CheckpointSession.FreeDayRolloverHour);

	/// <summary>Given today, so it works until the day turns over.</summary>
	public static bool ActiveToday => PlayerPrefs.GetInt(DayKey, -1) == Clock.Today;

	/// <summary>The death that has just happened brought it: the fail window presents it.</summary>
	public static bool JustGranted { get; set; }

	public static TimeSpan TimeLeft => Clock.UntilNextDay;

	/// <summary>False if it was already given today.</summary>
	public static bool Grant()
	{
		if (ActiveToday)
			return false;
		PlayerPrefs.SetInt(DayKey, Clock.Today);
		PlayerPrefs.Save();
		JustGranted = true;
		return true;
	}

	public static string Describe(float damageTaken) =>
		$"Урон по вам −{Mathf.RoundToInt((1f - damageTaken) * 100f)} % во всей кампании";

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	public static void DebugReset() => PlayerPrefs.DeleteKey(DayKey);
#endif
}

[Serializable]
public class CampaignBonusSettings
{
	public bool Enabled = true;

	[Tooltip("Only with the on-screen controls: they are what makes the same balance harder than on PC.")]
	public bool TouchOnly = true;

	[Tooltip("Multiplier of the damage the player takes (0.9 = −10 %).")]
	[Range(0.5f, 1f)] public float DamageTaken = 0.9f;
}
