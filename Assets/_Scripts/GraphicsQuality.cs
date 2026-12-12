using System;
using Game.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum GraphicsLevel
{
	Low,
	Medium,
	High
}

/// <summary>
/// The player's graphics quality (Settings ▸ Графика, <see cref="GameSettings.Graphics"/>) and what it means
/// (Docs/GraphicsQuality.md). Only things that were measured to matter on a weak phone (Docs/MobilePerf.md):
/// how blood stains are drawn, light ranges, the frame rate cap, the render scale and post-processing; not texture
/// sizes or shadows, which gave nothing. The level is chosen in the main menu; a match reads it as it loads.
/// </summary>
public static class GraphicsQuality
{
	private const float LowLightRange = 0.4f;

	private static GraphicsLevel? s_override;
	private static UniversalRenderPipelineAsset s_pipeline;
	private static float s_pipelineScale;

	public static GraphicsLevel Level => s_override ?? GameSettings.Graphics;

	/// <summary>Bench A/B (DevPerfOverrides <c>flatblood=0|1</c>); null = by the level.</summary>
	public static bool? FlatBloodOverride
	{
		get => s_flatBloodOverride;
		set
		{
			s_flatBloodOverride = value;
			ApplyDecalPass();
		}
	}
	private static bool? s_flatBloodOverride;

	/// <summary>Blood stains as flat quads in one mesh (<see cref="FlatDecals"/>) instead of URP projectors.</summary>
	public static bool FlatBlood => FlatBloodOverride ?? Level == GraphicsLevel.Low;

	/// <summary>The full (desktop) stain count and lifetime of DecalsConfigHolder instead of the reduced ones.</summary>
	public static bool FullDecalBudget => Level == GraphicsLevel.High;

	/// <summary>Frame rate cap in a match. Low: a steady 30 instead of jumping between 20 and 40.</summary>
	public static int FrameRate => Level == GraphicsLevel.Low ? 30 : 60;

	/// <summary>Multiplier of point/spot light ranges; <paramref name="mobile"/> = the level's own value for phones.</summary>
	public static float LightRange(float mobile) => Level switch
	{
		GraphicsLevel.High => 1f,
		GraphicsLevel.Medium => Application.isMobilePlatform ? mobile : 1f,
		_ => Mathf.Min(mobile, LowLightRange),
	};

	// Phones: the pipeline asset's 0.8 is the middle. Desktop: full, only Low gives some up.
	private static float RenderScale(float asset) => Application.isMobilePlatform
		? Level switch { GraphicsLevel.Low => asset * 0.875f, GraphicsLevel.Medium => asset, _ => 1f }
		: Level == GraphicsLevel.Low ? asset * 0.75f : asset;

	/// <summary>
	/// The level until the player picks one. Weak and old GPUs get Low. Nothing gets High by itself on a phone: no
	/// strong phone has been measured yet.
	/// </summary>
	public static GraphicsLevel Detect() => Application.isMobilePlatform
		? IsWeak(SystemInfo.graphicsDeviceName) ? GraphicsLevel.Low : GraphicsLevel.Medium
		: GraphicsLevel.High;

	// "Mali-G52 MC2", "Adreno (TM) 610", "PowerVR Rogue GE8320".
	internal static bool IsWeak(string gpu)
	{
		if (string.IsNullOrEmpty(gpu))
			return false;
		if (gpu.IndexOf("PowerVR Rogue", StringComparison.OrdinalIgnoreCase) >= 0)
			return true;
		int mali = gpu.IndexOf("Mali-", StringComparison.OrdinalIgnoreCase);
		if (mali >= 0)
		{
			string model = gpu.Substring(mali + 5);
			if (!model.StartsWith("G", StringComparison.OrdinalIgnoreCase))
				return true; // Mali-T…, Mali-4xx
			int number = FirstNumber(model);
			return number is 31 or 51 or 52 or 57 or 71 or 72; // G310/G610/G710… are three digits
		}
		return gpu.IndexOf("Adreno", StringComparison.OrdinalIgnoreCase) >= 0 && FirstNumber(gpu) is > 0 and < 620;
	}

	private static int FirstNumber(string text)
	{
		int value = 0;
		bool any = false;
		foreach (char c in text)
		{
			if (c is >= '0' and <= '9')
			{
				value = value * 10 + (c - '0');
				any = true;
			}
			else if (any)
				break;
		}
		return any ? value : -1;
	}

	/// <summary>The benchmark's level for this run; nothing is saved. Null = the player's again.</summary>
	public static void Override(GraphicsLevel? level)
	{
		s_override = level;
		Apply();
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Init()
	{
		GameSettings.Changed -= Apply;
		GameSettings.Changed += Apply;
		Apply();
	}

	// --- The URP decal pass. It draws the whole scene once more (depth + normals) and into extra full-screen targets, even
	// with no decal in sight: 5-10 ms on a Mali-G52. With flat stains a match has no projectors, so its camera goes to the
	// pipeline's second renderer, Mobile_Renderer_NoDecals. A renderer of its own rather than switching the feature off:
	// only then does the build keep the shader variants without decals (without them every floor is black). The PC
	// pipeline has one renderer and keeps the pass.
	private const int NoDecalsRenderer = 1;
	private static bool s_inMatch;

	/// <summary>EntryPoint: a match starts / ends (the main menu keeps its projectors).</summary>
	public static void SetInMatch(bool inMatch)
	{
		s_inMatch = inMatch;
		if (inMatch)
			ApplyDecalPass();
	}

	private static void ApplyDecalPass()
	{
		if (s_inMatch)
			SetDecalPass(!FlatBlood);
	}

	/// <summary>Whether the game camera draws with the decal pass (the first renderer).</summary>
	public static bool DecalPass { get; private set; } = true;

	internal static void SetDecalPass(bool on)
	{
		var camera = Camera.main;
		if (camera == null || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp ||
		    urp.rendererDataList.Length <= NoDecalsRenderer)
			return;
		DecalPass = on;
		camera.GetUniversalAdditionalCameraData().SetRenderer(on ? 0 : NoDecalsRenderer);
		if (on)
			return;
		// The pass switches these on and never off again; left on, the shaders read decal textures that aren't there.
		Shader.DisableKeyword("_DBUFFER_MRT1");
		Shader.DisableKeyword("_DBUFFER_MRT2");
		Shader.DisableKeyword("_DBUFFER_MRT3");
		Shader.DisableKeyword("_DECAL_LAYERS");
	}

	// What isn't read at the start of a match. Not in the Editor: it would change the pipeline asset on disk.
	private static void Apply()
	{
		MobileRenderDefaults.GamePostProcessing = Level == GraphicsLevel.High;
		ApplyDecalPass();
		if (Application.isEditor || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp)
			return;
		if (s_pipeline != urp)
		{
			s_pipeline = urp;
			s_pipelineScale = urp.renderScale;
		}
		float scale = RenderScale(s_pipelineScale);
		if (!Mathf.Approximately(urp.renderScale, scale))
			urp.renderScale = scale;
	}
}
