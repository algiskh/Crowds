using LightSide;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI view of the player's grenade counter.
/// The whole widget is shown when there's at least one grenade;
/// the numeric counter ("x3") is shown only when there's more than one grenade; at the limit it says so ("x3 МАКС").
/// </summary>
public class GrenadeCounter : MonoBehaviour
{
	[SerializeField] private GameObject _root;     // the whole widget (icon + counter)
	[SerializeField] private UniText _countText;   // "x{count}"
	[SerializeField] private Image _icon;          // grenade icon; empty = the first child Image of the widget

	private Sprite _defaultIcon;
	private bool _iconResolved;

	/// <summary>Swaps the grenade icon (shrapnel perk); null restores the icon set in the scene.</summary>
	public void SetIcon(Sprite sprite)
	{
		if (!_iconResolved)
		{
			_iconResolved = true;
			if (_icon == null)
				foreach (var image in GetComponentsInChildren<Image>(true))
					if (image.gameObject != gameObject)
					{
						_icon = image;
						break;
					}
			if (_icon != null)
				_defaultIcon = _icon.sprite;
		}
		if (_icon == null)
			return;
		var target = sprite != null ? sprite : _defaultIcon;
		if (_icon.sprite != target)
			_icon.sprite = target;
	}

	/// <param name="full">No more can be carried (world.GrenadeCapacity).</param>
	public void SetCount(int count, bool full)
	{
		if (_root != null)
			_root.SetActive(count > 0);

		if (_countText != null)
		{
			full &= count > 0;
			_countText.gameObject.SetActive(count > 1 || full);
			if (count > 1 || full)
				_countText.Text = full ? $"x{count} МАКС" : $"x{count}";
		}
	}
}
