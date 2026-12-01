using System.Collections.Generic;
using System.Diagnostics;
using Leopotam.EcsLite;
using Unity.Profiling;

namespace ECS
{
	/// <summary>
	/// <see cref="EcsSystems"/> that times every run system: a <see cref="ProfilerMarker"/> per system (so the Unity
	/// Profiler shows "ECS.MoveSystem" etc. instead of one opaque EntryPoint.Update) and a Stopwatch reading that
	/// <see cref="HitchMonitor"/> reports when a frame is slow. With the monitor off it is a plain EcsSystems.
	/// The same system type registered twice (CameraShakeSystem) is reported per slot, with its index.
	/// </summary>
	public sealed class ProfiledEcsSystems : EcsSystems
	{
		private IEcsRunSystem[] _run;
		private ProfilerMarker[] _markers;
		private string[] _names;
		private long[] _ticks; // last frame, Stopwatch ticks per run system

		public ProfiledEcsSystems(EcsWorld world) : base(world) { }

		public int RunSystemCount => _run?.Length ?? 0;
		public string GetName(int index) => _names[index];
		public double GetLastMs(int index) => _ticks[index] * 1000.0 / Stopwatch.Frequency;

		public override void Run()
		{
			if (!HitchMonitor.Enabled)
			{
				base.Run();
				return;
			}

			if (_run == null)
				Cache();

			for (int i = 0; i < _run.Length; i++)
			{
				long start = Stopwatch.GetTimestamp();
				using (_markers[i].Auto())
					_run[i].Run(this);
				_ticks[i] = Stopwatch.GetTimestamp() - start;
#if DEBUG && !LEOECSLITE_NO_SANITIZE_CHECKS
				// Same leak check base.Run() does.
				var worldName = CheckForLeakedEntities(this);
				if (worldName != null)
					throw new System.Exception($"Empty entity detected in world \"{worldName}\" after {_names[i]}.Run().");
#endif
			}

			HitchMonitor.ReportEcsFrame(this);
		}

		// Systems are only added before Init, so the run list is fixed by the first Run.
		private void Cache()
		{
			var list = new List<IEcsRunSystem>();
			foreach (var system in GetAllSystems())
				if (system is IEcsRunSystem run)
					list.Add(run);

			_run = list.ToArray();
			_markers = new ProfilerMarker[_run.Length];
			_names = new string[_run.Length];
			_ticks = new long[_run.Length];
			var seen = new Dictionary<string, int>();
			for (int i = 0; i < _run.Length; i++)
			{
				string name = _run[i].GetType().Name;
				seen.TryGetValue(name, out int count);
				seen[name] = count + 1;
				_names[i] = count == 0 ? name : $"{name}#{count + 1}";
				_markers[i] = new ProfilerMarker($"ECS.{_names[i]}");
			}
		}
	}
}
