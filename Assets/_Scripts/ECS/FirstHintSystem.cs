using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Short hints at the first encounter, once per player (PlayerPrefs): poisonous zombies when one comes near, the shield and the
	/// rage bonus when picked up, the first time the player ducks behind a cover. A long line in the UI log, no pause; waits while somebody is talking.
	/// Keep the texts within two rows of UiLogSlot (about 60 characters). Stands after BonusSystem and before UILogSystem. See Docs/TutorialLevelFeature.md.
	/// </summary>
	public sealed class FirstHintSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const string KeyPrefix = "hint.first.";
		private const float Interval = 0.4f; // seconds between checks
		private const float ToxicDistance = 11f;
		private const float Lifetime = 9f;
		private static readonly Color HintColor = new(1f, 0.85f, 0.35f);

		private readonly Hint _toxic = new("toxic",
			"Ядовитый! Яд жжёт и после удара — стреляй издалека", null);
		private readonly Hint _shield = new("shield",
			"Щит: урон по тебе втрое меньше — прорывайся", null);
		private readonly Hint _rage = new("rage",
			"Ярость: удар в разы сильнее! Бей вблизи — {Melee}",
			"Ярость: удар в разы сильнее! Жми кнопку удара");

		private readonly Hint _cover = new("cover",
			"У низкого укрытия Рэй пригибается сам. Стреляй — привстанет", null);

		private float _timer;

		public void Init(IEcsSystems systems)
		{
			_toxic.Load();
			_shield.Load();
			_rage.Load();
			_cover.Load();
		}

		public void Run(IEcsSystems systems)
		{
			if (_toxic.Seen && _shield.Seen && _rage.Seen && _cover.Seen)
				return;
			_timer -= Time.deltaTime;
			if (_timer > 0f)
				return;
			_timer = Interval;
			var world = systems.GetWorld();
			if (Crowds.Bench.BenchRunner.Active || world.IsDialogueActive() || world.TryGetAsSingleton<BarkComponent>(out _))
				return;

			// One hint per check, the bonus first: it runs out.
			if (!_shield.Seen && HasBonus(world, BonusType.Shield))
				Show(world, _shield);
			else if (!_rage.Seen && HasBonus(world, BonusType.Strength))
				Show(world, _rage);
			else if (!_cover.Seen && world.TryGetAsSingleton<CrouchComponent>(out var crouch) && crouch.Low >= 1f)
				Show(world, _cover);
			else if (!_toxic.Seen && IsPoisonousNear(world))
				Show(world, _toxic);
		}

		private static bool HasBonus(EcsWorld world, BonusType type)
		{
			if (!world.TryGetAsSingleton<ActiveBonusesComponent>(out var active) || active.Value == null)
				return false;
			foreach (var bonus in active.Value)
				if (bonus.Type == type)
					return true;
			return false;
		}

		// By the poison itself, not by the look: SlowRotten wears the toxic model but does not poison.
		private static bool IsPoisonousNear(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return false;
			var from = player.Value.transform.position;
			var mobs = world.GetPool<MobComponent>();
			foreach (int e in world.Filter<MobComponent>().End())
			{
				ref var mob = ref mobs.Get(e);
				if (mob.Value == null || !IsPoisonous(mob.Config))
					continue;
				var to = mob.Value.transform.position - from;
				to.y = 0f;
				if (to.sqrMagnitude < ToxicDistance * ToxicDistance)
					return true;
			}
			return false;
		}

		private static bool IsPoisonous(MobConfig config)
		{
			if (config == null || config.AttackModifiers == null)
				return false;
			foreach (var modifier in config.AttackModifiers)
				if (modifier is DamageModifier)
					return true;
			return false;
		}

		private static void Show(EcsWorld world, Hint hint)
		{
			var map = world.TryGetAsSingleton<InputActionsComponent>(out var input) ? input.ActionMap : null;
			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = MobileInput.Wanted && hint.Touch != null ? hint.Touch : InputHintFormatter.Format(hint.Text, map);
			log.Color = HintColor;
			log.Lifetime = Lifetime;
			hint.MarkSeen();
		}

		private sealed class Hint
		{
			public readonly string Text, Touch; // Touch null = the same text
			private readonly string _key;

			public bool Seen { get; private set; }

			public Hint(string id, string text, string touch)
			{
				_key = KeyPrefix + id;
				Text = text;
				Touch = touch;
			}

			public void Load() => Seen = PlayerPrefs.GetInt(_key, 0) != 0;

			public void MarkSeen()
			{
				Seen = true;
				PlayerPrefs.SetInt(_key, 1);
				PlayerPrefs.Save(); // Android may kill the app without a quit
			}
		}
	}
}
