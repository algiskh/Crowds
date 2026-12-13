
using Sirenix.OdinInspector;
using Sirenix.Serialization;
using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class DamageDecalSet
{
	[SerializeField] private DamageSourceType _source;
	[SerializeField] private string[] _decalIds;

	public DamageSourceType Source => _source;

	/// <summary>Random decal id from the pool, or null if the pool is empty.</summary>
	public string GetRandomId()
	{
		if (_decalIds == null || _decalIds.Length == 0)
			return null;
		return _decalIds[UnityEngine.Random.Range(0, _decalIds.Length)];
	}
}

[CreateAssetMenu(fileName = "MobConfig", menuName = "Scriptable Objects/MobConfig", order = 1)]
public class MobConfig: ScriptableObject
{

	[SerializeField] private string _id;
	[SerializeField] private float _health;
	[SerializeField] private float _speed;
	[SerializeField] private float _damage;
	[SerializeField] private float _collisionRadius;
	[SerializeField] private float _hitCooldown;
	[SerializeField] private Mob _prefab;
	[SerializeField] private PossibleLoot[] _possibleLoots;
	[SerializeField] private TargetType _targetType;
	[SerializeReference, OdinSerialize] private Modifier[] _attackModifiers;
	// Decal pools per damage source (bullet/melee/explosion). Empty -> fallback to the shared "Blood".
	[SerializeField] private DamageDecalSet[] _damageDecals;
	// Effect spawned on death (from EffectsHolder). Empty -> fallback to the shared "zombie_dead".
	[SerializeField, ValueDropdown(nameof(GetEffectIds))] private string _deathEffectId;
	// Optional: baked GPU-instanced crowd animation. When set, the mob is rendered by CrowdRenderSystem
	// (SkinnedMeshRenderer + Animator are disabled at spawn). Null -> classic skinned rendering.
	[SerializeField] private Scene.Animation.CrowdAnimationLibrary _crowdLibrary;
	// Playback speed of the baked Skid clip (ice skid / slipping, MobSkidSystem). VAT crowd mobs only.
	[SerializeField, MinValue(0.05f), Tooltip("Playback speed of the Skid (slipping) clip. 1 = as baked. VAT crowd mobs only.")]
	private float _skidAnimationSpeed = 1f;

	[Title("Appearance")]
	// Per-config visual variation applied at spawn, so one Mob prefab can back many configs. Tint
	// multiplies the mob's colours (white = unchanged; e.g. (1,0.6,0.6) = redder, (0.6,1,0.6) = greener).
	// VAT mobs: fed to the CrowdVat _InstColor per-instance prop. Skinned mobs: MaterialPropertyBlock _BaseColor.
	[SerializeField, Tooltip("Multiplies the mob's colours. White = unchanged, more red/green/blue tints it.")]
	private Color _tint = Color.white;

	// Uniform scale of the mob transform (scales the render + collider). Keep moderate — very large
	// scales can desync the NavMeshAgent radius and the health-bar offset. Set HitRadius per config too.
	[SerializeField, MinValue(0.05f), Tooltip("Uniform size multiplier. 1 = prefab default.")]
	private float _scale = 1f;

	// Optional hat/helmet (Headwear prefab, Tools ▸ Crowds ▸ Content ▸ Build Helmet Models). Put on the Head bone once per
	// pooled instance and fitted to the head size. Skinned mobs only — ignored when CrowdLibrary (VAT) is set.
	[SerializeField, Tooltip("Optional helmet/hat on the Head bone (skinned mobs only). Null = bare head.")]
	private Headwear _headwear;

	[Title("Audio")]
	// Heavy mobs (fatmen) get their own stomps (CrowdRunAudioSystem): the crowd loops weigh mobs by speed, so a
	// couple of slow fatmen were silent. 0 = no own steps (everyone else).
	[SerializeField, MinValue(0f), Tooltip("Metres per heavy step (stomp) heard from this mob. 0 = no own steps — only the crowd loops.")]
	private float _heavyStride;
	[SerializeField, Tooltip("Own step recordings for the heavy steps (a boss), played as they are. Empty = the shared low-pitched concrete ones.")]
	private AudioClip[] _heavySteps;

	[Title("Death")]
	// Seconds the corpse stays to play the Animator "die" state before it returns to the pool. The entity is
	// removed at the moment of death (no more hits/attacks/collisions); only the view lingers (DyingMobSystem).
	// 0 = vanish instantly (classic). Ignored for VAT crowd mobs (no live Animator).
	[SerializeField, MinValue(0f), Tooltip("Seconds to play the 'die' animation before the mob returns to the pool. 0 = vanish instantly. Skinned (non-VAT) mobs only.")]
	private float _deathAnimationTime;
	[SerializeField, Tooltip("The body stays after the 'die' animation until the level ends (a boss), and the wave isn't cleared before the animation is over.")]
	private bool _keepBody;

	public string Id => _id;
	public float Health => _health;
	public float Speed => _speed;
	public Mob Prefab => _prefab;
	public float HitRadius => _collisionRadius;
	public PossibleLoot[] PossibleLoots => _possibleLoots;
	public float HitCooldown => _hitCooldown;
	public float Damage => _damage;
	public TargetType TargetType => _targetType;
	public Modifier[] AttackModifiers => _attackModifiers;
	public string DeathEffectId => _deathEffectId;
	public Scene.Animation.CrowdAnimationLibrary CrowdLibrary => _crowdLibrary;
	public Color Tint => _tint;
	public float SkidAnimationSpeed => _skidAnimationSpeed > 0f ? _skidAnimationSpeed : 1f;
	public float Scale => _scale;
	public Headwear Headwear => _headwear;
	public float DeathAnimationTime => _deathAnimationTime;
	public bool KeepBody => _keepBody;
	public float HeavyStride => _heavyStride;
	public AudioClip[] HeavySteps => _heavySteps;

	/// <summary>
	/// False = an "extra" mob: it is not needed to clear a wave — MobsClearedCondition, the wave quota total and the
	/// "Осталось" counter ignore it (it still spawns from the quota and fights). Ticks (Docs/TickMobFeature.md).
	/// </summary>
	public virtual bool CountsTowardClear => true;

	/// <summary>
	/// Random decal id for the given damage source, or null if no pool is configured
	/// for that source (the caller applies a fallback).
	/// </summary>
	public string GetDecalId(DamageSourceType source)
	{
		if (_damageDecals == null)
			return null;
		for (int i = 0; i < _damageDecals.Length; i++)
		{
			if (_damageDecals[i].Source == source)
				return _damageDecals[i].GetRandomId();
		}
		return null;
	}

	private IEnumerable<string> GetEffectIds()
	{
		var holder = EffectsHolder.Instance;

		if (holder == null)
			yield break;

		foreach (var fx in holder.GetAll())
		{
			yield return fx.Id;
		}
	}
}
