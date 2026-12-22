using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Night look for a level, the same as the main menu backdrop (NeonUiBuilder.SetupLighting): dim violet moonlight,
/// trilight ambient, violet exp² fog, solid fog-coloured camera background, plus a global post volume (bloom for the
/// street lamps, vignette). Applied when the level is instantiated, restored when it goes away (render settings
/// belong to the scene, so a scene reload resets them anyway). A soft light follows the player so the hero stays
/// readable between the lamps. Put on the LevelRoot; used by the night Infinite Scroll (Docs/NightScrollFeature.md).
/// </summary>
public sealed class NightLighting : MonoBehaviour
{
	/// <summary>Another look the level can be taken to (OutdoorLight): the colours this component sets, without the player's light.</summary>
	[System.Serializable]
	public struct Look
	{
		public Color Sun;
		public float SunIntensity;
		public Color Sky, Equator, Ground, Fog;
		public float FogDensity;
	}

	[SerializeField, BoxGroup("Sun")] private Color _sunColor = new(0.58f, 0.52f, 0.95f);
	[SerializeField, BoxGroup("Sun"), Tooltip("Menu: 0.55. A bit more here: the top-down camera sees mostly the ground.")]
	private float _sunIntensity = 0.75f;
	[SerializeField, BoxGroup("Sun"), Tooltip("Light straight from above, as under ceiling lamps: shadows stay under the feet. The open sky of OutdoorLight keeps the scene's direction.")]
	private bool _sunOverhead;
	[SerializeField, BoxGroup("Sun"), Tooltip("Baked map of ceiling lamps (light cookie), centred on this object. Empty = even light.")]
	private Texture2D _sunCookie;
	[SerializeField, BoxGroup("Sun"), Tooltip("Side of the square the map covers, m.")] private float _sunCookieSize = 100f;
	[SerializeField, BoxGroup("Sun"), Tooltip("Pitch and yaw of the light the map is baked for.")]
	private Vector2 _sunCookieAngles = new(60f, -123f);

	[SerializeField, BoxGroup("Ambient")] private Color _ambientSky = new(0.27f, 0.21f, 0.43f);
	[SerializeField, BoxGroup("Ambient")] private Color _ambientEquator = new(0.17f, 0.13f, 0.27f);
	[SerializeField, BoxGroup("Ambient")] private Color _ambientGround = new(0.07f, 0.06f, 0.11f);

	[SerializeField, BoxGroup("Fog")] private Color _fogColor = new(0.102f, 0.078f, 0.188f); // NeonPalette 0x1A1430
	[SerializeField, BoxGroup("Fog")] private float _fogDensity = 0.0125f;

	[SerializeField, BoxGroup("Post"), Tooltip("Global volume profile (the menu's MenuBackdropProfile: bloom, vignette).")]
	private VolumeProfile _profile;

	[SerializeField, BoxGroup("Player light"), Tooltip("Soft light over the player. Intensity 0 = none.")]
	private float _playerLightIntensity = 2.2f;
	[SerializeField, BoxGroup("Player light")] private float _playerLightRange = 10f;
	[SerializeField, BoxGroup("Player light")] private Color _playerLightColor = new(1f, 0.92f, 0.8f);
	[SerializeField, BoxGroup("Player light")] private float _playerLightHeight = 4f;

	[SerializeField, BoxGroup("Mobile"), Range(0.1f, 1f), Tooltip(
		"Phones at medium graphics quality (low: 0.4 at most, high: full; GraphicsQuality): point/spot light ranges under this root (street lamps) and the player light × this. Forward+ " +
		"shades every light per pixel over its whole range: ×0.5 saves ~23 ms of an 84 ms frame on a Mali-G52 and " +
		"looks the same from the game camera (Docs/MobilePerf.md ▸ Night).")]
	private float _mobileLightRangeScale = 0.5f;

	private struct Saved
	{
		public bool Valid;
		public Light Sun;
		public Color SunColor;
		public float SunIntensity;
		public Quaternion SunRotation;
		public Vector3 SunPosition;
		public Texture SunCookie;
		public Vector2 SunCookieSize, SunCookieOffset;
		public AmbientMode AmbientMode;
		public Color AmbientSky, AmbientEquator, AmbientGround;
		public Material Skybox;
		public bool Fog;
		public FogMode FogMode;
		public Color FogColor;
		public float FogDensity;
		public Camera Camera;
		public CameraClearFlags ClearFlags;
		public Color Background;
	}

