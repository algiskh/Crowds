using System;
using UnityEngine;

namespace Game.Settings
{
	// Player options that aren't key bindings (Settings ▸ Gameplay / Graphics). Docs/SettingsMenuFeature.md.
	// Stored as plain key/value pairs behind IGameSettingsStore (PlayerPrefs by default), so they can later move to a
	// file / cloud save by swapping the store, the same way ControlSettings does for bindings.
	public interface IGameSettingsStore
	{
		bool HasKey(string key);
		int GetInt(string key, int fallback);
		void SetInt(string key, int value);
		void Flush();
	}

	public class PlayerPrefsGameSettingsStore : IGameSettingsStore
	{
		public bool HasKey(string key) => PlayerPrefs.HasKey(key);
		public int GetInt(string key, int fallback) => PlayerPrefs.GetInt(key, fallback);
		public void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
		public void Flush() => PlayerPrefs.Save();
	}

	public static class GameSettings
	{
		private const string AutoAimKey = "settings.gameplay.autoAim.v1";
		private const string AutoFireKey = "settings.gameplay.autoFire.v1";
		private const string VibrationKey = "settings.gameplay.vibration.v1";
		private const string DifficultyKey = "settings.gameplay.difficulty.v1";
		private const string GraphicsKey = "settings.graphics.quality.v1";
		private const string CameraDistanceKey = "settings.camera.distanceStep.v1";
		private const string CameraTiltKey = "settings.camera.tiltStep.v1";

		/// <summary>Camera distance steps (−/+ in the settings): <see cref="CameraDistanceStepPercent"/> % each.</summary>
		public const int CameraDistanceMin = -5, CameraDistanceMax = 3;
		public const int CameraDistanceStepPercent = 5;
		/// <summary>Camera tilt steps: <see cref="CameraTiltStepDegrees"/>° each, + = steeper (closer to top-down).</summary>
		public const int CameraTiltMin = -3, CameraTiltMax = 6;
		public const float CameraTiltStepDegrees = 4f;

		private static IGameSettingsStore s_store = new PlayerPrefsGameSettingsStore();
		private static bool? s_autoAim;
		private static int? s_autoFire;
		private static int? s_vibration;
		private static int? s_difficulty;
		private static int? s_graphics;
		private static int? s_cameraDistance;
		private static int? s_cameraTilt;

		/// <summary>Raised after any option changes (UI rows refresh, gameplay may react).</summary>
		public static event Action Changed;

		/// <summary>Bumped on every change: per-frame readers (ECS.CameraViewSystem) compare it instead of subscribing.</summary>
		public static int Version { get; private set; }

		public static void SetStore(IGameSettingsStore store)
		{
			s_store = store ?? new PlayerPrefsGameSettingsStore();
			s_autoAim = null;
			s_autoFire = null;
			s_vibration = null;
			s_difficulty = null;
			s_graphics = null;
			s_cameraDistance = null;
			s_cameraTilt = null;
			RaiseChanged();
		}

		private static void RaiseChanged()
		{
			Version++;
			Changed?.Invoke();
		}

		/// <summary>
		/// Auto-aim (ECS.AutoAimSystem): the gun turns to the best visible enemy by itself. Until the player picks a
		/// value it defaults to on for touch platforms (the mobile port has no mouse) and off on desktop.
		/// Cached: AutoAimSystem reads it every frame.
		/// </summary>
		public static bool AutoAim
		{
			get
			{
				s_autoAim ??= s_store.HasKey(AutoAimKey)
					? s_store.GetInt(AutoAimKey, 0) != 0
					: AutoAimDefault;
				return s_autoAim.Value;
			}
			set
			{
				if (s_autoAim == value && s_store.HasKey(AutoAimKey))
					return;
				s_autoAim = value;
				s_store.SetInt(AutoAimKey, value ? 1 : 0);
				s_store.Flush();
				RaiseChanged();
			}
		}

