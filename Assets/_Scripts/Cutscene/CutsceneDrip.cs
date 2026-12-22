using System;
using UnityEngine;

/// <summary>
/// Drops that fall one by one from an edge into a puddle (K2 «Ночная смена»: blood from Hale's table): each swells under the edge, comes off,
/// falls and throws up a few small ones. Like the rest of a cutscene a pure function of the time (<see cref="Evaluate"/>, called by
/// CutscenePlayer), so it can be scrubbed. Lies at the edge, the drops are its children. Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutsceneDrip : MonoBehaviour
{
	[SerializeField, Tooltip("The drop: a ball of diameter 1.")] private Transform _drop;
	[SerializeField, Tooltip("Small drops thrown up from the puddle.")] private Transform[] _splash = Array.Empty<Transform>();
	[SerializeField, Tooltip("When the drops come off the edge, s from the start of the cutscene, in order.")] private float[] _times = Array.Empty<float>();
	[SerializeField, Min(0.01f), Tooltip("From the edge down to the puddle, m.")] private float _height = 0.7f;
	[SerializeField, Min(0.001f), Tooltip("Diameter of a drop, m.")] private float _size = 0.015f;
	[SerializeField, Min(0.05f), Tooltip("A drop swells so long before it comes off, s.")] private float _swell = 1.1f;

	private const float Gravity = 9.81f, SplashTime = 0.24f;

	public void Set(Transform drop, Transform[] splash, float[] times, float height) =>
		(_drop, _splash, _times, _height) = (drop, splash, times, height);

	/// <summary>How long a drop falls, s.</summary>
	public static float Fall(float height) => Mathf.Sqrt(2f * height / Gravity);

	public void Evaluate(float time)
	{
		float fall = Fall(_height);
		int next = 0; // the first drop that hasn't come off yet
		while (next < _times.Length && time >= _times[next])
			next++;
		float since = next > 0 ? time - _times[next - 1] : float.MaxValue;
		bool falls = since < fall;
		float swell = !falls && next < _times.Length ? Mathf.Clamp01(1f - (_times[next] - time) / _swell) : 0f;
		Show(_drop, falls || swell > 0f);
		if (falls)
		{
			// Drawn out by its speed, as thin as the length asks for.
			float length = 1f + 2.2f * since / fall, width = 1f / Mathf.Sqrt(length);
			_drop.localPosition = Vector3.down * Mathf.Min(_height, 0.5f * Gravity * since * since + _size * 0.6f);
			_drop.localScale = new Vector3(width, length, width) * _size;
		}
		else if (swell > 0f)
		{
			float grown = Mathf.Sqrt(swell), hangs = Mathf.SmoothStep(0f, 1f, (swell - 0.7f) / 0.3f); // it hangs lower just before it comes off
			_drop.localPosition = Vector3.down * (_size * (0.15f + 0.45f * hangs) * grown);
			_drop.localScale = new Vector3(1f - 0.12f * hangs, 0.7f + 0.5f * hangs, 1f - 0.12f * hangs) * (_size * grown);
		}
		float s = (since - fall) / SplashTime;
		for (int i = 0; i < _splash.Length; i++)
		{
			bool shown = s >= 0f && s < 1f;
			Show(_splash[i], shown);
			if (!shown)
				continue;
			float angle = (i + 0.35f * next) * Mathf.PI * 2f / _splash.Length, far = 0.035f + 0.02f * Mathf.Repeat(i * 0.618f + next * 0.37f, 1f), up = 0.03f + 0.025f * Mathf.Repeat(i * 0.414f + next * 0.71f, 1f);
			_splash[i].localPosition = new Vector3(Mathf.Cos(angle) * far * s, -_height + 4f * up * s * (1f - s), Mathf.Sin(angle) * far * s);
			_splash[i].localScale = Vector3.one * (_size * 0.42f * (1f - 0.5f * s));
		}
	}

	private static void Show(Transform t, bool shown)
	{
		if (t.gameObject.activeSelf != shown)
			t.gameObject.SetActive(shown);
	}
}
