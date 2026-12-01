using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Live frosted glass for a screen whose background keeps moving (the main menu's 3D backdrop). The scene camera
/// renders into a texture instead of the screen; a full-screen RawImage on a bottom canvas (sorting order −1000)
/// shows it, and a tiny "presenter" camera (culling mask Nothing) owns the back buffer so the overlay UI still draws.
/// Every frame the scene texture is blurred into <see cref="Blurred"/> (1/4 res, <see cref="FrostGlass.BlurInto"/>):
/// <see cref="FrostGlassPanel"/>s attached with <c>live: true</c> read it, so the glass follows the moving world
/// without ever containing the UI itself. One frame of latency — invisible at this blur strength.
/// </summary>
[RequireComponent(typeof(Camera))]
public sealed class FrostGlassFeed : MonoBehaviour
{
	private const int BackdropSortingOrder = -1000;

	[SerializeField, Range(1, 4), Tooltip("Re-blur every N frames (1 = every frame).")]
	private int _blurInterval = 1;

	public static FrostGlassFeed Current { get; private set; }

	/// <summary>Blurred copy of the scene (1/4 screen); null until the first frame or without the blur shader.</summary>
	public RenderTexture Blurred => _blurValid ? _blurred : null;

	private Camera _camera;
	private Camera _presenter;
	private RenderTexture _scene;
	private RenderTexture _blurred;
	private RawImage _screen;
	private GameObject _screenCanvas;
	private bool _blurValid;
	private int _width, _height;

	private void OnEnable()
	{
		Current = this;
		_camera = GetComponent<Camera>();
		EnsurePresenter();
		EnsureScreen();
		Resize();
	}

	private void OnDisable()
	{
		if (Current == this)
			Current = null;
		if (_camera != null)
			_camera.targetTexture = null;
		if (_screen != null)
			_screen.texture = null;
		ReleaseTextures();
		if (_presenter != null)
			_presenter.enabled = false;
		if (_screenCanvas != null)
			_screenCanvas.SetActive(false);
	}

	private void OnDestroy()
	{
		if (_presenter != null)
			Destroy(_presenter.gameObject);
		if (_screenCanvas != null)
			Destroy(_screenCanvas);
	}

	private void LateUpdate()
	{
		if (Screen.width != _width || Screen.height != _height)
			Resize();
		// The scene texture holds the previous frame here (the camera renders after LateUpdate).
		if (_scene != null && _blurred != null && _scene.IsCreated() && Time.frameCount % _blurInterval == 0)
			_blurValid = FrostGlass.BlurInto(_scene, _blurred);
	}

	private void Resize()
	{
		_width = Mathf.Max(1, Screen.width);
		_height = Mathf.Max(1, Screen.height);
		_camera.targetTexture = null;
		ReleaseTextures();

		_scene = new RenderTexture(_width, _height, 24, RenderTextureFormat.ARGB32)
		{
			name = "MenuBackdropScene",
			antiAliasing = 1,
		};
		_scene.Create();
		_blurred = new RenderTexture(Mathf.Max(1, _width / 4), Mathf.Max(1, _height / 4), 0, RenderTextureFormat.ARGB32)
		{
			name = "MenuBackdropBlur",
			wrapMode = TextureWrapMode.Clamp,
		};
		_blurred.Create();
		_blurValid = false;
		_camera.targetTexture = _scene;
		if (_screen != null)
			_screen.texture = _scene;
		if (_presenter != null)
			_presenter.enabled = true;
		if (_screenCanvas != null)
			_screenCanvas.SetActive(true);
	}

	private void ReleaseTextures()
	{
		_blurValid = false;
		if (_scene != null)
		{
			_scene.Release();
			Destroy(_scene);
			_scene = null;
		}
		if (_blurred != null)
		{
			_blurred.Release();
			Destroy(_blurred);
			_blurred = null;
		}
	}

	// A camera that draws nothing but owns the screen: with the scene camera rendering into a texture, URP would
	// otherwise have no camera targeting the display.
	private void EnsurePresenter()
	{
		if (_presenter != null)
			return;
		var go = new GameObject("FrostGlassPresenter");
		go.transform.SetParent(transform, false);
		_presenter = go.AddComponent<Camera>();
		_presenter.cullingMask = 0;
		_presenter.clearFlags = CameraClearFlags.SolidColor;
		_presenter.backgroundColor = Color.black;
		_presenter.depth = _camera.depth + 1f;
		_presenter.useOcclusionCulling = false;
		_presenter.allowHDR = false;
		_presenter.allowMSAA = false;
		var data = go.AddComponent<UniversalAdditionalCameraData>();
		data.renderPostProcessing = false;
		data.renderShadows = false;
		data.requiresColorOption = CameraOverrideOption.Off;
		data.requiresDepthOption = CameraOverrideOption.Off;
	}

	private void EnsureScreen()
	{
		if (_screenCanvas != null)
			return;
		_screenCanvas = new GameObject("FrostGlassBackdrop");
		_screenCanvas.transform.SetParent(transform, false);
		var canvas = _screenCanvas.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = BackdropSortingOrder;
		var go = new GameObject("Scene", typeof(RectTransform));
		go.transform.SetParent(_screenCanvas.transform, false);
		_screen = go.AddComponent<RawImage>();
		_screen.raycastTarget = false;
		var rect = _screen.rectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = rect.offsetMax = Vector2.zero;
	}
}