	private static NightLighting _current;

	/// <summary>A dark level is on: things that glow turn their light up (Liquidator visor).</summary>
	public static bool Active => _current != null;

	private Saved _saved;
	private float _brightness = 1f, _outdoorShare;
	private Look _outdoor;
	private readonly System.Collections.Generic.List<(Light light, float range)> _scaledLights = new();
	private GameObject _volume;
	private Transform _playerLight;
	private Transform _player;

	private void OnEnable()
	{
		_current = this;
		var sun = FindSun();
		var camera = Camera.main;
		_saved = new Saved
		{
			Valid = true,
			Sun = sun,
			SunColor = sun != null ? sun.color : default,
			SunIntensity = sun != null ? sun.intensity : 0f,
			SunRotation = sun != null ? sun.transform.rotation : Quaternion.identity,
			AmbientMode = RenderSettings.ambientMode,
			AmbientSky = RenderSettings.ambientSkyColor,
			AmbientEquator = RenderSettings.ambientEquatorColor,
			AmbientGround = RenderSettings.ambientGroundColor,
			Skybox = RenderSettings.skybox,
			Fog = RenderSettings.fog,
			FogMode = RenderSettings.fogMode,
			FogColor = RenderSettings.fogColor,
			FogDensity = RenderSettings.fogDensity,
			Camera = camera,
			ClearFlags = camera != null ? camera.clearFlags : default,
			Background = camera != null ? camera.backgroundColor : default,
		};

		if (sun != null)
		{
			sun.color = _sunColor;
			sun.intensity = _sunIntensity;
			TurnSun(0f);
			PutCookie(sun);
		}
		RenderSettings.skybox = null;
		RenderSettings.ambientMode = AmbientMode.Trilight;
		RenderSettings.ambientSkyColor = _ambientSky;
		RenderSettings.ambientEquatorColor = _ambientEquator;
		RenderSettings.ambientGroundColor = _ambientGround;
		RenderSettings.fog = true;
		RenderSettings.fogMode = FogMode.ExponentialSquared;
		RenderSettings.fogColor = _fogColor;
		RenderSettings.fogDensity = _fogDensity;
		DynamicGI.UpdateEnvironment();
		if (camera != null)
		{
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = _fogColor;
			// Bloom/tonemapping volume below; on phones the game camera stays without post (MobileRenderDefaults).
			if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
				data.renderPostProcessing = !Application.isMobilePlatform || MobileRenderDefaults.GamePostProcessing;
		}

		if (_profile != null)
		{
			_volume = new GameObject("NightVolume");
			_volume.transform.SetParent(transform, false);
			var volume = _volume.AddComponent<Volume>();
			volume.isGlobal = true;
			volume.priority = 10f;
			volume.sharedProfile = _profile;
		}

		if (_playerLightIntensity > 0f)
		{
			var go = new GameObject("NightPlayerLight");
			go.transform.SetParent(transform, false);
			var light = go.AddComponent<Light>();
			light.type = LightType.Point;
			light.color = _playerLightColor;
			light.intensity = _playerLightIntensity;
			light.range = _playerLightRange;
			light.shadows = LightShadows.None;
			_playerLight = go.transform;
		}

		float rangeScale = GraphicsQuality.LightRange(_mobileLightRangeScale);
		if (rangeScale < 1f)
		{
			foreach (var light in GetComponentsInChildren<Light>(true))
			{
				if (light.type != LightType.Point && light.type != LightType.Spot)
					continue;
				_scaledLights.Add((light, light.range));
				light.range *= rangeScale;
			}
		}
	}

	/// <summary>Scales the sun and the ambient of this level light (1 = as set up): power cuts (TunnelLights).</summary>
	public void SetBrightness(float share)
	{
		_brightness = share;
		ApplyLook();
	}

	/// <summary>Mixes in the light of the open sky, 0..1; SetBrightness doesn't dim it.</summary>
	public void SetOutdoor(in Look look, float share)
	{
		_outdoor = look;
		_outdoorShare = share;
		ApplyLook();
	}

	// outdoor: 0 = the level's own light, 1 = the scene's direction.
	private void TurnSun(float outdoor)
	{
		if (!_sunOverhead && _sunCookie == null)
			return;
		var scene = _saved.SunRotation;
		var own = _sunCookie != null
			? Quaternion.Euler(_sunCookieAngles.x, _sunCookieAngles.y, 0f)
			: Quaternion.Euler(90f, scene.eulerAngles.y, 0f);
		_saved.Sun.transform.rotation = Quaternion.Slerp(own, scene, outdoor);
	}

