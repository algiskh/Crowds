using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Pixel minimap (Docs/MinimapFeature.md): finds the level's baked <see cref="LevelMinimap"/> once and drives the
	/// runtime <see cref="MinimapView"/> — player texel + 8-way facing, map turned in 90° steps to the camera's forward,
	/// keys (MissionComponent.Keys while available) and closed gates (MissionComponent.Gates); every
	/// <see cref="DotsInterval"/> s the live mobs (red) and the loot on the floor (yellow) are redrawn as one-texel
	/// dots around the player. Levels without a baked map (Infinite Scroll) cost one failed lookup. Hidden during the
	/// fail sequence.
	/// Registered after UILogSystem (final player/camera positions of the frame).
	/// </summary>
	public sealed class MinimapSystem : IEcsRunSystem, IEcsDestroySystem
	{
		private const float DotsInterval = 1f / 15f;
		private static readonly Color32 MobColor = new(0xFF, 0x3B, 0x3B, 0xFF);
		private static readonly Color32 LootColor = new(0xFF, 0xD1, 0x66, 0xFF); // NeonPalette.Ammo

		private static readonly Vector2Int[] Directions =
		{
			new(0, 1), new(1, 1), new(1, 0), new(1, -1), new(0, -1), new(-1, -1), new(-1, 0), new(-1, 1),
		};

		private bool _searched;
		private LevelMinimap _map;
		private MinimapView _view;
		private Camera _camera;
		private float _dotsTimer;
		private EcsFilter _mobs, _loot;
		private EcsPool<MobComponent> _mobPool;
		private EcsPool<HealthComponent> _healthPool;
		private EcsPool<LootComponent> _lootPool;
		private EcsPool<DisposableComponent> _disposablePool;
		// Gate footprints in texels, computed once (gates don't move).
		private readonly Dictionary<LevelGate, (Vector2Int Min, Vector2Int Max)> _gateRects = new();

		public void Run(IEcsSystems systems)
		{
			if (!_searched && systems.GetWorld().TryGetAsSingleton<IntroComponent>(out _))
				_searched = true; // the intro plays without a map
			if (!_searched)
			{
				_searched = true;
				_map = Object.FindFirstObjectByType<LevelMinimap>();
				if (_map != null && _map.Map != null)
				{
					_view = new MinimapView();
					_view.Create(_map.Map);
				}
			}
			if (_view == null)
				return;

			var world = systems.GetWorld();
			if (world.IsStoryScene() || world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
			{
				_view.SetVisible(false);
				return;
			}
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			_view.SetVisible(true);
			_view.Tick(Time.unscaledDeltaTime);

			if (_camera == null)
				_camera = Camera.main;
			int rotation = 0;
			if (_camera != null)
				rotation = ((Mathf.RoundToInt(_map.WorldYaw(_camera.transform.forward) / 90f) % 4) + 4) % 4;

			var playerTransform = player.Value.transform;
			var texel = Floor(_map.WorldToTexel(playerTransform.position));
			int dir = ((Mathf.RoundToInt(_map.WorldYaw(playerTransform.forward) / 45f) % 8) + 8) % 8;
			_view.SetPlayer(texel, Directions[dir], rotation);

			_dotsTimer -= Time.unscaledDeltaTime;
			if (_dotsTimer <= 0f)
			{
				_dotsTimer = DotsInterval;
				DrawDots(world, texel);
			}

			if (!world.TryGetAsSingleton<MissionComponent>(out var mission))
				return;
			if (mission.Keys != null)
				for (int i = 0; i < mission.Keys.Count; i++)
				{
					var key = mission.Keys[i];
					bool visible = key != null && key.IsAvailable;
					_view.SetKey(i, visible, visible ? Floor(_map.WorldToTexel(key.transform.position)) : default);
				}
			if (world.TryGetAsSingleton<CarryComponent>(out var load))
				_view.SetKey(mission.Keys != null ? mission.Keys.Count : 0, load.Waiting, load.Waiting ? Floor(_map.WorldToTexel(load.Position)) : default);
			if (mission.Gates != null)
				for (int i = 0; i < mission.Gates.Count; i++)
				{
					var gate = mission.Gates[i];
					if (gate == null)
						continue;
					var rect = GateRect(gate);
					bool closed = !gate.IsOpen;
					bool needsKey = closed && !gate.IsSealed && gate.Mode == LevelGate.OpenMode.WithKey;
					_view.SetGate(i, closed, needsKey, rect.Min, rect.Max);
				}
		}

		public void Destroy(IEcsSystems systems) => _view?.Destroy();

		private void DrawDots(EcsWorld world, Vector2Int center)
		{
			if (_mobs == null)
			{
				_mobs = world.Filter<MobComponent>().Inc<HealthComponent>().End();
				_loot = world.Filter<LootComponent>().Inc<DisposableComponent>().End();
				_mobPool = world.GetPool<MobComponent>();
				_healthPool = world.GetPool<HealthComponent>();
				_lootPool = world.GetPool<LootComponent>();
				_disposablePool = world.GetPool<DisposableComponent>();
			}

			_view.BeginDots(center);
			foreach (int entity in _mobs)
			{
				var mob = _mobPool.Get(entity).Value;
				if (mob == null || !mob.gameObject.activeInHierarchy || _healthPool.Get(entity).CurrentHealth <= 0f)
					continue;
				_view.Dot(Floor(_map.WorldToTexel(mob.transform.position)), MobColor);
			}
			// Loot last: a pickup inside a crowd stays visible.
			foreach (int entity in _loot)
			{
				if (_disposablePool.Get(entity).IsDisposed)
					continue;
				var loot = _lootPool.Get(entity).Loot;
				if (loot == null || !loot.gameObject.activeInHierarchy)
					continue;
				_view.Dot(Floor(_map.WorldToTexel(loot.transform.position)), LootColor);
			}
			_view.EndDots();
		}

		private (Vector2Int Min, Vector2Int Max) GateRect(LevelGate gate)
		{
			if (_gateRects.TryGetValue(gate, out var rect))
				return rect;

			// Footprint: the carving obstacle's box (what actually blocks the passage), else a 3-texel stub.
			var obstacle = gate.GetComponentInChildren<NavMeshObstacle>(true);
			var min = new Vector2(float.MaxValue, float.MaxValue);
			var max = new Vector2(float.MinValue, float.MinValue);
			if (obstacle != null && obstacle.shape == NavMeshObstacleShape.Box)
			{
				var half = obstacle.size * 0.5f;
				for (int i = 0; i < 4; i++)
				{
					var local = obstacle.center + new Vector3(i % 2 == 0 ? -half.x : half.x, 0f, i < 2 ? -half.z : half.z);
					var t = _map.WorldToTexel(obstacle.transform.TransformPoint(local));
					min = Vector2.Min(min, t);
					max = Vector2.Max(max, t);
				}
			}
			else
			{
				var t = _map.WorldToTexel(gate.transform.position);
				min = t - Vector2.one;
				max = t + Vector2.one;
			}
			// Texels the box mostly covers; at least one texel thick.
			var a = new Vector2Int(Mathf.RoundToInt(min.x), Mathf.RoundToInt(min.y));
			var b = new Vector2Int(Mathf.Max(a.x, Mathf.RoundToInt(max.x) - 1), Mathf.Max(a.y, Mathf.RoundToInt(max.y) - 1));
			rect = (a, b);
			_gateRects[gate] = rect;
			return rect;
		}

		private static Vector2Int Floor(Vector2 v) => new(Mathf.FloorToInt(v.x), Mathf.FloorToInt(v.y));
	}
}
