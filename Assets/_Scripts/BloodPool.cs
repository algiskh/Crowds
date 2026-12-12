using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Uniform XZ hash grid of live blood decals (BloodPoolSystem): O(1) add/remove, neighbourhood queries without
/// walking every decal. Items are plain entity ids — safe because DecalSystem unregisters a decal right before it
/// deletes the entity. See Docs/BloodPoolFeature.md.
/// </summary>
public sealed class BloodGrid
{
	public readonly struct Item
	{
		public readonly int Entity;
		public readonly Vector3 Position;

		public Item(int entity, Vector3 position)
		{
			Entity = entity;
			Position = position;
		}
	}

	private readonly float _cellSize;
	private readonly Dictionary<long, List<Item>> _cells = new();
	private readonly Stack<List<Item>> _spare = new();

	public BloodGrid(float cellSize) => _cellSize = Mathf.Max(0.1f, cellSize);

	private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
	private int Coord(float v) => Mathf.FloorToInt(v / _cellSize);

	public long Add(int entity, Vector3 position)
	{
		long key = Key(Coord(position.x), Coord(position.z));
		if (!_cells.TryGetValue(key, out var list))
			_cells[key] = list = _spare.Count > 0 ? _spare.Pop() : new List<Item>(8);
		list.Add(new Item(entity, position));
		return key;
	}

	public void Remove(int entity, long cell)
	{
		if (!_cells.TryGetValue(cell, out var list))
			return;
		for (int i = list.Count - 1; i >= 0; i--)
			if (list[i].Entity == entity)
			{
				list.RemoveAt(i);
				break;
			}
		if (list.Count == 0)
		{
			_cells.Remove(cell);
			_spare.Push(list);
		}
	}

	/// <summary>Appends every item within <paramref name="radius"/> (XZ) of <paramref name="position"/>.</summary>
	public void Query(Vector3 position, float radius, List<Item> results)
	{
		int x0 = Coord(position.x - radius), x1 = Coord(position.x + radius);
		int z0 = Coord(position.z - radius), z1 = Coord(position.z + radius);
		float r2 = radius * radius;
		for (int x = x0; x <= x1; x++)
			for (int z = z0; z <= z1; z++)
			{
				if (!_cells.TryGetValue(Key(x, z), out var list))
					continue;
				for (int i = 0; i < list.Count; i++)
				{
					var p = list[i].Position;
					float dx = p.x - position.x, dz = p.z - position.z;
					if (dx * dx + dz * dz <= r2)
						results.Add(list[i]);
				}
			}
	}

	public void Clear()
	{
		foreach (var list in _cells.Values)
		{
			list.Clear();
			_spare.Push(list);
		}
		_cells.Clear();
	}
}

/// <summary>
/// One live blood pool: a DecalProjector with its own generated texture (the merged shape of the stains it
/// absorbed) + the slippery BloodPoolZone. Created and driven by BloodPoolSystem. See Docs/BloodPoolFeature.md.
/// </summary>
public sealed class BloodPool
{
	public GameObject Root;
	public DecalProjector Projector;
	/// <summary>Low graphics: a flat quad on the floor instead of the projector (which then stays disabled).</summary>
	public MeshRenderer Flat;
	public BloodPoolZone Zone;
	public Material Material;
	public Texture2D Texture;
	/// <summary>Current full radius (eases towards TargetRadius); Stains = how many stains' worth of blood it holds
	/// (absorbed + fed drops × FeedStain), TargetRadius = RadiusFor(Stains).</summary>
	public float Radius;
	public float TargetRadius;
	public float Stains;
	public float Depth;
	public float Age;
	public float Grow;
	/// <summary>Stains being sucked in (BloodAbsorbComponent.Pool = this pool's index), how many are fully absorbed,
	/// and the summed progress of the ones in flight (recomputed every frame).</summary>
	public int AbsorbTotal;
	public int Absorbed;
	public float AbsorbProgress;
	/// <summary>Blood drops swallowed since the last blob (BloodPoolSettings.BlobFeedCount) and blobs spawned so far.</summary>
	public int Fed;
	public int Blobs;

	public Vector3 Center => Root.transform.position;

	public void Dispose()
	{
		if (Flat != null)
			Object.Destroy(Flat.sharedMaterial);
		if (Root != null)
			Object.Destroy(Root);
		if (Material != null)
			Object.Destroy(Material);
		if (Texture != null)
			Object.Destroy(Texture);
	}

	/// <summary>
	/// Merged pool shape: a soft metaball field of the absorbed stains (offsets from the centre, in metres) over a
	/// central body, cut at a threshold with a soft rim; darker where the blood is deep. The texture spans
	/// [-radius, radius] in X/Z.
	/// </summary>
	public static Texture2D BuildTexture(List<Vector2> stains, float radius, BloodPoolSettings s)
	{
		int size = Mathf.Clamp(s.TextureSize, 32, 512);
		var pixels = new Color32[size * size];
		float sigma2 = radius * 0.4f * (radius * 0.4f);
		float body = radius * 0.55f;
		Color32 edge = s.EdgeColor, core = s.CoreColor;
		int count = Mathf.Min(stains.Count, 24);
		for (int y = 0; y < size; y++)
		{
			float pz = ((y + 0.5f) / size * 2f - 1f) * radius;
			for (int x = 0; x < size; x++)
			{
				float px = ((x + 0.5f) / size * 2f - 1f) * radius;
				float d2 = px * px + pz * pz;
				float field = 1.1f * Mathf.Exp(-d2 / (body * body));
				for (int i = 0; i < count; i++)
				{
					float dx = px - stains[i].x, dz = pz - stains[i].y;
					field += Mathf.Exp(-(dx * dx + dz * dz) / sigma2);
				}
				// Stay inside the texture: fade the field out towards the projector's border.
				field *= Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.82f, 1f, Mathf.Sqrt(d2) / radius));
				float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.62f, field));
				var c = Color32.Lerp(edge, core, Mathf.InverseLerp(0.8f, 1.8f, field));
				c.a = (byte)(alpha * 255f);
				pixels[y * size + x] = c;
			}
		}
		var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
		{
			name = "BloodPool",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Bilinear,
		};
		texture.SetPixels32(pixels);
		texture.Apply(false, true);
		return texture;
	}
}
