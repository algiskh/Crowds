using System.Collections.Generic;
using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Run perks in the pause menu (Docs/PerkFeature.md): a panel to the left of the pause card titled УЛУЧШЕНИЯ, one
/// row per taken perk in pick order — round badge with the full-colour icon and rarity border (cyan common, pink rare), the
/// title, and "ур. 2 / 3 · +56 % к магазину" (the perk's current value, PerkConfig.DescribeCurrent). More than
/// <see cref="OneColumnMax"/> perks → two narrower columns. Hidden when the run has no perks. Display only (no
/// focusable elements: gamepad navigation stays on the card). Rebuilt on every pause open.
/// </summary>
public sealed class PausePerksPanel
{
	public readonly struct Entry
	{
		public readonly PerkConfig Perk;
		public readonly int Stacks;
		public readonly string Extra; // e.g. the favourite gun's name, shown before the value

		public Entry(PerkConfig perk, int stacks, string extra = null)
		{
			Perk = perk;
			Stacks = stacks;
			Extra = extra;
		}
	}

	private const int OneColumnMax = 9;
	private const float Margin = 64f;      // from the screen's left edge (like the camera page)
	private const float Pad = 26f;
	private const float HeaderHeight = 52f;
	private const float RowHeight = 58f;
	private const float RowGap = 8f;
	private const float ColumnGap = 14f;
	private const float WideColumn = 440f;
	private const float NarrowColumn = 270f;
	private const float Badge = 46f;

	private readonly RectTransform _root;
	private readonly RectTransform _rows;
	private readonly UniText _header;
	private readonly GridLayoutGroup _grid;

	public PausePerksPanel(Transform parent, float centreY)
	{
		var panel = NeonUi.Shape("Perks", parent, Color.white, NeonUi.PanelRadius);
		NeonUi.StylePanel(panel, 32f, 0.9f);
		panel.raycastTarget = false;
		_root = NeonUi.Place(panel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(Margin, centreY),
			new Vector2(WideColumn + Pad * 2f, 200f));
		SafeAreaInset.Attach(_root);

		_header = NeonUi.Label("Header", _root, "УЛУЧШЕНИЯ", NeonFont.Display, 24f, NeonPalette.CyanLight,
			HorizontalAlignment.Left);
		NeonUi.Place(_header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Pad, -18f),
			new Vector2(WideColumn, 34f));

		var rowsGo = new GameObject("Rows", typeof(RectTransform));
		rowsGo.transform.SetParent(_root, false);
		_rows = NeonUi.Place((RectTransform)rowsGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
			new Vector2(Pad, -HeaderHeight - 10f), new Vector2(WideColumn, 100f));
		_grid = rowsGo.AddComponent<GridLayoutGroup>();
		_grid.spacing = new Vector2(ColumnGap, RowGap);
		_grid.startAxis = GridLayoutGroup.Axis.Vertical; // columns fill top to bottom: pick order reads down
		_grid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
		_grid.childAlignment = TextAnchor.UpperLeft;
		_root.gameObject.SetActive(false);
	}

	public void Show(IReadOnlyList<Entry> entries)
	{
		for (int i = _rows.childCount - 1; i >= 0; i--)
			Object.Destroy(_rows.GetChild(i).gameObject);
		int count = entries?.Count ?? 0;
		_root.gameObject.SetActive(count > 0);
		if (count == 0)
			return;

		bool twoColumns = count > OneColumnMax;
		float column = twoColumns ? NarrowColumn : WideColumn;
		int perColumn = twoColumns ? (count + 1) / 2 : count;
		_grid.cellSize = new Vector2(column, RowHeight);
		_grid.constraintCount = perColumn;
		float width = twoColumns ? column * 2f + ColumnGap : column;
		float height = perColumn * RowHeight + (perColumn - 1) * RowGap;
		_rows.sizeDelta = new Vector2(width, height);
		_root.sizeDelta = new Vector2(width + Pad * 2f, HeaderHeight + 10f + height + Pad);
		_header.Text = $"УЛУЧШЕНИЯ · {count}";

		foreach (var entry in entries)
			BuildRow(entry, twoColumns);
	}

	private void BuildRow(in Entry entry, bool compact)
	{
		var perk = entry.Perk;
		bool rare = perk.Rarity == PerkRarity.Rare;
		Color accent = rare ? NeonPalette.Pink : NeonPalette.Cyan;
		Color accentLight = rare ? NeonPalette.PinkLight : NeonPalette.CyanLight;

		var row = new GameObject(perk.Id, typeof(RectTransform));
		row.transform.SetParent(_rows, false);

		var badge = NeonUi.Shape("Badge", row.transform, rare ? NeonPalette.PinkDeep : NeonPalette.Surface, Badge * 0.5f,
			NeonUi.StrokeWidth, accent);
		badge.raycastTarget = false;
		NeonUi.Place(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.one * Badge);
		var sprite = perk.IconAt(Mathf.Min(entry.Stacks, perk.MaxStacks)); // current level's icon
		if (sprite != null)
		{
			var iconGo = new GameObject("Icon", typeof(RectTransform));
			iconGo.transform.SetParent(badge.transform, false);
			var icon = iconGo.AddComponent<Image>();
			icon.sprite = sprite;
			icon.preserveAspect = true;
			icon.raycastTarget = false;
			icon.color = Color.white;
			NeonUi.Stretch(icon.rectTransform, 9f);
		}

		float textX = Badge + 12f;
		float textW = (compact ? NarrowColumn : WideColumn) - textX;
		var title = NeonUi.Label("Title", row.transform, perk.Title, NeonFont.Text, compact ? 17f : 19f, NeonPalette.Text,
			HorizontalAlignment.Left);
		FitLine(title, compact ? 13f : 14f, compact ? 17f : 19f);
		NeonUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(textX, -2f),
			new Vector2(textW, 28f));

		var detail = NeonUi.Label("Detail", row.transform, Detail(entry, compact), NeonFont.TextRegular, compact ? 14f : 15f,
			accentLight, HorizontalAlignment.Left);
		FitLine(detail, 10f, compact ? 14f : 15f);
		NeonUi.Place(detail.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(textX, -30f),
			new Vector2(textW, 24f));
	}

	// One line that shrinks to the row's width (UniText AutoSize) instead of wrapping into the line below.
	private static void FitLine(UniText label, float min, float max)
	{
		label.WordWrap = false;
		label.VerticalAlignment = VerticalAlignment.Middle;
		label.MinFontSize = min;
		label.MaxFontSize = max;
		label.AutoSize = true;
	}

	// "ур. 2 / 3 · +56 % к магазину"; the narrow column keeps only the level (+ the extra, e.g. the favourite gun).
	private static string Detail(in Entry entry, bool compact)
	{
		var perk = entry.Perk;
		var parts = new List<string>(3);
		if (perk.MaxStacks > 1)
			parts.Add($"ур. {Mathf.Min(entry.Stacks, perk.MaxStacks)} / {perk.MaxStacks}");
		if (!string.IsNullOrEmpty(entry.Extra))
			parts.Add(entry.Extra);
		if (!compact || parts.Count == 0)
		{
			string value = perk.DescribeCurrent(entry.Stacks);
			if (!string.IsNullOrEmpty(value))
				parts.Add(value);
		}
		return parts.Count > 0 ? string.Join(" · ", parts) : (perk.Rarity == PerkRarity.Rare ? "редкое" : "обычное");
	}
}
