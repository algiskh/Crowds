using LightSide;
using UnityEngine;
using UnityEngine.UI;

namespace Scene.UI
{
	public interface IValueBar
	{
		Transform Transform { get; }
		IValueBar ApplyValue(float value);
		IValueBar SetMaxValue(float value);
		IValueBar SetVisible(bool visible);
		IValueBar SetText(string text);
	}

	public class ValueBar : MonoBehaviour, IValueBar
	{
		[SerializeField] private Image _bar;
		[Tooltip("Optional: the bar's caption (e.g. the bonus seconds remaining).")]
		[SerializeField] private UniText _valueText;
		[SerializeField]
		private Gradient _gradient = new Gradient
		{
			colorKeys = new[]
				{
					new GradientColorKey(Color.red, 0f),
					new GradientColorKey(Color.yellow, 0.5f),
					new GradientColorKey(Color.green, 1f)
				}
		};
		private float _max;
		private string _lastText;

		public Transform Transform => transform;

		public IValueBar ApplyValue(float value)
		{
			float fill = value / _max;
			// Called every frame by health/bonus bars: writing the same fill/colour still dirties the Image and
			// rebuilds its canvas, so only touch it when the value really changes.
			if (fill != _lastFill)
			{
				_lastFill = fill;
				_bar.fillAmount = fill;
				_bar.color = _gradient.Evaluate(fill);
			}

			bool active = fill > 0f;
			if (gameObject.activeSelf != active)
				gameObject.SetActive(active);
			return this;
		}

		/// <summary>Replaces the fill colour gradient (e.g. to tint a bar cloned at runtime).</summary>
		public void SetGradient(Gradient gradient)
		{
			if (gradient != null)
			{
				_gradient = gradient;
				_lastFill = float.NaN; // re-evaluate the colour on the next ApplyValue
			}
		}

		private float _lastFill = float.NaN;

		public IValueBar SetMaxValue(float value)
		{
			_max = value;
			return this;
		}

		public IValueBar SetVisible(bool visible)
		{
			if (gameObject.activeSelf != visible)
				gameObject.SetActive(visible);
			return this;
		}

		/// <summary>The bar's caption. An empty string hides the text. No-op if the field isn't assigned.</summary>
		public IValueBar SetText(string text)
		{
			if (_valueText == null)
				return this;

			bool show = !string.IsNullOrEmpty(text);
			if (_valueText.gameObject.activeSelf != show)
				_valueText.gameObject.SetActive(show);
			if (show && text != _lastText)
			{
				_lastText = text;
				_valueText.Text = text;
			}
			return this;
		}
	}
}
