using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Where a liquidator stands at the start of the level (one per fighter). LiquidatorSystem spawns them as mobs from
/// <see cref="Config"/> on the first frame and keeps them idle until the squad notices the player. See Docs/LiquidatorFeature.md.
/// </summary>
public sealed class LiquidatorPost : MonoBehaviour
{
	[SerializeField, Required] private LiquidatorConfig _config;

	public LiquidatorConfig Config => _config;

	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(1f, 0.4f, 0f, 1f);
		Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(0.7f, 2f, 0.7f));
		Gizmos.DrawLine(transform.position + Vector3.up, transform.position + Vector3.up + transform.forward);
	}
}
