using System;
using System.Collections.Generic;
using System.Text;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>A failed Nakama call. Status = HTTP code (0 = no response: offline, timeout, DNS).</summary>
public sealed class NakamaException : Exception
{
	public long Status { get; }

	public NakamaException(long status, string message) : base(message) => Status = status;
}

public sealed class NakamaStorageObject
{
	[JsonProperty("collection")] public string Collection;
	[JsonProperty("key")] public string Key;
	[JsonProperty("user_id")] public string UserId;
	[JsonProperty("value")] public string Value;
	[JsonProperty("version")] public string Version;
}

public sealed class NakamaStorageWrite
{
	[JsonProperty("collection")] public string Collection;
	[JsonProperty("key")] public string Key;
	[JsonProperty("value")] public string Value;
	/// <summary>0 = no read, 1 = owner, 2 = public.</summary>
	[JsonProperty("permission_read")] public int PermissionRead = 1;
	/// <summary>0 = server only, 1 = owner.</summary>
	[JsonProperty("permission_write")] public int PermissionWrite = 1;
	/// <summary>null = last write wins; "*" = only if absent; a version = only if unchanged.</summary>
	[JsonProperty("version", NullValueHandling = NullValueHandling.Ignore)] public string Version;
}

public sealed class NakamaLeaderboardRecord
{
	[JsonProperty("owner_id")] public string OwnerId;
	[JsonProperty("username")] public string Username;
	[JsonProperty("score")] public long Score;
	[JsonProperty("subscore")] public long Subscore;
	[JsonProperty("rank")] public long Rank;
}

/// <summary>
/// Thin client for the Nakama REST API (no SDK): device login, session refresh with the session kept in
/// PlayerPrefs, storage, RPC, leaderboards. One instance per server profile. Every call may throw
/// <see cref="NakamaException"/>; callers treat the backend as optional. See Docs/OnlineBackendFeature.md.
/// </summary>
public sealed class NakamaRestClient
{
	private const string DeviceIdKey = "online.device_id";
	private const string SessionKeyPrefix = "online.session.";
	private const long ExpiryMarginSeconds = 60;

	[Serializable]
	private class StoredSession
	{
		public string token;
		public string refresh_token;
	}

	private readonly BackendProfile _profile;
	private readonly string _sessionKey;
	private readonly bool _verbose;

	private string _token;
	private string _refreshToken;
	private long _tokenExpiry;
	private long _refreshExpiry;
	private string _userId;
	private UniTaskCompletionSource _authInFlight;

	public NakamaRestClient(BackendProfile profile, bool verbose = false)
	{
		_profile = profile ?? throw new ArgumentNullException(nameof(profile));
		_verbose = verbose;
		_sessionKey = SessionKeyPrefix + profile.Host + ":" + profile.Port;
		RestoreSession();
	}

	public BackendProfile Profile => _profile;

	/// <summary>Nakama user id of this device on this server (null before the first login).</summary>
	public string UserId => _userId;

	public bool HasValidSession => _token != null && _tokenExpiry - ExpiryMarginSeconds > Now;

	/// <summary>Stable per-install id used for the device login (not SystemInfo.deviceUniqueIdentifier).</summary>
	public static string DeviceId
	{
		get
		{
			string id = PlayerPrefs.GetString(DeviceIdKey, string.Empty);
			if (string.IsNullOrEmpty(id))
			{
				id = Guid.NewGuid().ToString("N");
				PlayerPrefs.SetString(DeviceIdKey, id);
				PlayerPrefs.Save();
			}
			return id;
		}
	}

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	// ── Session ──────────────────────────────────────────────────────────────────────────────

