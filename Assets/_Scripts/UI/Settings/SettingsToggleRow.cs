using System;
using LightSide;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Settings
{
	// One on/off option of the settings page: the whole row is a Button (mouse, touch, gamepad Submit all toggle it),
	// the name on the left, "ВКЛ"/"ВЫКЛ" on the right. The value lives elsewhere (GameSettings); the row is bound to
	// it by SettingsMenu with a getter/setter pair. Layout built by Tools ▸ Crowds ▸ Neon UI ▸ Build Main Menu.
	public class SettingsToggleRow : MonoBehaviour
	{
		[Title("View")]
		[SerializeField, Required] private Button _button;
		[SerializeField] private UniText _valueLabel;
		[SerializeField] private string _onText = "ВКЛ";
		[SerializeField] private string _offText = "ВЫКЛ";
		[SerializeField] private Color _onColor = new(0.56f, 0.95f, 0.92f, 1f);
		[SerializeField] private Color _offColor = new(0.66f, 0.63f, 0.76f, 1f);

		private Func<bool> _get;
		private Action<bool> _set;

		public Button Button => _button;

		/// <summary>
		/// Runtime-built row (the pause menu's settings page), same look as the main menu's: a rounded neon button,
		/// the name on the left, ВКЛ/ВЫКЛ on the right. Bind it afterwards.
		/// </summary>
		public static SettingsToggleRow Create(Transform parent, string name, string title, float width, float height = 76f)
		{
			var neon = NeonUi.Button(parent, name, title, NeonButton.Variant.Secondary, new Vector2(width, height), null,
				NeonFont.Text, 22f);
			neon = NeonUi.Convert(neon.Button, NeonButton.Variant.Secondary, NeonFont.Text, 22f, pill: false, radius: 20f);
			if (neon.Label != null)
			{
				neon.Label.HorizontalAlignment = HorizontalAlignment.Left;
				neon.Label.rectTransform.offsetMin = new Vector2(32f, 0f);
				neon.Label.rectTransform.offsetMax = new Vector2(-160f, 0f);
			}
			var value = NeonUi.Label("Value", neon.transform, "ВЫКЛ", NeonFont.TextStrong, 20f, NeonPalette.Muted,
				HorizontalAlignment.Right);
			NeonUi.Place(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-32f, 0f),
				new Vector2(140f, 40f));

			var row = neon.gameObject.AddComponent<SettingsToggleRow>();
			row._button = neon.Button;
			row._valueLabel = value;
			row._onColor = NeonPalette.CyanLight;
			row._offColor = NeonPalette.Muted;
			return row;
		}

		public void Bind(Func<bool> get, Action<bool> set)
		{
			_get = get;
			_set = set;
			if (_button != null)
			{
				_button.onClick.RemoveListener(Toggle);
				_button.onClick.AddListener(Toggle);
			}
			Refresh();
		}

		public void Refresh()
		{
			if (_valueLabel == null || _get == null)
				return;
			bool on = _get();
			_valueLabel.Text = on ? _onText : _offText;
			_valueLabel.color = on ? _onColor : _offColor;
		}

		private void Toggle()
		{
			if (_get == null || _set == null)
				return;
			_set(!_get());
			Refresh();
		}
	}
}
