using System;
using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Settings
{
	/// <summary>
	/// Stepped option row of the settings (Docs/CameraSettingsFeature.md): the name on the left, then round − / +
	/// buttons around the value. Built at runtime by <see cref="Create"/> (camera options in the main-menu settings and
	/// the pause menu); the value lives elsewhere (<see cref="GameSettings"/>), bound with a getter/setter pair. A
	/// button at the end of the range is dimmed and does nothing. Mouse, touch and gamepad (Submit on a focused button)
	/// all work; navigation between rows is wired by the panel that owns them.
	/// </summary>
	public sealed class SettingsStepperRow : MonoBehaviour
	{
		public const float Height = 76f;
		private const float ButtonSize = 56f;
		private const float ValueWidth = 116f;

		private Button _minus;
		private Button _plus;
		private UniText _value;
		private Func<int> _get;
		private Action<int> _set;
		private Func<int, string> _format;
		private int _min;
		private int _max;

		public Button Minus => _minus;
		public Button Plus => _plus;

		public static SettingsStepperRow Create(Transform parent, string name, string title, float valueWidth = ValueWidth)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var layout = go.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = Height;
			layout.flexibleWidth = 1f;

			var body = NeonUi.Shape("Body", go.transform, NeonPalette.Surface, 20f, NeonUi.StrokeWidth, NeonPalette.Stroke);
			body.raycastTarget = false;
			NeonUi.Stretch(body.rectTransform, 0f);

			var label = NeonUi.Label("Label", go.transform, title, NeonFont.Text, 22f, NeonPalette.Text, HorizontalAlignment.Left);
			var labelRect = label.rectTransform;
			labelRect.anchorMin = new Vector2(0f, 0f);
			labelRect.anchorMax = new Vector2(1f, 1f);
			labelRect.offsetMin = new Vector2(32f, 0f);
			labelRect.offsetMax = new Vector2(-(ButtonSize * 2f + valueWidth + 40f), 0f);

			var row = go.AddComponent<SettingsStepperRow>();
			float right = -16f;
			row._plus = StepButton(go.transform, "Plus", "+", right);
			right -= ButtonSize;
			row._value = NeonUi.Label("Value", go.transform, "0", NeonFont.Numbers, 22f, NeonPalette.CyanLight);
			NeonUi.Place(row._value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(right, 0f),
				new Vector2(valueWidth, 40f));
			right -= valueWidth;
			row._minus = StepButton(go.transform, "Minus", "–", right);

			row._minus.onClick.AddListener(() => row.Step(-1));
			row._plus.onClick.AddListener(() => row.Step(+1));

			// Inside the row: − ⇄ +; up/down are set by the panel.
			var nav = row._minus.navigation;
			nav.mode = Navigation.Mode.Explicit;
			nav.selectOnRight = row._plus;
			row._minus.navigation = nav;
			nav = row._plus.navigation;
			nav.mode = Navigation.Mode.Explicit;
			nav.selectOnLeft = row._minus;
			row._plus.navigation = nav;
			return row;
		}

		private static Button StepButton(Transform parent, string name, string text, float x)
		{
			var neon = NeonUi.Button(parent, name, text, NeonButton.Variant.Secondary, new Vector2(ButtonSize, ButtonSize),
				null, NeonFont.Display, 28f);
			var rect = (RectTransform)neon.transform;
			NeonUi.Place(rect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(x, 0f), new Vector2(ButtonSize, ButtonSize));
			neon.GetComponent<LayoutElement>().ignoreLayout = true;
			return neon.Button;
		}

		public void Bind(Func<int> get, Action<int> set, int min, int max, Func<int, string> format)
		{
			_get = get;
			_set = set;
			_min = min;
			_max = max;
			_format = format;
			Refresh();
		}

		/// <summary>Up/down targets for both buttons (the row above / below, or null).</summary>
		public void SetVertical(Selectable up, Selectable down)
		{
			foreach (var button in new[] { _minus, _plus })
			{
				var nav = button.navigation;
				nav.selectOnUp = up;
				nav.selectOnDown = down;
				button.navigation = nav;
			}
		}

		public void Refresh()
		{
			if (_get == null)
				return;
			int value = _get();
			_value.Text = _format != null ? _format(value) : value.ToString();
			SetEnabled(_minus, value > _min);
			SetEnabled(_plus, value < _max);
		}

		private void Step(int delta)
		{
			if (_get == null || _set == null)
				return;
			int value = Mathf.Clamp(_get() + delta, _min, _max);
			if (value != _get())
				_set(value);
			Refresh();
		}

		// Dimmed at the end of the range, but still selectable: the gamepad focus must not fall out of the row.
		private static void SetEnabled(Button button, bool enabled)
		{
			var group = button.GetComponent<CanvasGroup>();
			if (group == null)
				group = button.gameObject.AddComponent<CanvasGroup>();
			group.alpha = enabled ? 1f : 0.35f;
		}
	}
}
