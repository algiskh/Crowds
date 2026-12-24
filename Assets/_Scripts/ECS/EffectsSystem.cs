using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	public class EffectsSystem : IEcsRunSystem
	{
		// Injected by ecslite-di in EntryPoint.RegisterSystems (Docs/tasks/T-001.md).
		private readonly EcsWorldInject _world = default;
		private readonly EcsFilterInject<Inc<EffectComponent>> _effects = default;
		private readonly EcsFilterInject<Inc<RequestEffectComponent>> _requests = default;
		private readonly EcsPoolInject<ModifierOwnerComponent> _modifierOwners = default;
		private readonly EcsCustomInject<EffectsHolder> _effectsHolder = default;
		private readonly EcsCustomInject<EffectPool> _effectPool = default;
		private readonly EcsCustomInject<SoundHolder> _sounds = default;
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;

		// Unknown effect ids already reported (one warning per id per session).
		private readonly System.Collections.Generic.HashSet<string> _missingWarned = new();

		// Burst cap for free-standing effects (no parent, no modifier link): a shotgun / MG volley into a crowd asked
		// for a "blood" burst per pellet, each one a pooled particle system activated the same frame. Requests of
		// the same id closer than MergeRadius to one already spawned this frame are dropped (they would overlap
		// anyway), and at most MaxSameIdPerFrame of one id spawn per frame.
		private const float MergeRadius = 0.6f;
		private const int MaxSameIdPerFrame = 10;
		private readonly System.Collections.Generic.List<(string Id, Vector3 Position)> _spawnedThisFrame = new(32);

		public void Run(IEcsSystems systems)
		{
			var world = _world.Value;
			var effectsHolder = _effectsHolder.Value;
			var effectMainPool = _effectPool.Value;
			var effectPool = _effects.Pools.Inc1;
			var requetEffectsPool = _requests.Pools.Inc1;
			var modifiersPool = _modifierOwners.Value;

			var filter = _effects.Value;

			#region IteratingEffects
			foreach (var entity in filter)
			{
				ref var fx = ref effectPool.Get(entity);

				if (fx.LifeTime <= 0 && fx.HasModifierLink)
				{
					// The owner died/was recycled → break the link, the effect returns to the pool (Pool() detaches
					// the child effect from the mob, otherwise it would "resurrect" with the recycled mob).
					if (fx.ModifierOwner.Unpack(world, out var ownerEntity) && modifiersPool.Has(ownerEntity))
					{
						ref var modifierOwner = ref modifiersPool.Get(ownerEntity);

						if (!fx.IsChild)
						{
							fx.Effect.transform.position = modifierOwner.Transform.position;
						}

						// DoT: the effect lives while the owner has a modifier of this damage type.
						// Others (DamageType.Unknown, e.g. SpeedShotDebuff) — while the linked modifier itself lives.
						bool stillActive = fx.DamageType != DamageType.Unknown
							? modifierOwner.HasModifierWithDamageType(fx.DamageType)
							: modifierOwner.Modifiers != null && modifierOwner.Modifiers.Contains(fx.LinkedModifier);

						if (!stillActive)
							fx.HasModifierLink = false;
					}
					else
					{
						fx.HasModifierLink = false;
					}
				}
				fx.LifeTime -= world.GameDeltaTime();
			}
			#endregion

			#region HandlingDisposedEffects
			foreach (var entity in filter)
			{
				ref var fx = ref effectPool.Get(entity);

				if (fx.LifeTime <= 0 && !fx.HasModifierLink)
				{
					effectMainPool.Release(fx.Effect);
					world.DelEntity(entity);
				}
			}
			#endregion

			#region CreatingEffects
			var requestFilter = _requests.Value;
			_spawnedThisFrame.Clear();
			foreach (var entity in requestFilter)
			{
				ref var request = ref requetEffectsPool.Get(entity);

				// Fuse: defer the spawn until the delay elapses (staggered destruction bursts).
				if (request.Delay > 0f)
				{
					request.Delay -= world.GameDeltaTime();
					continue;
				}

				var wrapper = effectsHolder.GetEffect(request.EffectId);

				if (wrapper == null)
				{
					// Delete the request: left in place it would log and be retried every frame forever.
					if (_missingWarned.Add(request.EffectId ?? string.Empty))
						Debug.LogWarning($"Couldn't find effect {request.EffectId} in EffectsHolder.");
					world.DelEntity(entity);
					continue;
				}

				// Crate particles have no audio source. Cluster even the visually culled impacts.
				if ((request.EffectId == "box_hit" || request.EffectId == "box_break") &&
				    _sounds.Value.TryGetClip(request.EffectId, out var wood))
					_sfx.Value?.Play(request.EffectId, wood, request.Position);

				bool freeStanding = request.Parent == null && !request.HasModifierLink;
				if (freeStanding && IsRedundant(request.EffectId, request.Position))
				{
					// The visual is dropped, but its sound still counts toward the cluster: the mass hit
					// gets louder/wider with every merged request (SfxPlayer), not just the spawned ones.
					if (_sfx.Value != null && wrapper.Prefab != null && wrapper.Prefab.TryGetSound(out var dropClip, out var dropTemplate))
						_sfx.Value.Play(request.EffectId, dropClip, request.Position, dropTemplate);
					world.DelEntity(entity);
					continue;
				}

				var effect = SpawnEffect(effectMainPool, wrapper, request.Rotation);
				if (effect != null && freeStanding)
					_spawnedThisFrame.Add((request.EffectId, request.Position));

				if (effect != null)
				{
					// Sound goes through SfxPlayer: same-frame same-id sounds nearby merge into one voice.
					var sfx = _sfx.Value;
					if (sfx != null && effect.TryGetSound(out var clip, out var template))
					{
						effect.Show(playSound: false);
						sfx.Play(request.EffectId, clip, request.Parent != null ? request.Parent.position : request.Position, template,
							// a sound longer than the effect would be cut when the effect is pooled: a pooled voice plays it
							clip.length <= wrapper.Duration + 0.2f ? effect : null);
					}
					else
					{
						effect.Show();
					}
					var newEntity = world.NewEntity();
					ref var effectComponent = ref effectPool.Add(newEntity);
					effectComponent.Effect = effect;
					effectComponent.LifeTime = wrapper.Duration;

					// Set modifier entity and damage type if they are specified in the request
					if (request.Parent != null)
					{
						effect.transform.position = request.Parent.position;
						effectComponent.IsChild = wrapper.IsChild;
						if (wrapper.IsChild)
						{
							effectComponent.Effect.SetParent(request.Parent);
						}
						effectComponent.DamageType = request.DamageType;
						effectComponent.HasModifierLink = request.HasModifierLink;
						effectComponent.ModifierOwner = request.ModifierOwner;
						effectComponent.LinkedModifier = request.LinkedModifier;
					}
					else
					{
						effect.transform.position = request.Position;
					}
				}
				world.DelEntity(entity);
			}
			#endregion
		}

		private bool IsRedundant(string id, Vector3 position)
		{
			int same = 0;
			for (int i = 0; i < _spawnedThisFrame.Count; i++)
			{
				var spawned = _spawnedThisFrame[i];
				if (spawned.Id != id)
					continue;
				if (++same >= MaxSameIdPerFrame || (spawned.Position - position).sqrMagnitude < MergeRadius * MergeRadius)
					return true;
			}
			return false;
		}

		/// <summary>
		/// Takes an effect by id from the pool (or instantiates a new one) and turns it to the requested yaw.
		/// </summary>
		private static SceneEffect SpawnEffect(EffectPool pool, FxWrapper config, float rotation)
		{
			var effect = pool.Spawn(config);
			if (effect != null)
				effect.transform.eulerAngles = new Vector3(0, rotation, 0);
			return effect;
		}
	}
}
