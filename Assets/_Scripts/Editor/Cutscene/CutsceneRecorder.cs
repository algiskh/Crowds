using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Plays and films a cutscene scene. The film is made in Play mode with a fixed step, every frame drawn by the camera into a texture →
	/// JPEGs + <c>cues.txt</c> (what sounds when), which <c>ArtSource/cutscene_video.py</c> joins into an mp4. From the command
	/// line (no <c>-quit</c>): <c>-executeMethod Crowds.EditorTools.CutsceneRecorder.Film</c>; environment: CROWDS_OUT = folder,
	/// CROWDS_STILLS = "1.5,9,20" for single moments instead of the film; with the Editor open the same list in
	/// <c>Temp/AgentBridge/stills.txt</c>, output in <c>Temp/Previews/film</c>. Docs/CutsceneFeature.md.
	/// </summary>
	public static class CutsceneRecorder
	{
		private const string Key = "Crowds.CutsceneRecorder";
		private const string StillsRequest = "Temp/AgentBridge/stills.txt";
		private const int Width = 1920, Height = 1080, Fps = 30;

		private static CutscenePlayer _player;
		private static RenderTexture _target;
		private static Texture2D _frame;
		private static List<float> _stills;
		private static int _count, _lastFrame, _wait;
		private static string _dir;

		// The scene being filmed: outlives the domain reload of Play mode.
		private static string Target
		{
			get => SessionState.GetString(Key + ".Target", CallCutsceneBuilder.ScenePath);
			set => SessionState.SetString(Key + ".Target", value);
		}

		[MenuItem("Tools/Crowds/Cutscenes/Play «Звонок»")]
		public static void Play() => Play(CallCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Play «Закусочная»")]
		public static void PlayDiner() => Play(DinerCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Play «Ночная смена»")]
		public static void PlayNightShift() => Play(NightShiftCutsceneBuilder.ScenePath);

		private static void Play(string scene)
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			EditorSceneManager.OpenScene(scene);
			EditorApplication.EnterPlaymode();
		}

		[MenuItem("Tools/Crowds/Cutscenes/Film «Звонок» (frames)")]
		public static void Film() => Film(CallCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Film «Закусочная» (frames)")]
		public static void FilmDiner() => Film(DinerCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Film «Ночная смена» (frames)")]
		public static void FilmNightShift() => Film(NightShiftCutsceneBuilder.ScenePath);

		internal static void Film(string scene)
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			Target = scene;
			// The open scenes stay as they are, unsaved changes included.
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(scene);
			SessionState.SetBool(Key, true);
			EditorApplication.EnterPlaymode();
		}

		[MenuItem("Tools/Crowds/Cutscenes/Build and Film «Звонок»")]
		public static void BuildAndFilm() => BuildAndFilm(CallCutsceneBuilder.Build, CallCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Build and Film «Закусочная»")]
		public static void BuildAndFilmDiner() => BuildAndFilm(DinerCutsceneBuilder.Build, DinerCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Build and Film «Ночная смена»")]
		public static void BuildAndFilmNightShift() => BuildAndFilm(NightShiftCutsceneBuilder.Build, NightShiftCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Play «Крыша»")]
		public static void PlayRoof() => Play(RoofCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Film «Крыша» (frames)")]
		public static void FilmRoof() => Film(RoofCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Build and Film «Крыша»")]
		public static void BuildAndFilmRoof() => BuildAndFilm(RoofCutsceneBuilder.Build, RoofCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Play «Счётчик» 1")]
		public static void PlayCounter1() => Play(CounterCutsceneBuilder.Scene(1));

		[MenuItem("Tools/Crowds/Cutscenes/Film «Счётчик» 1 (frames)")]
		public static void FilmCounter1() => Film(CounterCutsceneBuilder.Scene(1));

		[MenuItem("Tools/Crowds/Cutscenes/Play «Счётчик» 2")]
		public static void PlayCounter2() => Play(CounterCutsceneBuilder.Scene(2));

		[MenuItem("Tools/Crowds/Cutscenes/Film «Счётчик» 2 (frames)")]
		public static void FilmCounter2() => Film(CounterCutsceneBuilder.Scene(2));

		[MenuItem("Tools/Crowds/Cutscenes/Play «Счётчик» 3")]
		public static void PlayCounter3() => Play(CounterCutsceneBuilder.Scene(3));

		[MenuItem("Tools/Crowds/Cutscenes/Film «Счётчик» 3 (frames)")]
		public static void FilmCounter3() => Film(CounterCutsceneBuilder.Scene(3));

		[MenuItem("Tools/Crowds/Cutscenes/Play «Счётчик» 4")]
		public static void PlayCounter4() => Play(CounterCutsceneBuilder.Scene(4));

		[MenuItem("Tools/Crowds/Cutscenes/Film «Счётчик» 4 (frames)")]
		public static void FilmCounter4() => Film(CounterCutsceneBuilder.Scene(4));

		[MenuItem("Tools/Crowds/Cutscenes/Play «Ключи Боба»")]
		public static void PlayKeys() => Play(KeysCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Film «Ключи Боба» (frames)")]
		public static void FilmKeys() => Film(KeysCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Play «Сорок восьмой час»")]
		public static void PlayDose() => Play(DoseCutsceneBuilder.ScenePath);

		[MenuItem("Tools/Crowds/Cutscenes/Film «Сорок восьмой час» (frames)")]
		public static void FilmDose() => Film(DoseCutsceneBuilder.ScenePath);

		private static void BuildAndFilm(System.Action build, string scene)
		{
			string open = EditorSceneManager.GetActiveScene().path;
			build();
			SessionState.SetString(Key + ".Scene", open); // reopened after the film if the build replaced it
			Film(scene);
		}

		[InitializeOnLoadMethod]
		private static void Hook()
		{
			EditorApplication.update += Tick;
			EditorApplication.playModeStateChanged += state =>
			{
				if (!SessionState.GetBool(Key, false))
					return;
				if (state == PlayModeStateChange.EnteredPlayMode) // also while the Editor is in the background; silent
				{
					SessionState.SetBool(Key + ".Background", Application.runInBackground);
					SessionState.SetBool(Key + ".Muted", EditorUtility.audioMasterMute);
					Application.runInBackground = true;
					EditorUtility.audioMasterMute = true;
				}
				if (state != PlayModeStateChange.EnteredEditMode)
					return;
				SessionState.EraseBool(Key);
				EditorSceneManager.playModeStartScene = null;
				if (Application.isBatchMode)
					EditorApplication.Exit(0);
				Application.runInBackground = SessionState.GetBool(Key + ".Background", false);
				EditorUtility.audioMasterMute = SessionState.GetBool(Key + ".Muted", false);
				string before = SessionState.GetString(Key + ".Scene", "");
				SessionState.EraseString(Key + ".Scene");
				if (before.Length > 0 && before != EditorSceneManager.GetActiveScene().path && File.Exists(before))
					EditorSceneManager.OpenScene(before);
			};
		}

		private static void Tick()
		{
			if (!EditorApplication.isPlaying || Time.frameCount == _lastFrame || !SessionState.GetBool(Key, false))
				return;
			_lastFrame = Time.frameCount;
			if (_player == null)
			{
				_player = Object.FindFirstObjectByType<CutscenePlayer>();
				if (_player != null)
					Begin();
				return;
			}
			if (_wait-- > 0) // the first frames compile shaders, a jump needs a step
			{
				_player.Jump(_stills != null ? _stills[_count] : 0f);
				return;
			}
			RenderTexture.active = _target;
			_frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
			RenderTexture.active = null;
			string name = _stills != null ? "still_" + _stills[_count].ToString("00.0", CultureInfo.InvariantCulture) : _count.ToString("00000");
			File.WriteAllBytes($"{_dir}/{name}.jpg", _frame.EncodeToJPG(93));
			_count++;
			if (_stills != null && _count < _stills.Count)
			{
				_player.Jump(_stills[_count]);
				_wait = 2;
			}
			else if (_stills != null || _player.Now + 1.5f / Fps >= _player.Duration)
			{
				Debug.Log($"[CutsceneRecorder] {_count} frames in {_dir}.");
				Time.captureFramerate = 0;
				EditorApplication.ExitPlaymode();
			}
		}

		private static void Begin()
		{
			Time.captureFramerate = Fps;
			_dir = CutsceneCharacters.OutDir + "/film";
			Directory.CreateDirectory(_dir);
			foreach (var f in Directory.GetFiles(_dir, "*.jpg"))
				File.Delete(f);
			_target = new RenderTexture(Width, Height, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
			_frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
			_player.Camera.targetTexture = _target;
			foreach (var camera in UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(_player.Camera).cameraStack)
				camera.targetTexture = _target; // the caption is laid out for this size
			string stills = System.Environment.GetEnvironmentVariable("CROWDS_STILLS");
			if (string.IsNullOrEmpty(stills) && File.Exists(StillsRequest)) // through the open Editor
				stills = File.ReadAllText(StillsRequest).Trim();
			var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
			Debug.Log($"[CutsceneRecorder] {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {pipeline?.name}, light shadows: {pipeline?.supportsAdditionalLightShadows}, target {EditorUserBuildSettings.activeBuildTarget}.");
			_stills = string.IsNullOrEmpty(stills) ? null : stills.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToList();
			_count = 0;
			_wait = 3;
			WriteCues();
		}

		// The same mix as CutscenePlayer.Hear, for the film.
		private static void WriteCues()
		{
			var so = new SerializedObject(_player);
			var sb = new StringBuilder();
			string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
			string Asset(string field) => AssetDatabase.GetAssetPath(so.FindProperty(field).objectReferenceValue);
			float Value(string field) => so.FindProperty(field).floatValue;
			sb.Append($"fps|{Fps}\nduration|{F(_player.Duration)}\nfade|{F(Value("_fadeOut"))}\nmuffled|{F(Value("_muffledCutoff"))}|{F(Value("_muffledVolume"))}\n");
			float t = 0f;
			foreach (var s in _player.Shots)
			{
				sb.Append($"shot|{s.Name}|{F(t)}|{F(t + s.Duration)}|{(s.Outside ? 1 : 0)}\n");
				t += s.Duration;
			}
			var channels = _player.Tv != null ? _player.Tv.Channels : System.Array.Empty<CutsceneTv.Channel>();
			for (int i = 0; i < channels.Length; i++)
			{
				float end = i + 1 < channels.Length ? channels[i + 1].Time : _player.Duration;
				bool noise = channels[i].Picture == null;
				sb.Append($"{(noise ? "loop" : "tv")}|{(noise ? Asset("_staticSound") : AssetDatabase.GetAssetPath(channels[i].Sound))}|{F(channels[i].Time)}|{F(end)}|{F(Value(noise ? "_staticVolume" : "_tvVolume"))}\n");
				if (i > 0)
					sb.Append($"tv|{Asset("_switchSound")}|{F(channels[i].Time)}|{F(_player.Duration)}|{F(Value("_switchVolume"))}\n");
			}
			sb.Append($"night|{Asset("_nightSound")}|0|{F(_player.Duration)}|{F(Value("_nightVolume"))}\n");
			foreach (var noise in _player.Noises)
				sb.Append($"fx|{AssetDatabase.GetAssetPath(noise.Clip)}|{F(noise.Time)}|{F(_player.Duration)}|{F(noise.Volume)}\n");
			File.WriteAllText(_dir + "/cues.txt", sb.ToString());
		}
	}
}
