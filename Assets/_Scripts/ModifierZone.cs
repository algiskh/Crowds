using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A floor area that hands its modifiers to whoever stands in it — the player and every mob (ModifierZoneSystem).
/// The shape comes from the subclass (<see cref="Contains"/>): OilSlick (irregular blob, slow), IceRink (rounded
/// rectangle, inertial sliding via TractionModifier), SewerHatch (circle, light poison, player only). Each modifier is given once per owner and its Lifetime is
/// refreshed to <see cref="Linger"/> every frame while inside, so it never stacks and fades shortly after stepping out.
/// Any modifier type works (speed, traction, damage-over-time…). Active zones live in a static registry
/// (OnEnable/OnDisable). See Docs/HockeyLevelFeature.md.
/// </summary>
public abstract class ModifierZone : MonoBehaviour
{
	private static readonly List<ModifierZone> ActiveList = new();
	public static List<ModifierZone> Active => ActiveList;

	[SerializeReference, Tooltip("Given to the player / mobs standing in the zone. Id identifies the modifier: same " +
	                             "type + Id = refreshed, not stacked.")]
	private Modifier[] _modifiers = System.Array.Empty<Modifier>();
	[SerializeReference, Tooltip("Optional: what mobs get instead of Modifiers (same Id = same modifier, e.g. a " +
	                             "different grip). Empty = mobs get Modifiers.")]
	private Modifier[] _mobModifiers = System.Array.Empty<Modifier>();
	[SerializeField, Min(0.05f), Tooltip("How long the modifiers linger after stepping out, seconds.")]
	private float _linger = 0.25f;
	[SerializeField, Tooltip("Mobs get the modifiers too. Off = player only (e.g. sewer hatches: toxic zombies are immune).")]
	private bool _affectsMobs = true;
	[SerializeField, Tooltip("On entry, spawn the modifier's own VFX (HasEffect/EffectId), linked to the owner while the " +
	                         "modifier lasts. Off = no VFX (zones re-add their modifiers on every entry).")]
	private bool _entryEffect;

	public Modifier[] Modifiers => _modifiers;
	/// <summary>What an owner standing in the zone gets: mobs use MobModifiers when set.</summary>
	public Modifier[] ModifiersFor(bool isMob) =>
		isMob && _mobModifiers != null && _mobModifiers.Length > 0 ? _mobModifiers : _modifiers;
	public float Linger => _linger;
	public bool AffectsMobs => _affectsMobs;
	public bool EntryEffect => _entryEffect;

	/// <summary>True when <paramref name="worldPosition"/> is inside the zone (height ignored).</summary>
	public abstract bool Contains(Vector3 worldPosition);

	/// <summary>How the player's steps sound inside the zone (FootstepSystem); None = the ground under it.</summary>
	public virtual FootstepSurface FootstepSurface => FootstepSurface.None;

	// Per-frame transform cache: ModifierZoneSystem tests (player + every mob) × every zone each frame, so the
	// world→local matrix and the XZ bounding circle are read from the transform once per frame, not per test.
	// A zone moved later in the same frame (sector carry-over) is seen at its new place from the next frame.
	private int _cacheFrame = -1;
	private Matrix4x4 _worldToLocal;
	private Vector2 _centreXZ;
	private float _reachSqr = -1f;

	/// <summary>Radius around the pivot (local units, XZ) that encloses the whole shape; negative = unknown.</summary>
	protected virtual float LocalReach => -1f;

	/// <summary>World → local through the per-frame cached matrix (use instead of InverseTransformPoint).</summary>
	protected Vector3 ToLocal(Vector3 worldPosition)
	{
		RefreshCache();
		return _worldToLocal.MultiplyPoint3x4(worldPosition);
	}

	/// <summary>Cheap reject by the XZ bounding circle: false = certainly outside; true = run <see cref="Contains"/>.</summary>
	public bool MayContain(Vector3 worldPosition)
	{
		RefreshCache();
		if (_reachSqr < 0f)
			return true;
		float dx = worldPosition.x - _centreXZ.x, dz = worldPosition.z - _centreXZ.y;
		return dx * dx + dz * dz <= _reachSqr;
	}

	private void RefreshCache()
	{
#if UNITY_EDITOR
		if (!Application.isPlaying)
			_cacheFrame = -1; // edit mode: builders/gizmos move zones within one frame
#endif
		int frame = Time.frameCount;
		if (_cacheFrame == frame)
			return;
		_cacheFrame = frame;
		var t = transform;
		_worldToLocal = t.worldToLocalMatrix;
		var p = t.position;
		_centreXZ = new Vector2(p.x, p.z);
		float reach = LocalReach;
		if (reach < 0f)
		{
			_reachSqr = -1f;
			return;
		}
		var s = t.lossyScale;
		reach *= Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
		_reachSqr = reach * reach;
	}

	protected virtual void OnEnable()
	{
		if (!ActiveList.Contains(this))
			ActiveList.Add(this);
	}

	protected virtual void OnDisable() => ActiveList.Remove(this);

	/// <summary>Editor default (called from a subclass' Reset).</summary>
	protected void SetDefaults(float linger, params Modifier[] modifiers)
	{
		_linger = linger;
		_modifiers = modifiers;
	}

	protected void SetMobs(bool affectsMobs) => _affectsMobs = affectsMobs;
	protected void SetMobModifiers(params Modifier[] modifiers) => _mobModifiers = modifiers;
	protected void SetEntryEffect(bool entryEffect) => _entryEffect = entryEffect;
}
