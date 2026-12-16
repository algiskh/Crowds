using System;
using UnityEngine;

/// <summary>
/// The television of a cutscene: shows the channel of the current moment, switches with a glitch and lights the room. The
/// light is three spots across the screen, each in the colour of its third of the picture (measured by the builder), so
/// the room changes with the channel and the shadows are soft like those of a screen. Also the window of the trailer seen
/// from outside. A pure function of the time (<see cref="Evaluate"/>). Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutsceneTv : MonoBehaviour
{
	[Serializable]
	public sealed class Channel
	{
		public string Name;
		[Tooltip("None = static.")] public Texture2D Picture;
		public AudioClip Sound;
		[Tooltip("Seconds from the start of the cutscene.")] public float Time;
		[Tooltip("Colours of the left / middle / right third of the picture.")] public Color Left = Color.white, Middle = Color.white, Right = Color.white;
		[Range(0f, 1f), Tooltip("How much the light jumps: static and stage lights a lot, a still card hardly.")] public float Flicker = 0.2f;
		[Min(0f), Tooltip("Flashes per second, for music. 0 = none.")] public float Beat;
		[Min(1f), Tooltip("The picture grows up to this by the end of the channel, faster and faster. 1 = stands still.")] public float Zoom = 1f;
		[Tooltip("What it zooms in on, 0..1 from the lower left corner.")] public Vector2 ZoomAt = new(0.5f, 0.5f);
	}

	private static readonly int MainTex = Shader.PropertyToID("_MainTex"), Static = Shader.PropertyToID("_Static"), Glitch = Shader.PropertyToID("_Glitch"),
		Brightness = Shader.PropertyToID("_Brightness"), Clock = Shader.PropertyToID("_Clock"), Window = Shader.PropertyToID("_Window"), BaseColor = Shader.PropertyToID("_BaseColor");

	[SerializeField, Tooltip("In the order of time.")] private Channel[] _channels = Array.Empty<Channel>();
	[SerializeField] private Renderer _screen;
	[SerializeField] private float _screenBrightness = 1.25f;
	[SerializeField, Tooltip("Left, middle, right, as the viewer of the TV sees them.")] private Light[] _lights = Array.Empty<Light>();
	[SerializeField] private float _lightIntensity = 9f;
	[SerializeField, Tooltip("Light thrown back by the walls.")] private Light _bounce;
	[SerializeField] private float _bounceIntensity = 0.5f;
	[SerializeField] private Renderer[] _windows = Array.Empty<Renderer>();
	[SerializeField] private float _windowBrightness = 0.95f;
	[SerializeField, Tooltip("Of each window: x = how bright it is, y = how hard it blinks, those near the TV the most. Empty = 1, 1.")]
	private Vector2[] _windowShares = Array.Empty<Vector2>();
	[SerializeField] private Light _windowLight;
	[SerializeField] private float _windowIntensity = 22f;
	[SerializeField] private float _glitchTime = 0.4f;
	[SerializeField, Tooltip("When the last channel has fully zoomed in, s from its start.")] private float _lastChannel = 5f;

	private MaterialPropertyBlock _block;

	public Channel[] Channels => _channels;

	/// <summary>The channel at the moment, −1 before the first.</summary>
	public int At(float time)
	{
		int i = _channels.Length - 1;
		while (i >= 0 && _channels[i].Time > time)
			i--;
		return i;
	}

	/// <summary>0..1..0 around the moment a button of the remote switches the channel.</summary>
	public float Press(float time)
	{
		float best = 0f;
		foreach (var c in _channels)
			if (c.Time > 0f)
				best = Mathf.Max(best, 1f - Mathf.Abs(time - c.Time + 0.03f) / 0.16f);
		return Mathf.SmoothStep(0f, 1f, best);
	}

	// The visible part of the picture (size, centre): a camera move of the programme itself.
	private static Vector4 Zoomed(Channel channel, float share)
	{
		share = Mathf.Clamp01(share);
		float k = share * share * (1.6f - 0.6f * share); // slow at first
		float size = 1f / Mathf.Pow(Mathf.Max(1f, channel.Zoom), k), half = size * 0.5f;
		var centre = Vector2.Lerp(new Vector2(0.5f, 0.5f), channel.ZoomAt, k);
		return new Vector4(size, Mathf.Clamp(centre.x, half, 1f - half), Mathf.Clamp(centre.y, half, 1f - half));
	}

	public void Evaluate(float time)
	{
		int index = At(time);
		if (index < 0)
			return;
		var channel = _channels[index];
		float since = time - channel.Time;
		float glitch = index == 0 ? 0f : Mathf.Clamp01(1f - since / _glitchTime);
		bool noise = channel.Picture == null;

		_block ??= new MaterialPropertyBlock();
		_screen.GetPropertyBlock(_block);
		_block.SetTexture(MainTex, noise ? Texture2D.blackTexture : channel.Picture);
		_block.SetFloat(Static, noise ? 1f : 0f);
		_block.SetFloat(Glitch, glitch);
		_block.SetFloat(Clock, time);
		_block.SetVector(Window, Zoomed(channel, since / ((index + 1 < _channels.Length ? _channels[index + 1].Time : channel.Time + _lastChannel) - channel.Time)));

		// Light: a slow unrest + a fast one, stage flashes, and a blink to black on the switch.
		float slow = Mathf.PerlinNoise(time * 2.3f, index * 7.1f) - 0.5f, fast = Mathf.PerlinNoise(index * 3.3f, time * 17f) - 0.5f;
		float level = 1f + channel.Flicker * (slow * 0.9f + fast * 0.9f);
		if (channel.Beat > 0f)
			level *= 0.75f + 0.65f * Mathf.Exp(-Mathf.Repeat(since * channel.Beat, 1f) * 3.5f);
		if (glitch > 0f)
			level *= since < 0.07f ? 0.12f : 0.6f + 0.8f * Mathf.PerlinNoise(time * 40f, 1.5f);
		_block.SetFloat(Brightness, _screenBrightness * Mathf.Lerp(1f, level, 0.45f));
		_screen.SetPropertyBlock(_block);

		Color white = new(0.8f, 0.87f, 1f);
		Color Tint(Color c) => Color.Lerp(c, white, glitch * 0.6f);
		Color left = Tint(channel.Left), middle = Tint(channel.Middle), right = Tint(channel.Right), mean = (left + middle + right) / 3f;
		for (int i = 0; i < _lights.Length; i++)
		{
			// Each third moves a little on its own.
			float own = 1f + channel.Flicker * 0.7f * (Mathf.PerlinNoise(time * 6f, 20f + i * 5f) - 0.5f);
			_lights[i].color = i == 0 ? left : i == 1 ? middle : right;
			_lights[i].intensity = _lightIntensity * level * own;
		}
		if (_bounce != null)
		{
			_bounce.color = mean;
			_bounce.intensity = _bounceIntensity * level;
		}
		if (_windowLight != null)
		{
			_windowLight.color = mean;
			_windowLight.intensity = _windowIntensity * level;
		}
		for (int i = 0; i < _windows.Length; i++)
		{
			var w = _windows[i];
			var share = i < _windowShares.Length ? _windowShares[i] : Vector2.one;
			w.GetPropertyBlock(_block);
			_block.SetColor(BaseColor, mean * (_windowBrightness * share.x * Mathf.Max(0.12f, 1f + (level - 1f) * share.y)));
			w.SetPropertyBlock(_block);
		}
	}
}
