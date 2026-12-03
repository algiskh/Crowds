using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Gamepad/keyboard UI navigation glue, active in every scene (self-bootstrapped, DontDestroyOnLoad):
/// <list type="bullet">
/// <item>Nothing (or a hidden / disabled object) selected and a navigation input arrives (stick, D-pad, arrows) →
/// selects the first interactable Selectable on the topmost visible canvas, so the stick never "does nothing"
/// (a window opened without a pre-selection, the selection lost to a background click or a closed page).</item>
/// <item>The selection moved inside a ScrollRect → scrolls it so the selected item stays in the viewport
/// (level list, control settings).</item>
/// </list>
/// </summary>
public sealed class GamepadUiFocus : MonoBehaviour
{
	private const float StickThreshold = 0.5f;
	private const float ScrollPadding = 16f;

	private GameObject _lastSelected;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Bootstrap()
	{
		var go = new GameObject(nameof(GamepadUiFocus));
		DontDestroyOnLoad(go);
		go.AddComponent<GamepadUiFocus>();
	}

	private void Update()
	{
		var eventSystem = EventSystem.current;
		if (eventSystem == null || !NavigationPressed())
			return;

		var current = eventSystem.currentSelectedGameObject;
		if (IsUsable(current))
			return;

		var best = FindTopmostSelectable();
		if (best != null)
			eventSystem.SetSelectedGameObject(best.gameObject);
	}

	private void LateUpdate()
	{
		var eventSystem = EventSystem.current;
		var selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
		if (selected == _lastSelected)
			return;
		_lastSelected = selected;
		if (selected != null)
			KeepInView(selected.transform as RectTransform);
	}

	private static bool NavigationPressed()
	{
		var pad = Gamepad.current;
		if (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold
			|| pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.buttonSouth.wasPressedThisFrame))
			return true;

		var kb = Keyboard.current;
		return kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame
			|| kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame);
	}

	private static bool IsUsable(GameObject go)
	{
		if (go == null || !go.activeInHierarchy)
			return false;
		var selectable = go.GetComponent<Selectable>();
		if (selectable == null)
			return true; // something custom owns the focus (e.g. an input field wrapper) — leave it
		return selectable.IsInteractable() && IsVisible(selectable);
	}

	private static bool IsVisible(Selectable selectable)
	{
		var canvas = selectable.GetComponentInParent<Canvas>();
		if (canvas == null || !canvas.isActiveAndEnabled)
			return false;
		var root = canvas.rootCanvas;
		return root == null || root.isActiveAndEnabled;
	}

	// The first (hierarchy order) interactable, navigable button on the visible canvas drawn on top.
	private static Selectable FindTopmostSelectable()
	{
		Selectable best = null;
		int bestOrder = int.MinValue;
		var all = Selectable.allSelectablesArray; // active + enabled only
		for (int i = 0; i < all.Length; i++)
		{
			var s = all[i];
			// Buttons only: a HUD toggle/slider must never grab the stick (and South) during gameplay.
			if (s is not Button || !s.IsInteractable() || s.navigation.mode == Navigation.Mode.None || !IsVisible(s))
				continue;
			var root = s.GetComponentInParent<Canvas>().rootCanvas;
			int order = root != null ? root.sortingOrder : 0;
			if (best == null || order > bestOrder
				|| (order == bestOrder && IsBefore(s.transform, best.transform)))
			{
				best = s;
				bestOrder = order;
			}
		}
		return best;
	}

	// Hierarchy order: a is above b in the scene tree (siblings compared at their first differing ancestor).
	private static bool IsBefore(Transform a, Transform b)
	{
		if (a.root != b.root)
			return a.root.GetSiblingIndex() < b.root.GetSiblingIndex();
		var pathA = Path(a);
		var pathB = Path(b);
		int n = Mathf.Min(pathA.Length, pathB.Length);
		for (int i = 0; i < n; i++)
		{
			if (pathA[i] != pathB[i])
				return pathA[i] < pathB[i];
		}
		return pathA.Length < pathB.Length;
	}

	private static int[] Path(Transform t)
	{
		int depth = 0;
		for (var p = t; p != null; p = p.parent)
			depth++;
		var path = new int[depth];
		for (var p = t; p != null; p = p.parent)
			path[--depth] = p.GetSiblingIndex();
		return path;
	}

	private static void KeepInView(RectTransform item)
	{
		if (item == null)
			return;
		var scroll = item.GetComponentInParent<ScrollRect>();
		if (scroll == null || scroll.content == null || !item.IsChildOf(scroll.content))
			return;

		var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
		Canvas.ForceUpdateCanvases();
		Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, item);
		Rect view = viewport.rect;
		Vector2 shift = Vector2.zero;

		if (scroll.vertical)
		{
			if (bounds.max.y + ScrollPadding > view.yMax)
				shift.y = bounds.max.y + ScrollPadding - view.yMax;
			else if (bounds.min.y - ScrollPadding < view.yMin)
				shift.y = bounds.min.y - ScrollPadding - view.yMin;
		}
		if (scroll.horizontal)
		{
			if (bounds.max.x + ScrollPadding > view.xMax)
				shift.x = bounds.max.x + ScrollPadding - view.xMax;
			else if (bounds.min.x - ScrollPadding < view.xMin)
				shift.x = bounds.min.x - ScrollPadding - view.xMin;
		}
		if (shift == Vector2.zero)
			return;

		scroll.StopMovement();
		// Content moves opposite to the overflow; the ScrollRect clamps it on its next update.
		scroll.content.anchoredPosition -= shift;
	}
}