	private void PutCookie(Light sun)
	{
		if (_sunCookie == null)
			return;
		var data = sun.GetUniversalAdditionalLightData();
		_saved.SunPosition = sun.transform.position;
		_saved.SunCookie = sun.cookie;
		_saved.SunCookieSize = data.lightCookieSize;
		_saved.SunCookieOffset = data.lightCookieOffset;
		sun.transform.position = transform.position;
		sun.cookie = _sunCookie;
		data.lightCookieSize = Vector2.one * _sunCookieSize;
		data.lightCookieOffset = Vector2.zero;
	}

	private void TakeCookieOff()
	{
		if (_sunCookie == null)
			return;
		var data = _saved.Sun.GetUniversalAdditionalLightData();
		_saved.Sun.transform.position = _saved.SunPosition;
		_saved.Sun.cookie = _saved.SunCookie;
		data.lightCookieSize = _saved.SunCookieSize;
		data.lightCookieOffset = _saved.SunCookieOffset;
	}

	private void ApplyLook()
	{
		if (!_saved.Valid)
			return;
		float k = _outdoorShare;
		if (_saved.Sun != null)
		{
			_saved.Sun.color = Color.Lerp(_sunColor, _outdoor.Sun, k);
			_saved.Sun.intensity = Mathf.Lerp(_sunIntensity * _brightness, _outdoor.SunIntensity, k);
			TurnSun(k);
		}
		RenderSettings.ambientSkyColor = Color.Lerp(_ambientSky * _brightness, _outdoor.Sky, k);
		RenderSettings.ambientEquatorColor = Color.Lerp(_ambientEquator * _brightness, _outdoor.Equator, k);
		RenderSettings.ambientGroundColor = Color.Lerp(_ambientGround * _brightness, _outdoor.Ground, k);
		RenderSettings.fogColor = Color.Lerp(_fogColor, _outdoor.Fog, k);
		RenderSettings.fogDensity = Mathf.Lerp(_fogDensity, _outdoor.FogDensity, k);
		if (_saved.Camera != null)
			_saved.Camera.backgroundColor = RenderSettings.fogColor;
	}

	private void LateUpdate()
	{
		if (_playerLight == null)
			return;
		if (_player == null)
		{
			var player = FindFirstObjectByType<Player>();
			if (player == null)
				return;
			_player = player.transform;
		}
		_playerLight.position = _player.position + Vector3.up * _playerLightHeight;
	}

	private void OnDisable()
	{
		if (_current == this)
			_current = null;
		foreach (var (light, range) in _scaledLights)
			if (light != null)
				light.range = range;
		_scaledLights.Clear();
		if (_volume != null)
			Destroy(_volume);
		if (_playerLight != null)
			Destroy(_playerLight.gameObject);
		_volume = null;
		_playerLight = null;
		_player = null;
		if (!_saved.Valid)
			return;
		if (_saved.Sun != null)
		{
			_saved.Sun.color = _saved.SunColor;
			_saved.Sun.intensity = _saved.SunIntensity;
			if (_sunOverhead || _sunCookie != null)
				_saved.Sun.transform.rotation = _saved.SunRotation;
			TakeCookieOff();
		}
		RenderSettings.skybox = _saved.Skybox;
		RenderSettings.ambientMode = _saved.AmbientMode;
		RenderSettings.ambientSkyColor = _saved.AmbientSky;
		RenderSettings.ambientEquatorColor = _saved.AmbientEquator;
		RenderSettings.ambientGroundColor = _saved.AmbientGround;
		RenderSettings.fog = _saved.Fog;
		RenderSettings.fogMode = _saved.FogMode;
		RenderSettings.fogColor = _saved.FogColor;
		RenderSettings.fogDensity = _saved.FogDensity;
		DynamicGI.UpdateEnvironment();
		if (_saved.Camera != null)
		{
			_saved.Camera.clearFlags = _saved.ClearFlags;
			_saved.Camera.backgroundColor = _saved.Background;
		}
		_saved = default;
	}

	private static Light FindSun()
	{
		if (RenderSettings.sun != null)
			return RenderSettings.sun;
		foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
			if (light.type == LightType.Directional && light.isActiveAndEnabled)
				return light;
		return null;
	}
}
