using System;
using System.Collections.Generic;
using System.Text;
using Leopotam.EcsLite;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe; // ProfilerRecorderHandle (marker lookup by name)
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
	///
	/// Besides the spikes it writes a "[Perf]" summary every <see cref="SummaryIntervalSeconds"/>: average/worst frame,
	/// main/render thread and GPU time (FrameTimingManager, needs Player Settings ▸ Frame Timing Stats), ECS total and
	/// the most expensive systems on average, draw calls/batches/triangles, entity and mob counts. That answers "CPU or
	/// GPU bound" on a slow device where every frame is slow and no frame counts as a hitch.
	/// </summary>
	[DefaultExecutionOrder(-10000)] // before EntryPoint.Update: evaluates the previous frame before the systems run
	public sealed class HitchMonitor : MonoBehaviour
	{
		private const int TopSystems = 5;
		private const float IgnoreAboveSeconds = 3f; // editor pause, alt-tab, breakpoints
		private const int MaxNotes = 16;
		private const float SummaryIntervalSeconds = 5f;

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
		private ProfilerRecorder _drawCalls;
		private ProfilerRecorder _batches;
		private ProfilerRecorder _setPass;
		private ProfilerRecorder _triangles;
		private readonly FrameTiming[] _timings = new FrameTiming[1];
		private readonly EngineMarkers _engine = new();

		// [Perf] summary accumulators (since the last summary).
		private float _sumStart;
		private int _sumFrames;
		private double _sumMs, _sumMaxMs, _sumMain, _sumRender, _sumGpu, _sumEcs;
		private int _sumMainN, _sumRenderN, _sumGpuN, _sumEcsN;
		private double _sumDraw, _sumBatches, _sumSetPass, _sumTris;
		private int _sumRenderStatsN;
		private double[] _sumSystems;
		private int _summaryCount;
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
			if (enabled)
				DevPerfOverrides.Attach(go); // device dev builds: live quality switches from perf.txt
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

			if (m._sumSystems == null || m._sumSystems.Length != systems.RunSystemCount)
				m._sumSystems = new double[systems.RunSystemCount];
			for (int i = 0; i < m._sumSystems.Length; i++)
				m._sumSystems[i] += m._lastSystems[i].ms;
			m._sumEcs += total;
			m._sumEcsN++;
		}

		private void OnEnable()
		{
			_instance = this;
			_mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
			_renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
			_gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
			_drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
			_batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
			_setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 1);
			_triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
			ResetSummary();
			_lastGcCount = GC.CollectionCount(0);
			_framesSeen = 0;
		}

		private void OnDisable()
		{
			_mainThread.Dispose();
			_renderThread.Dispose();
			_gcAlloc.Dispose();
			_drawCalls.Dispose();
			_batches.Dispose();
			_setPass.Dispose();
			_triangles.Dispose();
			_engine.Dispose();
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
			{
				ResetSummary();
				return;
			}

			Accumulate(ms);

			bool hitch = ms >= ThresholdMs && ms >= _avgMs * 1.8f;
			if (hitch)
				Log(ms, gcDelta, dropped);
			else
				_avgMs = Mathf.Lerp(_avgMs, ms, 0.05f); // hitches don't pollute the baseline
		}

		private void ResetSummary()
		{
			_sumStart = Time.unscaledTime;
			_sumFrames = 0;
			_sumMs = _sumMaxMs = _sumMain = _sumRender = _sumGpu = _sumEcs = 0;
			_sumMainN = _sumRenderN = _sumGpuN = _sumEcsN = 0;
			_sumDraw = _sumBatches = _sumSetPass = _sumTris = 0;
			_sumRenderStatsN = 0;
			if (_sumSystems != null)
				Array.Clear(_sumSystems, 0, _sumSystems.Length);
		}

		private void Accumulate(float ms)
		{
			_sumFrames++;
			_sumMs += ms;
			if (ms > _sumMaxMs)
				_sumMaxMs = ms;

			if (_mainThread.Valid && _mainThread.LastValue > 0)
			{
				_sumMain += _mainThread.LastValue * 1e-6;
				_sumMainN++;
			}
			if (_renderThread.Valid && _renderThread.LastValue > 0)
			{
				_sumRender += _renderThread.LastValue * 1e-6;
				_sumRenderN++;
			}

			// GPU time arrives a few frames late; only on devices/APIs that report it.
			FrameTimingManager.CaptureFrameTimings();
			if (FrameTimingManager.GetLatestTimings(1, _timings) > 0 && _timings[0].gpuFrameTime > 0)
			{
				_sumGpu += _timings[0].gpuFrameTime;
				_sumGpuN++;
			}

			_engine.Accumulate();

			if (_drawCalls.Valid)
			{
				_sumDraw += _drawCalls.LastValue;
				_sumBatches += _batches.Valid ? _batches.LastValue : 0;
				_sumSetPass += _setPass.Valid ? _setPass.LastValue : 0;
				_sumTris += _triangles.Valid ? _triangles.LastValue : 0;
				_sumRenderStatsN++;
			}

			if (Time.unscaledTime - _sumStart >= SummaryIntervalSeconds && _sumFrames > 0)
			{
				LogSummary();
				ResetSummary();
				_engine.Reset(); // also retries markers that didn't exist yet
			}
		}

		private void LogSummary()
		{
			_summaryCount++;
			var sb = _sb;
			sb.Clear();
			double avg = _sumMs / _sumFrames;
			sb.Append("[Perf] #").Append(_summaryCount)
				.Append(" t=").Append(Time.timeSinceLevelLoad.ToString("0")).Append("s: ")
				.Append((1000.0 / avg).ToString("0.0")).Append(" fps, frame avg ").Append(avg.ToString("0.0"))
				.Append(" max ").Append(_sumMaxMs.ToString("0")).Append(" ms");
			sb.Append(" | main ").Append(Avg(_sumMain, _sumMainN))
				.Append(" render ").Append(Avg(_sumRender, _sumRenderN))
				.Append(" gpu ").Append(Avg(_sumGpu, _sumGpuN))
				.Append(" | ECS ").Append(Avg(_sumEcs, _sumEcsN));
			if (_sumRenderStatsN > 0)
			{
				sb.Append(" | draws ").Append((_sumDraw / _sumRenderStatsN).ToString("0"))
					.Append(" batches ").Append((_sumBatches / _sumRenderStatsN).ToString("0"))
					.Append(" setpass ").Append((_sumSetPass / _sumRenderStatsN).ToString("0"))
					.Append(" tris ").Append((_sumTris / _sumRenderStatsN / 1000.0).ToString("0")).Append('k');
			}
			if (_world != null && _world.IsAlive())
			{
				sb.Append(" | entities ").Append(_world.GetEntitiesCount())
					.Append(", mobs ").Append(_world.Filter<MobComponent>().End().GetEntitiesCount());
			}

			string config = DevPerfOverrides.Describe();
			if (config.Length > 0)
				sb.Append("\n  render: ").Append(config);

			_engine.Append(sb);

			if (_summaryCount == 1)
			{
				sb.Append("\n  device: ").Append(SystemInfo.deviceModel)
					.Append(", ").Append(SystemInfo.graphicsDeviceName)
					.Append(", ").Append(SystemInfo.graphicsDeviceType)
					.Append(", screen ").Append(Screen.width).Append('x').Append(Screen.height)
					.Append(", quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()]);
				if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is
				    UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset urp)
					sb.Append(", renderScale ").Append(urp.renderScale.ToString("0.00"))
						.Append(", HDR ").Append(urp.supportsHDR)
						.Append(", MSAA ").Append(urp.msaaSampleCount);
			}

			if (_sumSystems != null && _sumEcsN > 0 && _systems != null)
			{
				_sort.Clear();
				for (int i = 0; i < _sumSystems.Length; i++)
					_sort.Add((_systems.GetName(i), _sumSystems[i] / _sumEcsN));
				_sort.Sort((a, b) => b.ms.CompareTo(a.ms));
				sb.Append("\n  systems avg:");
				for (int i = 0; i < Mathf.Min(8, _sort.Count); i++)
					sb.Append(' ').Append(_sort[i].name).Append(' ').Append(_sort[i].ms.ToString("0.00")).Append(';');
			}

			Debug.Log(sb.ToString());
		}

		/// <summary>
		/// Average per-frame time of a few Unity engine markers (all threads), looked up by name — tells where the main
		/// thread goes outside the ECS systems: URP render loop, waiting for the render thread / present, UI canvases,
		/// animators, particles, navmesh. Markers that don't exist in this build are skipped (retried every summary).
		/// </summary>
		internal sealed class EngineMarkers : IDisposable
		{
			private static readonly (string marker, string label)[] Markers =
			{
				("PlayerLoop", "loop"),
				("Update.ScriptRunBehaviourUpdate", "Update"),
				("PreLateUpdate.ScriptRunBehaviourLateUpdate", "LateUpdate"),
				("RenderPipelineManager.DoRenderLoop_Internal()", "URP"),
				("CullScriptable", "cull"),
				("PostLateUpdate.PresentAfterDraw", "present"),
				("Gfx.WaitForPresentOnGfxThread", "waitPresent"),
				("Gfx.WaitForRenderThread", "waitRT"),
				("Gfx.PresentFrame", "RT.present"),
				("Gfx.WaitForGfxCommandsFromMainThread", "RT.idle"),
				("PostLateUpdate.FinishFrameRendering", "finishFrame"),
				("PostLateUpdate.PlayerUpdateCanvases", "canvases"),
				("UGUI.Rendering.RenderOverlays", "uiOverlay"),
				("PostLateUpdate.UpdateAllRenderers", "renderers"),
				("PreLateUpdate.DirectorUpdateAnimationBegin", "animBegin"),
				("PreLateUpdate.DirectorUpdateAnimationEnd", "animEnd"),
				("PreLateUpdate.ParticleSystemBeginUpdateAll", "particles"),
				("PreLateUpdate.AIUpdatePostScript", "navAI"),
				("PostLateUpdate.UpdateAudio", "audio"),
			};

			private readonly ProfilerRecorder[] _recorders = new ProfilerRecorder[Markers.Length];
			private readonly bool[] _started = new bool[Markers.Length];
			private readonly double[] _sum = new double[Markers.Length];
			private int _frames;
			private bool _lookedUp;
			private int _lookups; // GetAvailable walks thousands of handles: retry missing markers only a few times

			public void Accumulate()
			{
				if (!_lookedUp)
					Lookup();
				_frames++;
				for (int i = 0; i < Markers.Length; i++)
					if (_started[i] && _recorders[i].Valid)
						_sum[i] += _recorders[i].LastValue * 1e-6;
			}

			public void Reset()
			{
				_frames = 0;
				Array.Clear(_sum, 0, _sum.Length);
				for (int i = 0; i < _started.Length; i++)
					if (!_started[i] && _lookups < 3)
					{
						_lookedUp = false; // some marker missing: look again next frame
						break;
					}
			}

			/// <summary>Zero the sums without the marker re-lookup <see cref="Reset"/> may schedule (BenchRunner).</summary>
			public void ClearSums()
			{
				_frames = 0;
				Array.Clear(_sum, 0, _sum.Length);
			}

			public void Append(StringBuilder sb)
			{
				if (_frames == 0)
					return;
				sb.Append("\n  engine avg:");
				for (int i = 0; i < Markers.Length; i++)
					if (_started[i])
						sb.Append(' ').Append(Markers[i].label).Append(' ').Append((_sum[i] / _frames).ToString("0.0")).Append(';');
			}

			/// <summary>The last frame's markers that took at least <paramref name="minMs"/> ([Hitch] lines).</summary>
			public void AppendLast(StringBuilder sb, double minMs)
			{
				bool any = false;
				for (int i = 0; i < Markers.Length; i++)
				{
					if (!_started[i] || !_recorders[i].Valid)
						continue;
					double ms = _recorders[i].LastValue * 1e-6;
					if (ms < minMs)
						continue;
					sb.Append(any ? " " : "\n  engine: ").Append(Markers[i].label).Append(' ').Append(ms.ToString("0.0")).Append(';');
					any = true;
				}
			}

			private void Lookup()
			{
				_lookedUp = true;
				_lookups++;
				var handles = new List<ProfilerRecorderHandle>(4096);
				ProfilerRecorderHandle.GetAvailable(handles);
				var byName = new Dictionary<string, ProfilerRecorderHandle>(handles.Count);
				foreach (var handle in handles)
				{
					var name = ProfilerRecorderHandle.GetDescription(handle).Name;
					if (name != null && !byName.ContainsKey(name))
						byName.Add(name, handle);
				}
				for (int i = 0; i < Markers.Length; i++)
				{
					if (_started[i] || !byName.TryGetValue(Markers[i].marker, out var h))
						continue;
					_recorders[i] = new ProfilerRecorder(h, 1,
						ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
					_recorders[i].Start();
					_started[i] = true;
				}
			}

			public void Dispose()
			{
				for (int i = 0; i < _recorders.Length; i++)
					if (_started[i])
						_recorders[i].Dispose();
				Array.Clear(_started, 0, _started.Length);
				_lookedUp = false;
			}
		}

		private static string Avg(double sum, int n) => n > 0 ? (sum / n).ToString("0.0") : "?";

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
			// GPU time and the wait for it: reported a few frames late, so read them as "around this frame".
			if (FrameTimingManager.GetLatestTimings(1, _timings) > 0 && _timings[0].gpuFrameTime > 0)
				sb.Append(" gpu~").Append(_timings[0].gpuFrameTime.ToString("0.0"))
					.Append(" wait~").Append(_timings[0].cpuMainThreadPresentWaitTime.ToString("0.0"));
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

			_engine.AppendLast(sb, 3.0);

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
