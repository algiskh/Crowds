using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Solid level geometry that stops bullets of both teams (walls, closed gate panels). No collider/physics layer
/// needed: BulletOverlapSystem tests each bullet's per-frame path against this box in the blocker's local space
/// (so rotated walls work). The box is <see cref="_size"/> around <see cref="_center"/> in local units, i.e. for a
/// scaled unit cube leave the defaults. Active while the GameObject is active (static registry, OnEnable/OnDisable),
/// so a gate panel that hides itself when open stops blocking. See Docs/KeyLevelFeature.md.
/// </summary>
public sealed class BulletBlocker : MonoBehaviour
{
	private static readonly List<BulletBlocker> ActiveList = new();

	/// <summary>All enabled blockers (read-only use).</summary>
	public static List<BulletBlocker> Active => ActiveList;

	[SerializeField, Tooltip("Box centre in local space.")] private Vector3 _center = Vector3.zero;
	[SerializeField, Tooltip("Box size in local space (unit cube = 1,1,1).")] private Vector3 _size = Vector3.one;
	[SerializeField, Tooltip("Effect played where a bullet hits (EffectsHolder id). Empty = none.")]
	private string _impactEffectId = string.Empty;

	public string ImpactEffectId => _impactEffectId;

	private void OnEnable()
	{
		if (!ActiveList.Contains(this))
			ActiveList.Add(this);
	}

	private void OnDisable() => ActiveList.Remove(this);

	// Per-frame cache (every bullet is tested against every blocker): world→local matrix + world AABB of the box.
	// Refreshed on the first test of a frame, so moving gates / recycled sectors are picked up next frame.
	private int _cacheFrame = -1;
	private Matrix4x4 _worldToLocal;
	private Vector3 _worldMin, _worldMax;

	private void RefreshCache()
	{
#if UNITY_EDITOR
		if (!Application.isPlaying)
			_cacheFrame = -1;
#endif
		int frame = Time.frameCount;
		if (_cacheFrame == frame)
			return;
		_cacheFrame = frame;
		var t = transform;
		_worldToLocal = t.worldToLocalMatrix;
		var m = t.localToWorldMatrix;
		Vector3 c = m.MultiplyPoint3x4(_center);
		Vector3 h = _size * 0.5f;
		var e = new Vector3(
			Mathf.Abs(m.m00) * h.x + Mathf.Abs(m.m01) * h.y + Mathf.Abs(m.m02) * h.z,
			Mathf.Abs(m.m10) * h.x + Mathf.Abs(m.m11) * h.y + Mathf.Abs(m.m12) * h.z,
			Mathf.Abs(m.m20) * h.x + Mathf.Abs(m.m21) * h.y + Mathf.Abs(m.m22) * h.z);
		_worldMin = c - e;
		_worldMax = c + e;
	}

	/// <summary>
	/// Segment <paramref name="from"/>→<paramref name="to"/> (world) vs the box. Returns true and the world hit point
	/// of the first entry; a segment that starts inside the box hits at its start.
	/// </summary>
	public bool Intersects(Vector3 from, Vector3 to, out Vector3 hitPoint)
	{
		hitPoint = default;
		RefreshCache();
		// Broad phase: the segment's AABB vs the box's world AABB (most bullet × wall pairs end here).
		if (Mathf.Max(from.x, to.x) < _worldMin.x || Mathf.Min(from.x, to.x) > _worldMax.x ||
		    Mathf.Max(from.z, to.z) < _worldMin.z || Mathf.Min(from.z, to.z) > _worldMax.z ||
		    Mathf.Max(from.y, to.y) < _worldMin.y || Mathf.Min(from.y, to.y) > _worldMax.y)
			return false;
		Vector3 a = _worldToLocal.MultiplyPoint3x4(from) - _center;
		Vector3 b = _worldToLocal.MultiplyPoint3x4(to) - _center;
		Vector3 half = _size * 0.5f;
		Vector3 d = b - a;

		float tMin = 0f, tMax = 1f;
		for (int axis = 0; axis < 3; axis++)
		{
			float origin = a[axis], dir = d[axis], h = half[axis];
			if (Mathf.Abs(dir) < 1e-7f)
			{
				if (origin < -h || origin > h)
					return false;
				continue;
			}
			float inv = 1f / dir;
			float t1 = (-h - origin) * inv, t2 = (h - origin) * inv;
			if (t1 > t2) (t1, t2) = (t2, t1);
			if (t1 > tMin) tMin = t1;
			if (t2 < tMax) tMax = t2;
			if (tMin > tMax)
				return false;
		}
		hitPoint = Vector3.Lerp(from, to, tMin);
		return true;
	}

	/// <summary>Height of the top of the box in the world.</summary>
	public float Top
	{
		get
		{
			RefreshCache();
			return _worldMax.y;
		}
	}

	/// <summary>Flat distance squared from <paramref name="point"/> to the footprint, 0 inside.</summary>
	public float FlatSqrDistance(Vector3 point)
	{
		RefreshCache();
		Vector3 p = _worldToLocal.MultiplyPoint3x4(point) - _center, half = _size * 0.5f;
		var near = new Vector3(Mathf.Clamp(p.x, -half.x, half.x), p.y, Mathf.Clamp(p.z, -half.z, half.z));
		Vector3 to = transform.TransformVector(p - near);
		return to.x * to.x + to.z * to.z;
	}

	/// <summary>Footprint corner 0–3 of the box in the world (at its centre height).</summary>
	public Vector3 Corner(int index) => transform.TransformPoint(_center + new Vector3(
		(index & 1) == 0 ? -_size.x * 0.5f : _size.x * 0.5f, 0f, (index & 2) == 0 ? -_size.z * 0.5f : _size.z * 0.5f));

#if UNITY_EDITOR
	private void OnDrawGizmosSelected()
	{
		Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.8f);
		Gizmos.matrix = transform.localToWorldMatrix;
		Gizmos.DrawWireCube(_center, _size);
	}
#endif
}
