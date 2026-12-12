using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Snowstorm strength 0..1 for a winter level: more and faster snow (<see cref="Snowfall"/>), snow blown along the
/// ground (Crowds/Snow Drift quad) and thicker fog. Changes nothing until <see cref="Set"/> is called.
/// See Docs/WinterLevelFeature.md.
/// </summary>
public sealed class Blizzard : MonoBehaviour
{
	[SerializeField, Required] private Snowfall _snowfall;
	[SerializeField] private Renderer _groundDrift;

	[SerializeField, BoxGroup("Snow"), Tooltip("Wind X, fall speed, wind Z, m/s.")] private Vector3 _calmWind = new(1.1f, 1.7f, -0.6f);
	[SerializeField, BoxGroup("Snow")] private Vector3 _stormWind = new(9f, 4.5f, -5f);
	[SerializeField, BoxGroup("Snow"), Range(0f, 1f), Tooltip("Share of the flakes shown in calm weather.")] private float _calmFlakes = 0.4f;
	[SerializeField, BoxGroup("Snow"), Tooltip("Flakes stretched along the wind in the storm (0 = round).")] private float _stormStretch = 4f;
	[SerializeField, BoxGroup("Fog")] private float _stormFogDensity = 0.06f;
	[SerializeField, BoxGroup("Fog")] private Color _stormFogColor = new(0.43f, 0.47f, 0.57f);
	[SerializeField, BoxGroup("Fog"), Tooltip("Thick haze: nothing below is seen from high above (the fly-in).")]
	private float _hazeFogDensity = 0.09f;
	[SerializeField, BoxGroup("Ground"), Range(0f, 1f)] private float _calmDrift = 0.15f;
	[SerializeField, BoxGroup("Ground"), Range(0f, 1f)] private float _stormDrift = 1f;

	private static readonly int TravelId = Shader.PropertyToID("_Travel");
	private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

	private static readonly int NoiseId = Shader.PropertyToID("_Noise");
	private const int NoiseSize = 256; // CELLS in SnowDrift.shader

	private Texture2D _noise;
	private bool _captured;
	private float _calmFogDensity;
	private Color _calmFogColor;
	private Vector3 _travel;
	private MaterialPropertyBlock _block;

	public Color FogColor => RenderSettings.fogColor;

	/// <summary>Every frame: storm strength 0..1 and the frame's time (the wind's way is integrated, so it can change).
	/// <paramref name="haze"/> 0..1: thick fog on top of it.</summary>
	public void Set(float storm, float dt, float haze = 0f)
	{
		if (!_captured)
		{
			_captured = true; // what NightLighting has set
			_calmFogDensity = RenderSettings.fogDensity;
			_calmFogColor = RenderSettings.fogColor;
		}
		storm = Mathf.Clamp01(storm);
		_travel += Vector3.Lerp(_calmWind, _stormWind, storm) * dt;
		_snowfall.SetStorm(_travel, Vector3.Lerp(_calmWind, _stormWind, storm), Mathf.Lerp(_calmFlakes, 1f, storm), _stormStretch * storm);

		RenderSettings.fogDensity = Mathf.Lerp(Mathf.Lerp(_calmFogDensity, _stormFogDensity, storm), _hazeFogDensity, haze);
		RenderSettings.fogColor = Color.Lerp(_calmFogColor, _stormFogColor, storm);
		var camera = Camera.main;
		if (camera != null)
			camera.backgroundColor = RenderSettings.fogColor;

		if (_groundDrift == null)
			return;
		if (_block == null)
		{
			_block = new MaterialPropertyBlock();
			_block.SetTexture(NoiseId, _noise = BuildNoise());
		}
		_block.SetVector(TravelId, _travel);
		_block.SetFloat(IntensityId, Mathf.Lerp(_calmDrift, _stormDrift, storm));
		_groundDrift.SetPropertyBlock(_block);
	}

	private void OnDestroy()
	{
		if (_noise != null)
			Destroy(_noise);
	}

	// Random values for the drift's noise, one per cell; tiles.
	private static Texture2D BuildNoise()
	{
		var random = new System.Random(7351);
		var values = new byte[NoiseSize * NoiseSize];
		random.NextBytes(values);
		var texture = new Texture2D(NoiseSize, NoiseSize, TextureFormat.R8, false, true)
		{
			name = "SnowDriftNoise",
			hideFlags = HideFlags.HideAndDontSave,
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Bilinear,
		};
		texture.SetPixelData(values, 0);
		texture.Apply(false, true);
		return texture;
	}
}
