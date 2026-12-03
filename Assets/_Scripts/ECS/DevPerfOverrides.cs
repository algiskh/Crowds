using System;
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
	/// <item><c>decals=0|1</c> — the DecalRendererFeature.</item>
	/// <item><c>fps=30</c> — Application.targetFrameRate.</item>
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
		private DecalRendererFeature _decals;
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
		private bool _decalsActive;
		private int _fps;

		// Post override: null = leave the camera alone; the camera's own value is kept to put back.
		private bool? _post;
		private bool? _postOriginal;

		private static DevPerfOverrides _instance;

		public static void Attach(GameObject host)
		{
			if (Application.isEditor || !Debug.isDebugBuild)
				return;
			host.AddComponent<DevPerfOverrides>();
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
			sb.Append("scale ").Append(urp.renderScale.ToString("0.00", CultureInfo.InvariantCulture))
				.Append(' ').Append(urp.upscalingFilter)
				.Append(", hdr ").Append(urp.supportsHDR ? 1 : 0)
				.Append(", shadows ").Append(urp.shadowDistance.ToString("0", CultureInfo.InvariantCulture))
				.Append('@').Append(urp.mainLightShadowmapResolution)
				.Append(", post ").Append(post ? 1 : 0)
				.Append(", decals ").Append(m._decals != null && m._decals.isActive ? 1 : 0)
				.Append(", fps cap ").Append(Application.targetFrameRate);
			return sb.ToString();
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

			foreach (var data in _urp.rendererDataList)
			{
				if (data == null)
					continue;
				foreach (var feature in data.rendererFeatures)
					if (feature is DecalRendererFeature decal)
						_decals = decal;
			}

			_scale = _urp.renderScale;
			_upscale = _urp.upscalingFilter;
			_hdr = _urp.supportsHDR;
			_shadowDistance = _urp.shadowDistance;
			_shadowRes = _urp.mainLightShadowmapResolution;
			_decalsActive = _decals != null && _decals.isActive;
			_fps = Application.targetFrameRate;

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
			_urp.upscalingFilter = _upscale;
			_urp.supportsHDR = _hdr;
			_urp.shadowDistance = _shadowDistance;
			_urp.mainLightShadowmapResolution = _shadowRes;
			if (_decals != null)
				_decals.SetActive(_decalsActive);
			Application.targetFrameRate = _fps;
			_post = null;
			var cam = Camera.main;
			if (_postOriginal.HasValue && cam != null)
				cam.GetUniversalAdditionalCameraData().renderPostProcessing = _postOriginal.Value;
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
						case "upscale": _urp.upscalingFilter = ParseFilter(value); break;
						case "hdr": _urp.supportsHDR = ParseBool(value); break;
						case "shadows": _urp.shadowDistance = ParseFloat(value); break;
						case "shadowres": _urp.mainLightShadowmapResolution = int.Parse(value, CultureInfo.InvariantCulture); break;
						case "post": _post = ParseBool(value); break;
						case "decals":
							if (_decals != null)
								_decals.SetActive(ParseBool(value));
							break;
						case "fps": Application.targetFrameRate = int.Parse(value, CultureInfo.InvariantCulture); break;
						default: Debug.LogWarning($"[PerfTweak] unknown key '{key}'"); break;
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

		private void ApplyPost()
		{
			if (_post == null)
				return;
			var cam = Camera.main;
			if (cam == null)
				return;
			var data = cam.GetUniversalAdditionalCameraData();
			_postOriginal ??= data.renderPostProcessing;
			data.renderPostProcessing = _post.Value;
		}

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
