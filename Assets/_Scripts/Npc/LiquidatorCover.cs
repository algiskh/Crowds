using UnityEngine;

/// <summary>
/// A spot behind cover (a car, a barrier) where a liquidator may crouch. Placed by hand (the probe level builder puts
/// them around every obstacle); LiquidatorSystem takes only spots the player can't see at the moment and looks for a
/// side step from it that opens a line of fire. See Docs/LiquidatorFeature.md.
/// </summary>
public sealed class LiquidatorCover : MonoBehaviour
{
	/// <summary>Entity of the liquidator holding it, -1 = free. Runtime only.</summary>
	[System.NonSerialized] public int Owner = -1;

	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
		Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.3f, 0.35f);
	}
}
