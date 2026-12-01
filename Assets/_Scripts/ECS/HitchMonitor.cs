using System;
using System.Collections.Generic;
using System.Text;
using Leopotam.EcsLite;
using Unity.Profiling;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Frame hitch logger. Each frame it looks at the previous one; if it took longer than
	/// <see cref="ThresholdMs"/> (and noticeably longer than the running average) it writes one "[Hitch]" line to the
	/// log with everything known about that frame: total/main/render thread time, ECS total and the slowest systems
	/// (from <see cref="ProfiledEcsSystems"/>), GC allocations and collections, entity/mob counts, and the notes that
	/// heavy one-off operations left via <see cref="Note"/> (pool misses = runtime Instantiate, navmesh rebuilds,
	/// sector shifts). Created by EntryPoint once the level runs; off-switch and threshold on EntryPoint (Debug).
	///
	/// How to read a report:
	///  - ECS ≈ frame time → one of the listed systems is the cause.
	///  - gc collections > 0 → a GC pause (look at alloc of the previous frames / the GC list in Docs/KnownIssues.md).
	///  - main ≫ ECS and no GC → Unity work outside the systems: rendering, physics, animators, navmesh carving,
	///    shader compile (editor), Debug.Log spam in the console (editor). Capture it with the Profiler: the ECS
	///    systems show up there as "ECS.&lt;SystemName&gt;" markers.
	///  - render ≫ main → GPU/render thread bound (new shader variant, huge texture upload, shadows).
	/// </summary>
	[DefaultExecutionOrder(-10000)] // before EntryPoint.Update: evaluates the previous frame before the systems run
	public sealed class HitchMonitor : MonoBehaviour
	{
		private const int TopSystems = 5;
		private const float IgnoreAboveSeconds = 3f; // editor pause, alt-tab, breakpoints
		private const int MaxNotes = 16;

		public static bool Enabled { get; private set; }
		public static float ThresholdMs { get; private set; } = 40f;

		private static HitchMonitor _instance;
		private static readonly List<string> _notes = new();      // notes of the frame being collected
		private static readonly List<string> _lastNotes = new();  // notes of the previous frame (the one evaluated)
		private static int _droppedNotes;

		private EcsWorld _world;
		private ProfiledEcsSystems _systems;
		private bool _ecsRanLastFrame;
		private bool _ecsRanThisFrame;
		private double _lastEcsMs;
		private readonly List<(string name, double ms)> _lastSystems = new();
		private readonly List<(string name, double ms)> _sort = new();

		private ProfilerRecorder _mainThread;
		private ProfilerRecorder _renderThread;
		private ProfilerRecorder _gcAlloc;
		private int _lastGcCount;
		private float _avgMs = 16.7f;
		private int _framesSeen;
		private int _hitchCount;
		private readonly StringBuilder _sb = new(512);

		public static HitchMonitor Create(EcsWorld world, ProfiledEcsSystems systems, bool enabled, float thresholdMs)
		{
			var go = new GameObject("HitchMonitor");
			var monitor = go.AddComponent<HitchMonitor>();
			monitor._world = world;
			monitor._systems = systems;
			ThresholdMs = Mathf.Max(5f, thresholdMs);
			Enabled = enabled;
			monitor.enabled = enabled;
			return monitor;
		}

		/// <summary>
		/// Marks a heavy one-off event in the current frame ("pool miss: Fatman", "navmesh sync rebuild"); shown in the
		/// report if this frame turns out to be a hitch. No-op while the monitor is off — but build the string only
		/// when <see cref="Enabled"/>, if it's not a constant.
		/// </summary>
		public static void Note(string text)
		{
			if (!Enabled)
				return;
			if (_notes.Count < MaxNotes)
				_notes.Add(text);
			else
				_droppedNotes++;
		}

		/// <summary>Runtime Instantiate (pool miss) — the usual cause of a hitch on the first effect/mob of a kind.</summary>
		public static void NoteInstantiate(string kind, UnityEngine.Object prefab)
		{
			if (Enabled)
				Note($"new {kind} '{(prefab != null ? prefab.name : "null")}'");
		}

		internal static void ReportEcsFrame(ProfiledEcsSystems systems)
		{
			if (_instance == null || _instance._systems != systems)
				return;
			var m = _instance;
			m._ecsRanThisFrame = true;
			m._lastSystems.Clear();
			double total = 0;
			for (int i = 0; i < systems.RunSystemCount; i++)
			{
				double ms = systems.GetLastMs(i);
				total += ms;
				m._lastSystems.Add((systems.GetName(i), ms));
			}
			m._lastEcsMs = total;
		}

		private void OnEnable()
		{
			_instance = this;
			_mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
			_renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
			_gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
			_lastGcCount = GC.CollectionCount(0);
			_framesSeen = 0;
		}

		private void OnDisable()
		{
			_mainThread.Dispose();
			_renderThread.Dispose();
			_gcAlloc.Dispose();
			if (_instance == this)
				_instance = null;
		}

		private void OnDestroy()
		{
			if (_instance == this)
			{
				_instance = null;
				Enabled = false;
			}
			_notes.Clear();
		}

		private void Update()
		{
			// The notes/ECS data collected since the last Update belong to the frame that just ended.
			_lastNotes.Clear();
			_lastNotes.AddRange(_notes);
			_notes.Clear();
			int dropped = _droppedNotes;
			_droppedNotes = 0;
			_ecsRanLastFrame = _ecsRanThisFrame;
			_ecsRanThisFrame = false;

			int gcCount = GC.CollectionCount(0);
			int gcDelta = gcCount - _lastGcCount;
			_lastGcCount = gcCount;

			float dt = Time.unscaledDeltaTime;
			float ms = dt * 1000f;
			// Skip the first frames (the curtain lift) and wall-clock gaps that aren't real frames.
			if (++_framesSeen <= 3 || dt > IgnoreAboveSeconds)
				return;

			bool hitch = ms >= ThresholdMs && ms >= _avgMs * 1.8f;
			if (hitch)
				Log(ms, gcDelta, dropped);
			else
				_avgMs = Mathf.Lerp(_avgMs, ms, 0.05f); // hitches don't pollute the baseline
		}

		private void Log(float ms, int gcDelta, int droppedNotes)
		{
			_hitchCount++;
			var sb = _sb;
			sb.Clear();
			sb.Append("[Hitch] #").Append(_hitchCount)
				.Append(" frame ").Append(Time.frameCount - 1)
				.Append(" t=").Append(Time.timeSinceLevelLoad.ToString("0.0")).Append("s: ")
				.Append(ms.ToString("0.0")).Append(" ms (avg ").Append(_avgMs.ToString("0.0")).Append(')');

			if (_mainThread.Valid)
				sb.Append(" | main ").Append((_mainThread.LastValue * 1e-6).ToString("0.0"));
			if (_renderThread.Valid)
				sb.Append(" render ").Append((_renderThread.LastValue * 1e-6).ToString("0.0"));
			sb.Append(" | ECS ").Append(_ecsRanLastFrame ? _lastEcsMs.ToString("0.0") : "—");
			sb.Append(" | gc alloc ");
			if (_gcAlloc.Valid)
				sb.Append((_gcAlloc.LastValue / 1024f).ToString("0")).Append(" KB");
			else
				sb.Append('?');
			sb.Append(", collections ").Append(gcDelta);

			if (_world != null && _world.IsAlive())
			{
				sb.Append(" | entities ").Append(_world.GetEntitiesCount())
					.Append(", mobs ").Append(_world.Filter<MobComponent>().End().GetEntitiesCount());
			}

			if (_ecsRanLastFrame && _lastSystems.Count > 0)
			{
				_sort.Clear();
				_sort.AddRange(_lastSystems);
				_sort.Sort((a, b) => b.ms.CompareTo(a.ms));
				sb.Append("\n  systems:");
				for (int i = 0; i < Mathf.Min(TopSystems, _sort.Count); i++)
					sb.Append(' ').Append(_sort[i].name).Append(' ').Append(_sort[i].ms.ToString("0.00")).Append(';');
			}

			if (_lastNotes.Count > 0)
			{
				sb.Append("\n  notes:");
				foreach (var note in _lastNotes)
					sb.Append(" ").Append(note).Append(';');
				if (droppedNotes > 0)
					sb.Append(" +").Append(droppedNotes).Append(" more");
			}

			Debug.LogWarning(sb.ToString());
		}
	}
}
