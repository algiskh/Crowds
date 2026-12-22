using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Mold blob (Docs/MoldBlobFeature.md), registered right after DamageSystem:
	/// - animation without bones: "Ball" rolls by the distance travelled, "Body" squashes and stretches once per
	///   stride (idle pulse when standing), the bottom stays on the floor;
	/// - trail: every TrailInterval of movement a pooled <see cref="MoldTrail"/> puddle (slow + light poison, player only)
	///   is dropped; it pops in, holds, then shrinks away;
	/// - death (MoldSplitRequestComponent from DamageSystem): SplitCount smaller blobs around the corpse, or a gas cloud
	///   (the same zone, bigger) for the smallest ones;
	/// - sound: a squelch (MoldBlobConfig.SoundId) every clip length + SoundGap while rolling, through SfxPlayer
	///   (clustered; the death splat is the sound of the death effect), at most <see cref="MaxSquelches"/> at once so a crowd of blobs doesn't eat the voices;
	/// - grow-in: a fresh blob (split piece, blood blob rising from a pool) scales up over <see cref="GrowIn"/> s; one with a
	///   RiseTime (a boss) stands still and grows from a flat puddle upward, harmless until it is out.
	/// </summary>
	public sealed class MoldBlobSystem : IEcsRunSystem
	{
		private const float TrailHeight = 0.03f;
		private const float GrowTime = 0.15f;  // fraction of the lifetime spent popping in
		private const float FadeFrom = 0.6f;   // fraction of the lifetime after which the puddle shrinks
		private const float IdlePulse = 2.5f;  // rad/s of the squash phase while standing
		private const float GrowIn = 0.5f;     // s, scale-up of a fresh blob
		private const int MaxSquelches = 3;    // concurrent squelches
		internal const float EjectDuration = 0.4f; // s, a split piece flying out of the dead blob
		private const float EjectHop = 0.5f;      // m, height of that hop

		private readonly EcsCustomInject<SoundHolder> _sounds = default;
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;
		private readonly float[] _squelchEnds = new float[MaxSquelches];
		private AudioSource _template;

		private sealed class Puddle
		{
			public MoldTrail Prefab;
			public MoldTrail Zone;
			public Transform Transform;
			public float Age;
			public float Life;
			public float Radius;
		}

		private readonly List<Puddle> _active = new();
		private readonly Dictionary<MoldTrail, Stack<Puddle>> _free = new();
		private Transform _parent;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			float dt = world.GameDeltaTime(); // 0 while paused: no pulse, puddles don't dry

			HandleSplits(world);
			HandleTrailRequests(world);
			AnimateBlobs(world, dt);
			UpdatePuddles(dt);
		}

		// ---------------------------------------------------------------- blobs

		private void AnimateBlobs(EcsWorld world, float dt)
		{
			var pool = world.GetPool<MoldBlobComponent>();
			var mobPool = world.GetPool<MobComponent>();
			foreach (int entity in world.Filter<MoldBlobComponent>().Inc<MobComponent>().End())
			{
				ref var blob = ref pool.Get(entity);
				var mob = mobPool.Get(entity).Value;
				if (mob == null || blob.Body == null)
					continue;

				var cfg = blob.Config;
				var root = mob.transform;
				float before = blob.Age;
				blob.Age += dt;
				float grow = blob.Age < GrowIn ? Mathf.SmoothStep(0.2f, 1f, blob.Age / GrowIn) : 1f;
				float growY = grow;
				if (cfg.RiseTime > 0f)
				{
					float k = Mathf.Clamp01(blob.Age / cfg.RiseTime);
					grow = Mathf.Lerp(0.55f, 1f, Mathf.Sqrt(k));
					growY = Mathf.Lerp(0.02f, 1f, Mathf.SmoothStep(0f, 1f, k));
					bool rising = k < 1f;
					if (before < cfg.RiseTime)
					{
						world.GetPool<MoveComponent>().Get(entity).Speed = rising ? 0f : cfg.Speed;
						if (rising)
							mobPool.Get(entity).Cooldown = 0.2f; // no contact damage yet
					}
					if (dt > 0f && (before <= 0f || (before < cfg.RiseTime && !rising)))
					{
						Squelch(cfg, root.position);
						Splash(world, cfg, root.position + Vector3.up * 0.2f);
					}
				}

				// Fly-out of a split piece: slides out of the corpse (kept on the navmesh) with a hop.
				float hop = 0f;
				if (blob.EjectTime > 0f && dt > 0f)
				{
					blob.EjectTime = Mathf.Max(0f, blob.EjectTime - dt);
					var target = root.position + blob.Eject * dt;
					if (NavMesh.SamplePosition(target, out var onMesh, 0.4f, NavMesh.AllAreas))
						root.position = onMesh.position;
					float k = 1f - blob.EjectTime / EjectDuration;
					hop = Mathf.Sin(k * Mathf.PI) * EjectHop / Mathf.Max(0.05f, root.lossyScale.y);
				}
				Vector3 position = root.position;
				Vector3 delta = position - blob.LastPosition;
				delta.y = 0f;
				blob.LastPosition = position;
				float distance = delta.magnitude;
				if (distance > 2f) // teleported (pool reuse / sector shift): no roll, no trail jump
					distance = 0f;

				// Squash: one bounce per stride while moving, a slow pulse while standing.
				blob.Phase += distance > 0.0005f ? distance / cfg.Stride * Mathf.PI * 2f : IdlePulse * dt;
				if (blob.Phase > Mathf.PI * 2f)
					blob.Phase -= Mathf.PI * 2f;
				float s = Mathf.Sin(blob.Phase);
				float amount = distance > 0.0005f ? cfg.Wobble : cfg.Wobble * 0.5f;
				float sy = 1f - amount * s;
				float sxz = 1f + amount * 0.6f * s;
				sxz *= grow * cfg.Spread;
				sy *= growY * cfg.Flatten;
				blob.Body.localScale = new Vector3(sxz, sy, sxz);
				blob.Body.localPosition = new Vector3(0f, cfg.BodyRadius * sy + hop, 0f);

				// Roll about the horizontal axis across the movement.
				if (blob.Ball != null && distance > 0.0005f)
				{
					float radius = Mathf.Max(0.05f, cfg.BodyRadius * root.lossyScale.y);
					var axis = Vector3.Cross(Vector3.up, delta / distance);
					blob.Ball.rotation = Quaternion.AngleAxis(distance / radius * Mathf.Rad2Deg, axis) * blob.Ball.rotation;
				}

				if (distance > 0.0005f)
				{
					blob.SoundTimer -= dt;
					if (blob.SoundTimer <= 0f)
					{
						var clip = Squelch(cfg, position);
						blob.SoundTimer = (clip != null ? clip.length : 2f) + Random.Range(cfg.SoundGap.x, cfg.SoundGap.y);
					}
				}

				// Trail: only while moving, so a blob chewing on the player doesn't stack puddles.
				if (cfg.Trail != null && distance > 0.0005f)
				{
					blob.TrailTimer -= dt;
					if (blob.TrailTimer <= 0f)
					{
						blob.TrailTimer = cfg.TrailInterval;
						Spawn(cfg.Trail, position, cfg.TrailRadius * cfg.Scale, cfg.TrailLifetime);
					}
				}
			}
		}

		// ---------------------------------------------------------------- death

		private void HandleSplits(EcsWorld world)
		{
			var requests = world.GetPool<MoldSplitRequestComponent>();
			foreach (int entity in world.Filter<MoldSplitRequestComponent>().End())
			{
				var request = requests.Get(entity);
				world.DelEntity(entity);
				var cfg = request.Config;
				if (cfg == null)
					continue;

				for (int i = 0; i < cfg.DeathSplashes; i++)
				{
					float angle = i * Mathf.PI * 2f / cfg.DeathSplashes;
					Splash(world, cfg, request.Position + new Vector3(Mathf.Cos(angle), 0.6f, Mathf.Sin(angle)) * (cfg.BodyRadius * cfg.Scale * 0.8f));
				}

				if (cfg.PopGas && cfg.Trail != null)
					Spawn(cfg.Trail, request.Position, cfg.GasRadius, cfg.GasLifetime);

				if (cfg.SplitInto == null || cfg.SplitCount <= 0)
					continue;
				// The pieces are born in the corpse and fly out in a fan (MoldBlobComponent.Eject), so the split reads.
				if (!NavMesh.SamplePosition(request.Position, out var hit, 1.5f, NavMesh.AllAreas))
					continue;
				var blobPool = world.GetPool<MoldBlobComponent>();
				float start = Random.Range(0f, Mathf.PI * 2f);
				for (int i = 0; i < cfg.SplitCount; i++)
				{
					float angle = start + i * Mathf.PI * 2f / cfg.SplitCount + Random.Range(-0.3f, 0.3f);
					var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
					int child = MobSpawnSystem.CreateMob(world, cfg.SplitInto, hit.position + direction * 0.05f);
					if (request.Extra)
						MarkExtra(world, child);
					if (!blobPool.Has(child))
						continue;
					ref var piece = ref blobPool.Get(child);
					piece.Eject = direction * (cfg.SplitSpread * Random.Range(0.9f, 1.3f) / EjectDuration);
					piece.EjectTime = EjectDuration;
					piece.Age = GrowIn * 0.4f; // already a bit grown: it was inside the big one
				}
			}
		}

		private static void Splash(EcsWorld world, MoldBlobConfig cfg, Vector3 position)
		{
			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = cfg.DeathEffectId;
			fx.Position = position;
		}

		/// <summary>The mob is not needed to clear a wave (ExtraMobComponent).</summary>
		internal static void MarkExtra(EcsWorld world, int entity)
		{
			var pool = world.GetPool<ExtraMobComponent>();
			if (!pool.Has(entity))
				pool.Add(entity);
		}

		private void HandleTrailRequests(EcsWorld world)
		{
			var requests = world.GetPool<RequestMoldTrailComponent>();
			foreach (int entity in world.Filter<RequestMoldTrailComponent>().End())
			{
				var request = requests.Get(entity);
				world.DelEntity(entity);
				if (request.Prefab != null)
					Spawn(request.Prefab, request.Position, request.Radius, request.Lifetime);
			}
		}

		// ---------------------------------------------------------------- sound

		/// <summary>Queues the blob's squelch unless MaxSquelches are already playing. Returns the clip (null = none).</summary>
		private AudioClip Squelch(MoldBlobConfig cfg, Vector3 position)
		{
			if (string.IsNullOrEmpty(cfg.SoundId) || _sounds.Value == null || _sfx.Value == null)
				return null;
			var clip = _sounds.Value.GetClip(cfg.SoundId);
			if (clip == null)
				return null;
			float now = Time.time;
			int slot = -1;
			for (int i = 0; i < _squelchEnds.Length; i++)
				if (_squelchEnds[i] <= now)
				{
					slot = i;
					break;
				}
			if (slot < 0)
				return clip; // busy: skip this one, try again after a clip length
			_squelchEnds[slot] = now + clip.length;

			if (_template == null)
			{
				var go = new GameObject("MoldBlobSfxTemplate");
				_template = go.AddComponent<AudioSource>();
				_template.playOnAwake = false;
				_template.enabled = false;
				_template.spatialBlend = 1f;
				_template.rolloffMode = AudioRolloffMode.Linear;
				_template.minDistance = 4f;
				_template.maxDistance = 30f;
			}
			_template.volume = cfg.SoundVolume;
			_sfx.Value.Play(cfg.SoundId, clip, position, _template);
			return clip;
		}

		// ---------------------------------------------------------------- puddles

		private void Spawn(MoldTrail prefab, Vector3 position, float radius, float life)
		{
			if (!_free.TryGetValue(prefab, out var stack))
				_free[prefab] = stack = new Stack<Puddle>();

			Puddle puddle;
			if (stack.Count > 0)
				puddle = stack.Pop();
			else
			{
				if (_parent == null)
					_parent = new GameObject("MoldTrails").transform;
				var zone = Object.Instantiate(prefab, _parent);
				HitchMonitor.NoteInstantiate("mold trail", prefab);
				puddle = new Puddle { Prefab = prefab, Zone = zone, Transform = zone.transform };
			}

			puddle.Age = 0f;
			puddle.Life = Mathf.Max(0.1f, life);
			puddle.Radius = radius;
			puddle.Transform.SetPositionAndRotation(position + Vector3.up * TrailHeight,
				Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
			puddle.Transform.localScale = Vector3.one * 0.01f;
			puddle.Zone.gameObject.SetActive(true);
			_active.Add(puddle);
		}

		private void UpdatePuddles(float dt)
		{
			for (int i = _active.Count - 1; i >= 0; i--)
			{
				var puddle = _active[i];
				if (puddle.Zone == null)
				{
					_active.RemoveAt(i);
					continue;
				}
				puddle.Age += dt;
				float t = puddle.Age / puddle.Life;
				if (t >= 1f)
				{
					puddle.Zone.gameObject.SetActive(false);
					_active[i] = _active[^1];
					_active.RemoveAt(_active.Count - 1);
					_free[puddle.Prefab].Push(puddle);
					continue;
				}
				float k = t < GrowTime ? t / GrowTime : t > FadeFrom ? 1f - (t - FadeFrom) / (1f - FadeFrom) : 1f;
				float scale = Mathf.Max(0.01f, puddle.Radius * Mathf.SmoothStep(0f, 1f, k));
				puddle.Transform.localScale = new Vector3(scale, 1f, scale);
			}
		}
	}
}