		/// <summary>
		/// Auto-fire with the on-screen controls: shoots by itself while auto-aim has an enemy on the barrel line
		/// (InputSystem, AutoAimComponent.CanFire). On by default; needs <see cref="AutoAim"/>.
		/// </summary>
		public static bool AutoFire
		{
			get => (s_autoFire ??= s_store.GetInt(AutoFireKey, 1)) != 0;
			set => SetInt(AutoFireKey, ref s_autoFire, value ? 1 : 0);
		}

		/// <summary>Phone vibration on hits and explosions (<see cref="Haptics"/>). On by default.</summary>
		public static bool Vibration
		{
			get => (s_vibration ??= s_store.GetInt(VibrationKey, 1)) != 0;
			set => SetInt(VibrationKey, ref s_vibration, value ? 1 : 0);
		}

		/// <summary>
		/// Difficulty; what it changes: <see cref="DifficultyRules"/>. Until the player picks one: easy on touch devices,
		/// normal on desktop. Docs/DifficultyFeature.md.
		/// </summary>
		public static GameDifficulty Difficulty
		{
			get => (GameDifficulty)(s_difficulty ??= s_store.HasKey(DifficultyKey)
				? Mathf.Clamp(s_store.GetInt(DifficultyKey, 0), (int)GameDifficulty.Easy, (int)GameDifficulty.Hard)
				: (int)(MobileInput.Wanted ? GameDifficulty.Easy : GameDifficulty.Normal));
			set => SetInt(DifficultyKey, ref s_difficulty, (int)value);
		}

		/// <summary>
		/// Graphics quality; what it changes: <see cref="GraphicsQuality"/>. Until the player picks one it's chosen by
		/// the GPU. Read at the start of a match. Docs/GraphicsQuality.md.
		/// </summary>
		public static GraphicsLevel Graphics
		{
			get => (GraphicsLevel)(s_graphics ??= s_store.HasKey(GraphicsKey)
				? Mathf.Clamp(s_store.GetInt(GraphicsKey, 0), (int)GraphicsLevel.Low, (int)GraphicsLevel.High)
				: (int)GraphicsQuality.Detect());
			set => SetInt(GraphicsKey, ref s_graphics, (int)value);
		}

		public static bool AutoAimDefault => Application.isMobilePlatform;

		/// <summary>
		/// Camera distance to the player, in steps from the level's own framing (0). Applied by CameraView:
		/// factor = 1 + step × <see cref="CameraDistanceStepPercent"/> %. Docs/CameraSettingsFeature.md.
		/// </summary>
		public static int CameraDistanceStep
		{
			get => s_cameraDistance ??= Mathf.Clamp(s_store.GetInt(CameraDistanceKey, 0), CameraDistanceMin, CameraDistanceMax);
			set => SetInt(CameraDistanceKey, ref s_cameraDistance, Mathf.Clamp(value, CameraDistanceMin, CameraDistanceMax));
		}

		/// <summary>Camera tilt in steps from the level's own pitch (0); + looks more straight down.</summary>
		public static int CameraTiltStep
		{
			get => s_cameraTilt ??= Mathf.Clamp(s_store.GetInt(CameraTiltKey, 0), CameraTiltMin, CameraTiltMax);
			set => SetInt(CameraTiltKey, ref s_cameraTilt, Mathf.Clamp(value, CameraTiltMin, CameraTiltMax));
		}

		public static float CameraDistanceFactor => 1f + CameraDistanceStep * CameraDistanceStepPercent * 0.01f;
		public static float CameraTiltDegrees => CameraTiltStep * CameraTiltStepDegrees;

		/// <summary>Both camera options back to the level's framing.</summary>
		public static void ResetCamera()
		{
			if (CameraDistanceStep == 0 && CameraTiltStep == 0)
				return;
			s_cameraDistance = 0;
			s_cameraTilt = 0;
			s_store.SetInt(CameraDistanceKey, 0);
			s_store.SetInt(CameraTiltKey, 0);
			s_store.Flush();
			RaiseChanged();
		}

		private static void SetInt(string key, ref int? cache, int value)
		{
			if (cache == value && s_store.HasKey(key))
				return;
			cache = value;
			s_store.SetInt(key, value);
			s_store.Flush();
			RaiseChanged();
		}
	}
}
