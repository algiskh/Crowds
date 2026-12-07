using UnityEngine;

/// <summary>
/// Wall ambush point of the tick jumper (Docs/TickMobFeature.md). The transform sits on the wall face at the height
/// the tick clings to (above the line of fire, ~3 m); its forward is the wall's outward normal. When one of
/// <see cref="Stages"/> starts and the player is at least TickMobConfig.PerchSpawnDistance away, TickSystem spawns
/// <see cref="MobId"/> here, clinging to the wall head down. Place only on walls facing the camera.
/// </summary>
public class TickPerch : MonoBehaviour
{
	[SerializeField, Tooltip("MobConfig id (a TickMobConfig).")]
	private string _mobId = "Tick";
	[SerializeField, Tooltip("A tick appears here when any of these stages starts.")]
	private DifficultyLevel[] _stages;
	[SerializeField, Range(0f, 1f), Tooltip("Chance to spawn at each listed stage start.")]
	private float _chance = 1f;

	public string MobId => _mobId;
	public DifficultyLevel[] Stages => _stages;
	public float Chance => _chance;

	public bool HasStage(DifficultyLevel level)
	{
		if (_stages == null)
			return false;
		foreach (var s in _stages)
			if (s == level)
				return true;
		return false;
	}

	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.9f);
		Gizmos.DrawWireSphere(transform.position, 0.35f);
		Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.8f);
	}
}
