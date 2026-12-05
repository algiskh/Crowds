using LightSide;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Settings
{
	/// <summary>
	/// The camera options block (Docs/CameraSettingsFeature.md): "КАМЕРА" caption, Дистанция and Наклон − / + rows
	/// (<see cref="SettingsStepperRow"/> bound to <see cref="GameSettings"/>) and a Сбросить button. Built at runtime
	/// into the main-menu settings (Графика tab, next to <see cref="CameraPreview"/>) and the pause menu's camera page;
	/// refreshes itself on <see cref="GameSettings.Changed"/>.
	/// </summary>
	public sealed class CameraSettingsPanel : MonoBehaviour
	{
		private const float ResetHeight = 56f;

		private SettingsStepperRow _distance;
		private SettingsStepperRow _tilt;
		private Button _reset;

		/// <summary>What a gamepad focuses when the block opens.</summary>
		public Selectable FirstSelectable => _distance != null ? _distance.Minus : null;
		public Button ResetButton => _reset;

		/// <summary>Adds the block as a child of <paramref name="parent"/> (a vertical layout stacks it).</summary>
		public static CameraSettingsPanel Build(Transform parent, bool caption = true)
		{
			var go = new GameObject("CameraSettings", typeof(RectTransform));
			go.transform.SetParent(parent, false);
			var layout = go.AddComponent<VerticalLayoutGroup>();
			layout.spacing = 12f;
			layout.childAlignment = TextAnchor.UpperCenter;
			layout.childControlWidth = true;
			layout.childControlHeight = true;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;
			var fitter = go.AddComponent<LayoutElement>();
			fitter.flexibleWidth = 1f;

			if (caption)
			{
				var section = NeonUi.Label("CameraSection", go.transform, "К А М Е Р А", NeonFont.TextStrong, 16f,
					NeonPalette.Muted, HorizontalAlignment.Left);
				Fixed(section.gameObject, 30f);
			}

			var panel = go.AddComponent<CameraSettingsPanel>();
			panel._distance = SettingsStepperRow.Create(go.transform, "DistanceRow", "Дистанция");
			panel._distance.Bind(() => GameSettings.CameraDistanceStep, v => GameSettings.CameraDistanceStep = v,
				GameSettings.CameraDistanceMin, GameSettings.CameraDistanceMax,
				step => $"{100 + step * GameSettings.CameraDistanceStepPercent}%");

			panel._tilt = SettingsStepperRow.Create(go.transform, "TiltRow", "Наклон");
			panel._tilt.Bind(() => GameSettings.CameraTiltStep, v => GameSettings.CameraTiltStep = v,
				GameSettings.CameraTiltMin, GameSettings.CameraTiltMax,
				step => FormatDegrees(step * GameSettings.CameraTiltStepDegrees));

			// Reset: a small ghost pill, right-aligned under the rows.
			var resetRow = new GameObject("ResetRow", typeof(RectTransform));
			resetRow.transform.SetParent(go.transform, false);
			Fixed(resetRow, ResetHeight);
			var reset = NeonUi.Button(resetRow.transform, "Reset", "Сбросить", NeonButton.Variant.Ghost,
				new Vector2(220f, ResetHeight), GameSettings.ResetCamera, NeonFont.Text, 19f);
			NeonUi.Place((RectTransform)reset.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero,
				new Vector2(220f, ResetHeight));
			panel._reset = reset.Button;

			panel._distance.SetVertical(null, panel._tilt.Minus);
			panel._tilt.SetVertical(panel._distance.Minus, panel._reset);
			var nav = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = panel._tilt.Plus };
			panel._reset.navigation = nav;
			return panel;
		}

		/// <summary>Links the block's ends to the selectables around it (gamepad up from the first row / down from Reset).</summary>
		public void LinkOutside(Selectable above, Selectable below)
		{
			_distance.SetVertical(above, _tilt.Minus);
			var nav = _reset.navigation;
			nav.selectOnDown = below;
			_reset.navigation = nav;
		}

		private void OnEnable()
		{
			GameSettings.Changed += Refresh;
			Refresh();
		}

		private void OnDisable() => GameSettings.Changed -= Refresh;

		private void Refresh()
		{
			if (_distance != null)
				_distance.Refresh();
			if (_tilt != null)
				_tilt.Refresh();
		}

		private static string FormatDegrees(float degrees)
		{
			int d = Mathf.RoundToInt(degrees);
			return d > 0 ? $"+{d}°" : d < 0 ? $"–{-d}°" : "0°";
		}

		private static void Fixed(GameObject go, float height)
		{
			if (!go.TryGetComponent<LayoutElement>(out var element))
				element = go.AddComponent<LayoutElement>();
			element.minHeight = element.preferredHeight = height;
		}
	}
}
