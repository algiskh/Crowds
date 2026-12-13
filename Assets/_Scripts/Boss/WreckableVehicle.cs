using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A street vehicle a charging boss can smash out of the way (ECS.BossChargeSystem → ECS.VehicleWreckSystem): its obstacle and
/// bullet blocker go at once, the body bursts into pieces (<see cref="VehicleDebris"/>) that fly off along the charge and
/// vanish. Added per placed vehicle by the level
/// builder (the trailer park's lot); without it a vehicle stays indestructible. See Docs/BossFeature.md ▸ Charge.
/// </summary>
[RequireComponent(typeof(NavMeshObstacle))]
public sealed class WreckableVehicle : MonoBehaviour
{
	private static readonly List<WreckableVehicle> ActiveList = new();

	[SerializeField, Tooltip("Pieces of this model (Crowds.EditorTools.VehicleDebrisBuilder). Null = only the explosion.")]
	private VehicleDebris _debris;

	private NavMeshObstacle _obstacle;

	public VehicleDebris Debris => _debris;

	private void Awake() => _obstacle = GetComponent<NavMeshObstacle>();
	private void OnEnable() => ActiveList.Add(this);
	private void OnDisable() => ActiveList.Remove(this);

	/// <summary>Centre of the footprint on the ground.</summary>
	public Vector3 Center
	{
		get
		{
			var center = transform.TransformPoint(_obstacle.center);
			center.y = transform.position.y;
			return center;
		}
	}

	/// <summary>The standing vehicle nearest to a point (flat distance to its footprint), or null if none is that close.</summary>
	public static WreckableVehicle FindAt(Vector3 point, float maxDistance)
	{
		WreckableVehicle best = null;
		float bestDistance = maxDistance;
		foreach (var vehicle in ActiveList)
		{
			if (!vehicle._obstacle.enabled)
				continue; // already smashed
			var local = vehicle.transform.InverseTransformPoint(point) - vehicle._obstacle.center;
			var half = vehicle._obstacle.size * 0.5f;
			float x = Mathf.Max(0f, Mathf.Abs(local.x) - half.x), z = Mathf.Max(0f, Mathf.Abs(local.z) - half.z);
			float distance = Mathf.Sqrt(x * x + z * z);
			if (distance > bestDistance)
				continue;
			bestDistance = distance;
			best = vehicle;
		}
		return best;
	}

	/// <summary>Frees the navmesh and lets bullets through; hides the body (not the crates in its bed).</summary>
	public void Release()
	{
		_obstacle.enabled = false;
		if (TryGetComponent<BulletBlocker>(out var blocker))
			blocker.enabled = false;
		foreach (var body in GetComponentsInChildren<Renderer>())
			if (body.GetComponentInParent<Breakable>() == null)
				body.enabled = false;
	}
}
