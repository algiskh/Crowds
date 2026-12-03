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
