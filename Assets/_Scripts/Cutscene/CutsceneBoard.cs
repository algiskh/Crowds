using System;
using UnityEngine;

/// <summary>
/// What the scoreboard of the arena shows in a cutscene, as a pure function of the time (called by CutscenePlayer).
/// Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutsceneBoard : MonoBehaviour
{
	[Serializable]
	public struct Moment
	{
		[Tooltip("From this second on.")] public float Time;
		[Tooltip("Left and right of the colon, up to three digits; empty = dark.")] public string Home, Away;
	}

	[SerializeField] private ArenaScoreboard _scoreboard;
	[SerializeField] private Moment[] _moments = Array.Empty<Moment>();

	public void Set(ArenaScoreboard scoreboard, params Moment[] moments)
	{
		_scoreboard = scoreboard;
		_moments = moments;
	}

	public void Evaluate(float time)
	{
		if (_scoreboard == null || _moments.Length == 0)
			return;
		var now = _moments[0];
		foreach (var moment in _moments)
			if (moment.Time <= time)
				now = moment;
		_scoreboard.Show(now.Home, now.Away);
	}
}
