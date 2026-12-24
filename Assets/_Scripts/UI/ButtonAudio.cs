using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Menu feedback survives the scene change triggered by a click.
[DisallowMultipleComponent]
public sealed class ButtonAudio : MonoBehaviour, IPointerEnterHandler, ISelectHandler
{
	private static AudioSource _source;
	private static AudioClip _primary, _secondary, _back, _hover;
	private static float _nextHover;
	private Button _button;
	private NeonButton _neon;
	private bool _cancel;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Register()
	{
		_nextHover = 0;
		SceneManager.sceneLoaded -= BindScene;
		SceneManager.sceneLoaded += BindScene;
	}

	private static void BindScene(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
	{
		foreach (var root in scene.GetRootGameObjects())
			foreach (var button in root.GetComponentsInChildren<Button>(true))
				Attach(button);
	}

	public static void Attach(Button button)
	{
		if (Application.isPlaying && button && !button.TryGetComponent<ButtonAudio>(out _))
			button.gameObject.AddComponent<ButtonAudio>();
	}

	private void Awake()
	{
		_button = GetComponent<Button>();
		_neon = GetComponent<NeonButton>();
		string key = name.ToLowerInvariant();
		_cancel = key.Contains("cancel") || key.Contains("back") || key.Contains("close") || key.Contains("quit");
		_button.onClick.AddListener(Click);
	}

	private static void EnsureSource()
	{
		if (_source) return;
		var root = new GameObject("Button feedback");
		DontDestroyOnLoad(root);
		_source = root.AddComponent<AudioSource>();
		_source.playOnAwake = false;
		_source.ignoreListenerPause = true;
		_primary = Resources.Load<AudioClip>("InterfaceAudio/ui_a");
		_secondary = Resources.Load<AudioClip>("InterfaceAudio/ui_b");
		_back = Resources.Load<AudioClip>("InterfaceAudio/cancel");
		_hover = Resources.Load<AudioClip>("InterfaceAudio/hover");
	}

	private void Click()
	{
		EnsureSource();
		var variant = _neon ? _neon.Kind : NeonButton.Variant.Secondary;
		var clip = _cancel || variant == NeonButton.Variant.Ghost ? _back :
			variant == NeonButton.Variant.Primary || variant == NeonButton.Variant.Accent ? _primary : _secondary;
		if (clip) _source.PlayOneShot(clip, 0.52f);
	}

	private void Hover()
	{
		if (!_button.IsInteractable() || Time.unscaledTime < _nextHover) return;
		_nextHover = Time.unscaledTime + 0.08f;
		EnsureSource();
		if (_hover) _source.PlayOneShot(_hover, 0.22f);
	}

	public void OnPointerEnter(PointerEventData e)
	{
		if (e is UnityEngine.InputSystem.UI.ExtendedPointerEventData data &&
		    data.pointerType == UnityEngine.InputSystem.UI.UIPointerType.Touch) return;
		Hover();
	}

	public void OnSelect(BaseEventData e)
	{
		if (e is AxisEventData) Hover();
	}

	private void OnDestroy()
	{
		if (_button) _button.onClick.RemoveListener(Click);
	}
}
