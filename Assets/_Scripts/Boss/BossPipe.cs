using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The mouth of an open wall pipe on a boss's platform, +Z = out of the wall: mobs pour out of it in the boss's finale
/// (<see cref="BossSpill"/>, BossSpillSystem). See Docs/BossFeature.md.
/// </summary>
public sealed class BossPipe : MonoBehaviour
{
	private static readonly List<BossPipe> ActiveList = new();
	public static List<BossPipe> Active => ActiveList;

	private void OnEnable() => ActiveList.Add(this);
	private void OnDisable() => ActiveList.Remove(this);

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(0.5f, 0.9f, 0.2f, 0.9f);
		Gizmos.DrawWireSphere(transform.position, 0.4f);
		Gizmos.DrawRay(transform.position, transform.forward * 1.5f);
	}
#endif
}
