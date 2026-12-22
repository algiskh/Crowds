using LightSide;
using MPUIKIT;
using UnityEngine;

/// <summary>
/// A narrow row of the campaign list over the level a cutscene stands before: play sign, name, length. Only for a cutscene
/// already watched or skipped (<see cref="CutscenePlayer.Seen"/>); pressing it plays the cutscene on its own
/// (<see cref="LevelLauncher.ReplayCutscene"/>). Built in code. Docs/CutsceneFeature.md.
/// </summary>
public static class CutsceneRow
{
	private static readonly Vector2 Size = new(500f, 64f); // as wide as LevelSelectButton
	private const float IconSize = 20f, Side = 32f, TextLeft = 68f, TimeWidth = 80f;

	/// <summary>Whether the level has a cutscene that may be shown in the list.</summary>
	public static bool Available(LevelDefinition level) =>
		!string.IsNullOrEmpty(level.CutsceneBefore) && CutscenePlayer.Seen(level.CutsceneBefore);

	public static NeonButton Create(Transform list, LevelDefinition level, System.Action<LevelDefinition> onClick)
	{
		var row = NeonUi.Button(list, "Cutscene_" + level.Id, level.CutsceneTitle, NeonButton.Variant.Secondary, Size,
			() => onClick(level), NeonFont.Text, 21f);
		var title = row.Label;
		title.HorizontalAlignment = HorizontalAlignment.Left;
		title.WordWrap = false;
		title.rectTransform.offsetMin = new Vector2(TextLeft, 0f);
		title.rectTransform.offsetMax = new Vector2(-(Side + TimeWidth), 0f);

		var icon = NeonUi.Shape("Play", row.transform, NeonPalette.Cyan, 0f);
		icon.DrawShape = DrawShape.Triangle;
		icon.raycastTarget = false;
		NeonUi.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Side + IconSize * 0.5f, 0f),
			new Vector2(IconSize, IconSize));
		icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f); // the triangle points up by itself

		if (level.CutsceneSeconds > 0f)
		{
			var time = NeonUi.Label("Time", row.transform, LevelProgress.FormatTime(level.CutsceneSeconds), NeonFont.TextRegular, 19f,
				NeonPalette.Muted, HorizontalAlignment.Right);
			NeonUi.Place(time.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-Side, 0f), new Vector2(TimeWidth, Size.y));
		}
		return row;
	}
}
