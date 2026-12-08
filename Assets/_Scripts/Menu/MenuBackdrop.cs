using System;
using System.Collections.Generic;
using Scene.Animation;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Endless 3D diorama behind the main menu: a night suburban street (the Infinite Scroll dressing — street, house
/// rows, vehicles, lamps) scrolls away from the camera while a horde walks toward it, so the camera seems to retreat
/// in front of the crowd forever. No player, no ECS, no navmesh.
///
/// <para><b>Street.</b> <see cref="_segments"/> (built by Tools ▸ Crowds ▸ Neon UI ▸ Build Main Menu) are laid along
/// Z, <see cref="_segmentLength"/> apart; each frame they move −Z by <see cref="_scrollSpeed"/> and the farthest one
/// leap-frogs behind the camera once it passes <see cref="_recycleZ"/>.</para>
/// <para><b>Crowd.</b> VAT mobs (<see cref="CrowdKind"/>, the same <see cref="CrowdAnimationLibrary"/> assets and
/// instanced draw as ECS.CrowdRenderSystem) and a few skinned mobs (<see cref="_skinnedWalkers"/>, stripped prefab
/// instances with their Animator) run +Z at their MobConfig speed (the street scrolls slower), so they close in at
/// different paces — fast and cheer zombies close in faster, fatmen and gunners lag. Walkers of one speed group
/// share lanes and everyone in a lane moves at the lane's speed, so nobody walks through anybody; a walker
/// that has left the frame (under the camera) respawns at the far end of its lane, in the fog. They sidestep vehicles/props (footprints read from the
/// segments' <c>Vehicles</c>/<c>Props</c> renderers).</para>
/// <para><b>Warm-up.</b> Everything placed here (VAT libraries, skinned mobs + helmets/guns, breakables, weapons,
/// loot with its aura, blood decals, street kit) is what levels load and draw anyway: the assets get loaded,
/// uploaded and their shaders compiled in the menu instead of on the first gameplay frames.</para>
/// </summary>
public sealed class MenuBackdrop : MonoBehaviour
{
	[Serializable]
	public struct CrowdKind
	{
		public CrowdAnimationLibrary Library;
		public Color Tint;
		[Tooltip("Mob prefab root scale (the VAT mesh is in the prefab's local space).")]
		public Vector3 Scale;
		[Tooltip("Relative share in the crowd.")]
		public float Weight;
		[Tooltip("Speed relative to the ground, m/s (the mob config's speed with a little spread).")]
		public Vector2 Speed;
		[Tooltip("Play the run clip, like gameplay (else walk if the library has one, falling back to run).")]
		public bool Run;
		[Tooltip("Lane width, m (wide mobs need wider lanes). 0: default.")]
		public float Width;
	}

	[Serializable]
	public struct LootItem
	{
		public Loot Loot;
		public LootType Type;
	}

	private struct Walker
	{
		public Vector3 Position;
		public float Speed;      // relative to the ground
		public float Lateral;    // current sidestep speed
		public float Yaw;
		public float Time;
		public float Rate;       // animation playback rate
		public int Kind;         // index into _kinds, or −1 for a skinned walker
		public int Lane;         // index into _lanes
		public float Offset;     // fixed offset from the lane centre
		public float BaseSpeed;  // skinned walker: its config speed (0 = default)
		public Transform Skinned;
		public Animator Animator;
	}

	private const int BatchSize = 1023;
	private const float DefaultLaneWidth = 1.25f;
	private static readonly int FrameId = Shader.PropertyToID("_Frame");
	private static readonly int ColorId = Shader.PropertyToID("_InstColor");
	private static readonly int VatWId = Shader.PropertyToID("_VatWidth");
	private static readonly int VatHId = Shader.PropertyToID("_VatHeight");
	private static readonly int VatVcId = Shader.PropertyToID("_VatVertexCount");

	[Title("Street")]
	[SerializeField, BoxGroup("Street")] private Transform[] _segments = Array.Empty<Transform>();
	[SerializeField, BoxGroup("Street")] private float _segmentLength = 50f;
	[SerializeField, BoxGroup("Street"), Tooltip("Ground speed toward −Z (away from the camera), m/s.")]
	private float _scrollSpeed = 1.5f;
	[SerializeField, BoxGroup("Street"), Tooltip("A segment whose centre passes this Z jumps to the near end.")]
	private float _recycleZ = -225f;

	[Title("Crowd")]
	[SerializeField, BoxGroup("Crowd")] private CrowdKind[] _kinds = Array.Empty<CrowdKind>();
	[SerializeField, BoxGroup("Crowd")] private int _crowdCount = 170;
	[SerializeField, BoxGroup("Crowd"), Tooltip("Street surface height (walkers' feet), backdrop-local.")]
	private float _groundY = -0.5f;
	[SerializeField, BoxGroup("Crowd"), Tooltip("Walkable band across the street (x min/max).")]
	private Vector2 _laneX = new(-23f, 21f);
	[SerializeField, BoxGroup("Crowd"), Tooltip("Crowd depth: far spawn Z .. Z after which a walker is recycled once out of view.")]
	private Vector2 _crowdZ = new(-135f, 6f);
	[SerializeField, BoxGroup("Crowd")] private Transform[] _skinnedWalkers = Array.Empty<Transform>();
	[SerializeField, BoxGroup("Crowd"), Tooltip("Ground speed of each skinned walker (its MobConfig.Speed), m/s.")]
	private float[] _skinnedSpeeds = Array.Empty<float>();
	[SerializeField, BoxGroup("Crowd")] private int _seed = 1337;

	[Title("Props")]
	[SerializeField, BoxGroup("Props"), Tooltip("Loot items on the street: aura colour by type.")]
	private LootItem[] _loot = Array.Empty<LootItem>();
	[SerializeField, BoxGroup("Props"), Tooltip("Keep the loot (loaded, set up) but don't draw it.")]
	private bool _hideLoot = true;
	[SerializeField, BoxGroup("Props"), Tooltip("Mobs standing on the lawns, playing their victory animation.")]
	private Animator[] _posers = Array.Empty<Animator>();
	[SerializeField, BoxGroup("Props"), Tooltip("Off-ground mobs (ticks stuck on a house): idle at a random phase, no blob shadow.")]
	private Animator[] _idlers = Array.Empty<Animator>();
	[SerializeField, BoxGroup("Props"), Tooltip("Camera the loot icons face and the crowd is culled against. Empty: Camera.main.")]
	private Camera _camera;
	[SerializeField, BoxGroup("Props"), Tooltip("Stains on the street, given a random blood decal config on start.")]
	private Decal[] _decals = Array.Empty<Decal>();
	[SerializeField, BoxGroup("Props")] private DecalsConfigHolder _decalsHolder;

	private Walker[] _walkers = Array.Empty<Walker>();
	private Lane[] _lanes = Array.Empty<Lane>();
	private readonly Plane[] _frustum = new Plane[6];
	private List<Rect>[] _segmentObstacles = Array.Empty<List<Rect>>();
	private float[] _weights = Array.Empty<float>();
	private System.Random _random;

	private readonly Matrix4x4[] _drawMatrices = new Matrix4x4[BatchSize];
	private readonly float[] _drawFrames = new float[BatchSize];
	private readonly Vector4[] _drawColors = new Vector4[BatchSize];
	private List<Matrix4x4>[] _batchMatrices = Array.Empty<List<Matrix4x4>>();
	private List<float>[] _batchFrames = Array.Empty<List<float>>();
	private MaterialPropertyBlock _mpb;

	private void Start()
	{
		_random = new System.Random(_seed);
		if (_camera == null)
			_camera = Camera.main;
		CollectObstacles();
		SetupLoot();
		SetupDecals();
		SetupPosers();
		SetupIdlers();
		SetupCrowd();
		DisableMobShadows();
	}

	private void Update()
	{
		float dt = Mathf.Min(Time.deltaTime, 0.1f);
		ScrollStreet(dt);
		MoveWalkers(dt);
		DrawCrowd();
		DrawBlobShadows();
	}

	// Mobs cast no real shadows here either (like in gameplay, BlobShadows): a soft disc under every walker and poser.
	private const float SkinnedBlobRadius = 0.62f, PoserBlobRadius = 1.2f;
	private readonly List<Matrix4x4> _blobs = new(256);

	private void DrawBlobShadows()
	{
		_blobs.Clear();
		var origin = transform.localToWorldMatrix;
		for (int i = 0; i < _walkers.Length; i++)
		{
			ref var w = ref _walkers[i];
			float radius = SkinnedBlobRadius;
			if (w.Kind >= 0)
			{
				ref var kind = ref _kinds[w.Kind];
				float scale = kind.Scale == Vector3.zero ? 1f : kind.Scale.x;
				radius = (kind.Width > 0f ? kind.Width : DefaultLaneWidth) * 0.5f * scale;
			}
			BlobShadows.Add(_blobs, origin.MultiplyPoint3x4(w.Position), radius);
		}
		foreach (var poser in _posers)
			if (poser != null && poser.isActiveAndEnabled)
				BlobShadows.Add(_blobs, poser.transform.position, PoserBlobRadius);
		BlobShadows.Draw(_blobs, gameObject.layer);
	}

	private void DisableMobShadows()
	{
		foreach (var skinned in _skinnedWalkers)
			if (skinned != null)
				BlobShadows.DisableRealShadows(skinned.gameObject);
		foreach (var poser in _posers)
			if (poser != null) // the model's Animator: its parent is the mob root (weapon, helmet)
				BlobShadows.DisableRealShadows(poser.transform.parent != null ? poser.transform.parent.gameObject : poser.gameObject);
	}

	// ------------------------------------------------------------------ street

	// World-UV materials (_CROWDS_WORLD_UV: asphalt, sidewalks, grass, siding…) project the world position: the street
	// slides through the world here, so the projection is shifted with it (global _CrowdsWorldUvOffset), otherwise the
	// textures stand still while the ground moves. Wrapped at a multiple of every texture's tile size (0.5…4.8 m).
	private static readonly int WorldUvOffsetId = Shader.PropertyToID("_CrowdsWorldUvOffset");
	private const float WorldUvWrap = 1200f;
	private Vector3 _worldUvOffset;

	private void ShiftWorldUv(Vector3 groundDelta)
	{
		_worldUvOffset -= groundDelta;
		for (int i = 0; i < 3; i++)
			_worldUvOffset[i] = Mathf.Repeat(_worldUvOffset[i], WorldUvWrap);
		Shader.SetGlobalVector(WorldUvOffsetId, _worldUvOffset);
	}

	private void OnDisable() => Shader.SetGlobalVector(WorldUvOffsetId, Vector4.zero); // globals outlive the scene

	private void ScrollStreet(float dt)
	{
		float step = _scrollSpeed * dt;
		var parent = _segments.Length > 0 && _segments[0] != null ? _segments[0].parent : null;
		ShiftWorldUv(parent != null ? parent.TransformVector(0f, 0f, -step) : new Vector3(0f, 0f, -step));
		float span = _segmentLength * _segments.Length;
		foreach (var segment in _segments)
		{
			if (segment == null)
				continue;
			var p = segment.localPosition;
			p.z -= step;
			if (p.z < _recycleZ)
				p.z += span;
			segment.localPosition = p;
		}
	}

	// Footprints (segment-local XZ) of everything solid a walker should sidestep.
	private void CollectObstacles()
	{
		_segmentObstacles = new List<Rect>[_segments.Length];
		for (int i = 0; i < _segments.Length; i++)
		{
			var list = new List<Rect>();
			_segmentObstacles[i] = list;
			var segment = _segments[i];
			if (segment == null)
				continue;
			// Street lamps: just the pole (the arm hangs over the road, high above the heads).
			var lamps = segment.Find("Lamps");
			if (lamps != null)
				for (int c = 0; c < lamps.childCount; c++)
				{
					var pole = lamps.GetChild(c).position - segment.position;
					list.Add(new Rect(pole.x - 0.25f, pole.z - 0.25f, 0.5f, 0.5f));
				}
			foreach (var groupName in new[] { "Vehicles", "Props" })
			{
				var group = segment.Find(groupName);
				if (group == null)
					continue;
				for (int c = 0; c < group.childCount; c++)
				{
					var child = group.GetChild(c);
					if (!child.gameObject.activeInHierarchy || child.GetComponent<Loot>() != null)
						continue;
					var renderers = child.GetComponentsInChildren<Renderer>();
					if (renderers.Length == 0)
						continue;
					var bounds = renderers[0].bounds;
					for (int r = 1; r < renderers.Length; r++)
						bounds.Encapsulate(renderers[r].bounds);
					if (bounds.size.y < 0.3f)
						continue; // flat (decals, puddles) — walk over it
					// Backdrop root at the origin, segments unrotated: world offsets = segment-local.
					var min = bounds.min - segment.position;
					list.Add(new Rect(min.x, min.z, bounds.size.x, bounds.size.z));
				}
			}
		}
	}

	private void SetupLoot()
	{
		foreach (var item in _loot)
		{
			if (item.Loot == null)
				continue;
			item.Loot.SetAuraColor(LootAura.ColorFor(item.Type));
			if (_camera != null && item.Loot.SpriteLooker != null)
				item.Loot.SpriteLooker.transform.rotation = _camera.transform.rotation;
			if (_hideLoot)
				Hide(item.Loot.gameObject);
		}
	}

	// Invisible but alive: every renderer and UI graphic off, the objects (and their loaded assets) stay.
	private static void Hide(GameObject go)
	{
		foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
			renderer.enabled = false;
		foreach (var graphic in go.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
			graphic.enabled = false;
	}

	private void SetupDecals()
	{
		if (_decalsHolder == null || _decalsHolder.Configs == null || _decalsHolder.Configs.Count == 0)
			return;
		var blood = new List<DecalConfig>();
		foreach (var config in _decalsHolder.Configs)
			if (config != null && config.Id != null && config.Id.IndexOf("blood", StringComparison.OrdinalIgnoreCase) >= 0)
				blood.Add(config);
		if (blood.Count == 0)
			blood.AddRange(_decalsHolder.Configs);
		foreach (var decal in _decals)
		{
			if (decal == null)
				continue;
			var config = blood[_random.Next(blood.Count)];
			decal.Initialize(config);
			decal.ApplyVariation(config, false, 1.6f);
		}
	}

	// Each idler loops its idle from a random point, so the group doesn't breathe in sync.
	private void SetupIdlers()
	{
		int idle = AnimationType.Idle.ToHash();
		var random = new System.Random(_seed + 7); // own sequence: the crowd layout stays as it was
		foreach (var animator in _idlers)
		{
			if (animator == null || animator.runtimeAnimatorController == null)
				continue;
			animator.applyRootMotion = false;
			animator.speed = 0.85f + (float)random.NextDouble() * 0.3f;
			if (animator.HasState(0, idle))
				animator.Play(idle, 0, (float)random.NextDouble());
		}
	}

	// Each poser picks idle or victory at random.
	private void SetupPosers()
	{
		foreach (var poser in _posers)
		{
			var animator = poser == null ? null : poser.runtimeAnimatorController != null ? poser : FindAnimator(poser.transform);
			if (animator == null)
				continue;
			animator.applyRootMotion = false;
			int state = (_random.Next(2) == 0 ? AnimationType.Idle : AnimationType.Victory).ToHash();
			if (!animator.HasState(0, state))
				state = AnimationType.Idle.ToHash();
			if (animator.HasState(0, state))
				animator.Play(state, 0, (float)_random.NextDouble());
		}
	}

	/// <summary>
	/// A standing mob of the menu scene to copy for the camera settings preview (Game.Settings.CameraPreview): the
	/// first poser's mob root (model + weapon/helmet). Null when the scene has no backdrop or no posers.
	/// </summary>
	public static GameObject PreviewMobTemplate()
	{
		var backdrop = FindAnyObjectByType<MenuBackdrop>();
		if (backdrop == null)
			return null;
		foreach (var poser in backdrop._posers)
			if (poser != null)
				return poser.transform.parent != null ? poser.transform.parent.gameObject : poser.gameObject;
		return null;
	}

	/// <summary>The animating Animator under a mob root (see <see cref="FindAnimator"/>).</summary>
	public static Animator FindMobAnimator(Transform root) => root != null ? FindAnimator(root) : null;

	// Mob prefabs carry an extra empty Animator (no controller) next to the model's one: take the one that animates.
	private static Animator FindAnimator(Transform root)
	{
		Animator fallback = null;
		foreach (var animator in root.GetComponentsInChildren<Animator>(true))
		{
			if (animator.runtimeAnimatorController != null)
				return animator;
			fallback ??= animator;
		}
		return fallback;
	}

	// ------------------------------------------------------------------ crowd

	// Lanes: walkers of one speed group (a VAT kind, or skinned mobs of one config speed) share lanes, and everyone in a
	// lane moves at exactly the lane's speed — nobody catches up with the walker ahead, so nobody walks through anyone.
	private struct Lane
	{
		public float X;
		public float Width;
		public float Speed;
		public float Rate;
	}

	private void SetupCrowd()
	{
		_weights = new float[_kinds.Length];
		float total = 0f;
		for (int i = 0; i < _kinds.Length; i++)
		{
			bool usable = _kinds[i].Library != null && _kinds[i].Library.RenderMesh != null && _kinds[i].Library.Material != null;
			total += usable ? Mathf.Max(0f, _kinds[i].Weight) : 0f;
			_weights[i] = total;
		}
		_batchMatrices = new List<Matrix4x4>[_kinds.Length];
		_batchFrames = new List<float>[_kinds.Length];
		for (int i = 0; i < _kinds.Length; i++)
		{
			_batchMatrices[i] = new List<Matrix4x4>(_crowdCount);
			_batchFrames[i] = new List<float>(_crowdCount);
		}

		int vatCount = total > 0f ? _crowdCount : 0;
		var walkers = new List<Walker>(vatCount + _skinnedWalkers.Length);
		for (int i = 0; i < vatCount; i++)
			walkers.Add(new Walker { Kind = PickKind(total) });

		for (int s = 0; s < _skinnedWalkers.Length; s++)
		{
			var skinned = _skinnedWalkers[s];
			if (skinned == null)
				continue;
			var animator = FindAnimator(skinned);
			walkers.Add(new Walker
			{
				Kind = -1, Skinned = skinned, Animator = animator,
				BaseSpeed = s < _skinnedSpeeds.Length && _skinnedSpeeds[s] > 0f ? _skinnedSpeeds[s] : 2.8f,
			});
			if (animator != null)
			{
				animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
				animator.applyRootMotion = false; // MenuBackdrop owns the position
				// Gameplay moves every mob with its run state; walk only if a controller lacks it.
				int state = AnimationType.Run.ToHash();
				if (!animator.HasState(0, state))
					state = AnimationType.Walk.ToHash();
				if (animator.HasState(0, state))
					animator.Play(state, 0, (float)_random.NextDouble());
			}
		}
		_walkers = walkers.ToArray();
		if (_walkers.Length == 0)
			return;
		BuildLanes();

		// Spread each lane's walkers evenly over the crowd depth (jittered, never closer than the lane's gap).
		var perLane = new int[_lanes.Length];
		foreach (var w in _walkers)
			perLane[w.Lane]++;
		var placed = new int[_lanes.Length];
		float depth = _crowdZ.y - 4f - _crowdZ.x;
		for (int i = 0; i < _walkers.Length; i++)
		{
			ref var w = ref _walkers[i];
			float step = depth / Mathf.Max(1, perLane[w.Lane]);
			float jitter = ((float)_random.NextDouble() - 0.5f) * Mathf.Max(0f, step - Gap(w.Lane)) * 0.8f;
			Place(ref w, _crowdZ.x + (placed[w.Lane]++ + 0.5f) * step + jitter);
		}
	}

	// Groups → lanes across _laneX, lane count per group proportional to its walkers, lanes of all groups shuffled.
	private void BuildLanes()
	{
		var groupOf = new int[_walkers.Length];
		var groupKeys = new List<(int kind, float speed)>();
		var groupCounts = new List<int>();
		for (int i = 0; i < _walkers.Length; i++)
		{
			var key = _walkers[i].Kind >= 0 ? (_walkers[i].Kind, 0f) : (-1, _walkers[i].BaseSpeed);
			int g = groupKeys.IndexOf(key);
			if (g < 0)
			{
				g = groupKeys.Count;
				groupKeys.Add(key);
				groupCounts.Add(0);
			}
			groupCounts[g]++;
			groupOf[i] = g;
		}

		float band = Mathf.Max(1f, _laneX.y - _laneX.x);
		float weighted = 0f;
		for (int g = 0; g < groupKeys.Count; g++)
			weighted += groupCounts[g] * GroupWidth(groupKeys[g].kind);
		var laneCount = new int[groupKeys.Count];
		float used = 0f;
		for (int g = 0; g < groupKeys.Count; g++)
		{
			laneCount[g] = Mathf.Max(1, Mathf.RoundToInt(band * groupCounts[g] / Mathf.Max(0.01f, weighted)));
			used += laneCount[g] * GroupWidth(groupKeys[g].kind);
		}
		while (used > band)
		{
			int most = -1;
			for (int g = 0; g < laneCount.Length; g++)
				if (laneCount[g] > 1 && (most < 0 || laneCount[g] > laneCount[most]))
					most = g;
			if (most < 0)
				break;
			laneCount[most]--;
			used -= GroupWidth(groupKeys[most].kind);
		}

		var lanes = new List<(int group, Lane lane)>();
		for (int g = 0; g < groupKeys.Count; g++)
		{
			var (kind, baseSpeed) = groupKeys[g];
			Vector2 range = kind >= 0 ? _kinds[kind].Speed : new Vector2(baseSpeed * 0.9f, baseSpeed * 1.05f);
			if (range.y <= 0f)
				range = new Vector2(2.6f, 3.1f);
			for (int l = 0; l < laneCount[g]; l++)
			{
				float speed = Mathf.Lerp(range.x, range.y, (float)_random.NextDouble());
				lanes.Add((g, new Lane
				{
					Width = GroupWidth(kind),
					// Faster lanes play faster; the clamp keeps feet from visibly skating.
					Rate = Mathf.Clamp(speed / Mathf.Max(0.1f, (range.x + range.y) * 0.5f), 0.85f, 1.2f),
					// A walker slower than the street would drift away forever.
					Speed = Mathf.Max(speed, _scrollSpeed + 0.12f),
				}));
			}
		}
		for (int i = lanes.Count - 1; i > 0; i--)
		{
			int j = _random.Next(i + 1);
			(lanes[i], lanes[j]) = (lanes[j], lanes[i]);
		}

		// Lay the lanes side by side, the slack spread evenly between them.
		float slack = Mathf.Max(0f, band - used) / Mathf.Max(1, lanes.Count);
		float x = _laneX.x;
		_lanes = new Lane[lanes.Count];
		var groupLanes = new List<int>[groupKeys.Count];
		for (int g = 0; g < groupLanes.Length; g++)
			groupLanes[g] = new List<int>();
		for (int i = 0; i < lanes.Count; i++)
		{
			var lane = lanes[i].lane;
			lane.X = x + (lane.Width + slack) * 0.5f;
			x += lane.Width + slack;
			_lanes[i] = lane;
			groupLanes[lanes[i].group].Add(i);
		}

		var next = new int[groupKeys.Count];
		for (int i = 0; i < _walkers.Length; i++)
		{
			var list = groupLanes[groupOf[i]];
			ref var w = ref _walkers[i];
			w.Lane = list[next[groupOf[i]]++ % list.Count];
			w.Speed = _lanes[w.Lane].Speed;
			w.Rate = _lanes[w.Lane].Rate;
		}
	}

	private float GroupWidth(int kind) =>
		kind >= 0 && _kinds[kind].Width > 0f ? _kinds[kind].Width : DefaultLaneWidth;

	// Minimal distance between two walkers of one lane.
	private float Gap(int lane) => _lanes[lane].Width + 0.6f;

	private int PickKind(float total)
	{
		float roll = (float)_random.NextDouble() * total;
		for (int i = 0; i < _weights.Length; i++)
			if (roll < _weights[i])
				return i;
		return Mathf.Max(0, _weights.Length - 1);
	}

	private void Place(ref Walker walker, float z)
	{
		var lane = _lanes[walker.Lane];
		walker.Offset = ((float)_random.NextDouble() - 0.5f) * Mathf.Max(0f, lane.Width - 0.8f);
		walker.Position = new Vector3(lane.X + walker.Offset, _groundY, z);
		walker.Lateral = 0f;
		walker.Yaw = 0f;
		walker.Time = (float)_random.NextDouble() * 10f;
	}

	// Back to the far end of its lane: in the fog, and behind the lane's last walker.
	private void Respawn(ref Walker walker, int self)
	{
		float z = _crowdZ.x - (float)_random.NextDouble() * 6f;
		for (int i = 0; i < _walkers.Length; i++)
			if (i != self && _walkers[i].Lane == walker.Lane)
				z = Mathf.Min(z, _walkers[i].Position.z - Gap(walker.Lane));
		Place(ref walker, z);
	}

	private void MoveWalkers(float dt)
	{
		bool cull = _camera != null;
		if (cull)
			GeometryUtility.CalculateFrustumPlanes(_camera, _frustum);
		for (int i = 0; i < _walkers.Length; i++)
		{
			ref var w = ref _walkers[i];
			float forward = w.Speed - _scrollSpeed; // world speed toward the camera (+Z)
			float laneX = _lanes[w.Lane].X + w.Offset;

			// Sidestep: probe ahead (in ground space the walker moves at its full speed), steer to the nearer free side;
			// otherwise drift back to the lane.
			float desired = Mathf.Clamp((laneX - w.Position.x) * 1.5f, -1f, 1f);
			if (Blocking(w.Position, 2.4f, out var block))
			{
				float left = block.xMin - 0.7f, right = block.xMax + 0.7f;
				float target = (w.Position.x - left < right - w.Position.x && left > _laneX.x) || right > _laneX.y ? left : right;
				desired = Mathf.Clamp((target - w.Position.x) * 1.8f, -1.6f, 1.6f);
			}
			w.Lateral = Mathf.MoveTowards(w.Lateral, desired, 4f * dt);
			w.Position.x += w.Lateral * dt;
			w.Position.z += forward * dt;
			// Stuck inside a footprint anyway (scrolled into it sideways): push out across X.
			if (Blocking(w.Position, 0f, out block))
			{
				float left = block.xMin - 0.5f, right = block.xMax + 0.5f;
				float target = w.Position.x - left < right - w.Position.x ? left : right;
				w.Position.x = Mathf.MoveTowards(w.Position.x, target, 3f * dt);
			}

			float yaw = Mathf.Atan2(w.Lateral, w.Speed) * Mathf.Rad2Deg;
			w.Yaw = Mathf.LerpAngle(w.Yaw, yaw, 6f * dt);
			w.Time += dt * w.Rate;

			// Recycled only once it has left the frame (it passes under the camera), with a hard stop behind it.
			if (w.Position.z > _crowdZ.y && (!cull || w.Position.z > _crowdZ.y + 20f || !InView(w)))
				Respawn(ref w, i);

			if (w.Skinned != null)
			{
				w.Skinned.SetLocalPositionAndRotation(w.Position, Quaternion.Euler(0f, w.Yaw, 0f));
				if (w.Animator != null)
					w.Animator.speed = w.Rate;
			}
		}
	}

	private bool InView(in Walker w)
	{
		float size = w.Kind >= 0 ? Mathf.Max(1f, _kinds[w.Kind].Scale.y) : 1f;
		var center = transform.TransformPoint(w.Position + Vector3.up * size);
		return GeometryUtility.TestPlanesAABB(_frustum, new Bounds(center, new Vector3(1.6f, 2.4f, 1.6f) * size));
	}

	private bool Blocking(Vector3 position, float lookAhead, out Rect block)
	{
		block = default;
		for (int s = 0; s < _segments.Length; s++)
		{
			var segment = _segments[s];
			if (segment == null)
				continue;
			float localZ = position.z - segment.localPosition.z;
			if (localZ < -_segmentLength || localZ > _segmentLength)
				continue;
			float localX = position.x - segment.localPosition.x;
			foreach (var rect in _segmentObstacles[s])
			{
				if (localX < rect.xMin - 0.45f || localX > rect.xMax + 0.45f)
					continue;
				// Ahead = toward +Z; the probe covers [z, z + lookAhead].
				if (localZ + lookAhead < rect.yMin - 0.45f || localZ > rect.yMax + 0.45f)
					continue;
				block = rect;
				block.x += segment.localPosition.x;
				return true;
			}
		}
		return false;
	}

	private void DrawCrowd()
	{
		if (_kinds.Length == 0)
			return;
		for (int k = 0; k < _kinds.Length; k++)
		{
			_batchMatrices[k].Clear();
			_batchFrames[k].Clear();
		}

		var origin = transform.localToWorldMatrix;
		for (int i = 0; i < _walkers.Length; i++)
		{
			ref var w = ref _walkers[i];
			if (w.Kind < 0)
				continue;
			ref var kind = ref _kinds[w.Kind];
			var library = kind.Library;
			if (library == null || !TryClip(library, kind.Run, out var clip))
				continue;
			float duration = Mathf.Max(0.01f, clip.FrameCount / Mathf.Max(1f, library.BakeFps));
			_batchFrames[w.Kind].Add(library.GetFrame(clip, w.Time / duration));
			var scale = kind.Scale == Vector3.zero ? Vector3.one : kind.Scale;
			_batchMatrices[w.Kind].Add(origin * Matrix4x4.TRS(w.Position, Quaternion.Euler(0f, w.Yaw, 0f), scale));
		}

		_mpb ??= new MaterialPropertyBlock();
		for (int k = 0; k < _kinds.Length; k++)
		{
			var library = _kinds[k].Library;
			var matrices = _batchMatrices[k];
			if (library == null || matrices.Count == 0)
				continue;
			Vector4 tint = _kinds[k].Tint.a <= 0f ? (Vector4)Color.white : (Vector4)_kinds[k].Tint;
			for (int start = 0; start < matrices.Count; start += BatchSize)
			{
				int n = Mathf.Min(BatchSize, matrices.Count - start);
				matrices.CopyTo(start, _drawMatrices, 0, n);
				_batchFrames[k].CopyTo(start, _drawFrames, 0, n);
				for (int c = 0; c < n; c++)
					_drawColors[c] = tint;
				_mpb.Clear();
				_mpb.SetFloat(VatWId, library.TextureWidth);
				_mpb.SetFloat(VatHId, library.TextureHeight);
				_mpb.SetFloat(VatVcId, library.VertexCount);
				_mpb.SetFloatArray(FrameId, _drawFrames);
				_mpb.SetVectorArray(ColorId, _drawColors);
				Graphics.DrawMeshInstanced(library.RenderMesh, 0, library.Material, _drawMatrices, n, _mpb,
					ShadowCastingMode.Off, true, gameObject.layer); // blob shadows instead
			}
		}
	}

	// Exact clip match: CrowdAnimationLibrary.TryGetClip falls back to the first clip (idle), and the baked crowd
	// libraries have no walk clip — asking for Walk would stand the mob still.
	private static bool TryClip(CrowdAnimationLibrary library, bool run, out CrowdClip clip)
	{
		if (!run && FindClip(library, AnimationType.Walk, out clip))
			return true;
		if (FindClip(library, AnimationType.Run, out clip) || FindClip(library, AnimationType.Walk, out clip))
			return true;
		return library.TryGetClip(AnimationType.Run, out clip);
	}

	private static bool FindClip(CrowdAnimationLibrary library, AnimationType type, out CrowdClip clip)
	{
		var clips = library.Clips;
		for (int i = 0; i < clips.Count; i++)
			if (clips[i].Type == type)
			{
				clip = clips[i];
				return true;
			}
		clip = default;
		return false;
	}
}
