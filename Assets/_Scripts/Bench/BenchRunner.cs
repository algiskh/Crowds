using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ECS;
using Leopotam.EcsLite;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Crowds.Bench
{
	/// <summary>
	/// Runs a <see cref="BenchConfig"/> in the loaded scene (Docs/BenchmarkFeature.md): optional god mode and no level
	/// spawns for a repeatable scene, then each stage = apply render keys (<see cref="DevPerfOverrides"/>) / crowd /
	/// teleport → settle → measure (frame time percentiles, main/render thread, draws, engine markers) → screenshot.
	/// Results: "[Bench]" log lines + <c>persistentDataPath/bench/result.txt</c>, <c>summary.csv</c>, <c>*.jpg</c>, and
	/// <c>done.txt</c> last (the host script polls it). Created by EntryPoint (gameplay) or MainMenuController
	/// (level=menu) when <see cref="BenchConfig.Pending"/> is set.
	/// </summary>
	public sealed class BenchRunner : MonoBehaviour
	{
		private const int MaxSpawnPerFrame = 8;

		private BenchConfig _config;
		private EcsWorld _world;
		private Transform _player;
		private Vector3? _home; // the player's start point; each stage begins there
		private Vector3? _pinAt; // pin=1: where the current stage holds the player
		private bool _overrides;
		private bool _godOver; // intro=ending: the player has to die

		private bool _measuring;
		private readonly List<float> _frames = new(2048);
		private double _main, _render, _draws, _batches, _setPass, _tris, _gc, _gpu;
		private int _mainN, _renderN, _statsN, _gpuN;
		private ProfilerRecorder _mainRec, _renderRec, _drawRec, _batchRec, _setPassRec, _trisRec, _gcRec;
		private HitchMonitor.EngineMarkers _engine;
		private readonly FrameTiming[] _timings = new FrameTiming[1];

		private int _crowdTarget = -1;
		private string _crowdMob;
		private int _spawnIndex;

		private readonly StringBuilder _result = new(4096);
		private readonly StringBuilder _csv = new(1024);

		public static bool Active { get; private set; }

		/// <summary>Starts the pending run, if any. <paramref name="world"/>/<paramref name="player"/> null in the menu.</summary>
		public static void StartIfPending(EcsWorld world, Transform player)
		{
			if (Active || BenchConfig.Pending == null || BenchConfig.Pending.Ran)
				return;
			BenchConfig.Pending.Ran = true;
			var go = new GameObject("BenchRunner");
			var runner = go.AddComponent<BenchRunner>();
			runner._config = BenchConfig.Pending;
			runner._world = world;
			runner._player = player;
			Active = true;
		}

		private void Start()
		{
			_mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
			_renderRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
			_drawRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
			_batchRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
			_setPassRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 1);
			_trisRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
			_gcRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
			_engine = new HitchMonitor.EngineMarkers();

			_overrides = DevPerfOverrides.Ensure(gameObject);
			DevPerfOverrides.BenchControlled = true;
			if (_world != null && !_config.NaturalSpawns)
				DisableLevelSpawns();
			if (_player != null)
				_home = _player.position;
			StartCoroutine(Run());
		}

		private void OnDestroy()
		{
			_mainRec.Dispose();
			_renderRec.Dispose();
			_drawRec.Dispose();
			_batchRec.Dispose();
			_setPassRec.Dispose();
			_trisRec.Dispose();
			_gcRec.Dispose();
			_engine?.Dispose();
			DevPerfOverrides.BenchControlled = false;
			Active = false;
		}

		private void Update()
		{
			if (_world != null && _world.IsAlive())
			{
				if (_config.God && !_godOver)
					KeepPlayerAlive();
				if (_crowdTarget >= 0)
					FillCrowd();
				if (_config.Pin && _pinAt.HasValue && _player != null
				    && (_player.position - _pinAt.Value).sqrMagnitude > 0.0025f)
					Teleport(_pinAt.Value);
			}

			if (!_measuring)
				return;
			_frames.Add(Time.unscaledDeltaTime * 1000f);
			if (_mainRec.Valid && _mainRec.LastValue > 0) { _main += _mainRec.LastValue * 1e-6; _mainN++; }
			if (_renderRec.Valid && _renderRec.LastValue > 0) { _render += _renderRec.LastValue * 1e-6; _renderN++; }
			if (_drawRec.Valid)
			{
				_draws += _drawRec.LastValue;
				_batches += _batchRec.Valid ? _batchRec.LastValue : 0;
				_setPass += _setPassRec.Valid ? _setPassRec.LastValue : 0;
				_tris += _trisRec.Valid ? _trisRec.LastValue : 0;
				_statsN++;
			}
			if (_gcRec.Valid)
				_gc += _gcRec.LastValue;
			FrameTimingManager.CaptureFrameTimings();
			if (FrameTimingManager.GetLatestTimings(1, _timings) > 0 && _timings[0].gpuFrameTime > 0)
			{
				_gpu += _timings[0].gpuFrameTime;
				_gpuN++;
			}
			_engine.Accumulate();
		}

		private IEnumerator Run()
		{
			Directory.CreateDirectory(BenchConfig.OutputDir);
			foreach (var file in Directory.GetFiles(BenchConfig.OutputDir))
				File.Delete(file);

			string header = Header();
			Debug.Log("[Bench] START " + header);
			_result.Append("# ").Append(header).Append('\n');
			string volumes = DevPerfOverrides.DescribeVolumes();
			Debug.Log("[Bench] volumes: " + volumes);
			_result.Append("# volumes (fx.<Name> keys): ").Append(volumes).Append('\n');
			_result.Append("# config:\n");
			foreach (var line in _config.Source.Split('\n'))
				if (line.Trim().Length > 0)
					_result.Append("#   ").Append(line.Trim()).Append('\n');
			if (!_overrides)
				_result.Append("# WARNING: render keys ignored (no URP asset / editor)\n");
			_csv.Append("pass,stage,fps,avg_ms,p50,p95,p99,max,jank50,main,render,gpu,draws,batches,setpass,tris_k,gc_kb,mobs,render_cfg\n");

			if (_world != null && !_config.NaturalSpawns)
				KillLevelMobs(); // spawned while the level loaded (e.g. NightScroll hatch toxics): they'd push the player
			yield return new WaitForSecondsRealtime(_config.Warmup);

			for (int pass = 0; pass < _config.Repeat; pass++)
			{
				foreach (var stage in _config.Stages)
				{
					ApplyStage(stage);
					yield return new WaitForSecondsRealtime(stage.Settle >= 0f ? stage.Settle : _config.Settle);
					// The crowd may still be spawning: wait (bounded) until it's complete.
					float wait = 0f;
					while (_crowdTarget >= 0 && MobCount() < _crowdTarget && wait < 10f)
					{
						wait += Time.unscaledDeltaTime;
						yield return null;
					}
					// Keys that act on scene objects (particles=, lights=, lightrange=) must also reach the new mobs.
					if (stage.Crowd > 0 && _overrides)
						DevPerfOverrides.ApplyLines(StageLines(stage));

					BeginMeasure();
					float start = Time.realtimeSinceStartup;
					float measure = stage.Measure > 0f ? stage.Measure : _config.Measure;
					if (stage.Hurt >= 0f)
						HurtMobs(stage.Hurt);
					float nextKill = stage.Kill >= 0f ? stage.Kill : float.MaxValue;
					float nextPicture = _config.Film > 0f ? 0f : float.MaxValue;
					while (Time.realtimeSinceStartup - start < measure)
					{
						float at = Time.realtimeSinceStartup - start;
						if (at >= nextPicture)
						{
							nextPicture += 1f / _config.Film;
							yield return Screenshot($"film_{stage.Name}_{at:000.00}");
						}
						if (Time.realtimeSinceStartup - start >= nextKill)
						{
							nextKill += 0.5f;
							KillLevelMobs();
						}
						yield return null;
					}
					_measuring = false;
					Report(pass, stage);

					if (_config.Shots && pass == 0)
						yield return Screenshot(stage.Name);
				}
			}

			DevPerfOverrides.RestoreBuild();
			File.WriteAllText(Path.Combine(BenchConfig.OutputDir, "result.txt"), _result.ToString());
			File.WriteAllText(Path.Combine(BenchConfig.OutputDir, "summary.csv"), _csv.ToString());
			File.WriteAllText(Path.Combine(BenchConfig.OutputDir, "done.txt"), "ok\n");
			Debug.Log("[Bench] DONE " + BenchConfig.OutputDir);

			if (_config.Quit)
			{
				yield return new WaitForSecondsRealtime(0.5f);
				Application.Quit();
#if UNITY_EDITOR
				UnityEditor.EditorApplication.ExitPlaymode();
#endif
			}
		}

		private void ApplyStage(BenchStage stage)
		{
			var lines = StageLines(stage);
			if (_overrides)
				DevPerfOverrides.ApplyLines(lines);
			else if (lines.Length > 0)
				Debug.LogWarning($"[Bench] stage '{stage.Name}': render keys ignored here");

			if (_world == null)
				return;
			// Every stage from the same spot (at=x:z or the start point): mobs push the player, and the camera follows.
			if (stage.At.HasValue && _player != null)
				Teleport(new Vector3(stage.At.Value.x, _player.position.y, stage.At.Value.y));
			else if (_home.HasValue && _player != null)
				Teleport(_home.Value);
			if (_player != null)
				_pinAt = _player.position;
			if (stage.Crowd >= 0)
			{
				if (_crowdTarget > stage.Crowd)
					Debug.LogWarning($"[Bench] stage '{stage.Name}': crowd {stage.Crowd} < alive mobs — mobs are never removed");
				_crowdTarget = Mathf.Max(_crowdTarget, stage.Crowd);
			}
			if (!string.IsNullOrEmpty(stage.Intro))
				SetIntro(stage);
			if (!string.IsNullOrEmpty(stage.Wave))
				JumpToWave(stage.Wave);
			_crowdMob = !string.IsNullOrEmpty(stage.Mob) ? stage.Mob : _config.Mob;
		}

		private void BeginMeasure()
		{
			_frames.Clear();
			_main = _render = _draws = _batches = _setPass = _tris = _gc = _gpu = 0;
			_mainN = _renderN = _statsN = _gpuN = 0;
			_engine.Reset();
			_engine.Accumulate(); // looks the markers up now, not in the first measured frame
			_engine.ClearSums();
			_measuring = true;
		}

		private void Report(int pass, BenchStage stage)
		{
			int n = _frames.Count;
			if (n == 0)
				return;
			var sorted = new List<float>(_frames);
			sorted.Sort();
			double sum = 0;
			int jank = 0;
			foreach (var ms in _frames)
			{
				sum += ms;
				if (ms > 50f)
					jank++;
			}
			double avg = sum / n;
			float P(float q) => sorted[Mathf.Clamp(Mathf.CeilToInt(q * n) - 1, 0, n - 1)];
			string render = DevPerfOverrides.Describe();
			int mobs = MobCount();

			var sb = new StringBuilder(512);
			sb.Append("[Bench] ").Append(stage.Name);
			if (_config.Repeat > 1)
				sb.Append(" (pass ").Append(pass + 1).Append(')');
			sb.Append(": ").Append(N(1000.0 / avg, "0.0")).Append(" fps, frame avg ").Append(N(avg))
				.Append(" p50 ").Append(N(P(0.5f))).Append(" p95 ").Append(N(P(0.95f))).Append(" p99 ").Append(N(P(0.99f)))
				.Append(" max ").Append(N(sorted[n - 1], "0")).Append(" ms, >50ms ").Append(jank).Append('/').Append(n)
				.Append(" | main ").Append(Avg(_main, _mainN)).Append(" render ").Append(Avg(_render, _renderN))
				.Append(" gpu ").Append(Avg(_gpu, _gpuN))
				.Append(" | draws ").Append(Avg(_draws, _statsN, "0")).Append(" batches ").Append(Avg(_batches, _statsN, "0"))
				.Append(" setpass ").Append(Avg(_setPass, _statsN, "0"))
				.Append(" tris ").Append(_statsN > 0 ? N(_tris / _statsN / 1000.0, "0") + "k" : "?")
				.Append(" | gc ").Append(N(_gc / n / 1024.0, "0.0")).Append(" KB/frame | mobs ").Append(mobs);
			if (render.Length > 0)
				sb.Append("\n  render: ").Append(render);
			_engine.Append(sb);
			string line = sb.ToString();
			Debug.Log(line);
			_result.Append(line.Substring("[Bench] ".Length)).Append('\n');

			_csv.Append(pass + 1).Append(',').Append(stage.Name).Append(',').Append(N(1000.0 / avg, "0.0")).Append(',')
				.Append(N(avg)).Append(',').Append(N(P(0.5f))).Append(',').Append(N(P(0.95f))).Append(',')
				.Append(N(P(0.99f))).Append(',').Append(N(sorted[n - 1], "0")).Append(',').Append(jank).Append(',')
				.Append(Avg(_main, _mainN)).Append(',').Append(Avg(_render, _renderN)).Append(',').Append(Avg(_gpu, _gpuN)).Append(',')
				.Append(Avg(_draws, _statsN, "0")).Append(',').Append(Avg(_batches, _statsN, "0")).Append(',')
				.Append(Avg(_setPass, _statsN, "0")).Append(',')
				.Append(_statsN > 0 ? N(_tris / _statsN / 1000.0, "0") : "?").Append(',')
				.Append(N(_gc / n / 1024.0, "0.0")).Append(',').Append(mobs).Append(",\"").Append(render).Append("\"\n");
		}

		private IEnumerator Screenshot(string stageName)
		{
			yield return new WaitForEndOfFrame();
			var tex = ScreenCapture.CaptureScreenshotAsTexture();
			if (tex == null)
				yield break;
			var bytes = tex.EncodeToJPG(85);
			Destroy(tex);
			string safe = stageName;
			foreach (char c in Path.GetInvalidFileNameChars())
				safe = safe.Replace(c, '_');
			File.WriteAllBytes(Path.Combine(BenchConfig.OutputDir, safe + ".jpg"), bytes);
		}

		#region World

		private string[] StageLines(BenchStage stage)
		{
			var lines = new List<string>(_config.BaseLines);
			lines.AddRange(stage.PerfLines);
			return lines.ToArray();
		}

		private void HurtMobs(float share)
		{
			if (_world == null)
				return;
			foreach (var e in _world.Filter<MobComponent>().Inc<HealthComponent>().End())
			{
				ref var health = ref _world.GetPool<HealthComponent>().Get(e);
				health.CurrentHealth = Mathf.Min(health.CurrentHealth, health.MaxHealth * share);
			}
		}

		private void KillLevelMobs()
		{
			var mobs = new List<int>();
			foreach (var e in _world.Filter<MobComponent>().Inc<HealthComponent>().End())
				mobs.Add(e);
			var damage = _world.GetPool<RequestDamageComponent>();
			foreach (var e in mobs)
			{
				ref var request = ref damage.Add(_world.NewEntity());
				request.Damage = 1e7f;
				request.Target = _world.PackEntity(e);
			}
			if (mobs.Count > 0)
				Debug.Log($"[Bench] killed {mobs.Count} mob(s)");
		}

		private void DisableLevelSpawns()
		{
			var doomed = new List<int>();
			foreach (var e in _world.Filter<SpawnPointComponent>().End())
				doomed.Add(e);
			foreach (var e in _world.Filter<GroupSpawnPointComponent>().End())
				doomed.Add(e);
			foreach (var e in doomed)
				_world.DelEntity(e);
			Debug.Log($"[Bench] level spawns off ({doomed.Count} spawn point entities)");
		}

		private void KeepPlayerAlive()
		{
			var health = _world.GetPool<HealthComponent>();
			foreach (var e in _world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
			{
				ref var h = ref health.Get(e);
				h.MaxHealth = 1_000_000f;
				h.CurrentHealth = 1_000_000f;
			}
			foreach (var e in _world.Filter<AllyComponent>().Inc<HealthComponent>().End())
			{
				ref var h = ref health.Get(e);
				h.CurrentHealth = h.MaxHealth;
			}
		}

		private void SetIntro(BenchStage stage)
		{
			var level = FindFirstObjectByType<IntroLevel>();
			if (level == null || !_world.TryGetAsSingleton<IntroComponent>(out _))
			{
				Debug.LogWarning($"[Bench] stage '{stage.Name}': intro={stage.Intro} on a level without the intro");
				return;
			}
			if (stage.Intro == "ending")
			{
				_godOver = true;
				ref var damage = ref _world.GetPool<RequestDamageComponent>().Add(_world.NewEntity());
				damage.Damage = 1e9f;
				foreach (var e in _world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
					damage.Target = _world.PackEntity(e);
				return;
			}
			ref var intro = ref _world.GetAsSingleton<IntroComponent>();
			intro.JumpToFight = true;
			intro.JumpTimer = stage.Intro == "storm" ? level.StormTime : 0f;
		}

		// The stage before the wanted one, finished: DifficultySystem moves on to the wanted one by itself next frame.
		private void JumpToWave(string wave)
		{
			var config = _world.GetAsSingleton<CurrentLevelConfigComponent>().Value;
			for (var stage = config.GetFirstStage(true); stage != null && stage.DifficultyLevel != DifficultyLevel.finish;)
			{
				var next = config.GetNextStage(stage.DifficultyLevel);
				if (next != null && next.DifficultyLevel.ToString() == wave)
				{
					ref var difficulty = ref _world.GetAsSingleton<DifficultyComponent>();
					var conditions = _world.GetPool<SmartConditionComponent>();
					foreach (var e in _world.Filter<SmartConditionComponent>().End())
						if (System.Array.IndexOf(difficulty.Conditions, conditions.Get(e).Value) >= 0)
							conditions.Del(e);
					foreach (var condition in difficulty.Conditions)
						condition?.Dispose();
					difficulty.Stage = stage;
					difficulty.Conditions = System.Array.Empty<ISmartCondition>();
					difficulty.DifficultyTimer = -1f;
					return;
				}
				stage = next;
			}
			Debug.LogWarning($"[Bench] wave={wave}: no such stage after the first one");
		}

		private int MobCount() =>
			_world != null && _world.IsAlive() ? _world.Filter<MobComponent>().Inc<HealthComponent>().End().GetEntitiesCount() : 0;

		private void FillCrowd()
		{
			if (_player == null)
				return;
			int missing = _crowdTarget - MobCount();
			if (missing <= 0)
				return;
			var holder = _world.GetAsSingleton<MainHolderComponent>().Value.MobConfigHolder;
			var ids = (string.IsNullOrEmpty(_crowdMob) ? DefaultMobId() : _crowdMob)?.Split('+');
			if (holder == null || ids == null || ids.Length == 0)
			{
				Debug.LogWarning("[Bench] no mob id for the crowd");
				_crowdTarget = -1;
				return;
			}

			for (int i = 0; i < Mathf.Min(missing, MaxSpawnPerFrame); i++)
			{
				string id = ids[_spawnIndex % ids.Length].Trim();
				var config = holder.GetConfigById(id);
				if (config == null)
				{
					Debug.LogWarning($"[Bench] unknown mob id '{id}'");
					_crowdTarget = -1;
					return;
				}
				// Golden-angle ring, three rows deep: an even, repeatable spread around the player.
				float angle = _spawnIndex * 2.39996f;
				float r = _config.Radius + (_spawnIndex % 3) * 1.5f;
				Vector3 pos = _player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
				_spawnIndex++;
				if (!NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas))
					continue;
				MobSpawnSystem.CreateMob(_world, config, hit.position);
			}
		}

		private static string DefaultMobId()
		{
			foreach (var point in FindObjectsByType<SpawnPoint>(FindObjectsSortMode.None))
				if (point.SpawnConfigs != null)
					foreach (var c in point.SpawnConfigs)
						if (c != null && !string.IsNullOrEmpty(c.MobId))
							return c.MobId;
			return null;
		}

		private void Teleport(Vector3 position)
		{
			var agent = _player.GetComponent<NavMeshAgent>();
			if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
				agent.Warp(position);
			else
				_player.position = position;
		}

		#endregion

		private string Header()
		{
			var sb = new StringBuilder(256);
			sb.Append(SystemInfo.deviceModel).Append(", ").Append(SystemInfo.graphicsDeviceName)
				.Append(", ").Append(SystemInfo.graphicsDeviceType).Append(' ').Append(SystemInfo.graphicsDeviceVersion)
				.Append(", screen ").Append(Screen.width).Append('x').Append(Screen.height)
				.Append(", quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()])
				.Append(", ").Append(Debug.isDebugBuild ? "dev" : "release").Append(" build v").Append(Application.version)
				.Append(", level ").Append(_config.Level);
			if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
				sb.Append(", urp ").Append(urp.name);
			return sb.ToString();
		}

		private static string N(double v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);
		private static string Avg(double sum, int n, string format = "0.0") => n > 0 ? N(sum / n, format) : "?";
	}
}
