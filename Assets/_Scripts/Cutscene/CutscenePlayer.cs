using System;
using LightSide;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Plays a cutscene scene: a list of camera shots, the characters, the television, the caption and the sound. The picture is
/// a pure function of the time (<see cref="Evaluate"/>): the slider in the inspector scrubs it in edit mode, the recorder
/// (Tools ▸ Crowds ▸ Cutscenes) films it frame by frame. Not ECS: no game runs here, like in the main menu.
/// In the campaign it stands before a level (<see cref="LevelDefinition.Cutscenes"/>, <see cref="LevelLauncher"/>) and goes on into
/// it; started on its own it ends in the menu. Built by CallCutsceneBuilder and DinerCutsceneBuilder. Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutscenePlayer : MonoBehaviour
{
	[Serializable]
	public sealed class Shot
	{
		public string Name;
		public float Duration = 4f;
		[Tooltip("The camera moves from one to the other. Move them in the scene view.")] public Transform From, To;
		public float FovFrom = 40f, FovTo = 40f;
		[Tooltip("Sharp at this object.")] public Transform Focus;
		[Tooltip("Street: moon, fog and sky; the TV is muffled.")] public bool Outside;
		[Tooltip("Hand-held sway, degrees.")] public float Sway = 0.25f;
		[Tooltip("Shown only in this shot's absence (a wall in front of the camera).")] public GameObject Hidden;
	}

	/// <summary>A line under the picture.</summary>
	[Serializable]
	public struct Line
	{
		public string Speaker, SpeakerEn;
		public Color Color;
		[TextArea(1, 3)] public string Text, TextEn;
		[Tooltip("Seconds from the start.")] public float From, To;
	}

	/// <summary>A sound at a moment.</summary>
	[Serializable]
	public struct Noise
	{
		public AudioClip Clip;
		public float Time;
		[Range(0f, 1f)] public float Volume;
	}

	[SerializeField] private Camera _camera;
	[SerializeField] private Shot[] _shots = Array.Empty<Shot>();
	[SerializeField] private CutsceneActor[] _actors = Array.Empty<CutsceneActor>();
	[SerializeField] private CutsceneMover[] _movers = Array.Empty<CutsceneMover>();
	[SerializeField] private CutsceneTv _tv;
	[SerializeField] private CutsceneExhaust _exhaust;
	[SerializeField, Tooltip("Breath in the cold.")] private CutsceneExhaust[] _breaths = Array.Empty<CutsceneExhaust>();
	[SerializeField] private CutsceneBoard _board;
	[SerializeField] private CutsceneFlash _flash;
	[SerializeField] private CutsceneLamps _lamps;
	[SerializeField, Tooltip("Drops falling from an edge, only inside.")] private CutsceneDrip _drip;
	[SerializeField] private Line[] _lines = Array.Empty<Line>();
	[SerializeField] private Noise[] _noises = Array.Empty<Noise>();
	[SerializeField] private Volume _volume;
	[SerializeField] private GameObject _outside, _inside;
	[SerializeField, Tooltip("Graphics settings while the cutscene plays (shadows from the TV), whatever the quality level and the platform are.")]
	private RenderPipelineAsset _pipeline;

	[SerializeField, Header("Caption")] private string _title = "ШЕСТЬЮ МЕСЯЦАМИ РАНЕЕ", _titleEn = "SIX MONTHS EARLIER";
	[SerializeField] private Vector2 _titleTime = new(1.1f, 3.3f);
	[SerializeField, Tooltip("Shown on the colour of the first seconds too, not only on the picture.")] private bool _titleOverVeil;

	[SerializeField, Header("Light")] private Light _moon;
	[SerializeField] private Color _outsideSky = new(0.16f, 0.17f, 0.34f), _outsideEquator = new(0.1f, 0.1f, 0.2f), _outsideGround = new(0.04f, 0.04f, 0.07f);
	[SerializeField] private Color _insideAmbient = new(0.022f, 0.024f, 0.04f);
	[SerializeField] private Color _fadeFrom = IntroEndScreen.Snow;
	[SerializeField, Tooltip("The first seconds are nothing but that colour.")] private float _hold = 0.6f;
	[SerializeField] private float _fadeIn = 0.9f, _fadeOut = 1.5f;
	[SerializeField, Tooltip("Goes through black at these moments, s: time passes.")] private float[] _dips = Array.Empty<float>();
	[SerializeField, Tooltip("Black from–to, s. A heavy set switched on at the beginning of it is loaded and drawn for the first time out of sight.")]
	private Vector2[] _blackouts = Array.Empty<Vector2>();
	[SerializeField] private EarlierSky _earlier;

	/// <summary>The street before a moment of the cutscene looks different (night, later dawn). Until 0 = always the same.</summary>
	[Serializable]
	public struct EarlierSky
	{
		public float Until;
		public Light Sun;
		public Material Skybox, SkyboxAfter;
		public Color Sky, Equator, Ground, Fog, FogAfter;
	}

	[SerializeField, Header("Sound")] private AudioClip _switchSound;
	[SerializeField] private AudioClip _staticSound, _nightSound;
	[SerializeField, Range(0f, 1f)] private float _tvVolume = 0.75f, _switchVolume = 0.4f, _staticVolume = 0.35f, _nightVolume = 0.5f;
	[SerializeField, Tooltip("The TV through the wall of the trailer.")] private float _muffledCutoff = 750f;
	[SerializeField, Range(0f, 1f)] private float _muffledVolume = 0.45f;

	[SerializeField, Header("Preview"), Range(0f, 90f), Tooltip("Edit mode: drag to see this moment in the Game view.")] private float _preview;

	private float _time;
	private bool _done;
	private RenderPipelineAsset _before;
	private int _heard = -1;
	private AudioSource _tvSource, _switchSource, _staticSource, _nightSource;
	private AudioLowPassFilter _muffle;
	private CanvasGroup _caption;
	private Image _veil;
	private CanvasGroup _subtitle;
	private UniText _speaker, _words;
	private int _line = -1;
	private AudioSource _noiseSource;
	private DepthOfField _focus;

	public Camera Camera => _camera;
	public float Duration { get { float t = 0f; foreach (var s in _shots) t += s.Duration; return t; } }
	public float Now => _time;
	public Shot[] Shots => _shots;
	public CutsceneTv Tv => _tv;
	public Line[] Lines { get => _lines; set => _lines = value; }
	public Noise[] Noises { get => _noises; set => _noises = value; }

	private static bool s_beforeLevel;
	private bool _beforeLevel;
	private NeonButton _skip;
	private float _skipTime;

	private static string SeenKey(string scene) => "cutscene.v1." + scene;

	/// <summary>Watched to the end or skipped on this device.</summary>
	public static bool Seen(string scene) => PlayerPrefs.GetInt(SeenKey(scene), 0) != 0;

	/// <summary>Loads the cutscene; after it comes the level picked in GameSession.</summary>
	internal static void PlayBeforeLevel(string scene)
	{
		s_beforeLevel = true;
		SceneManager.LoadSceneAsync(scene);
	}

	private void Awake()
	{
		(_beforeLevel, s_beforeLevel) = (s_beforeLevel, false);
		_before = QualitySettings.renderPipeline;
		if (_pipeline != null)
			QualitySettings.renderPipeline = _pipeline;
	}

	private void OnDestroy()
	{
		if (_pipeline != null)
			QualitySettings.renderPipeline = _before;
	}

	private void Start()
	{
		if (_volume != null)
			_volume.profile.TryGet(out _focus); // the instance: the asset stays as it is
		BuildUi();
		AudioSource Source(string name, AudioClip clip, bool loop)
		{
			var source = new GameObject(name).AddComponent<AudioSource>();
			source.transform.SetParent(transform, false);
			source.playOnAwake = false;
			source.spatialBlend = 0f;
			source.clip = clip;
			source.loop = loop;
			source.volume = 0f;
			if (loop && clip != null)
				source.Play();
			return source;
		}
		_tvSource = Source("Sound_Tv", null, false);
		_muffle = _tvSource.gameObject.AddComponent<AudioLowPassFilter>();
		_switchSource = Source("Sound_Switch", null, false);
		_staticSource = Source("Sound_Static", _staticSound, true);
		_nightSource = Source("Sound_Night", _nightSound, true);
		_noiseSource = Source("Sound_Noises", null, false);
		_noiseSource.volume = 1f;
		Evaluate(0f);
		LoadingScreen.HideAndDestroy(); // from the menu it comes from under the curtain
	}

	private void Update()
	{
		if (_done)
			return;
		if (SkipPressed())
		{
			Finish();
			return;
		}
		SkipButton();
		Hear(_time);
		float before = _time;
		_time += Time.deltaTime;
		foreach (var noise in _noises)
			if (noise.Clip != null && noise.Time >= before && noise.Time < _time)
				_noiseSource.PlayOneShot(noise.Clip, noise.Volume);
		if (_time >= Duration)
			Finish();
	}

	private void LateUpdate()
	{
		if (!_done)
			Evaluate(_time);
	}

	/// <summary>Straight to a moment (recorder, tests).</summary>
	public void Jump(float time) => _time = Mathf.Clamp(time, 0f, Duration - 0.01f);

	private static bool SkipPressed()
	{
		var keys = Keyboard.current;
		var pad = Gamepad.current;
		return keys != null && (keys.escapeKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame) ||
		       pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
	}

	// Mouse and touch: a press anywhere brings the button up for a while.
	private void SkipButton()
	{
		const float shown = 4f;
		var pointer = Pointer.current;
		if (pointer != null && pointer.press.wasPressedThisFrame)
		{
			_skipTime = shown;
			if (_skip == null)
			{
				if (EventSystem.current == null)
					new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
				var go = new GameObject("SkipUi");
				var canvas = go.AddComponent<Canvas>();
				canvas.renderMode = RenderMode.ScreenSpaceOverlay;
				go.AddComponent<GraphicRaycaster>();
				NeonUi.Scaler(go);
				var size = new Vector2(260f, 64f);
				_skip = NeonUi.Button(go.transform, "Skip", "ПРОПУСТИТЬ", NeonButton.Variant.Secondary, size, Finish);
				NeonUi.Place((RectTransform)_skip.transform, Vector2.one, Vector2.one, new Vector2(-48f, -40f), size);
				SafeAreaInset.Attach(_skip);
			}
			_skip.gameObject.SetActive(true);
		}
		if (_skip == null || !_skip.gameObject.activeSelf)
			return;
		_skipTime -= Time.unscaledDeltaTime;
		if (_skipTime <= 0f)
			_skip.gameObject.SetActive(false);
	}

	private void Finish()
	{
		if (_done)
			return;
		_done = true;
		if (_beforeLevel)
		{
			PlayerPrefs.SetInt(SeenKey(gameObject.scene.name), 1);
			PlayerPrefs.Save();
			LevelLauncher.AfterCutscene(gameObject.scene.name);
			return;
		}
		Time.timeScale = 1f;
		SceneManager.LoadScene(ECS.PauseMenuSystem.MainMenuScene);
	}

	// ------------------------------------------------------------------ picture

	private static readonly int CutsceneTime = Shader.PropertyToID("_CutsceneTime");

	public void Evaluate(float time)
	{
		if (_shots.Length == 0)
			return;
		Shader.SetGlobalFloat(CutsceneTime, time); // for what is drawn by the time (Crowds/Wiped Glass)
		int index = 0;
		float start = 0f;
		while (index < _shots.Length - 1 && time >= start + _shots[index].Duration)
			start += _shots[index++].Duration;
		var shot = _shots[index];
		float t = Mathf.Clamp01((time - start) / shot.Duration);
		float ease = Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), 0.6f);

		foreach (var s in _shots)
			if (s.Hidden != null)
				s.Hidden.SetActive(s.Hidden != shot.Hidden);
		SetLight(shot.Outside, time);
		if (_flash != null)
			_flash.Evaluate(time);
		if (_tv != null)
			_tv.Evaluate(time);
		foreach (var mover in _movers)
			if (mover != null)
				mover.Evaluate(time);
		foreach (var actor in _actors)
			if (actor != null && actor.isActiveAndEnabled)
				actor.Evaluate(time, _tv != null ? _tv.Press(time) : 0f);

		float Wander(float seed) => (Mathf.PerlinNoise(time * 0.45f, seed) - 0.5f) * 2f * shot.Sway;
		var view = _camera.transform;
		view.SetPositionAndRotation(Vector3.Lerp(shot.From.position, shot.To.position, ease),
			Quaternion.Slerp(shot.From.rotation, shot.To.rotation, ease) * Quaternion.Euler(Wander(index + 0.3f), Wander(index + 40.7f), Wander(index + 80.1f) * 0.4f));
		_camera.fieldOfView = Mathf.Lerp(shot.FovFrom, shot.FovTo, ease);
		if (_exhaust != null && shot.Outside)
			_exhaust.Evaluate(time, view);
		foreach (var breath in _breaths)
			if (breath != null)
				breath.Evaluate(time, view);
		if (_board != null)
			_board.Evaluate(time);
		if (_lamps != null)
			_lamps.Evaluate(time, view);
		if (_drip != null && !shot.Outside)
			_drip.Evaluate(time);
		if (_focus != null && shot.Focus != null)
			_focus.focusDistance.Override(Mathf.Max(0.2f, Vector3.Dot(shot.Focus.position - view.position, view.forward)));

		if (_veil != null)
		{
			float total = Duration;
			bool end = time > total * 0.5f;
			float alpha = end ? Mathf.SmoothStep(0f, 1f, 1f - (total - 0.25f - time) / _fadeOut) : 1f - Mathf.SmoothStep(0f, 1f, (time - _hold) / _fadeIn);
			foreach (float dip in _dips) // half a second, black in the middle
				if (Mathf.Abs(time - dip) < 0.32f)
					(alpha, end) = (Mathf.Max(alpha, Mathf.SmoothStep(0f, 1f, (0.32f - Mathf.Abs(time - dip)) / 0.22f)), true);
			const float blackoutFade = 0.4f;
			foreach (var black in _blackouts)
			{
				float away = Mathf.Max(black.x - time, time - black.y);
				if (away < blackoutFade)
					(alpha, end) = (Mathf.Max(alpha, Mathf.SmoothStep(0f, 1f, 1f - away / blackoutFade)), true);
			}
			_veil.color = NeonPalette.WithAlpha(end ? Color.black : _fadeFrom, alpha);
			_veil.enabled = alpha > 0f;
			Subtitle(time);
			_caption.alpha = Mathf.Clamp01(Mathf.Min((time - _titleTime.x) / 0.5f, (_titleTime.y - time) / 0.35f));
		}
	}

	// The language picked in the main menu (GameLanguage); the rest of the game isn't translated yet.
	private static string Local(string ru, string en) => GameLanguage.Current == "en" && !string.IsNullOrEmpty(en) ? en : ru;

	private void Subtitle(float time)
	{
		int index = -1;
		for (int i = 0; i < _lines.Length; i++)
			if (time >= _lines[i].From && time < _lines[i].To)
				index = i;
		if (index < 0)
		{
			_subtitle.alpha = 0f;
			return;
		}
		var line = _lines[index];
		if (index != _line)
		{
			_line = index;
			_speaker.Text = Local(line.Speaker, line.SpeakerEn);
			_speaker.color = line.Color;
			string words = Local(line.Text, line.TextEn);
			_words.Text = words;
			// Two rows of words need a taller plate, or they run into the name.
			float row = words.Length > 60 ? 48f : 0f;
			_words.rectTransform.sizeDelta = new Vector2(1460f, 58f + row);
			((RectTransform)_subtitle.transform).sizeDelta = new Vector2(1500f, 132f + row);
		}
		_subtitle.alpha = Mathf.Clamp01(Mathf.Min((time - line.From) / 0.15f, (line.To - time) / 0.15f));
	}

	private void SetLight(bool outside, float time)
	{
		if (_outside != null)
			_outside.SetActive(outside);
		if (_inside != null)
			_inside.SetActive(!outside);
		if (_moon != null)
			_moon.enabled = outside && time >= _earlier.Until;
		RenderSettings.fog = outside;
		RenderSettings.ambientMode = AmbientMode.Trilight;
		RenderSettings.ambientSkyColor = outside ? _outsideSky : _insideAmbient;
		RenderSettings.ambientEquatorColor = outside ? _outsideEquator : _insideAmbient;
		RenderSettings.ambientGroundColor = outside ? _outsideGround : _insideAmbient * 0.6f;
		_camera.clearFlags = outside ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
		if (_earlier.Until <= 0f)
			return;
		bool earlier = time < _earlier.Until;
		RenderSettings.skybox = earlier ? _earlier.Skybox : _earlier.SkyboxAfter;
		RenderSettings.fogColor = earlier ? _earlier.Fog : _earlier.FogAfter;
		if (_earlier.Sun != null)
			_earlier.Sun.enabled = outside && earlier;
		if (!outside || !earlier)
			return;
		RenderSettings.ambientSkyColor = _earlier.Sky;
		RenderSettings.ambientEquatorColor = _earlier.Equator;
		RenderSettings.ambientGroundColor = _earlier.Ground;
	}

	// ------------------------------------------------------------------ sound

	/// <summary>Whether the moment is seen from the street.</summary>
	public bool IsOutside(float time)
	{
		float start = 0f;
		foreach (var s in _shots)
		{
			if (time < start + s.Duration)
				return s.Outside;
			start += s.Duration;
		}
		return false;
	}

	private void Hear(float time)
	{
		bool outside = IsOutside(time);
		float end = Mathf.Clamp01((Duration - 0.1f - time) / _fadeOut), inside = outside ? _muffledVolume : 1f;
		int index = _tv != null ? _tv.At(time) : -1;
		bool noise = _tv != null && index < 0 || index >= 0 && _tv.Channels[index].Picture == null;
		if (index != _heard)
		{
			_heard = index;
			_tvSource.Stop();
			if (!noise && _tv.Channels[index].Sound != null)
			{
				_tvSource.clip = _tv.Channels[index].Sound;
				_tvSource.Play();
			}
			if (index > 0 && _switchSound != null)
				_switchSource.PlayOneShot(_switchSound);
		}
		_tvSource.volume = _tvVolume * inside * end;
		_switchSource.volume = _switchVolume * inside * end;
		_staticSource.volume = noise ? _staticVolume * inside * Mathf.Clamp01((time - _hold) / _fadeIn) : 0f;
		_muffle.cutoffFrequency = outside ? _muffledCutoff : 22000f;
		_nightSource.volume = Mathf.MoveTowards(_nightSource.volume, outside ? _nightVolume : _nightVolume * 0.08f * end, Time.deltaTime * 2.5f);
	}

	// ------------------------------------------------------------------ caption, veil

	private void BuildUi()
	{
		var go = new GameObject("CutsceneUi");
		go.transform.SetParent(transform, false);
		var canvas = go.AddComponent<Canvas>();
		// An own camera on top of the picture: no depth of field and bloom on the caption, and the recorder gets it too.
		int layer = LayerMask.NameToLayer("UI");
		var ui = new GameObject("CutsceneUiCamera").AddComponent<Camera>();
		ui.transform.SetParent(transform, false);
		ui.orthographic = true;
		ui.orthographicSize = 5f;
		ui.cullingMask = 1 << layer;
		ui.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
		_camera.GetUniversalAdditionalCameraData().cameraStack.Add(ui);
		_camera.cullingMask &= ~(1 << layer);
		canvas.renderMode = RenderMode.ScreenSpaceCamera;
		canvas.worldCamera = ui;
		canvas.planeDistance = 10f;
		NeonUi.Scaler(go);
		var caption = new GameObject("Caption", typeof(RectTransform));
		caption.transform.SetParent(go.transform, false);
		NeonUi.Stretch((RectTransform)caption.transform, 0f);
		_caption = caption.AddComponent<CanvasGroup>();
		var plate = new GameObject("Plate", typeof(RectTransform)).AddComponent<Image>();
		plate.transform.SetParent(caption.transform, false);
		plate.color = new Color(0f, 0f, 0f, 0.72f);
		var center = new Vector2(0.5f, 0.5f);
		NeonUi.Place(plate.rectTransform, center, center, Vector2.zero, new Vector2(1120f, 120f));
		var label = NeonUi.Label("Text", caption.transform, Local(_title, _titleEn), NeonFont.Display, 54f, Color.white);
		NeonUi.Stretch(label.rectTransform, 0f);

		var subtitle = new GameObject("Subtitle", typeof(RectTransform));
		subtitle.transform.SetParent(go.transform, false);
		var low = new Vector2(0.5f, 0f);
		NeonUi.Place((RectTransform)subtitle.transform, low, low, new Vector2(0f, 46f), new Vector2(1500f, 132f));
		_subtitle = subtitle.AddComponent<CanvasGroup>();
		_subtitle.alpha = 0f;
		var shade = new GameObject("Shade", typeof(RectTransform)).AddComponent<Image>();
		shade.transform.SetParent(subtitle.transform, false);
		shade.color = new Color(0f, 0f, 0f, 0.55f);
		NeonUi.Stretch(shade.rectTransform, 0f);
		var top = new Vector2(0.5f, 1f);
		_speaker = NeonUi.Label("Speaker", subtitle.transform, string.Empty, NeonFont.Display, 26f, Color.white);
		NeonUi.Place(_speaker.rectTransform, top, top, new Vector2(0f, -12f), new Vector2(1460f, 34f));
		_words = NeonUi.Label("Words", subtitle.transform, string.Empty, NeonFont.Text, 40f, Color.white);
		NeonUi.Place(_words.rectTransform, top, top, new Vector2(0f, -54f), new Vector2(1460f, 58f));

		_veil = new GameObject("Veil", typeof(RectTransform)).AddComponent<Image>();
		_veil.transform.SetParent(go.transform, false);
		_veil.raycastTarget = false;
		NeonUi.Stretch(_veil.rectTransform, -20f);
		if (_titleOverVeil)
			_caption.transform.SetAsLastSibling();
		foreach (var t in go.GetComponentsInChildren<Transform>(true))
			t.gameObject.layer = layer;
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		if (Application.isPlaying || !isActiveAndEnabled || _camera == null)
			return;
		UnityEditor.EditorApplication.delayCall += () =>
		{
			if (this != null && !Application.isPlaying && gameObject.scene.isLoaded)
				Evaluate(Mathf.Min(_preview, Duration - 0.01f));
		};
	}
#endif
}
