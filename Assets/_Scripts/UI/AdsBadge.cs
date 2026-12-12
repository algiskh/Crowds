using UnityEngine;

/// <summary>
/// The "ADS" tag on a button that plays a rewarded video: the same small red plate with white rim and letters everywhere
/// (the theme fonts have a dark outline: only light letters stay readable), over the button's lower right corner.
/// The button's own text never mentions the ad. See Ads/RewardedAds.cs.
/// </summary>
public static class AdsBadge
{
	private const string Name = "AdsBadge";
	private static readonly Color Plate = NeonPalette.Hex(0xE5262B);
	private static readonly Vector2 Size = new(76f, 36f);
	private static readonly Vector2 Offset = new(-14f, 4f); // of the plate's middle right point from the corner

	/// <summary>Shows or hides the tag; builds it on first use.</summary>
	public static void Set(NeonButton button, bool visible)
	{
		if (button == null)
			return;
		var existing = button.transform.Find(Name);
		if (existing == null)
		{
			if (!visible)
				return;
			existing = Build(button.transform);
		}
		existing.gameObject.SetActive(visible);
	}

	private static Transform Build(Transform button)
	{
		var plate = NeonUi.Shape(Name, button, Plate, 8f, 3f, NeonPalette.Text);
		plate.raycastTarget = false;
		NeonUi.Place(plate.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0.5f), Offset, Size);
		var label = NeonUi.Label("Text", plate.transform, "ADS", NeonFont.Display, 19f, NeonPalette.Text);
		label.raycastTarget = false;
		NeonUi.Stretch(label.rectTransform, 0f);
		plate.transform.SetAsLastSibling();
		return plate.transform;
	}
}