	/// <summary>Valid token after this, or a NakamaException. Refresh first, device login as the fallback.</summary>
	public async UniTask EnsureSessionAsync()
	{
		if (HasValidSession)
			return;
		if (_authInFlight != null)
		{
			await _authInFlight.Task;
			if (!HasValidSession)
				throw new NakamaException(0, "login failed");
			return;
		}

		_authInFlight = new UniTaskCompletionSource();
		try
		{
			if (_refreshToken != null && _refreshExpiry - ExpiryMarginSeconds > Now)
			{
				try
				{
					await RefreshAsync();
				}
				catch (NakamaException e) when (e.Status != 0)
				{
					Log($"refresh rejected ({e.Status}), logging in again");
					_refreshToken = null;
				}
			}
			if (!HasValidSession)
				await AuthenticateDeviceAsync();
		}
		finally
		{
			var inFlight = _authInFlight;
			_authInFlight = null;
			inFlight.TrySetResult();
		}
	}

	public void ClearSession()
	{
		_token = _refreshToken = _userId = null;
		_tokenExpiry = _refreshExpiry = 0;
		PlayerPrefs.DeleteKey(_sessionKey);
		PlayerPrefs.Save();
	}

	private async UniTask AuthenticateDeviceAsync()
	{
		string body = new JObject { ["id"] = DeviceId }.ToString(Formatting.None);
		string json = await SendAsync("POST", "/v2/account/authenticate/device?create=true", body, basicAuth: true);
		ApplySession(json);
		Log($"device login ok, user {_userId}");
	}

	private async UniTask RefreshAsync()
	{
		string body = new JObject { ["token"] = _refreshToken }.ToString(Formatting.None);
		string json = await SendAsync("POST", "/v2/account/session/refresh", body, basicAuth: true);
		ApplySession(json);
		Log("session refreshed");
	}

	private void ApplySession(string json)
	{
		var response = JObject.Parse(json);
		string token = (string)response["token"];
		string refresh = (string)response["refresh_token"];
		if (string.IsNullOrEmpty(token))
			throw new NakamaException(0, "no token in the login response");
		SetTokens(token, string.IsNullOrEmpty(refresh) ? _refreshToken : refresh);
		PlayerPrefs.SetString(_sessionKey, JsonUtility.ToJson(new StoredSession { token = _token, refresh_token = _refreshToken }));
		PlayerPrefs.Save();
	}

	private void RestoreSession()
	{
		string json = PlayerPrefs.GetString(_sessionKey, string.Empty);
		if (string.IsNullOrEmpty(json))
			return;
		try
		{
			var stored = JsonUtility.FromJson<StoredSession>(json);
			if (stored != null && !string.IsNullOrEmpty(stored.token))
				SetTokens(stored.token, stored.refresh_token);
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[Online] Broken stored session: {e.Message}");
			ClearSession();
		}
	}

	private void SetTokens(string token, string refreshToken)
	{
		_token = token;
		_refreshToken = refreshToken;
		var claims = ReadJwt(token);
		_tokenExpiry = claims?.Value<long?>("exp") ?? 0;
		_userId = claims?.Value<string>("uid") ?? _userId;
		_refreshExpiry = string.IsNullOrEmpty(refreshToken) ? 0 : ReadJwt(refreshToken)?.Value<long?>("exp") ?? 0;
	}

	private static JObject ReadJwt(string jwt)
	{
		try
		{
			string[] parts = jwt.Split('.');
			if (parts.Length < 2)
				return null;
			string payload = parts[1].Replace('-', '+').Replace('_', '/');
			payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
			return JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
		}
		catch (Exception)
		{
			return null;
		}
	}

	// ── API ──────────────────────────────────────────────────────────────────────────────────

	/// <summary>Own objects of <paramref name="collection"/> with the given keys; missing keys are simply absent.</summary>
	public async UniTask<List<NakamaStorageObject>> ReadStorageAsync(string collection, IReadOnlyList<string> keys)
	{
		await EnsureSessionAsync();
		var ids = new JArray();
		foreach (string key in keys)
			ids.Add(new JObject { ["collection"] = collection, ["key"] = key, ["user_id"] = _userId });
		string json = await CallAsync("POST", "/v2/storage", new JObject { ["object_ids"] = ids }.ToString(Formatting.None));
		return JObject.Parse(json)["objects"]?.ToObject<List<NakamaStorageObject>>() ?? new List<NakamaStorageObject>();
	}

