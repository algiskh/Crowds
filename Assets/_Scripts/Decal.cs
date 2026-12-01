using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class Decal : MonoBehaviour
{
	private string _id;
	private DecalProjector _projector;
	private Vector3 _baseSize;
	public string Id => _id;

	public void Initialize(DecalConfig config)
	{
		_id = config.Id;
		_projector = GetComponent<DecalProjector>();
		if (_projector == null)
		{
			throw new NullReferenceException("Failed to find decal projector in prefab");
		}
		_projector.material = config.GetMaterial();
		_baseSize = _projector.size;
	}

	/// <summary>
	/// Applies a random variation (atlas cell, rotation, scale) on spawn.
	/// Called on every pop from the pool, not only on creation.
	/// If <paramref name="alignToDirection"/> — the random rotation is skipped, to
	/// keep the orientation along the given direction (e.g. along the bullet trajectory).
	/// </summary>
	public void ApplyVariation(DecalConfig config, bool alignToDirection = false, float scale = 1f)
	{
		if (_projector == null)
			_projector = GetComponent<DecalProjector>();
		SetShrink(1f); // a pooled decal may come back shrunk (sucked into a blood pool)

		if (config.TryGetRandomCell(out var uvScale, out var uvBias))
		{
			_projector.uvScale = uvScale;
			_projector.uvBias = uvBias;
		}

		transform.localScale = Vector3.one * config.Size * config.GetScaleJitter() * (scale > 0f ? scale : 1f);

		if (config.RandomRoll && !alignToDirection)
			transform.Rotate(0f, 0f, UnityEngine.Random.Range(0f, 360f), Space.Self);
	}

	public void Show()
	{
		SetFade(1f);
		gameObject.SetActive(true);
	}

	/// <summary>Opacity 0..1 (DecalProjector.fadeFactor): DecalSystem fades decals out at the end of their life.</summary>
	public void SetFade(float fade)
	{
		if (_projector == null)
			_projector = GetComponent<DecalProjector>();
		_projector.fadeFactor = fade;
	}

	/// <summary>Footprint multiplier (projector width/height; the depth stays): blood stains shrink into a pool.</summary>
	public void SetShrink(float k)
	{
		if (_projector == null)
			_projector = GetComponent<DecalProjector>();
		if (_baseSize == Vector3.zero)
			_baseSize = _projector.size;
		_projector.size = new Vector3(_baseSize.x * k, _baseSize.y * k, _baseSize.z);
	}

	public void Hide()
	{
		gameObject.SetActive(false);
	}
}
