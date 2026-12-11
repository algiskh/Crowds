using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Baked top-down grid of footstep surfaces (Docs/FootstepsFeature.md), in this transform's local XZ, so it moves
/// with a recycled FloorSector. Made by Tools ▸ Crowds ▸ Level Tools ▸ Bake Footstep Surfaces (FootstepSurfaceBaker) from the
/// ground materials under this object; runtime cost = a bounds test + one array read per footstep.
/// </summary>
[DisallowMultipleComponent]
public sealed class FootstepSurfaceMap : MonoBehaviour
{
	private static readonly List<FootstepSurfaceMap> ActiveList = new();
	public static List<FootstepSurfaceMap> Active => ActiveList;

	[SerializeField, HideInInspector] private Vector2 _origin;   // local XZ of cell (0,0)'s corner
	[SerializeField, HideInInspector] private float _cellSize = 0.5f;
	[SerializeField, HideInInspector] private int _width;
	[SerializeField, HideInInspector] private int _depth;
	[SerializeField, HideInInspector] private byte[] _surfaces;  // FootstepSurface per cell, row-major (z * width + x)
	[SerializeField, HideInInspector] private short[] _heights;  // local Y of the surface, centimetres

	public int Width => _width;
	public int Depth => _depth;

	private void OnEnable() => ActiveList.Add(this);
	private void OnDisable() => ActiveList.Remove(this);

	/// <summary>
	/// Surface under <paramref name="worldPosition"/> and its world height (to pick between overlapping maps: a rink
	/// over the base platform). False outside the grid or on an unknown cell.
	/// </summary>
	public bool TryGet(Vector3 worldPosition, out FootstepSurface surface, out float surfaceY)
	{
		surface = FootstepSurface.None;
		surfaceY = 0f;
		if (_surfaces == null || _width == 0)
			return false;
		var local = transform.InverseTransformPoint(worldPosition);
		int x = Mathf.FloorToInt((local.x - _origin.x) / _cellSize);
		int z = Mathf.FloorToInt((local.z - _origin.y) / _cellSize);
		if (x < 0 || z < 0 || x >= _width || z >= _depth)
			return false;
		int i = z * _width + x;
		surface = (FootstepSurface)_surfaces[i];
		if (surface == FootstepSurface.None)
			return false;
		surfaceY = transform.TransformPoint(new Vector3(local.x, _heights[i] * 0.01f, local.z)).y;
		return true;
	}

#if UNITY_EDITOR
	/// <summary>Editor baker only.</summary>
	public void SetData(Vector2 origin, float cellSize, int width, int depth, byte[] surfaces, short[] heights)
	{
		_origin = origin;
		_cellSize = cellSize;
		_width = width;
		_depth = depth;
		_surfaces = surfaces;
		_heights = heights;
	}

	private void OnDrawGizmosSelected()
	{
		if (_surfaces == null)
			return;
		Gizmos.matrix = transform.localToWorldMatrix;
		for (int z = 0; z < _depth; z += 2)
		for (int x = 0; x < _width; x += 2)
		{
			int i = z * _width + x;
			if (_surfaces[i] == 0)
				continue;
			Gizmos.color = Color.HSVToRGB(_surfaces[i] / 10f, 0.8f, 1f);
			Gizmos.DrawCube(new Vector3(_origin.x + (x + 1) * _cellSize, _heights[i] * 0.01f + 0.05f,
				_origin.y + (z + 1) * _cellSize), new Vector3(_cellSize * 1.8f, 0.02f, _cellSize * 1.8f));
		}
	}
#endif
}
