using UnityEngine;

/// <summary>
/// Frosted glass for UI panels. <see cref="CaptureBlurred"/> grabs the current screen once, downsamples it ×4 and
/// blurs it with a 3-level dual-Kawase chain (<c>Resources/Shaders/UIFrostBlur.shader</c>); the result is shown in a
/// RawImage whose uvRect is the panel's screen rect, so the glass shows exactly what lies behind it.
/// Used by the pause menu (built at runtime) and, through <see cref="FrostGlassPanel"/>, by the prefab win/fail windows.
/// The snapshot is taken once: the world behind it may keep moving (win/fail don't freeze it), the blurred glass
/// just doesn't follow — at this blur strength that reads fine.
/// The main menu's glass is live instead: <see cref="FrostGlassFeed"/> renders the 3D backdrop into a texture and
/// re-blurs it every frame with <see cref="BlurInto"/>.
/// </summary>
public static class FrostGlass
{
	/// <summary>Glass tint over the blur — the neon panel colour (NeonPalette.GlassTint).</summary>
	public static readonly Color DefaultTint = NeonPalette.GlassTint;

	private const int Downsample = 4;
	private const int Iterations = 3;
	private const string ShaderPath = "Shaders/UIFrostBlur";
	private static readonly int OffsetId = Shader.PropertyToID("_Offset");
	private static Material _material;
	private static bool _unsupported;

	/// <summary>
	/// Blurred copy of the screen as it is right now. Call at the end of a frame (WaitForEndOfFrame), with the UI that
	/// should not be in the snapshot hidden. Null if the blur shader is missing/unsupported. Release with <see cref="Release"/>.
	/// </summary>
	public static RenderTexture CaptureBlurred(string name)
	{
		if (!EnsureMaterial())
			return null;

		int width = Mathf.Max(1, Screen.width);
		int height = Mathf.Max(1, Screen.height);
		var screen = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
		ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);

		int w = Mathf.Max(1, width / Downsample);
		int h = Mathf.Max(1, height / Downsample);
		var chain = new RenderTexture[Iterations + 1];
		chain[0] = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
		// The capture is upside down where UV starts at the top (D3D/Metal/Vulkan).
		if (SystemInfo.graphicsUVStartsAtTop)
			Graphics.Blit(screen, chain[0], new Vector2(1f, -1f), new Vector2(0f, 1f));
		else
			Graphics.Blit(screen, chain[0]);
		RenderTexture.ReleaseTemporary(screen);

		// Down chain (each half size), then back up: a wide, smooth blur for a handful of tiny blits.
		_material.SetFloat(OffsetId, 1f);
		for (int i = 1; i <= Iterations; i++)
		{
			chain[i] = RenderTexture.GetTemporary(Mathf.Max(1, w >> i), Mathf.Max(1, h >> i), 0, RenderTextureFormat.ARGB32);
			Graphics.Blit(chain[i - 1], chain[i], _material, 0);
		}

		var result = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = name };
		_material.SetFloat(OffsetId, 0.5f);
		for (int i = Iterations; i >= 1; i--)
			Graphics.Blit(chain[i], i == 1 ? result : chain[i - 1], _material, 1);
		for (int i = 0; i <= Iterations; i++)
			RenderTexture.ReleaseTemporary(chain[i]);
		return result;
	}

	/// <summary>
	/// Blurs <paramref name="source"/> (any size, right side up — e.g. a camera's target texture) into
	/// <paramref name="target"/> (normally 1/4 of the source). The first steps are Kawase downsamples from the full
	/// source, not a plain 4× blit, so a moving scene doesn't shimmer. False if the blur shader is unavailable.
	/// </summary>
	public static bool BlurInto(Texture source, RenderTexture target, int extraLevels = 3)
	{
		if (source == null || target == null || !EnsureMaterial())
			return false;

		// Down: source → 1/2 → … → target size (1/4) → extraLevels more halvings; up: back to target.
		int levels = 2 + Mathf.Max(0, extraLevels);
		var chain = new RenderTexture[levels + 1];
		int w = source.width, h = source.height;
		_material.SetFloat(OffsetId, 1f);
		Texture previous = source;
		for (int i = 1; i <= levels; i++)
		{
			w = Mathf.Max(1, w >> 1);
			h = Mathf.Max(1, h >> 1);
			chain[i] = RenderTexture.GetTemporary(w, h, 0, target.format);
			Graphics.Blit(previous, chain[i], _material, 0);
			previous = chain[i];
		}

		_material.SetFloat(OffsetId, 0.5f);
		for (int i = levels; i > 2; i--)
			Graphics.Blit(chain[i], i == 3 ? target : chain[i - 1], _material, 1);
		if (levels <= 2)
			Graphics.Blit(chain[levels], target);
		for (int i = 1; i <= levels; i++)
			RenderTexture.ReleaseTemporary(chain[i]);
		return true;
	}

	public static void Release(ref RenderTexture texture)
	{
		if (texture == null)
			return;
		texture.Release();
		Object.Destroy(texture);
		texture = null;
	}

	/// <summary>The rect's screen area as 0..1 UVs (for RawImage.uvRect over a full-screen snapshot).</summary>
	public static Rect ScreenUv(RectTransform rect, bool forceCanvasUpdate = true)
	{
		if (forceCanvasUpdate)
			Canvas.ForceUpdateCanvases();
		var canvas = rect.GetComponentInParent<Canvas>();
		var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
		var corners = new Vector3[4];
		rect.GetWorldCorners(corners);
		Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
		Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
		// Camera-space canvases measure in the camera's pixels (equal to the screen unless it renders into a texture).
		float sw = Mathf.Max(1, camera != null ? camera.pixelWidth : Screen.width);
		float sh = Mathf.Max(1, camera != null ? camera.pixelHeight : Screen.height);
		return Rect.MinMaxRect(min.x / sw, min.y / sh, max.x / sw, max.y / sh);
	}

	private static bool EnsureMaterial()
	{
		if (_material != null)
			return true;
		if (_unsupported)
			return false;
		var shader = Resources.Load<Shader>(ShaderPath);
		if (shader == null || !shader.isSupported)
		{
			_unsupported = true;
			return false;
		}
		_material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
		return true;
	}
}
