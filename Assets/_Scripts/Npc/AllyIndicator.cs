using Scene.UI;
using UnityEngine;

/// <summary>
/// Over an allied soldier's head: a cyan "ours" arrow and a health bar (always shown, unlike the mobs'). Child of the
/// AllySoldier prefab (Build Ally Soldier), shown and fed by ECS.AllySystem.
/// </summary>
public sealed class AllyIndicator : MonoBehaviour
{
	[SerializeField] private MeshHealthBar _bar;
	[SerializeField] private MeshFilter _arrow;

	private static Mesh _arrowMesh;
	private Camera _camera;
	private bool _shown;
	private float _health = -1f;

	public void Setup(float maxHealth)
	{
		_arrow.sharedMesh = ArrowMesh();
		_bar.SetMaxValue(maxHealth);
		gameObject.SetActive(false);
		_shown = false;
	}

	public void Set(bool shown, float health)
	{
		if (shown != _shown)
		{
			_shown = shown;
			gameObject.SetActive(shown);
		}
		if (!shown || Mathf.Approximately(health, _health))
			return;
		_health = health;
		_bar.ApplyValue(health);
	}

	// Not by LookAtCameraSystem: it runs before the soldier turns, and the bar came out tilted.
	private void LateUpdate()
	{
		if (_camera == null)
			_camera = Camera.main;
		if (_camera != null)
			transform.rotation = _camera.transform.rotation;
	}

	// A triangle pointing down, 1 × 1.
	private static Mesh ArrowMesh()
	{
		if (_arrowMesh != null)
			return _arrowMesh;
		_arrowMesh = new Mesh
		{
			name = "AllyArrow",
			vertices = new[] { new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0f, -0.5f) },
			triangles = new[] { 0, 1, 2 },
		};
		_arrowMesh.RecalculateBounds();
		return _arrowMesh;
	}
}
