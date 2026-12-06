using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>Online backend helpers (Docs/OnlineBackendFeature.md, plan Docs/tasks/T-005.md).</summary>
	internal static class OnlineBackendMenu
	{
		private const string AssetPath = "Assets/Resources/" + BackendConfig.ResourcePath + ".asset";

		[MenuItem("Tools/Crowds/Online/Create Backend Config")]
		private static void CreateConfig()
		{
			var existing = AssetDatabase.LoadAssetAtPath<BackendConfig>(AssetPath);
			if (existing != null)
			{
				Selection.activeObject = existing;
				EditorGUIUtility.PingObject(existing);
				return;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(AssetPath)!);
			var config = ScriptableObject.CreateInstance<BackendConfig>();
			AssetDatabase.CreateAsset(config, AssetPath);
			AssetDatabase.SaveAssets();
			Selection.activeObject = config;
			Debug.Log($"[Online] Created {AssetPath} (disabled, profile 'local' = http://127.0.0.1:7350). Tick Enabled to go online.");
		}

		/// <summary>Logs in with the active profile (even if the config is disabled) and logs the user id.</summary>
		[MenuItem("Tools/Crowds/Online/Test Connection")]
		private static void TestConnection()
		{
			var config = BackendConfig.Load();
			var profile = config != null ? config.ActiveProfile : null;
			if (profile == null)
			{
				Debug.LogWarning("[Online] No BackendConfig or active profile — Tools ▸ Crowds ▸ Online ▸ Create Backend Config.");
				return;
			}
			TestAsync(new NakamaRestClient(profile, verbose: true)).Forget();
		}

		[MenuItem("Tools/Crowds/Online/Reset Session")]
		private static void ResetSession()
		{
			var profile = BackendConfig.Load()?.ActiveProfile;
			if (profile == null)
				return;
			new NakamaRestClient(profile).ClearSession();
			Debug.Log($"[Online] Session for '{profile.Id}' cleared; the device id stays (same account on next login).");
		}

		private static async UniTaskVoid TestAsync(NakamaRestClient client)
		{
			try
			{
				await client.EnsureSessionAsync();
				Debug.Log($"[Online] '{client.Profile.Id}' OK — user {client.UserId}, device {NakamaRestClient.DeviceId}");
			}
			catch (Exception e)
			{
				Debug.LogError($"[Online] '{client.Profile.Id}' ({client.Profile.BaseUrl}) failed: {e.Message}");
			}
		}
	}
}
