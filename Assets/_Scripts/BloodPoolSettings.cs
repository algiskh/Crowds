using System;
using UnityEngine;

/// <summary>
/// Blood pool tuning (on DecalsConfigHolder). When too many blood decals pile up in one spot they merge into a single
/// big pool: the stains fade out, the pool grows from 0 to full size, then turns slippery (BloodPoolZone, a
/// TractionModifier) and stays until the end of the match. New blood decals never spawn deep inside a pool — they
/// "feed" it instead — so the hottest spots of a fight cost one projector instead of dozens.
/// See Docs/BloodPoolFeature.md.
/// </summary>
[Serializable]
public class BloodPoolSettings
{
	[Tooltip("Master switch (LevelConfig.AllowBloodPools turns it off per level).")]
	public bool Enabled = true;
	[Tooltip("Decal ids (DecalsConfigHolder) that count as blood.")]
	public string[] DecalIds = { "Blood" };

	[Header("Merging")]
	[Min(2), Tooltip("This many blood decals within ClusterRadius of a fresh one merge into a pool.")]
	public int Threshold = 12;
	[Min(0.1f), Tooltip("Search radius around a fresh blood decal, metres.")]
	public float ClusterRadius = 2f;
	[Min(0.05f), Tooltip("Visible radius of one blood stain at scale 1, metres. Pool radius = StainRadius x sqrt(N) " +
	                     "x RadiusScale: the pool covers the area of the N stains it absorbed.")]
	public float StainRadius = 0.55f;
	[Min(0.1f)] public float RadiusScale = 1f;
	[Min(0.1f)] public float MaxRadius = 4f;
	[Range(0f, 1f), Tooltip("No new blood decals closer than this fraction of the radius to a pool's centre.")]
	public float NoDecalZone = 0.7f;
	[Min(0f), Tooltip("Pools never start closer than this many diameters of an existing pool (centre to centre).")]
	public float Separation = 1.5f;
	[Min(1), Tooltip("Pools per match; when reached, decals just pile up as before.")]
	public int MaxPools = 8;

	[Header("Growth")]
	[Min(0.05f), Tooltip("Seconds for the pool to suck in its stains and grow from 0 to full size.")]
	public float GrowTime = 4f;
	[Range(0f, 0.9f), Tooltip("Stains start being sucked in one by one over this fraction of GrowTime.")]
	public float AbsorbStagger = 0.5f;
	[Tooltip("Seconds-fraction of GrowTime one stain takes to slide into the centre (random min..max).")]
	public Vector2 AbsorbDuration = new(0.3f, 0.5f);
	[Range(0f, 1f), Tooltip("Stain size when it vanishes into the pool (fraction of its own size).")]
	public float AbsorbShrink = 0.3f;
	[Range(0f, 1f), Tooltip("Where the stain vanishes: fraction of its starting distance from the centre.")]
	public float AbsorbEnd = 0.15f;
	[Range(0f, 180f), Tooltip("Swirl angle of the slide towards the centre, degrees (random sign per pool).")]
	public float AbsorbSwirl = 40f;

	[Range(0f, 1f), Tooltip("A blood drop landing inside a pool (fed instead of spawned) adds this many stains' worth " +
	                        "of area: the pool slowly spreads with every kill on it, up to MaxRadius.")]
	public float FeedStain = 0.35f;
	[Min(0.01f), Tooltip("How fast a fed pool spreads to its new radius, metres per second (smooth, no twitch).")]
	public float FeedSpreadSpeed = 0.12f;

	[Header("Slipperiness")]
	[Range(0f, 1f), Tooltip("The pool turns slippery once it has grown to this fraction of its size.")]
	public float SlipFrom = 0.5f;
	[Min(0.1f), Tooltip("Player grip on the pool (TractionModifier, m/s²). Hockey ice is 3: higher = less slippery.")]
	public float PlayerGrip = 8f;
	[Min(0.1f), Tooltip("Mob grip on the pool (TractionModifier, m/s²).")]
	public float MobGrip = 3f;
	[Min(0.05f)] public float Linger = 0.15f;

	[Header("Blood blob")]
	[Tooltip("Mob that rises from a grown pool fed with BlobFeedCount more blood drops (BloodBlob, Tools ▸ Crowds ▸ " +
	         "Build Blood Blob). Null = pools never spawn anything.")]
	public MobConfig Blob;
	[Min(1), Tooltip("Blood decal requests swallowed by a grown pool before a blob rises from its centre.")]
	public int BlobFeedCount = 20;
	[Range(0.3f, 1.5f), Tooltip("Blood drops landing within this × pool radius feed the blob counter (the inner " +
	         "NoDecalZone part is also swallowed; the rest still leaves stains).")]
	public float BlobFeedZone = 1.1f;
	[Min(0), Tooltip("Blobs one pool may spawn per match (0 = none).")]
	public int BlobsPerPool = 3;
	[Range(0.1f, 1f), Tooltip("Blood the pool keeps when a blob rises (fraction of its stains): the pool shrinks.")]
	public float BlobKeep = 0.55f;
	[Min(0.01f), Tooltip("How fast the pool shrinks after giving birth, metres per second.")]
	public float BlobShrinkSpeed = 0.8f;
	[Tooltip("Effect (EffectsHolder) at the pool centre when the blob rises.")]
	public string BlobEffectId = "blood";

	[Header("Look")]
	public Color EdgeColor = new(0.36f, 0.015f, 0.015f, 1f);
	public Color CoreColor = new(0.2f, 0.005f, 0.005f, 1f);
	[Range(32, 512)] public int TextureSize = 128;
	[Min(0f), Tooltip("Extra lift of the projector box above the regular stains' box, metres. The pool copies the stain " +
	                  "prefab's depth and decal layer mask, so it lands only on the floor (not on the player or mobs).")]
	public float ProjectionHeight = 0.05f;
	[Tooltip("DecalProjector draw order: below 0 = under the regular blood decals (_DrawOrder).")]
	public int DrawOrder = -1;

	public bool IsBlood(string decalId)
	{
		if (DecalIds == null || string.IsNullOrEmpty(decalId))
			return false;
		for (int i = 0; i < DecalIds.Length; i++)
			if (DecalIds[i] == decalId)
				return true;
		return false;
	}

	/// <summary>Full radius of a pool made of <paramref name="stains"/> blood decals.</summary>
	public float RadiusFor(float stains) => Mathf.Min(MaxRadius, StainRadius * Mathf.Sqrt(stains) * RadiusScale);
}
