using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ECS
{
	/// <summary>
	/// Development builds on a device only: live render-quality experiments without rebuilding. Once a second it checks
	/// <c>Application.persistentDataPath/perf.txt</c> (on Android
	/// <c>/sdcard/Android/data/&lt;package&gt;/files/perf.txt</c>, pushed with <c>adb push</c>) and, when the file
	/// changed, applies its <c>key=value</c> lines on top of the settings the build started with (a removed key goes
	/// back to the original). Keys:
	/// <list type="bullet">
	/// <item><c>scale=0.6</c> — URP render scale.</item>
	/// <item><c>upscale=linear|point|fsr|auto</c> — upscaling filter.</item>
	/// <item><c>hdr=0|1</c>.</item>
	/// <item><c>shadows=30</c> — main light shadow distance, 0 = no shadows; <c>shadowres=512</c>.</item>
	/// <item><c>post=0|1</c> — post-processing on the game camera.</item>
	/// <item><c>decals=0|1</c> — the game camera with / without the URP decal pass (GraphicsQuality.SetDecalPass).</item>
	/// <item><c>fps=30</c> — Application.targetFrameRate.</item>
	/// <item><c>aa=none|fxaa|smaa|taa</c> — game camera anti-aliasing (a post pass).</item>
	/// <item><c>fx.Bloom=0</c> — that volume component type on/off in every Volume of the scene
	/// (<see cref="DescribeVolumes"/> lists the ones in use).</item>
	/// <item><c>lights=0</c> — every point/spot light in the scene off (lamps, the night player light);
	/// <c>sun=0</c> — directional lights off; <c>fog=0</c> — RenderSettings.fog off.</item>
	/// <item><c>lightrange=0.6</c> — point/spot light ranges × this; <c>perobj=2</c> — additional lights per object
	/// (Forward path only; Forward+ ignores it).</item>
	/// <item><c>hide.Snowfall=1</c> — every renderer under the scene objects of that name isn't drawn.</item>
	/// <item><c>particles=0</c> — every particle system renderer in the scene off (applies to what exists now).</item>
	/// <item><c>cut=0</c> — every see-through renderer cut-free (no hole, no discard); <c>cut=1</c> — always the cutting
	/// material (the behaviour before SeeThroughCulling, for A/B); without the key SeeThroughCulling decides;
	/// <c>split=0</c> — occluders over the player cut with the discarding material on their whole surface;
	/// <c>cloudthin=0</c> — mob clouds at full rate (no MobCloudThinningSystem);
	/// <c>decalcap=N</c> — active decal cap (0 = none) instead of DecalsConfigHolder's; <c>decallife=k</c> — decal
	/// lifetime multiplier instead of the platform one (applies to new decals);
	/// <c>flatblood=0|1</c> — blood stains as projectors / as one flat mesh instead of by the graphics quality (new stains);
	/// <c>msaa=1|2|4</c> — pipeline MSAA sample count;
	/// <c>texlimit=1</c> — QualitySettings.globalTextureMipmapLimit (skip the top N mip levels).</item>
	/// </list>
	/// The current state goes into every HitchMonitor "[Perf]" summary (<see cref="Describe"/>), so each 5 s line says
	/// what it measured. Changes the pipeline asset in memory only; never active in the editor (it would dirty the
	/// asset). See Docs/HitchMonitor.md.
	/// </summary>
	public sealed class DevPerfOverrides : MonoBehaviour
	{
		private const string FileName = "perf.txt";
		private const float PollSeconds = 1f;

		private UniversalRenderPipelineAsset _urp;
		private string _path;
		private DateTime _lastWrite = DateTime.MinValue;
		private bool _hadFile;
		private float _nextPoll;

		// The build's own settings, restored for keys the file doesn't set.
		private float _scale;
		private UpscalingFilterSelection _upscale;
		private bool _hdr;
		private float _shadowDistance;
		private int _shadowRes;
		private int _fps;

		// Post override: null = leave the camera alone; the camera's own value is kept to put back.
		private bool? _post;
		private bool? _postOriginal;
		// Camera anti-aliasing override (aa=none|fxaa|smaa|taa; runs in the post pass, so only with post on).
		private AntialiasingMode? _aa;
		private AntialiasingMode? _aaOriginal;

		// fx.<Name> overrides: volume component → its original active flag.
		private readonly Dictionary<VolumeComponent, bool> _fxOriginal = new();
		// lights= / sun= overrides: light → its original enabled flag; fog= override: the original RenderSettings.fog.
		private readonly Dictionary<Light, bool> _lightOriginal = new();
		private bool? _fogOriginal;
		// lightrange= override: light → its original range.
		private readonly Dictionary<Light, float> _rangeOriginal = new();
		private int _perObject;
		private int _texLimit;
		private int _msaa;
		// particles= override: renderer → its original enabled flag.
		private readonly Dictionary<ParticleSystemRenderer, bool> _particleOriginal = new();

		// hide.<Name>=1: renderers switched off through forceRenderingOff (scripts may own their enabled flag).
		private readonly List<Renderer> _hidden = new();

		private static DevPerfOverrides _instance;

		public static void Attach(GameObject host)
		{
			if (Application.isEditor || !Debug.isDebugBuild)
				return;
			host.AddComponent<DevPerfOverrides>();
		}

		/// <summary>
		/// The benchmark (Crowds.Bench.BenchRunner, Docs/BenchmarkFeature.md) drives the settings itself: makes sure an
		/// instance exists (also in release builds and the menu scene), and while <see cref="BenchControlled"/> the
		/// perf.txt file is ignored. False in the editor (it would change the pipeline asset on disk).
		/// </summary>
		public static bool Ensure(GameObject host)
		{
			if (_instance != null)
				return _instance._urp != null;
			if (Application.isEditor)
				return false;
			host.AddComponent<DevPerfOverrides>();
			return _instance != null && _instance._urp != null;
		}

		/// <summary>While true, perf.txt is not polled (the benchmark owns the settings).</summary>
		public static bool BenchControlled { get; set; }

		/// <summary>Build settings + these <c>key=value</c> lines (same keys as perf.txt). No-op without an instance.</summary>
		public static void ApplyLines(string[] lines)
		{
			if (_instance != null && _instance._urp != null)
				_instance.Apply(lines);
		}

		/// <summary>Back to the build's own settings. No-op without an instance.</summary>
		public static void RestoreBuild()
		{
			if (_instance != null && _instance._urp != null)
				_instance.Restore();
		}

		/// <summary>Short description of the live render settings for the [Perf] line; empty when not attached.</summary>
		public static string Describe()
		{
			var m = _instance;
			if (m == null || m._urp == null)
				return string.Empty;
			var urp = m._urp;
			var cam = Camera.main;
			bool post = cam != null && cam.GetUniversalAdditionalCameraData().renderPostProcessing;
			var sb = new StringBuilder(96);
			sb.Append("quality ").Append(GraphicsQuality.Level).Append(GraphicsQuality.FlatBlood ? " flat blood" : " projectors")
				.Append(", scale ").Append(urp.renderScale.ToString("0.00", CultureInfo.InvariantCulture))
				.Append(' ').Append(urp.upscalingFilter)
				.Append(", hdr ").Append(urp.supportsHDR ? 1 : 0)
				.Append(", shadows ").Append(urp.shadowDistance.ToString("0", CultureInfo.InvariantCulture))
				.Append('@').Append(urp.mainLightShadowmapResolution)
				.Append(", post ").Append(post ? 1 : 0)
				.Append(", aa ").Append(cam != null ? cam.GetUniversalAdditionalCameraData().antialiasing.ToString() : "?")
				.Append(", msaa ").Append(urp.msaaSampleCount)
				.Append(", decals ").Append(GraphicsQuality.DecalPass ? 1 : 0)
				.Append(", fps cap ").Append(Application.targetFrameRate);
			foreach (var kv in m._fxOriginal)
				if (kv.Key != null && kv.Key.active != kv.Value)
					sb.Append(", fx.").Append(kv.Key.GetType().Name).Append(' ').Append(kv.Key.active ? 1 : 0);
			int lightsOff = 0;
			foreach (var kv in m._lightOriginal)
				if (kv.Key != null && kv.Value && !kv.Key.enabled)
					lightsOff++;
			if (lightsOff > 0)
				sb.Append(", lights off ").Append(lightsOff);
			if (m._fogOriginal.HasValue)
				sb.Append(", fog ").Append(RenderSettings.fog ? 1 : 0);
			int particlesOff = 0;
			foreach (var kv in m._particleOriginal)
				if (kv.Key != null && kv.Value && !kv.Key.enabled)
					particlesOff++;
			if (particlesOff > 0)
				sb.Append(", particles off ").Append(particlesOff);
			if (m._hidden.Count > 0)
				sb.Append(", hidden ").Append(m._hidden.Count);
			if (m._rangeOriginal.Count > 0)
				foreach (var kv in m._rangeOriginal)
					if (kv.Key != null && kv.Value > 0f)
					{
						sb.Append(", lightrange x").Append((kv.Key.range / kv.Value).ToString("0.##", CultureInfo.InvariantCulture));
						break;
					}
			sb.Append(", perobj ").Append(urp.maxAdditionalLightsCount);
			return sb.ToString();
		}

		/// <summary>
		/// The volume components that do something in this scene: per Volume (global or local, weight, priority), the
		/// active components that override at least one parameter. For the benchmark header — the names are the
		/// <c>fx.&lt;Name&gt;</c> keys.
		/// </summary>
		public static string DescribeVolumes()
		{
			var sb = new StringBuilder(256);
			foreach (var volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
			{
				var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
				if (!volume.isActiveAndEnabled || profile == null)
					continue;
				sb.Append(sb.Length > 0 ? "; " : "").Append(volume.name)
					.Append(volume.isGlobal ? " (global" : " (local").Append(", w ").Append(volume.weight.ToString("0.##", CultureInfo.InvariantCulture))
					.Append(", prio ").Append(volume.priority.ToString("0.##", CultureInfo.InvariantCulture)).Append("):");
				foreach (var c in profile.components)
				{
					if (c == null || !c.active)
						continue;
					bool any = false;
					foreach (var p in c.parameters)
						any |= p.overrideState;
					if (any)
						sb.Append(' ').Append(c.GetType().Name);
				}
			}
			return sb.Length > 0 ? sb.ToString() : "none";
		}

		private void Awake()
		{
			_instance = this;
			_urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
			if (_urp == null)
			{
				enabled = false;
				return;
			}

			_scale = _urp.renderScale;
			_upscale = _urp.upscalingFilter;
			_hdr = _urp.supportsHDR;
			_shadowDistance = _urp.shadowDistance;
			_shadowRes = _urp.mainLightShadowmapResolution;
			_fps = Application.targetFrameRate;
			_perObject = _urp.maxAdditionalLightsCount;
			_texLimit = QualitySettings.globalTextureMipmapLimit;
			_msaa = _urp.msaaSampleCount;

			_path = Path.Combine(Application.persistentDataPath, FileName);
			Debug.Log($"[PerfTweak] watching {_path}");
		}

		private void OnDestroy()
		{
			// The asset is shared with the next scene load: leave the build's settings behind.
			if (_urp != null)
				Restore();
			if (_instance == this)
				_instance = null;
		}

		private void Update()
		{
			if (BenchControlled)
			{
				ApplyPost(); // the camera can be recreated (scene change)
				return;
			}
			if (Time.unscaledTime < _nextPoll)
				return;
			_nextPoll = Time.unscaledTime + PollSeconds;

			if (!File.Exists(_path))
			{
				if (_hadFile)
				{
					_hadFile = false;
					_lastWrite = DateTime.MinValue;
					Restore();
					Debug.Log($"[PerfTweak] {FileName} removed, build settings back: {Describe()}");
				}
				ApplyPost();
				return;
			}

			var write = File.GetLastWriteTimeUtc(_path);
			if (write != _lastWrite)
			{
				_lastWrite = write;
				_hadFile = true;
				Apply(File.ReadAllLines(_path));
			}
			ApplyPost(); // the camera can be recreated (restart)
		}

		private void Restore()
		{
			_urp.renderScale = _scale;
			_urp.msaaSampleCount = _msaa;
			_urp.upscalingFilter = _upscale;
			_urp.supportsHDR = _hdr;
			_urp.shadowDistance = _shadowDistance;
			_urp.mainLightShadowmapResolution = _shadowRes;
			Application.targetFrameRate = _fps;
			foreach (var kv in _fxOriginal)
				if (kv.Key != null)
					kv.Key.active = kv.Value;
			_fxOriginal.Clear();
			foreach (var kv in _lightOriginal)
				if (kv.Key != null)
					kv.Key.enabled = kv.Value;
			_lightOriginal.Clear();
			if (_fogOriginal.HasValue)
				RenderSettings.fog = _fogOriginal.Value;
			_fogOriginal = null;
			foreach (var kv in _rangeOriginal)
				if (kv.Key != null)
					kv.Key.range = kv.Value;
			_rangeOriginal.Clear();
			_urp.maxAdditionalLightsCount = _perObject;
			foreach (var kv in _particleOriginal)
				if (kv.Key != null)
					kv.Key.enabled = kv.Value;
			_particleOriginal.Clear();
			foreach (var r in _hidden)
				if (r != null)
					r.forceRenderingOff = false;
			_hidden.Clear();
			SeeThroughCulling.Force = null;
			SeeThroughCulling.Split = true;
			MobCloudThinningSystem.Disabled = false;
			DecalSystem.CapOverride = -1;
			DecalSystem.LifetimeScaleOverride = -1f;
			GraphicsQuality.FlatBloodOverride = null; // also puts the decal pass back
			QualitySettings.globalTextureMipmapLimit = _texLimit;
			_post = null;
			_aa = null;
			var cam = Camera.main;
			if (_postOriginal.HasValue && cam != null)
				cam.GetUniversalAdditionalCameraData().renderPostProcessing = _postOriginal.Value;
			if (_aaOriginal.HasValue && cam != null)
				cam.GetUniversalAdditionalCameraData().antialiasing = _aaOriginal.Value;
		}

		private void Apply(string[] lines)
		{
			Restore();
			foreach (var raw in lines)
			{
				var line = raw.Trim();
				if (line.Length == 0 || line[0] == '#')
					continue;
				int eq = line.IndexOf('=');
				if (eq <= 0)
					continue;
				string key = line.Substring(0, eq).Trim().ToLowerInvariant();
				string value = line.Substring(eq + 1).Trim().ToLowerInvariant();
				try
				{
					switch (key)
					{
						case "scale": _urp.renderScale = ParseFloat(value); break;
						case "cut": SeeThroughCulling.Force = !ParseBool(value); break;
						case "split": SeeThroughCulling.Split = ParseBool(value); break;
						case "cloudthin": MobCloudThinningSystem.Disabled = !ParseBool(value); break;
						case "decalcap": DecalSystem.CapOverride = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "decallife": DecalSystem.LifetimeScaleOverride = ParseFloat(value); break;
						case "flatblood": GraphicsQuality.FlatBloodOverride = ParseBool(value); break;
						case "msaa": _urp.msaaSampleCount = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "texlimit": QualitySettings.globalTextureMipmapLimit = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "upscale": _urp.upscalingFilter = ParseFilter(value); break;
						case "hdr": _urp.supportsHDR = ParseBool(value); break;
						case "shadows": _urp.shadowDistance = ParseFloat(value); break;
						case "shadowres": _urp.mainLightShadowmapResolution = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "post": _post = ParseBool(value); break;
						case "aa": _aa = ParseAa(value); break;
						case "decals":
							GraphicsQuality.SetDecalPass(ParseBool(value));
							break;
						case "fps": Application.targetFrameRate = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "lights": SetLights(directional: false, ParseBool(value)); break;
						case "sun": SetLights(directional: true, ParseBool(value)); break;
						case "particles":
							bool particlesOn = ParseBool(value);
							foreach (var ps in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
							{
								if (!_particleOriginal.ContainsKey(ps))
									_particleOriginal.Add(ps, ps.enabled);
								ps.enabled = particlesOn;
							}
							break;
						case "perobj": _urp.maxAdditionalLightsCount = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "lightrange":
							float k = ParseFloat(value);
							foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
							{
								if (light.type != LightType.Point && light.type != LightType.Spot)
									continue;
								if (!_rangeOriginal.ContainsKey(light))
									_rangeOriginal.Add(light, light.range);
								light.range = _rangeOriginal[light] * k;
							}
							break;
						case "fog":
							_fogOriginal ??= RenderSettings.fog;
							RenderSettings.fog = ParseBool(value);
							break;
						default:
							if (key.StartsWith("fx.", StringComparison.Ordinal))
								SetVolumeComponent(key.Substring(3), ParseBool(value));
							else if (key.StartsWith("hide.", StringComparison.Ordinal))
							{
								if (ParseBool(value))
									Hide(key.Substring(5));
							}
							else
								Debug.LogWarning($"[PerfTweak] unknown key '{key}'");
							break;
					}
				}
				catch (Exception e)
				{
					Debug.LogWarning($"[PerfTweak] bad line '{line}': {e.Message}");
				}
			}
			ApplyPost();
			Debug.Log($"[PerfTweak] applied: {Describe()}");
		}

		private void Hide(string objectName)
		{
			int count = 0;
			foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
				for (var t = r.transform; t != null; t = t.parent)
					if (t.name.Equals(objectName, StringComparison.OrdinalIgnoreCase))
					{
						if (!r.forceRenderingOff)
						{
							r.forceRenderingOff = true;
							_hidden.Add(r);
						}
						count++;
						break;
					}
			if (count == 0)
				Debug.LogWarning($"[PerfTweak] hide.{objectName}: no such object with a renderer");
		}

		// fx.<Name>=0|1: switches that volume component type (e.g. bloom, tonemapping, vignette) in every Volume of the
		// scene; the original state is kept for Restore.
		private void SetVolumeComponent(string typeName, bool on)
		{
			int count = 0;
			foreach (var volume in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
			{
				var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
				if (profile == null)
					continue;
				foreach (var c in profile.components)
				{
					if (c == null || !c.GetType().Name.Equals(typeName, StringComparison.OrdinalIgnoreCase))
						continue;
					if (!_fxOriginal.ContainsKey(c))
						_fxOriginal.Add(c, c.active);
					c.active = on;
					count++;
				}
			}
			if (count == 0)
				Debug.LogWarning($"[PerfTweak] fx.{typeName}: no such volume component in the scene");
		}

		// lights=0|1 (point/spot) or sun=0|1 (directional): every such Light in the scene; originals kept for Restore.
		private void SetLights(bool directional, bool on)
		{
			int count = 0;
			foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
			{
				if ((light.type == LightType.Directional) != directional)
					continue;
				if (!_lightOriginal.ContainsKey(light))
					_lightOriginal.Add(light, light.enabled);
				light.enabled = on;
				count++;
			}
			Debug.Log($"[PerfTweak] {(directional ? "sun" : "lights")}={(on ? 1 : 0)}: {count} light(s)");
		}

		private void ApplyPost()
		{
			if (_post == null && _aa == null)
				return;
			var cam = Camera.main;
			if (cam == null)
				return;
			var data = cam.GetUniversalAdditionalCameraData();
			if (_post != null)
			{
				_postOriginal ??= data.renderPostProcessing;
				data.renderPostProcessing = _post.Value;
			}
			if (_aa != null)
			{
				_aaOriginal ??= data.antialiasing;
				data.antialiasing = _aa.Value;
			}
		}

		private static AntialiasingMode ParseAa(string s) => s switch
		{
			"fxaa" => AntialiasingMode.FastApproximateAntialiasing,
			"smaa" => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
			"taa" => AntialiasingMode.TemporalAntiAliasing,
			_ => AntialiasingMode.None,
		};

		private static float ParseFloat(string s) => float.Parse(s, CultureInfo.InvariantCulture);
		private static bool ParseBool(string s) => s == "1" || s == "true" || s == "on";

		private static UpscalingFilterSelection ParseFilter(string s) => s switch
		{
			"linear" => UpscalingFilterSelection.Linear,
			"point" => UpscalingFilterSelection.Point,
			"fsr" => UpscalingFilterSelection.FSR,
			"stp" => UpscalingFilterSelection.STP,
			_ => UpscalingFilterSelection.Auto,
		};
	}
}
