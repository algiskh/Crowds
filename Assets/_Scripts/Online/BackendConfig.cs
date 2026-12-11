using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// One Nakama server (one region). The server key is the public client key (`--socket.server_key`), not a secret.
/// </summary>
[Serializable]
public class BackendProfile
{
	[Tooltip("Profile id used by the store builds: local, ru, eu…")]
	public string Id = "local";
	public string Scheme = "http";
	public string Host = "127.0.0.1";
	public int Port = 7350;
	public string ServerKey = "defaultkey";
	[Min(1)] public int TimeoutSeconds = 10;

	public string BaseUrl => $"{Scheme}://{Host}:{Port}";
}

/// <summary>
/// Online backend settings: which Nakama server this build talks to. Lives at Resources/BackendConfig
/// (Tools ▸ Crowds ▸ Debug ▸ Online ▸ Create Backend Config). Missing asset or Enabled = false → the game stays offline.
/// The store build picks the profile (T-005). See Docs/OnlineBackendFeature.md.
/// </summary>
[CreateAssetMenu(menuName = "Crowds/Online/Backend Config", fileName = "BackendConfig")]
public class BackendConfig : ScriptableObject
{
	public const string ResourcePath = "BackendConfig";

	[Title("Backend")]
	[SerializeField] private bool _enabled;
	[SerializeField] private string _activeProfile = "local";
	[SerializeField] private bool _verboseLog = true;

	[Title("Servers (one per region)")]
	[SerializeField] private List<BackendProfile> _profiles = new() { new BackendProfile() };

	public bool Enabled => _enabled;
	public bool VerboseLog => _verboseLog;
	public string ActiveProfileId => _activeProfile;
	public IReadOnlyList<BackendProfile> Profiles => _profiles;

	public BackendProfile ActiveProfile => Find(_activeProfile);

	public BackendProfile Find(string id)
	{
		foreach (var profile in _profiles)
			if (profile != null && profile.Id == id)
				return profile;
		return null;
	}

	/// <summary>Editor / build pipeline: switch the server this build talks to.</summary>
	public void SetActiveProfile(string id) => _activeProfile = id;

	public void SetEnabled(bool enabled) => _enabled = enabled;

	public static BackendConfig Load() => Resources.Load<BackendConfig>(ResourcePath);
}
