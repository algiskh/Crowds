using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>Local analytics summary (PlayerPrefs) of this machine's Editor runs — Docs/AnalyticsFeature.md.</summary>
	internal static class AnalyticsMenu
	{
		[MenuItem("Tools/Crowds/Debug/Analytics/Log Local Stats")]
		private static void LogStats()
		{
			var stats = Application.isPlaying && Analytics.Stats != null ? Analytics.Stats : AnalyticsLocalStats.Load();
			Debug.Log("[Analytics] Local stats\n" + stats.Describe());
		}

		[MenuItem("Tools/Crowds/Debug/Analytics/Reset Local Stats")]
		private static void Reset()
		{
			if (Application.isPlaying)
			{
				Debug.LogWarning("[Analytics] Stop Play Mode first: the running game would write its stats back.");
				return;
			}
			if (EditorUtility.DisplayDialog("Analytics", "Forget the local analytics stats and install id?", "Reset", "Cancel"))
				Analytics.ResetLocalData();
		}
	}
}
