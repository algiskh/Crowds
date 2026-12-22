using System;
using LightSide;
using MPUIKIT;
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
		private SettingsToggleRow _autoFireRow, _vibrationRow;
		private SettingsStepperRow _difficultyRow;

		[Title("Graphics")]
		[SerializeField, Tooltip("Name of the tab view that gets the camera options + preview (built at runtime).")]
		private string _cameraViewName = "GraphicsView";

		private int _current = -1;
		private SettingsStepperRow _qualityRow;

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

			BuildAutoFireRow();
			BuildVibrationRow();
			BuildDifficultyRow();
			BuildCameraTab();
		}

		// Touch devices only: the auto-fire switch under the auto-aim one, at runtime (the scene needs no rebuild).
		private void BuildAutoFireRow()
		{
			if (_autoAimRow == null || !MobileInput.Wanted)
				return;
			var parent = _autoAimRow.transform.parent;
			_autoFireRow = SettingsToggleRow.Create(parent, "AutoFireRow", "Автоогонь", ((RectTransform)_autoAimRow.transform).rect.width);
			float height = _autoAimRow.TryGetComponent<LayoutElement>(out var aimLayout) ? aimLayout.preferredHeight : 76f;
			if (!_autoFireRow.TryGetComponent<LayoutElement>(out var layout))
				layout = _autoFireRow.gameObject.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = height;
			_autoFireRow.transform.SetSiblingIndex(_autoAimRow.transform.GetSiblingIndex() + 1);
			_autoFireRow.Bind(() => GameSettings.AutoFire, value => GameSettings.AutoFire = value);
			var hint = parent.Find("AutoAimHint");
			if (hint != null && hint.TryGetComponent<UniText>(out var text))
				text.Text = "Оружие само наводится на ближайшего врага, а правая кнопка только стреляет. С автоогнём оно и стреляет " +
				            "само; по ящикам — только кнопкой. Без автоприцела целиться нужно правым стиком.";
		}

		// Touch devices only, the last row of the gameplay tab.
		private void BuildVibrationRow()
		{
			if (_autoAimRow == null || !MobileInput.Wanted)
				return;
			_vibrationRow = SettingsToggleRow.Create(_autoAimRow.transform.parent, "VibrationRow", "Вибрация", ((RectTransform)_autoAimRow.transform).rect.width);
			float height = _autoAimRow.TryGetComponent<LayoutElement>(out var aimLayout) ? aimLayout.preferredHeight : 76f;
			if (!_vibrationRow.TryGetComponent<LayoutElement>(out var layout))
				layout = _vibrationRow.gameObject.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = height;
			_vibrationRow.transform.SetAsLastSibling();
			_vibrationRow.Bind(() => GameSettings.Vibration, value => GameSettings.Vibration = value);
		}

		// Difficulty (Docs/DifficultyFeature.md): the first row of the gameplay tab, at runtime.
		private void BuildDifficultyRow()
		{
			if (_autoAimRow == null)
				return;
			var parent = _autoAimRow.transform.parent;
			const int at = 0; // over the "aiming" section
			float width = ((RectTransform)_autoAimRow.transform).rect.width;
			_difficultyRow = SettingsStepperRow.Create(parent, "DifficultyRow", "Сложность", 190f);
			((RectTransform)_difficultyRow.transform).sizeDelta = new Vector2(width, SettingsStepperRow.Height);
			_difficultyRow.Bind(() => (int)GameSettings.Difficulty, v => GameSettings.Difficulty = (GameDifficulty)v,
				(int)GameDifficulty.Easy, (int)GameDifficulty.Hard, v => DifficultyRules.Title((GameDifficulty)v));
			_difficultyRow.transform.SetSiblingIndex(at);
			var hint = NeonUi.Label("DifficultyHint", parent,
				"Лёгкая: на земле видно, куда упадут гранаты врагов и прыгнут клещи, а с автоприцелом ваша граната сама летит в цель. " +
				"На средней и высокой подсказок нет, дальность броска — по времени удержания.",
				NeonFont.TextRegular, 16f, NeonPalette.Muted, HorizontalAlignment.Left);
			hint.VerticalAlignment = VerticalAlignment.Top;
			hint.rectTransform.sizeDelta = new Vector2(width, 72f);
			var layout = hint.gameObject.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = 72f;
			hint.transform.SetSiblingIndex(at + 1);

			var tab = Array.Find(_tabs, t => t.View != null && _autoAimRow.transform.IsChildOf(t.View.transform));
			var aim = _autoAimRow.GetComponentInChildren<Selectable>(true);
			_difficultyRow.SetVertical(tab?.Button != null ? tab.Button.Button : null, aim);
			if (tab != null)
				tab.FirstSelectable = _difficultyRow.Minus;
		}

		// Camera options (Docs/CameraSettingsFeature.md) go into the Graphics tab at runtime, replacing its
		// "nothing yet" placeholder: the − / + rows on the left, a live preview (a zombie through the gameplay
		// framing) on the right. Runtime-built, so the scene needs no rebuild.
		private void BuildCameraTab()
		{
			int index = Array.FindIndex(_tabs, t => t.View != null && t.View.name == _cameraViewName);
			if (index < 0)
				return;
			var tab = _tabs[index];
			var view = tab.View.transform;
			var empty = view.Find("Empty");
			if (empty != null)
				Destroy(empty.gameObject);
			if (view.TryGetComponent<VerticalLayoutGroup>(out var viewLayout))
				viewLayout.childAlignment = TextAnchor.UpperCenter;

			var split = new GameObject("CameraTab", typeof(RectTransform));
			split.transform.SetParent(view, false);
			var row = split.AddComponent<HorizontalLayoutGroup>();
			row.spacing = 28f;
			row.childControlWidth = true;
			row.childControlHeight = true;
			row.childForceExpandWidth = false;
			row.childForceExpandHeight = true;
			var splitLayout = split.AddComponent<LayoutElement>();
			splitLayout.flexibleHeight = 1f;
			splitLayout.flexibleWidth = 1f;

			// Left: caption, rows, reset, hint.
			var left = new GameObject("Controls", typeof(RectTransform));
			left.transform.SetParent(split.transform, false);
			var leftLayout = left.AddComponent<VerticalLayoutGroup>();
			leftLayout.spacing = 12f;
			leftLayout.childAlignment = TextAnchor.UpperCenter;
			leftLayout.childControlWidth = true;
			leftLayout.childControlHeight = true;
			leftLayout.childForceExpandWidth = true;
			leftLayout.childForceExpandHeight = false;
			// Fixed, or the one-line width of the hint takes everything and squeezes the preview into a strip.
			var leftWidth = left.AddComponent<LayoutElement>();
			leftWidth.minWidth = leftWidth.preferredWidth = 484f;
			leftWidth.flexibleWidth = 0f;
			_qualityRow = SettingsStepperRow.Create(left.transform, "QualityRow", "Качество", 170f);
			_qualityRow.Bind(() => (int)GameSettings.Graphics, v => GameSettings.Graphics = (GraphicsLevel)v,
				(int)GraphicsLevel.Low, (int)GraphicsLevel.High, v => (GraphicsLevel)v switch
				{
					GraphicsLevel.Low => "Низкое",
					GraphicsLevel.Medium => "Среднее",
					_ => "Высокое",
				});
			var panel = CameraSettingsPanel.Build(left.transform);
			var hint = NeonUi.Label("CameraHint", left.transform,
				"Низкое качество — для слабых телефонов, до 30 кадров/с; новое качество действует со следующего уровня. Ракурс один для всех уровней, во время игры его можно поменять в меню паузы.",
				NeonFont.TextRegular, 16f, NeonPalette.Muted, HorizontalAlignment.Left);
			hint.VerticalAlignment = VerticalAlignment.Top;
			var hintLayout = hint.gameObject.AddComponent<LayoutElement>();
			hintLayout.minHeight = hintLayout.preferredHeight = 100f;

			// Right: rounded preview frame.
			var frame = NeonUi.Shape("PreviewFrame", split.transform, Color.white, 20f);
			frame.gameObject.AddComponent<Mask>().showMaskGraphic = false;
			frame.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
			var previewGo = new GameObject("CameraPreview", typeof(RectTransform));
			previewGo.transform.SetParent(frame.transform, false);
			previewGo.AddComponent<RawImage>();
			NeonUi.Stretch((RectTransform)previewGo.transform, 0f);
			previewGo.AddComponent<CameraPreview>();
			var stroke = NeonUi.Shape("Stroke", frame.transform, NeonPalette.Stroke, 20f);
			stroke.StrokeWidth = NeonUi.StrokeWidth;
			stroke.raycastTarget = false;
			NeonUi.Stretch(stroke.rectTransform, 0f);

			var tabButton = tab.Button != null ? tab.Button.Button : null;
			_qualityRow.SetVertical(tabButton, panel.FirstSelectable);
			panel.LinkOutside(_qualityRow.Minus, null);
			tab.FirstSelectable = _qualityRow.Minus;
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
			if (_autoFireRow != null)
				_autoFireRow.Refresh();
			if (_vibrationRow != null)
				_vibrationRow.Refresh();
			if (_difficultyRow != null)
				_difficultyRow.Refresh();
			if (_qualityRow != null)
				_qualityRow.Refresh();
		}
	}
}
