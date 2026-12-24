using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Run perks (Docs/PerkFeature.md). On in survival and on Infinite Scroll (recycling sectors) when MainHolder has a
	/// <see cref="PerkConfigHolder"/>. Every stage change (not the finish) queues an offer; after a short live delay,
	/// when nothing else holds the game (pause, fail sequence, input lock, end of the run), the world pauses
	/// (<see cref="SignalSource.UI"/>) and <see cref="PerkChoiceWindow"/> shows the cards. Picking one folds its stat
	/// into <see cref="PerkStateComponent"/> (consumers read it via <see cref="PerkExtensions.GetPerk"/>) and applies
	/// the one-shot stats (max HP, grenades, weapon grant). Also runs the Regeneration perk (HP/s while not hit
	/// recently). Reroll = a rewarded ad (<see cref="RewardedAds"/>). On campaign levels with perk cards
	/// (<see cref="PerkCardSystem"/>) there are no stage offers: each picked-up card (RequestPerkOfferComponent) is one.
	/// Registered before PauseMenuSystem/PauseSystem, so the pause request applies the same frame.
	/// </summary>
	public sealed class PerkSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const string RerollPlacement = "perk_reroll";
		private const int MaxQueuedOffers = 2;

		private readonly EcsCustomInject<PerkConfigHolder> _holder = default;

		private readonly List<PerkConfig> _offer = new();
		private readonly List<PerkConfig> _candidates = new();
		private PerkChoiceWindow _window;
		private DifficultyStage _lastStage;
		private int _queued;
		private float _delay;
		private bool _open;
		private bool _stageOffers; // survival / Infinite Scroll: an offer on every stage change; campaign: cards only
		private int _rerollsLeft;
		private int _rerollResult; // 0 none, 1 rewarded, -1 failed (ad callbacks may come later than the click)

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var holder = _holder.Value;
			if (holder == null || holder.Perks.Count == 0)
				return;
			_stageOffers = IsPerkRun(world);
			if (!_stageOffers && !PerkCardSystem.IsCardRun(world))
				return;

			ref var state = ref world.CreateSimpleEntity<PerkStateComponent>();
			state.Values = new float[PerkExtensions.StatCount];
			for (int i = 0; i < state.Values.Length; i++)
				state.Values[i] = PerkExtensions.Neutral((PerkStat)i);
			state.Stacks = new Dictionary<string, int>();

			// The bonus pickup sound ("Collect") rings as the cards pop in.
			var sounds = world.TryGetAsSingleton<MainHolderComponent>(out var main) && main.Value != null
				? main.Value.SoundHolder : null;
			_window = PerkChoiceWindow.Create(sounds != null ? sounds.GetClip("perk_card") : null);
			if (world.TryGetAsSingleton<DifficultyComponent>(out var difficulty))
				_lastStage = difficulty.Stage; // the first stage isn't a change
		}

		/// <summary>Survival levels and Infinite Scroll (recycling sectors), never the campaign's finite levels.</summary>
		public static bool IsPerkRun(EcsWorld world)
		{
			if (GameSession.SelectedMode == GameMode.Survival)
				return true;
			return world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null &&
				level.Value.SectorMode == SectorMode.Recycling;
		}

		public void Run(IEcsSystems systems)
		{
			if (_window == null)
				return;
			var world = systems.GetWorld();
			Regenerate(world);
			BulletFan(world);
			PassiveAggression(world);

			if (_open)
			{
				HandleWindow(world);
				return;
			}

			// A picked-up campaign perk card (CollisionSystem): one more offer, opens almost at once.
			foreach (var e in world.Filter<RequestPerkOfferComponent>().End())
			{
				world.DelEntity(e);
				if (_queued < MaxQueuedOffers && _window != null)
					_window.PlayPickupCue(); // the bonus pickup sound on the card itself, not 0.25 s later
				_queued = Mathf.Min(_queued + 1, MaxQueuedOffers);
				_delay = _delay > 0f ? Mathf.Min(_delay, 0.25f) : 0.25f;
			}

			var difficulty = world.GetAsSingleton<DifficultyComponent>();
			if (_stageOffers && difficulty.Stage != _lastStage)
			{
				_lastStage = difficulty.Stage;
				if (difficulty.Stage != null && difficulty.Stage.DifficultyLevel != DifficultyLevel.finish)
				{
					_queued = Mathf.Min(_queued + 1, MaxQueuedOffers);
					_delay = _holder.Value.OfferDelay;
				}
			}

			if (_queued == 0 || !CanOpen(world))
				return;
			if (_delay > 0f)
			{
				_delay -= world.GameDeltaTime();
				return;
			}

			_queued--;
			_offer.Clear();
			if (!Roll(world, null))
				return; // every perk is maxed out
			_rerollsLeft = _holder.Value.RerollsPerOffer;
			_rerollResult = 0;
			_open = true;
			ShowOffer(world);
			ref var pause = ref world.CreateSimpleEntity<RequestPauseComponent>();
			pause.Source = SignalSource.UI;
			Analytics.Track("perk_offer", new() { ["offer"] = OfferIds() });
		}

		private static bool CanOpen(EcsWorld world)
		{
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return false;
			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
				return false;
			if (world.TryGetAsSingleton<InputLockComponent>(out var inputLock) && inputLock.Locked)
				return false;
			if (world.TryGetAsSingleton<EndGameComponent>(out _))
				return false;
			if (world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null)
			{
				var healthPool = world.GetPool<HealthComponent>();
				if (healthPool.Has(player.Value.Entity) && healthPool.Get(player.Value.Entity).CurrentHealth <= 0f)
					return false;
			}
			return true;
		}

		private void HandleWindow(EcsWorld world)
		{
			if (_window.ConsumeReroll() && _rerollsLeft > 0 && _rerollResult == 0 && RewardedAds.IsReady(RerollPlacement))
			{
				_window.SetRerollBusy(true);
				RewardedAds.Show(RerollPlacement, rewarded => _rerollResult = rewarded ? 1 : -1);
			}

			if (_rerollResult != 0)
			{
				bool rewarded = _rerollResult > 0;
				_rerollResult = 0;
				if (rewarded)
				{
					_rerollsLeft--;
					var previous = new List<PerkConfig>(_offer);
					_offer.Clear();
					Roll(world, previous);
					Analytics.Track("perk_reroll", new() { ["offer"] = OfferIds() });
				}
				ShowOffer(world);
			}

			int chosen = _window.ConsumeChoice();
			if (chosen < 0 || chosen >= _offer.Count || RewardedAds.IsShowing)
				return;

			var perk = _offer[chosen];
			Apply(world, perk);
			Analytics.Track("perk_pick", new() { ["perk"] = perk.Id, ["offer"] = OfferIds() });

			_open = false;
			_window.Hide();
			ref var unpause = ref world.CreateSimpleEntity<RequestUnpauseComponent>();
			unpause.Source = SignalSource.UI;
		}

		private void ShowOffer(EcsWorld world)
		{
			var stacks = world.GetAsSingleton<PerkStateComponent>().Stacks;
			bool canReroll = _rerollsLeft > 0 && RewardedAds.IsReady(RerollPlacement);
			var gun = world.GetAsSingleton<WeaponComponent>().GunConfig;
			string heldGun = gun != null
				? LootLogFormatter.WeaponName(world.GetAsSingleton<MainHolderComponent>().Value, gun.Id)
				: null;
			_window.Show(_offer, stacks, canReroll, _rerollsLeft > 0, heldGun);
		}

		private string OfferIds()
		{
			var ids = new string[_offer.Count];
			for (int i = 0; i < ids.Length; i++)
				ids[i] = _offer[i].Id;
			return string.Join(",", ids);
		}

		/// <summary>
		/// Weighted draw (by rarity) without repeats of perks that still have stacks left. <paramref name="avoid"/>
		/// (the offer being rerolled) is skipped while enough other perks remain.
		/// </summary>
		private bool Roll(EcsWorld world, List<PerkConfig> avoid)
		{
			var holder = _holder.Value;
			var stacks = world.GetAsSingleton<PerkStateComponent>().Stacks;
			int count = holder.CardsPerOffer;

			_candidates.Clear();
			foreach (var perk in holder.Perks)
			{
				if (perk == null || string.IsNullOrEmpty(perk.Id))
					continue;
				stacks.TryGetValue(perk.Id, out int taken);
				if (taken < perk.MaxStacks && !Contradicts(world, perk))
					_candidates.Add(perk);
			}
			if (avoid != null)
			{
				int fresh = 0;
				foreach (var perk in _candidates)
					if (!avoid.Contains(perk))
						fresh++;
				if (fresh >= 1)
					_candidates.RemoveAll(avoid.Contains);
			}

			while (_offer.Count < count && _candidates.Count > 0)
			{
				float total = 0f;
				foreach (var perk in _candidates)
					total += holder.Weight(perk.Rarity);
				int index = _candidates.Count - 1;
				float roll = Random.value * total;
				for (int i = 0; i < _candidates.Count; i++)
				{
					roll -= holder.Weight(_candidates[i].Rarity);
					if (roll <= 0f)
					{
						index = i;
						break;
					}
				}
				_offer.Add(_candidates[index]);
				_candidates.RemoveAt(index);
			}
			return _offer.Count > 0;
		}

		// With a favourite gun a supply perk would put another gun in hands.
		private static bool Contradicts(EcsWorld world, PerkConfig perk)
		{
			var favorite = world.FavoriteGun();
			if (perk.Stat is PerkStat.FavoriteWeapon or PerkStat.WeaponGrant &&
			    world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null && level.Value.ScriptedWeapons)
				return true;
			return favorite != null && perk.Stat == PerkStat.WeaponGrant && perk.Gun != favorite;
		}

		private void Apply(EcsWorld world, PerkConfig perk)
		{
			ref var state = ref world.GetAsSingleton<PerkStateComponent>();
			state.Stacks.TryGetValue(perk.Id, out int taken);
			state.Stacks[perk.Id] = taken + 1;
			state.Picks++;
			int stat = (int)perk.Stat;
			if (perk.ValuePerLevel != null && perk.ValuePerLevel.Length > 0)
				state.Values[stat] = perk.ValuePerLevel[Mathf.Min(taken, perk.ValuePerLevel.Length - 1)];
			else if (PerkExtensions.IsAdditive(perk.Stat))
				state.Values[stat] += perk.Value;
			else
				state.Values[stat] *= perk.Value;

			switch (perk.Stat)
			{
				case PerkStat.MaxHealth:
					GrowMaxHealth(world, perk.Value);
					break;
				case PerkStat.WeaponGrant:
					GrantWeapon(world, perk);
					break;
				case PerkStat.Grenades:
					ref var grenades = ref world.GetAsSingleton<GrenadeStateComponent>();
					grenades.Count += Mathf.RoundToInt(perk.Value);
					if (grenades.CurrentConfig == null)
					{
						var holder = world.GetAsSingleton<MainHolderComponent>().Value.GrenadeConfigHolder;
						if (holder != null)
							grenades.CurrentConfig = holder.Default;
					}
					world.CreateSimpleEntity<UpdateGrenadeViewRequestComponent>();
					break;
				case PerkStat.GrenadeCapacity:
					world.CreateSimpleEntity<UpdateGrenadeViewRequestComponent>(); // the counter marks the limit
					break;
				case PerkStat.Shrapnel:
					RefreshShrapnelIcons(world);
					break;
			}

			string title = perk.Title;
			if (perk.Stat == PerkStat.FavoriteWeapon)
				title = ChooseFavorite(world, title);
			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = $"Улучшение: {title}";
		}

		/// <summary>
		/// Favourite Weapon picked: the gun in hands becomes the favourite, other guns lying around vanish (new ones no
		/// longer drop, see LootSystem), the magazine view picks up the bigger capacity. Returns the log title.
		/// </summary>
		private static string ChooseFavorite(EcsWorld world, string title)
		{
			var gun = world.GetAsSingleton<WeaponComponent>().GunConfig;
			if (gun == null)
				return title;
			world.GetAsSingleton<PerkStateComponent>().FavoriteGun = gun; // GetAsSingleton returns a ref
			var lootPool = world.GetPool<LootComponent>();
			var disposablePool = world.GetPool<DisposableComponent>();
			foreach (var entity in world.Filter<LootComponent>().Inc<DisposableComponent>().End())
			{
				ref var loot = ref lootPool.Get(entity);
				if (loot.LootType == LootType.Weapon && loot.Id != gun.Id)
					disposablePool.Get(entity).IsDisposed = true;
			}
			world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
			var holder = world.GetAsSingleton<MainHolderComponent>().Value;
			return $"{title} — {LootLogFormatter.WeaponName(holder, gun.Id)}";
		}

		/// <summary>
		/// Shrapnel perk picked: the HUD grenade icon and the grenade loot already lying around switch to the
		/// shrapnel icon (new grenade loot gets it in LootSystem).
		/// </summary>
		private static void RefreshShrapnelIcons(EcsWorld world)
		{
			world.CreateSimpleEntity<UpdateGrenadeViewRequestComponent>();
			var holder = world.GetAsSingleton<MainHolderComponent>().Value.PerkConfigHolder;
			var icon = world.ShrapnelGrenadeIcon(holder, hud: false);
			if (icon == null)
				return;
			var lootPool = world.GetPool<LootComponent>();
			foreach (var entity in world.Filter<LootComponent>().End())
			{
				ref var loot = ref lootPool.Get(entity);
				if (loot.LootType == LootType.Grenade && loot.Loot != null)
					loot.Loot.SetSprite(icon);
			}
		}

		/// <summary>
		/// Regeneration perk: Values[Regeneration] HP per second of game time, in whole-HP steps (the bar updates once
		/// per HP). Any HP loss (hit, poison) pauses it for <see cref="PerkConfigHolder.RegenDelayAfterHit"/> seconds.
		/// Stops at max HP and when dead.
		/// </summary>
		private void Regenerate(EcsWorld world)
		{
			ref var state = ref world.GetAsSingleton<PerkStateComponent>();
			float rate = state.Values[(int)PerkStat.Regeneration];
			if (rate <= 0f || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var healthPool = world.GetPool<HealthComponent>();
			if (!healthPool.Has(player.Value.Entity))
				return;
			ref var health = ref healthPool.Get(player.Value.Entity);
			float dt = world.GameDeltaTime();
			if (health.CurrentHealth < state.RegenLastHealth - 0.001f)
			{
				state.RegenDelay = _holder.Value.RegenDelayAfterHit;
				state.RegenPool = 0f;
			}
			if (health.CurrentHealth <= 0f || health.CurrentHealth >= health.MaxHealth)
			{
				state.RegenPool = 0f;
			}
			else if (state.RegenDelay > 0f)
			{
				state.RegenDelay -= dt;
			}
			else
			{
				state.RegenPool += rate * dt;
				if (state.RegenPool >= 1f)
				{
					float heal = Mathf.Floor(state.RegenPool);
					state.RegenPool -= heal;
					health.CurrentHealth = Mathf.Min(health.MaxHealth, health.CurrentHealth + heal);
					world.CreateSimpleEntity<UpdateHealthViewRequestComponent>();
				}
			}
			state.RegenLastHealth = health.CurrentHealth;
		}

		// Bullet Fan ring: bullets start this far from the player's centre (outside the body, inside the crowd).
		private const float FanStartOffset = 0.45f;
		private static readonly Color FanLogColor = new(1f, 0.78f, 0.3f, 1f);

		/// <summary>
		/// Bullet Fan perk: a direct hit on the player (HealthComponent.HitCounter grew, DoT doesn't count) fires a ring
		/// of Values[BulletFan] bullets of <see cref="PerkConfigHolder.FanGun"/> in all directions from the muzzle
		/// height, then waits <see cref="PerkConfigHolder.FanCooldown"/> seconds of game time. Bullets go through the
		/// regular bullet pipeline (RequestSpawnBulletComponent, player team).
		/// </summary>
		private void BulletFan(EcsWorld world)
		{
			ref var state = ref world.GetAsSingleton<PerkStateComponent>();
			int count = Mathf.RoundToInt(state.Values[(int)PerkStat.BulletFan]);
			var gun = _holder.Value.FanGun;
			if (count <= 0 || gun == null || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var healthPool = world.GetPool<HealthComponent>();
			if (!healthPool.Has(player.Value.Entity))
				return;
			ref var health = ref healthPool.Get(player.Value.Entity);
			bool hit = health.HitCounter != state.FanLastHits;
			state.FanLastHits = health.HitCounter;
			if (state.FanCooldown > 0f)
				state.FanCooldown -= world.GameDeltaTime();
			if (!hit || state.FanCooldown > 0f || health.CurrentHealth <= 0f)
				return;
			state.FanCooldown = _holder.Value.FanCooldown;

			var center = player.Value.transform.position;
			AudioSource audio = null;
			if (world.TryGetAsSingleton<WeaponComponent>(out var weapon) && weapon.Weapon != null)
			{
				if (weapon.Weapon.Muzzle != null)
					center.y = weapon.Weapon.Muzzle.position.y;
				audio = weapon.Weapon.AudioSource;
			}
			var bulletPool = world.GetPool<RequestSpawnBulletComponent>();
			float step = 360f / count;
			float phase = Random.Range(0f, 360f);
			for (int i = 0; i < count; i++)
			{
				float angle = phase + step * i + Random.Range(-0.15f, 0.15f) * step;
				var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
				ref var bullet = ref bulletPool.Add(world.NewEntity());
				bullet.Position = center + dir * FanStartOffset;
				bullet.Direction = dir;
				bullet.GunConfig = gun;
				bullet.Team = BulletTeam.Player;
			}

			if (audio != null && !string.IsNullOrEmpty(gun.FireSoundId))
			{
				var clip = world.GetAsSingleton<MainHolderComponent>().Value.SoundHolder.GetClip(gun.FireSoundId);
				if (clip != null)
					audio.PlayOneShot(clip, 1.4f);
			}
			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = "Веер пуль!";
			log.Color = FanLogColor;
		}

		private float _auraTimer;

		/// <summary>
		/// Passive Aggression perk: every <see cref="PerkConfigHolder.AuraScanInterval"/> s of game time each mob within
		/// Values[PassiveAggression] m (XZ) of the player gets <see cref="PerkConfigHolder.AuraBurn"/> — a fire DoT with
		/// linked flames, put on through TryApplyModifierComponent (ModifiersSystem spawns the effect) and, while the mob
		/// stays inside, only its Lifetime is refreshed (the tick timer runs on, the flames stay). Below
		/// <see cref="PerkConfigHolder.AuraAlwaysFromLevel"/> it works only while the current gun's caliber has no
		/// reserve ammo. Frozen world → no game time → no scans.
		/// </summary>
		private void PassiveAggression(EcsWorld world)
		{
			ref var state = ref world.GetAsSingleton<PerkStateComponent>();
			float radius = state.Values[(int)PerkStat.PassiveAggression];
			var template = _holder.Value.AuraBurn;
			if (radius <= 0f || template == null)
				return;
			if ((_auraTimer -= world.GameDeltaTime()) > 0f)
				return;
			_auraTimer = _holder.Value.AuraScanInterval;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var healthPool = world.GetPool<HealthComponent>();
			if (healthPool.Has(player.Value.Entity) && healthPool.Get(player.Value.Entity).CurrentHealth <= 0f)
				return;

			int level = 0;
			foreach (var perk in _holder.Value.Perks)
				if (perk.Stat == PerkStat.PassiveAggression && state.Stacks.TryGetValue(perk.Id, out int taken))
					level += taken;
			if (level < _holder.Value.AuraAlwaysFromLevel && HasReserve(world))
				return;

			var center = player.Value.transform.position;
			float radiusSqr = radius * radius;
			var movePool = world.GetPool<MoveComponent>();
			var ownerPool = world.GetPool<ModifierOwnerComponent>();
			var applyPool = world.GetPool<TryApplyModifierComponent>();
			foreach (var entity in world.Filter<MobComponent>().Inc<MoveComponent>().Inc<ModifierOwnerComponent>()
				         .Inc<HealthComponent>().End())
			{
				var transform = movePool.Get(entity).Transform;
				if (transform == null || healthPool.Get(entity).CurrentHealth <= 0f)
					continue;
				var offset = transform.position - center;
				if (offset.x * offset.x + offset.z * offset.z > radiusSqr)
					continue;
				ref var owner = ref ownerPool.Get(entity);
				Modifier burning = null;
				if (owner.Modifiers != null)
					foreach (var modifier in owner.Modifiers)
						if (modifier is DamageModifier && modifier.Id == template.Id)
						{
							burning = modifier;
							break;
						}
				if (burning != null)
				{
					burning.Lifetime = Mathf.Max(burning.Lifetime, template.Lifetime);
					continue;
				}
				ref var request = ref applyPool.Add(world.NewEntity());
				request.Target = world.PackEntity(entity);
				request.Modifier = template.Clone<DamageModifier>();
			}
		}

		// Reserve ammo of the gun in hands (no gun / no caliber = none).
		private static bool HasReserve(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<WeaponComponent>(out var weapon) || weapon.GunConfig == null)
				return false;
			return world.TryGetAsSingleton<AmmoInventoryComponent>(out var ammo) && ammo.Ammo != null &&
			       ammo.Get(weapon.GunConfig.Caliber) > 0;
		}

		/// <summary>
		/// WeaponGrant perk: the perk's gun goes into the hands (like a weapon pickup, the old gun is dropped from the
		/// slot) with a full magazine, plus <see cref="PerkConfig.Magazines"/> magazines in the caliber's reserve.
		/// Any reload in progress is cancelled.
		/// </summary>
		private static void GrantWeapon(EcsWorld world, PerkConfig perk)
		{
			var gun = perk.Gun;
			if (gun == null)
			{
				Debug.LogError($"[Perks] {perk.Id}: WeaponGrant without a gun.");
				return;
			}
			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			int capacity = world.MagazineCapacity(gun);
			weapon.GunConfig = gun;
			weapon.CurrentMagazineCount = capacity;
			weapon.CoolDown = 0f;
			weapon.SpinUp = 0f;
			if (world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null)
			{
				var reloadPool = world.GetPool<ReloadingComponent>();
				if (reloadPool.Has(player.Value.Entity))
				{
					ref var reload = ref reloadPool.Get(player.Value.Entity);
					reload.ReloadTime = 0f;
					reload.ShutteringTime = 0f;
				}
			}
			ref var ammo = ref world.GetAsSingleton<AmmoInventoryComponent>();
			ammo.Add(gun.Caliber, capacity * Mathf.Max(0, perk.Magazines));
			world.CreateSimpleEntity<UpdateWeaponViewRequestComponent>();
			world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
		}

		// Max HP × factor; the gain is healed at once (a fresh "+20 % HP" shouldn't leave the bar emptier).
		private static void GrowMaxHealth(EcsWorld world, float factor)
		{
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var healthPool = world.GetPool<HealthComponent>();
			if (!healthPool.Has(player.Value.Entity))
				return;
			ref var health = ref healthPool.Get(player.Value.Entity);
			float gain = health.MaxHealth * (factor - 1f);
			health.MaxHealth += gain;
			health.CurrentHealth = Mathf.Min(health.MaxHealth, health.CurrentHealth + Mathf.Max(0f, gain));
			world.CreateSimpleEntity<UpdateHealthViewRequestComponent>();
		}
	}

	/// <summary>Read side of the run perks: neutral values when perks are off (campaign) or not taken.</summary>
	public static class PerkExtensions
	{
		public const int StatCount = (int)PerkStat.Spread + 1;

		public static bool IsAdditive(PerkStat stat) =>
			stat is PerkStat.Pierce or PerkStat.Grenades or PerkStat.Shrapnel or PerkStat.Dodge
				or PerkStat.Regeneration or PerkStat.WeaponGrant or PerkStat.BulletFan or PerkStat.PassiveAggression;
		public static float Neutral(PerkStat stat) => IsAdditive(stat) ? 0f : 1f;

		public static float GetPerk(this EcsWorld world, PerkStat stat)
		{
			if (!world.TryGetAsSingleton<PerkStateComponent>(out var state) || state.Values == null)
				return Neutral(stat);
			return state.Values[(int)stat];
		}

		/// <summary>Magazine size of <paramref name="gun"/> with the MagazineSize perk (rounded, at least +1 per stack).</summary>
		/// <summary>
		/// How many grenades the player can carry from pickups: <see cref="GrenadeConfigHolder.MaxCarried"/> × the
		/// GrenadeCapacity perk (×2, ×4). 0 in the holder = no limit (int.MaxValue).
		/// </summary>
		public static int GrenadeCapacity(this EcsWorld world, GrenadeConfigHolder holder)
		{
			int baseCap = holder != null ? holder.MaxCarried : 0;
			if (baseCap <= 0)
				return int.MaxValue;
			return Mathf.Max(1, Mathf.RoundToInt(baseCap * world.GetPerk(PerkStat.GrenadeCapacity)));
		}

		/// <summary>The player carries as many grenades as he can: the ones on the ground stay there.</summary>
		public static bool IsGrenadesFull(this EcsWorld world) =>
			world.TryGetAsSingleton<GrenadeStateComponent>(out var grenades) &&
			world.TryGetAsSingleton<MainHolderComponent>(out var holder) && holder.Value != null &&
			grenades.Count >= world.GrenadeCapacity(holder.Value.GrenadeConfigHolder);

		/// <summary>
		/// Shrapnel perk taken: the grenade icons switch to the shrapnel (pineapple) ones. Null = keep the normal icon.
		/// </summary>
		public static Sprite ShrapnelGrenadeIcon(this EcsWorld world, PerkConfigHolder holder, bool hud)
		{
			if (holder == null || world.GetPerk(PerkStat.Shrapnel) <= 0f)
				return null;
			return hud ? holder.ShrapnelHudIcon : holder.ShrapnelLootIcon;
		}

		/// <summary>Favourite Weapon perk: the chosen gun, null when not taken (or no perks in this run).</summary>
		public static GunConfig FavoriteGun(this EcsWorld world) =>
			world.TryGetAsSingleton<PerkStateComponent>(out var state) ? state.FavoriteGun : null;

		/// <summary>False for a gun other than the favourite one (Favourite Weapon perk): such loot doesn't drop.</summary>
		public static bool IsWeaponAllowed(this EcsWorld world, string gunId)
		{
			var favorite = world.FavoriteGun();
			return favorite == null || favorite.Id == gunId;
		}

		// Favourite Weapon bonus for this gun (1 = none).
		private static float FavoriteFactor(EcsWorld world, GunConfig gun)
		{
			var favorite = world.FavoriteGun();
			return favorite != null && favorite == gun ? Mathf.Max(1f, world.GetPerk(PerkStat.FavoriteWeapon)) : 1f;
		}

		/// <summary>Reload time multiplier of <paramref name="gun"/>: ReloadTime perk ÷ the Favourite Weapon bonus.</summary>
		public static float ReloadTimeFactor(this EcsWorld world, GunConfig gun) =>
			world.GetPerk(PerkStat.ReloadTime) / FavoriteFactor(world, gun);

		/// <summary>
		/// Magazine size of <paramref name="gun"/> with the MagazineSize and Favourite Weapon perks (rounded, at least +1
		/// when any of them is taken).
		/// </summary>
		public static int MagazineCapacity(this EcsWorld world, GunConfig gun)
		{
			int baseCapacity = gun.MagazineCapacity;
			float factor = world.GetPerk(PerkStat.MagazineSize) * FavoriteFactor(world, gun);
			if (factor <= 1.0001f)
				return baseCapacity;
			return Mathf.Max(baseCapacity + 1, Mathf.RoundToInt(baseCapacity * factor));
		}
	}
}
