using Leopotam.EcsLite;

namespace ECS
{
	/// <summary>
	/// LevelConfig.FirstBiteDialogue: a bark after the first hit from a mob on the level (poison ticks don't count); waits for
	/// its turn if somebody is talking. Reads PlayerDamagedEventComponent, so it stands after DamageSystem and before
	/// DamageFeedbackSystem, which deletes the events. Docs/DialogueFeature.md.
	/// </summary>
	public sealed class FirstBiteSystem : IEcsRunSystem
	{
		private bool _bitten, _done;

		public void Run(IEcsSystems systems)
		{
			if (_done)
				return;
			var world = systems.GetWorld();
			if (!_bitten)
			{
				var events = world.GetPool<PlayerDamagedEventComponent>();
				foreach (int e in world.Filter<PlayerDamagedEventComponent>().End())
				{
					ref var hit = ref events.Get(e);
					_bitten |= hit.HasSource && !hit.IsPeriodic && hit.CurrentHealth > 0f;
				}
				if (!_bitten)
					return;
			}
			var line = world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null
				? level.Value.FirstBiteDialogue
				: null;
			if (line == null)
			{
				_done = true;
				return;
			}
			if (world.IsDialogueActive() || world.TryGetAsSingleton<BarkComponent>(out _))
				return;
			world.StartBark(line);
			_done = true;
		}
	}
}
