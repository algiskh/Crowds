using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class Decal : MonoBehaviour
{
	private string _id;
	private DecalProjector _projector;
	private Vector3 _baseSize;
	private Material _material;
	private FlatDecals _flat;
	public string Id => _id;

	// Drawn flat (FlatDecals): place in the batch and the floor found under the stain.
	internal int FlatIndex = -1;
	internal bool FlatDirty, FlatGroundKnown, FlatOnGround;
	internal Vector3 FlatGroundAt;
	internal float FlatGroundY;

	public void Initialize(DecalConfig config)
	{
		_id = config.Id;
		_projector = GetComponent<DecalProjector>();
		if (_projector == null)
		{
			throw new NullReferenceException("Failed to find decal projector in prefab");
		}
		_projector.material = _material = config.GetMaterial();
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

	/// <param name="flat">As a flat quad of the shared mesh (<see cref="FlatDecals"/>, low graphics) instead of a projector.</param>
	public void Show(bool flat = false)
	{
		SetFade(1f);
		LeaveBatch();
		if (flat && (_flat = FlatDecals.For(_material)) != null)
		{
			FlatGroundKnown = false;
			_flat.Add(this);
		}
		_projector.enabled = _flat == null; // a disabled projector still keeps the size, atlas cell and fade
		gameObject.SetActive(true);
	}

	internal void GetFlat(out Vector2 size, out Vector2 uvScale, out Vector2 uvBias, out float fade)
	{
		size = _projector.size;
		if (_projector.scaleMode == DecalScaleMode.InheritFromHierarchy)
			size *= transform.lossyScale.x;
		uvScale = _projector.uvScale;
		uvBias = _projector.uvBias;
		fade = _projector.fadeFactor;
	}

	private void LeaveBatch()
	{
		if (_flat != null)
			_flat.Remove(this);
		_flat = null;
	}

	private void OnDestroy() => LeaveBatch();

	/// <summary>Opacity 0..1 (DecalProjector.fadeFactor): DecalSystem fades decals out at the end of their life.</summary>
	public void SetFade(float fade)
	{
		if (_projector == null)
			_projector = GetComponent<DecalProjector>();
		_projector.fadeFactor = fade;
		FlatDirty = true;
	}

	/// <summary>Footprint multiplier (projector width/height; the depth stays): blood stains shrink into a pool.</summary>
	public void SetShrink(float k)
	{
		if (_projector == null)
			_projector = GetComponent<DecalProjector>();
		if (_baseSize == Vector3.zero)
			_baseSize = _projector.size;
		_projector.size = new Vector3(_baseSize.x * k, _baseSize.y * k, _baseSize.z);
		FlatDirty = true;
	}

	public void Hide()
	{
		LeaveBatch();
		gameObject.SetActive(false);
	}
}
