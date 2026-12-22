using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Mold blob (Docs/MoldBlobFeature.md): a non-humanoid mob — a lumpy rolling ball of mold with junk stuck in it,
/// animated without bones by MoldBlobSystem (roll + squash-and-stretch). Leaves a short sticky toxic trail
/// (<see cref="MoldTrail"/> zones, player only), splits into <see cref="SplitCount"/> × <see cref="SplitInto"/> on
/// death; the smallest ones pop into a short gas cloud instead.
/// </summary>
[CreateAssetMenu(fileName = "MoldBlob", menuName = "Scriptable Objects/MoldBlobConfig", order = 2)]
public class MoldBlobConfig : MobConfig
{
	[Title("Mold blob: body")]
	[SerializeField, Min(0.05f), Tooltip("Ball radius in metres at scale 1 (sets the roll speed).")]
	private float _bodyRadius = 0.55f;
	[SerializeField, Range(0f, 0.4f), Tooltip("Squash-and-stretch amplitude per bounce.")]
	private float _wobble = 0.14f;
	[SerializeField, Min(0.1f), Tooltip("Metres travelled per bounce.")]
	private float _stride = 1.1f;

	[SerializeField, Range(0.3f, 1f), Tooltip("Height of the body against a ball (a heavy one sags and spreads a little). 1 = a ball.")]
	private float _flatten = 1f;

	[SerializeField, Min(0f), Tooltip("Surfacing: stands still and grows from flat to full height for so long, s (a boss out of an oil puddle). " +
		"0 = the usual quick grow-in.")]
	private float _riseTime;

	[Title("Mold blob: trail")]
	[SerializeField, Tooltip("Sticky toxic puddle left behind (player only). Null = no trail.")]
	private MoldTrail _trail;
	[SerializeField, Min(0.1f)] private float _trailInterval = 0.55f;
	[SerializeField, Min(0.1f)] private float _trailLifetime = 3.5f;
	[SerializeField, Min(0.1f)] private float _trailRadius = 0.7f;

	[Title("Mold blob: sound")]
	[SerializeField, Tooltip("SoundHolder id of the squelch played while rolling. Empty = silent.")]
	private string _soundId = "blob_squelch";
	[SerializeField, Tooltip("Extra pause after a squelch ends before the next one, s (random min..max).")]
	private Vector2 _soundGap = new(0.5f, 2.5f);
	[SerializeField, Range(0f, 1f)] private float _soundVolume = 0.55f;

	[Title("Mold blob: death")]
	[SerializeField, Tooltip("Spawned on death (smaller blobs). Null = no split.")]
	private MoldBlobConfig _splitInto;
	[SerializeField, Min(0)] private int _splitCount = 2;
	[SerializeField, Min(0f), Tooltip("How far the pieces fly out of the dead blob, m (over 0.4 s, with a hop).")]
	private float _splitSpread = 1.2f;
	[SerializeField, Tooltip("Pop into a gas cloud on death (the same trail zone, bigger and longer).")]
	private bool _popGas;
	[SerializeField, Min(0.1f)] private float _gasRadius = 1.8f;
	[SerializeField, Min(0.1f)] private float _gasLifetime = 3f;
	[SerializeField, Min(0), Tooltip("Extra death effects in a ring at the edge of the body (a big one needs more than one splash).")]
	private int _deathSplashes;

	public float BodyRadius => _bodyRadius;
	public float Wobble => _wobble;
	public float Stride => _stride;
	public float Flatten => _flatten;
	/// <summary>Width of the flattened body against a ball.</summary>
	public float Spread => 1f + (1f - _flatten) * 0.3f;
	public float RiseTime => _riseTime;
	public MoldTrail Trail => _trail;
	public float TrailInterval => _trailInterval;
	public float TrailLifetime => _trailLifetime;
	public float TrailRadius => _trailRadius;
	public string SoundId => _soundId;
	public Vector2 SoundGap => _soundGap;
	public float SoundVolume => _soundVolume;
	public MoldBlobConfig SplitInto => _splitInto;
	public int SplitCount => _splitCount;
	public float SplitSpread => _splitSpread;
	public bool PopGas => _popGas;
	public float GasRadius => _gasRadius;
	public float GasLifetime => _gasLifetime;
	public int DeathSplashes => _deathSplashes;
}
