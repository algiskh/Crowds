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

		private static IGameSettingsStore s_store = new PlayerPrefsGameSettingsStore();
		private static bool? s_autoAim;

		/// <summary>Raised after any option changes (UI rows refresh, gameplay may react).</summary>
		public static event Action Changed;

		public static void SetStore(IGameSettingsStore store)
		{
			s_store = store ?? new PlayerPrefsGameSettingsStore();
			s_autoAim = null;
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
				Changed?.Invoke();
			}
		}

		public static bool AutoAimDefault => Application.isMobilePlatform;
	}
}
