using System;
using UnityEngine;

/// <summary>
/// A flash far away that comes in pulses: a glow behind the mountains, a light without shadows from there, the ambient light and the
/// haze go with it. Like the rest of a cutscene a pure function of the time (<see cref="Evaluate"/>, called by CutscenePlayer after it
/// has set the light of the shot). Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutsceneFlash : MonoBehaviour
{
	[Serializable]
	public struct Pulse
	{
		[Tooltip("Begins, s from the start of the cutscene.")] public float Time;
		public float Rise, Fall, Power;
	}

	[SerializeField] private Pulse[] _pulses = Array.Empty<Pulse>();
	[SerializeField] private Light _light;
	[SerializeField, Tooltip("Intensity of the light at power 1.")] private float _intensity = 1.6f;
	[SerializeField, Tooltip("Additive pictures: the wide glow and its core.")] private Renderer[] _glows = Array.Empty<Renderer>();
	[SerializeField, ColorUsage(false, true)] private Color[] _colors = Array.Empty<Color>();
	[SerializeField, Tooltip("Added to the ambient light and to the fog at power 1.")] private Color _ambient = Color.black, _fog = Color.black;

	private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
	private MaterialPropertyBlock _block;

	public void Set(Pulse[] pulses, Light light, float intensity, Renderer[] glows, Color[] colors, Color ambient, Color fog) =>
		(_pulses, _light, _intensity, _glows, _colors, _ambient, _fog) = (pulses, light, intensity, glows, colors, ambient, fog);

	public float Power(float time)
	{
		float power = 0f;
		foreach (var p in _pulses)
		{
			float t = time - p.Time;
			if (t > 0f)
				power += p.Power * (t < p.Rise ? Mathf.SmoothStep(0f, 1f, t / p.Rise) : Mathf.Exp(-(t - p.Rise) * 3f / p.Fall));
		}
		return power < 0.004f ? 0f : power * (0.9f + 0.1f * Mathf.Sin(time * 47f) * Mathf.Sin(time * 29f));
	}

	public void Evaluate(float time)
	{
		float power = Power(time);
		if (_light != null)
		{
			_light.enabled = power > 0f;
			_light.intensity = _intensity * power;
		}
		_block ??= new MaterialPropertyBlock();
		for (int i = 0; i < _glows.Length; i++)
		{
			_glows[i].enabled = power > 0f;
			var color = _colors[i] * power;
			color.a = 1f;
			_block.SetColor(BaseColor, color);
			_glows[i].SetPropertyBlock(_block);
		}
		if (power <= 0f)
			return;
		RenderSettings.ambientSkyColor += _ambient * power;
		RenderSettings.ambientEquatorColor += _ambient * power;
		RenderSettings.fogColor += _fog * power;
	}
}