	public async UniTask WriteStorageAsync(IReadOnlyList<NakamaStorageWrite> objects)
	{
		string body = JsonConvert.SerializeObject(new { objects });
		await CallAsync("PUT", "/v2/storage", body);
	}

	/// <summary>Calls a server RPC with a JSON payload; returns the RPC's own payload string.</summary>
	public async UniTask<string> RpcAsync(string id, string payloadJson)
	{
		// The REST gateway takes the payload as a JSON string literal.
		string body = JsonConvert.SerializeObject(payloadJson ?? "{}");
		string json = await CallAsync("POST", "/v2/rpc/" + Uri.EscapeDataString(id), body);
		return (string)JObject.Parse(json)["payload"] ?? string.Empty;
	}

	/// <summary>Top of a leaderboard.</summary>
	public async UniTask<List<NakamaLeaderboardRecord>> ListLeaderboardAsync(string leaderboardId, int limit)
	{
		string json = await CallAsync("GET", $"/v2/leaderboard/{Uri.EscapeDataString(leaderboardId)}?limit={limit}", null);
		return ParseRecords(json);
	}

	/// <summary>Records around this player (own record included if any).</summary>
	public async UniTask<List<NakamaLeaderboardRecord>> ListLeaderboardAroundMeAsync(string leaderboardId, int limit)
	{
		await EnsureSessionAsync();
		string path = $"/v2/leaderboard/{Uri.EscapeDataString(leaderboardId)}/owner/{_userId}?limit={limit}";
		return ParseRecords(await CallAsync("GET", path, null));
	}

	/// <summary>Name shown in the leaderboards.</summary>
	public UniTask UpdateDisplayNameAsync(string displayName) =>
		CallAsync("PUT", "/v2/account", new JObject { ["display_name"] = displayName }.ToString(Formatting.None));

	private static List<NakamaLeaderboardRecord> ParseRecords(string json) =>
		JObject.Parse(json)["records"]?.ToObject<List<NakamaLeaderboardRecord>>() ?? new List<NakamaLeaderboardRecord>();

	// ── Transport ────────────────────────────────────────────────────────────────────────────

	// Bearer call; one retry with a fresh login after a 401 (token revoked or server keys rotated).
	private async UniTask<string> CallAsync(string method, string path, string body)
	{
		await EnsureSessionAsync();
		try
		{
			return await SendAsync(method, path, body, basicAuth: false);
		}
		catch (NakamaException e) when (e.Status == 401)
		{
			Log("401, logging in again");
			_token = null;
			_tokenExpiry = 0;
			await EnsureSessionAsync();
			return await SendAsync(method, path, body, basicAuth: false);
		}
	}

	private async UniTask<string> SendAsync(string method, string path, string body, bool basicAuth)
	{
		using var request = new UnityWebRequest(_profile.BaseUrl + path, method);
		request.downloadHandler = new DownloadHandlerBuffer();
		if (body != null)
		{
			request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
			request.SetRequestHeader("Content-Type", "application/json");
		}
		request.SetRequestHeader("Accept", "application/json");
		request.SetRequestHeader("Authorization", basicAuth
			? "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(_profile.ServerKey + ":"))
			: "Bearer " + _token);
		request.timeout = Mathf.Max(1, _profile.TimeoutSeconds);

		try
		{
			await request.SendWebRequest();
		}
		catch (UnityWebRequestException e)
		{
			throw new NakamaException(e.ResponseCode, $"{method} {path}: {e.ResponseCode} {ErrorText(e)}");
		}
		return request.downloadHandler.text;
	}

	private static string ErrorText(UnityWebRequestException e)
	{
		if (!string.IsNullOrEmpty(e.Text))
		{
			try
			{
				string message = (string)JObject.Parse(e.Text)["message"];
				if (!string.IsNullOrEmpty(message))
					return message;
			}
			catch (Exception)
			{
				// not JSON — fall through
			}
		}
		return e.Error;
	}

	private void Log(string message)
	{
		if (_verbose)
			Debug.Log($"[Online:{_profile.Id}] {message}");
	}
}
