using LightSide;
using MPUIKIT;
using Scene.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Neon UI ▸ 5. HUD Layout (SampleScene) — one-off re-layout of the top-left HUD (run after
	/// "4. Restyle HUD"; skipped if already applied). Everything goes into a <see cref="HudTopLeft"/> column at
	/// (50, −50) that the pixel minimap pushes down on levels with a map:
	/// <list type="bullet">
	/// <item><b>Health strip</b> (HealthPanel, 300×56): heart icon (pink, red at low HP — PlayerStats._heart) + a
	/// horizontal pink bar (new ValueBar "HeartBar").</item>
	/// <item><b>Difficulty timer</b> right of it: a compact pill with a cyan progress ring, time and level.</item>
	/// <item><b>Bonus row</b> (<see cref="HudBonusRow"/>) under the timer: speed / shield / rage as separate square
	/// popups (icon fill + seconds), lined up by a HorizontalLayoutGroup; the row rises to the health line while the
	/// timer is hidden.</item>
	/// <item>Kills pill and the UI log below the health strip.</item>
	/// </list>
	/// See Docs/MinimapFeature.md (HUD section).
	/// </summary>
	public static class HudLayoutBuilder
	{
		private const string Log = "[HudLayoutBuilder]";
		private const string ScenePath = "Assets/Scenes/SampleScene.unity";
		internal const string ColumnName = "TopLeftHud";

		private const float StripWidth = 300f, StripHeight = 56f;
		private const float RightX = StripWidth + 12f;   // timer / bonus row
		private const float Gap = 10f;
		private const float BonusSize = 64f;

		private static readonly Color Red = NeonPalette.Hex(0xFF2929);

		[MenuItem("Tools/Crowds/Neon UI/5. HUD Layout (SampleScene)", priority = 24)]
		public static void Apply()
		{
			if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
			GameObject canvasGo = null;
			foreach (var go in scene.GetRootGameObjects())
				if (go.name == "Canvas")
					canvasGo = go;
			if (canvasGo == null)
			{
				Debug.LogError($"{Log} SampleScene: no Canvas.");
				return;
			}
			var canvas = canvasGo.transform;
			if (canvas.Find(ColumnName) != null)
			{
				Debug.Log($"{Log} Already applied ({ColumnName} exists) — nothing to do.");
				return;
			}

			var health = canvas.Find("HealthPanel") as RectTransform;
			var timer = canvas.Find("DifficultyTimerView") as RectTransform;
			var stats = health != null ? health.GetComponent<PlayerStats>() : null;
			if (health == null || timer == null || stats == null)
			{
				Debug.LogError($"{Log} SampleScene: HealthPanel (with PlayerStats) or DifficultyTimerView not found.");
				return;
			}
			var kills = health.Find("KillsPanel") as RectTransform;
			var log = health.Find("UiLogView") as RectTransform;
			var heart = health.Find("HeartBG") as RectTransform;
			var statsSo = new SerializedObject(stats);

			// --- Column
			var column = NewRect(ColumnName, canvas);
			column.SetSiblingIndex(health.GetSiblingIndex());
			TopLeft(column, new Vector2(50f, -50f), new Vector2(RightX + 3 * BonusSize + 2 * 8f, 420f));
			column.gameObject.AddComponent<HudTopLeft>();

			// --- Health strip
			health.SetParent(column, false);
			TopLeft(health, Vector2.zero, new Vector2(StripWidth, StripHeight));
			if (health.TryGetComponent<MPImage>(out var healthPanel))
				NeonUi.StylePanel(healthPanel, StripHeight * 0.5f, 0.85f);

			if (heart != null)
			{
				if (heart.TryGetComponent<ValueBar>(out var oldHeartBar))
					Object.DestroyImmediate(oldHeartBar);
				for (int i = heart.childCount - 1; i >= 0; i--)
					Object.DestroyImmediate(heart.GetChild(i).gameObject); // HeartFill
				heart.anchorMin = heart.anchorMax = heart.pivot = new Vector2(0f, 0.5f);
				heart.anchoredPosition = new Vector2(14f, 0f);
				heart.sizeDelta = new Vector2(40f, 36f);
				var heartImage = heart.GetComponent<Image>();
				heartImage.type = Image.Type.Simple;
				heartImage.preserveAspect = true;
				heartImage.raycastTarget = false;
				heartImage.color = NeonPalette.Pink;
				statsSo.FindProperty("_heart").objectReferenceValue = heartImage;
			}

			var track = NeonUi.Shape("HeartBar", health, NeonPalette.WithAlpha(NeonPalette.Shade, 0.9f), 10f, 1f,
				NeonPalette.Stroke);
			track.raycastTarget = false;
			var trackRect = track.rectTransform;
			trackRect.anchorMin = trackRect.anchorMax = trackRect.pivot = new Vector2(0f, 0.5f);
			trackRect.anchoredPosition = new Vector2(66f, 0f);
			trackRect.sizeDelta = new Vector2(StripWidth - 66f - 18f, 20f);
			var fill = NeonUi.Shape("Fill", trackRect, NeonPalette.Pink, 7f);
			fill.raycastTarget = false;
			fill.type = Image.Type.Filled;
			fill.fillMethod = Image.FillMethod.Horizontal;
			fill.fillOrigin = (int)Image.OriginHorizontal.Left;
			NeonUi.Stretch(fill.rectTransform, 3f);
			var hpBar = track.gameObject.AddComponent<ValueBar>();
			var hpSo = new SerializedObject(hpBar);
			hpSo.FindProperty("_bar").objectReferenceValue = fill;
			hpSo.FindProperty("_gradient").gradientValue = Flat(NeonPalette.Pink, Red, 0.3f);
			hpSo.ApplyModifiedPropertiesWithoutUndo();
			statsSo.FindProperty("_healthbar").objectReferenceValue = hpBar;

			// --- Kills + log below the strip
			float y = -(StripHeight + Gap);
			if (kills != null)
			{
				kills.SetParent(column, false);
				TopLeft(kills, new Vector2(0f, y), new Vector2(200f, 44f));
				if (kills.TryGetComponent<MPImage>(out var killsPanel))
					NeonUi.StylePanel(killsPanel, 22f, 0.85f);
				foreach (var label in kills.GetComponentsInChildren<UniText>(true))
				{
					var r = label.rectTransform;
					r.anchorMin = Vector2.zero;
					r.anchorMax = Vector2.one;
					r.pivot = new Vector2(0.5f, 0.5f);
					r.offsetMin = new Vector2(12f, 2f);
					r.offsetMax = new Vector2(-12f, -2f);
				}
				y -= 44f + Gap;
			}
			if (log != null)
			{
				log.SetParent(column, false);
				TopLeft(log, new Vector2(0f, y), log.sizeDelta);
			}

			// --- Timer pill
			timer.SetParent(column, false);
			TopLeft(timer, new Vector2(RightX, 0f), new Vector2(236f, StripHeight));
			if (timer.TryGetComponent<MPImage>(out var timerPanel))
				NeonUi.StylePanel(timerPanel, StripHeight * 0.5f, 0.85f);
			Circle("RingTrack", timer, NeonPalette.WithAlpha(NeonPalette.Stroke, 0.9f));
			var ring = Circle("Ring", timer, NeonPalette.Cyan);
			ring.type = Image.Type.Filled;
			ring.fillMethod = Image.FillMethod.Radial360;
			ring.fillOrigin = (int)Image.Origin360.Top;
			ring.fillClockwise = false;
			var timerView = timer.GetComponent<DifficultyTimerView>();
			var timerSo = new SerializedObject(timerView);
			timerSo.FindProperty("_image").objectReferenceValue = ring;
			var timeLabel = timerSo.FindProperty("_timerText").objectReferenceValue as UniText;
			var levelLabel = timerSo.FindProperty("_levelText").objectReferenceValue as UniText;
			timerSo.ApplyModifiedPropertiesWithoutUndo();
			if (timeLabel != null)
			{
				NeonUi.StyleLabel(timeLabel, NeonFont.Numbers, 22f, NeonPalette.Text, HorizontalAlignment.Left);
				timeLabel.WordWrap = false;
				Row(timeLabel.rectTransform, 60f, 8f, 28f);
			}
			if (levelLabel != null)
			{
				NeonUi.StyleLabel(levelLabel, NeonFont.TextStrong, 13f, NeonPalette.Muted, HorizontalAlignment.Left);
				levelLabel.WordWrap = false;
				Row(levelLabel.rectTransform, 60f, -14f, 18f);
			}

			// --- Bonus row
			var row = NewRect("BonusRow", column);
			TopLeft(row, new Vector2(RightX, -(StripHeight + Gap)), new Vector2(3 * BonusSize + 2 * 8f, BonusSize));
			var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
			layout.spacing = 8f;
			layout.childAlignment = TextAnchor.UpperLeft;
			layout.childControlWidth = layout.childControlHeight = false;
			layout.childForceExpandWidth = layout.childForceExpandHeight = false;
			var rowView = row.gameObject.AddComponent<HudBonusRow>();
			var rowSo = new SerializedObject(rowView);
			rowSo.FindProperty("_timer").objectReferenceValue = timerView;
			rowSo.FindProperty("_belowTimerY").floatValue = -(StripHeight + Gap);
			rowSo.FindProperty("_topY").floatValue = 0f;
			rowSo.ApplyModifiedPropertiesWithoutUndo();

			int popups = 0;
			foreach (var (field, name) in new[] { ("_speedbar", "SpeedBonus"), ("_shieldbar", "ShieldBonus"), ("_strengthbar", "RageBonus") })
			{
				var property = statsSo.FindProperty(field);
				var oldBar = property.objectReferenceValue as ValueBar;
				if (oldBar == null)
					continue;
				property.objectReferenceValue = BonusPopup(name, row, oldBar);
				popups++;
			}

			statsSo.ApplyModifiedPropertiesWithoutUndo();
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			Debug.Log($"{Log} HUD laid out: health strip, timer pill, {popups} bonus popups.");
		}

		/// <summary>
		/// Square glass popup wrapping an old icon-shaped bonus bar: the icon (track + filled child) moves inside, the
		/// ValueBar moves to the popup root (so the whole popup hides when the bonus ends) with a seconds caption.
		/// </summary>
		private static ValueBar BonusPopup(string name, RectTransform row, ValueBar oldBar)
		{
			var popup = NeonUi.Shape(name, row, NeonPalette.WithAlpha(NeonPalette.Panel, 0.85f), 16f, NeonUi.StrokeWidth,
				NeonPalette.Stroke);
			popup.raycastTarget = false;
			var rect = popup.rectTransform;
			rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
			rect.pivot = new Vector2(0.5f, 0.5f);
			rect.sizeDelta = Vector2.one * BonusSize;

			var oldSo = new SerializedObject(oldBar);
			var fill = oldSo.FindProperty("_bar").objectReferenceValue;
			var gradient = oldSo.FindProperty("_gradient").gradientValue;

			var icon = (RectTransform)oldBar.transform;
			icon.SetParent(rect, false);
			icon.name = "Icon";
			var size = icon.sizeDelta;
			float scale = 36f / Mathf.Max(1f, Mathf.Max(size.x, size.y));
			icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
			icon.anchoredPosition = new Vector2(0f, 7f);
			icon.sizeDelta = size * scale;
			icon.localScale = Vector3.one;
			Object.DestroyImmediate(oldBar);
			if (!icon.gameObject.activeSelf)
				icon.gameObject.SetActive(true);

			var seconds = NeonUi.Label("Seconds", rect, string.Empty, NeonFont.Numbers, 15f, NeonPalette.Text);
			seconds.WordWrap = false;
			var sr = seconds.rectTransform;
			sr.anchorMin = new Vector2(0f, 0f);
			sr.anchorMax = new Vector2(1f, 0f);
			sr.pivot = new Vector2(0.5f, 0f);
			sr.anchoredPosition = new Vector2(0f, 3f);
			sr.sizeDelta = new Vector2(0f, 20f);

			var bar = rect.gameObject.AddComponent<ValueBar>();
			var so = new SerializedObject(bar);
			so.FindProperty("_bar").objectReferenceValue = fill;
			so.FindProperty("_valueText").objectReferenceValue = seconds;
			so.FindProperty("_gradient").gradientValue = gradient;
			so.ApplyModifiedPropertiesWithoutUndo();
			rect.gameObject.SetActive(false); // PlayerStats shows it on pickup
			return bar;
		}

		private static MPImage Circle(string name, RectTransform parent, Color color)
		{
			var image = NeonUi.Shape(name, parent, color, 0f);
			image.DrawShape = DrawShape.Circle;
			var circle = image.Circle;
			circle.FitToRect = true;
			image.Circle = circle;
			image.StrokeWidth = 5f;
			image.raycastTarget = false;
			var r = image.rectTransform;
			r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0.5f);
			r.anchoredPosition = new Vector2(12f, 0f);
			r.sizeDelta = Vector2.one * 36f;
			return image;
		}

		/// <summary>Left-aligned text line inside the timer pill, from <paramref name="x"/> to the right edge.</summary>
		private static void Row(RectTransform r, float x, float y, float height)
		{
			r.anchorMin = new Vector2(0f, 0.5f);
			r.anchorMax = new Vector2(1f, 0.5f);
			r.pivot = new Vector2(0f, 0.5f);
			r.offsetMin = new Vector2(x, y - height * 0.5f);
			r.offsetMax = new Vector2(-12f, y + height * 0.5f);
		}

		/// <summary>Solid <paramref name="color"/>, <paramref name="low"/> at or below <paramref name="threshold"/>.</summary>
		private static Gradient Flat(Color color, Color low, float threshold)
		{
			var g = new Gradient { mode = GradientMode.Fixed };
			g.SetKeys(
				new[] { new GradientColorKey(low, threshold), new GradientColorKey(color, 1f) },
				new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
			return g;
		}

		private static RectTransform NewRect(string name, Transform parent)
		{
			var go = new GameObject(name, typeof(RectTransform));
			go.transform.SetParent(parent, false);
			return (RectTransform)go.transform;
		}

		private static void TopLeft(RectTransform r, Vector2 position, Vector2 size)
		{
			r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
			r.anchoredPosition = position;
			r.sizeDelta = size;
			r.localScale = Vector3.one;
		}
	}
}
