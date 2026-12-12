using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The campaign bonus of the day (<see cref="CampaignBonus"/>). On a campaign level the first death of the day grants
	/// it; a run that starts with it active gets the singleton <see cref="CampaignBonusComponent"/> that DamageSystem reads.
	/// Does nothing on survival and in the story intro. Registered after CheckEndSystem (which starts the fail sequence).
	/// </summary>
	public sealed class CampaignBonusSystem : IEcsInitSystem, IEcsRunSystem
	{
		private static readonly Color LogColor = new(0.35f, 1f, 0.45f, 1f);

		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;
		private bool _campaign, _announced, _died;

		public void Init(IEcsSystems systems)
		{
			CampaignBonus.JustGranted = false;
			var settings = _playerConfig.Value != null ? _playerConfig.Value.CampaignBonus : null;
			_campaign = settings != null && settings.Enabled && GameSession.SelectedMode == GameMode.Campaign &&
			            (!settings.TouchOnly || MobileInput.Wanted) && Object.FindFirstObjectByType<IntroLevel>() == null;
			if (_campaign && CampaignBonus.ActiveToday)
				systems.GetWorld().CreateSimpleEntity<CampaignBonusComponent>().DamageTaken = settings.DamageTaken;
		}

		public void Run(IEcsSystems systems)
		{
			if (!_campaign)
				return;
			var world = systems.GetWorld();
			if (!_announced)
			{
				_announced = true;
				if (world.TryGetAsSingleton<CampaignBonusComponent>(out var bonus))
				{
					ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
					log.Message = $"{CampaignBonus.Title}: {CampaignBonus.Describe(bonus.DamageTaken)}";
					log.Color = LogColor;
				}
			}
			if (_died || world.GetAsSingleton<FailSequenceComponent>().Phase == FailSequencePhase.Inactive)
				return;
			_died = true;
			if (CampaignBonus.Grant())
				Analytics.Track("campaign_bonus", new()
				{
					["level"] = GameSession.SelectedLevel != null ? GameSession.SelectedLevel.Id : string.Empty,
				});
		}
	}
}
