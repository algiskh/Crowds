using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Settings
{
	// Settings page of the main menu (Docs/SettingsMenuFeature.md): a tab bar — Gameplay / Graphics / Controls — over
	// one shared glass panel; each tab shows its own view (the Controls view is the existing ControlsSettingsMenu).
	// The active tab is the Primary pill, the rest Secondary. Gamepad LB/RB switch tabs. Layout built by
	// Tools ▸ Crowds ▸ Neon UI ▸ Build Main Menu (NeonUiBuilder.BuildSettingsPage).
	public class SettingsMenu : MonoBehaviour
	{
		[Serializable]
		public class Tab
		{
			public NeonButton Button;
			public GameObject View;
			[Tooltip("Focused when the tab opens with a gamepad (empty = the tab button itself).")]
			public Selectable FirstSelectable;
		}

		[Title("Tabs")]
		[SerializeField] private Tab[] _tabs = Array.Empty<Tab>();
		[SerializeField, Tooltip("Tab shown when the page opens.")] private int _defaultTab;

		[Title("Gameplay")]
		[SerializeField] private SettingsToggleRow _autoAimRow;

		private int _current = -1;

		/// <summary>What the main menu focuses when the page opens (the active tab's button).</summary>
		public Selectable DefaultSelectable =>
			_current >= 0 && _current < _tabs.Length && _tabs[_current].Button != null ? _tabs[_current].Button.Button : null;

		private void Awake()
		{
			for (int i = 0; i < _tabs.Length; i++)
			{
				int index = i;
				var button = _tabs[i].Button != null ? _tabs[i].Button.Button : null;
				if (button == null)
					continue;
				button.onClick.RemoveAllListeners();
				// The clicked tab keeps the focus (EventSystem selected it); the gamepad moves down into the view.
				button.onClick.AddListener(() => Select(index, focusContent: false));
			}

			if (_autoAimRow != null)
				_autoAimRow.Bind(() => GameSettings.AutoAim, value => GameSettings.AutoAim = value);
		}

		private void OnEnable()
		{
			GameSettings.Changed += RefreshRows;
			_current = -1;
			Select(Mathf.Clamp(_defaultTab, 0, Mathf.Max(0, _tabs.Length - 1)), focusContent: false);
			RefreshRows();
		}

		private void OnDisable() => GameSettings.Changed -= RefreshRows;

		private void Update()
		{
			var pad = Gamepad.current;
			if (pad == null || _tabs.Length < 2)
				return;
			if (pad.leftShoulder.wasPressedThisFrame)
				Select((_current - 1 + _tabs.Length) % _tabs.Length, focusContent: false, focusTab: true);
			else if (pad.rightShoulder.wasPressedThisFrame)
				Select((_current + 1) % _tabs.Length, focusContent: false, focusTab: true);
		}

		public void Select(int index, bool focusContent, bool focusTab = false)
		{
			if (index < 0 || index >= _tabs.Length)
				return;
			_current = index;
			for (int i = 0; i < _tabs.Length; i++)
			{
				var tab = _tabs[i];
				bool active = i == index;
				if (tab.View != null && tab.View.activeSelf != active)
					tab.View.SetActive(active);
				if (tab.Button != null)
					tab.Button.SetVariant(active ? NeonButton.Variant.Primary : NeonButton.Variant.Secondary);
			}

			var target = focusContent ? _tabs[index].FirstSelectable : null;
			if (target == null && (focusTab || focusContent))
				target = DefaultSelectable;
			if (target != null && EventSystem.current != null && target.gameObject.activeInHierarchy)
				EventSystem.current.SetSelectedGameObject(target.gameObject);
		}

		private void RefreshRows()
		{
			if (_autoAimRow != null)
				_autoAimRow.Refresh();
		}
	}
}
