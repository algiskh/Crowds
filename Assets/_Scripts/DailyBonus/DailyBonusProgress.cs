using System;
using System.Collections.Generic;
using UnityEngine;

// Daily login bonus — persistence, day clock, roll and the facade the menu / gameplay talk to.
// SKELETON: contracts and data only, bodies are TODO(T-004). Pattern: LevelProgress (store interface + PlayerPrefs).

/// <summary>Everything the daily bonus keeps between launches. One JSON blob in PlayerPrefs.</summary>
[Serializable]
public class DailyBonusState
{
	/// <summary>Random per install, salts the roll so the same day gives different players different bonuses.</summary>
	public int InstallSalt;

	/// <summary>Day (see <see cref="IDailyBonusClock.Today"/>) the offer below was rolled for; −1 = none.</summary>
	public int OfferDay = -1;
	/// <summary>Rolled but not yet claimed — kept so reopening the menu doesn't re-roll.</summary>
	public string OfferId;

	/// <summary>Day the active bonus was claimed; it works until the day changes. −1 = never claimed.</summary>
	public int ActiveDay = -1;
	public string ActiveId;

	/// <summary>Consecutive days with a claim (for analytics / a future streak reward).</summary>
	public int Streak;

	/// <summary>Last claimed ids, newest first, capped at DailyBonusConfigHolder.NoRepeatDays.</summary>
	public List<string> History = new();

	public long UpdatedAtUtc;
}

/// <summary>Local storage of <see cref="DailyBonusState"/> (default: PlayerPrefs). Swap via DailyBonus.SetStore.</summary>
public interface IDailyBonusStore
{
	DailyBonusState Load();
	void Save(DailyBonusState state);
	void Clear();
}

public sealed class PlayerPrefsDailyBonusStore : IDailyBonusStore
{
	public const string Key = "daily.bonus.v1";

	public DailyBonusState Load() => throw new NotImplementedException();   // TODO(T-004): JSON → state, new state on missing/broken
	public void Save(DailyBonusState state) => throw new NotImplementedException(); // TODO(T-004)
	public void Clear() => throw new NotImplementedException();             // TODO(T-004)
}

/// <summary>
/// "What day is it" for the bonus. Local device time by default (can be cheated by changing the clock —
/// acceptable for a non-competitive bonus); swap for server time if leaderboards start to depend on it.
/// </summary>
public interface IDailyBonusClock
{
	/// <summary>Day index (days since 1970-01-01 in local time, shifted back by the rollover hour).</summary>
	int Today { get; }
	/// <summary>Time left until <see cref="Today"/> changes (for the "next bonus in 05:12:40" caption).</summary>
	TimeSpan UntilNextDay { get; }
}

public sealed class LocalDailyBonusClock : IDailyBonusClock
{
	private readonly int _rolloverHour;

	public LocalDailyBonusClock(int rolloverHour) => _rolloverHour = rolloverHour;

	public int Today => throw new NotImplementedException();            // TODO(T-004): (DateTime.Now - rollover).Date → days since epoch
	public TimeSpan UntilNextDay => throw new NotImplementedException(); // TODO(T-004)
}

/// <summary>Picks the bonus of the day: weighted, seeded by (InstallSalt, day), honouring the no-repeat rules.</summary>
public static class DailyBonusRoller
{
	public static DailyBonusConfig Roll(DailyBonusConfigHolder holder, DailyBonusState state, int day)
	{
		// TODO(T-004):
		//  1) candidates = holder.Bonuses with Weight > 0, not in state.History (NoRepeatDays),
		//     not the same Category as History[0] when AvoidSameCategoryTwice; if empty — relax rules in that order;
		//  2) new System.Random(HashCode.Combine(state.InstallSalt, day)) → weighted pick (deterministic per day).
		throw new NotImplementedException();
	}
}

/// <summary>What the menu shows.</summary>
public readonly struct DailyBonusStatus
{
	/// <summary>Today's offer is waiting to be claimed (show the popup).</summary>
	public readonly bool CanClaim;
	/// <summary>Today's offer (CanClaim) or null.</summary>
	public readonly DailyBonusConfig Offer;
	/// <summary>The bonus that will be applied to the next run (claimed today) or null.</summary>
	public readonly DailyBonusConfig Active;
	public readonly TimeSpan UntilNextDay;
	public readonly int Streak;

	public DailyBonusStatus(bool canClaim, DailyBonusConfig offer, DailyBonusConfig active, TimeSpan untilNextDay, int streak)
	{
		CanClaim = canClaim;
		Offer = offer;
		Active = active;
		UntilNextDay = untilNextDay;
		Streak = streak;
	}
}

/// <summary>
/// Facade over the daily login bonus. Menu: <see cref="GetStatus"/> on open → popup → <see cref="Claim"/>.
/// Gameplay: DailyBonusSystem asks <see cref="GetActiveFor"/> once at level start.
/// Static like LevelProgress / Analytics because it is shared by the menu scene and the gameplay scene.
/// </summary>
public static class DailyBonus
{
	private static IDailyBonusStore _store = new PlayerPrefsDailyBonusStore();
	private static IDailyBonusClock _clock;

	public static void SetStore(IDailyBonusStore store)
	{
		if (store != null)
			_store = store;
	}

	/// <summary>Defaults to <see cref="LocalDailyBonusClock"/> with the holder's rollover hour.</summary>
	public static void SetClock(IDailyBonusClock clock) => _clock = clock;

	private static IDailyBonusClock ClockFor(DailyBonusConfigHolder holder) =>
		_clock ??= new LocalDailyBonusClock(holder.RolloverHourLocal);

	/// <summary>Rolls (and saves) today's offer if there is none yet; never re-rolls within a day.</summary>
	public static DailyBonusStatus GetStatus(DailyBonusConfigHolder holder)
	{
		// TODO(T-004): load state; if OfferDay != today && ActiveDay != today → Roll, save OfferDay/OfferId.
		throw new NotImplementedException();
	}

	/// <summary>Moves today's offer to active, updates Streak/History, fires analytics "daily_bonus_claim".</summary>
	public static bool Claim(DailyBonusConfigHolder holder, out DailyBonusConfig claimed)
	{
		// TODO(T-004): Streak = ActiveDay == today-1 ? Streak+1 : 1; History.Insert(0, id) + trim; save.
		throw new NotImplementedException();
	}

	/// <summary>The bonus to apply to a run of this level: claimed today and the level isn't excluded; else null.</summary>
	public static DailyBonusConfig GetActiveFor(DailyBonusConfigHolder holder, string levelId)
	{
		// TODO(T-004)
		throw new NotImplementedException();
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	/// <summary>Debug: forget the claim so the popup shows again (menu item Tools ▸ Crowds ▸ Daily Bonus ▸ Reset).</summary>
	public static void DebugReset() => _store.Clear();

	/// <summary>Debug: make a specific bonus active today, bypassing the roll.</summary>
	public static void DebugForceActive(string bonusId)
	{
		// TODO(T-004)
		throw new NotImplementedException();
	}
#endif
}
