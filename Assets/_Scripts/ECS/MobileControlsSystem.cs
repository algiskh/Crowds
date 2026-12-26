using Game.Settings;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;

namespace ECS
{
	/// <summary>
	/// On-screen sticks for touch devices (Docs/MobileSticksFeature.md). When <see cref="MobileInput.Wanted"/>
	/// (mobile platform / Device Simulator / EntryPoint debug force) and <see cref="MobileControlsSettings.Enabled"/>,
	/// it creates the <see cref="MobileControls"/> overlay once. The overlay is shown only during live gameplay: it is
	/// hidden on pause, when input is locked and in the fail sequence, so it never covers the menus and the sticks
	/// release. <see cref="MobileInput.Enabled"/> mirrors the visibility. Registered right before InputSystem, which
	/// reads the stick values.
	/// </summary>
	public sealed class MobileControlsSystem : IEcsInitSystem, IEcsRunSystem
	{
		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		// The reload button pulses at this share of the magazine or less (the game never tops it up by itself).
		private const float ReloadHintShare = 0.4f;

		private MobileControls _controls;

		public void Init(IEcsSystems systems)
		{
			MobileInput.Enabled = false;
			MobileInput.Reset();
			var settings = _playerConfig.Value != null ? _playerConfig.Value.MobileControls : null;
			if (settings != null)
				MobileInput.FireOnAimHold = settings.FireOnAimHold;
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var settings = _playerConfig.Value != null ? _playerConfig.Value.MobileControls : null;
			bool wanted = settings != null && settings.Enabled && MobileInput.Wanted;
			if (world.TryGetAsSingleton<WeaponUIViewComponent>(out var weaponView) && weaponView.Value != null)
				weaponView.Value.SetBesidePause(wanted);
			if (!wanted)
			{
				_controls?.SetVisible(false);
				MobileInput.Enabled = false;
				return;
			}

			_controls ??= MobileControls.Create(settings);

			bool paused = world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused;
			bool locked = world.TryGetAsSingleton<InputLockComponent>(out var inputLock) && inputLock.Locked;
			bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			bool visible = !paused && !locked && !failing;

			_controls.SetVisible(visible);
			MobileInput.Enabled = visible;
			if (!visible)
				return;

			_controls.SetArmed(!world.IsUnarmed() || world.IsCarrying()); // any of the buttons drops the load
			var autoAim = _playerConfig.Value.AutoAim;
			_controls.SetAimLocked(GameSettings.AutoAim && autoAim != null && autoAim.Enabled && autoAim.LockOnTouch);
			if (world.TryGetAsSingleton<GrenadeStateComponent>(out var grenades))
				_controls.SetGrenades(grenades.CurrentConfig != null ? grenades.Count : 0, world.IsGrenadesFull());
			// Shrapnel perk: the button shows the shrapnel grenade, as the HUD slot does on PC.
			if (world.TryGetAsSingleton<MainHolderComponent>(out var holder) && holder.Value != null)
				_controls.SetGrenadeIcon(world.ShrapnelGrenadeIcon(holder.Value.PerkConfigHolder, hud: true));
			if (world.TryGetAsSingleton<PlayerInputComponent>(out var input))
				_controls.SetMeleeReady(input.MeleeCooldown <= 0f);
			_controls.SetReloadHint(ShouldReload(world));
		}

		private static bool ShouldReload(EcsWorld world) =>
			!world.IsUnarmed() &&
			world.TryGetAsSingleton<WeaponComponent>(out var weapon) && weapon.GunConfig != null &&
			world.TryGetAsSingleton<ReloadingComponent>(out var reloading) &&
			reloading.ReloadTime <= 0f && reloading.ShutteringTime <= 0f &&
			weapon.CurrentMagazineCount <= world.MagazineCapacity(weapon.GunConfig) * ReloadHintShare &&
			world.GetAsSingleton<AmmoInventoryComponent>().Get(weapon.GunConfig.Caliber) > 0;
	}
}
