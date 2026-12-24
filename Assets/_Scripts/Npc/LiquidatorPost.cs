using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Where a liquidator appears (one per fighter). LiquidatorSystem spawns them as mobs from <see cref="Config"/> when the difficulty
/// stage <see cref="Stage"/> begins (by default at once) and keeps them idle until the squad notices the player. A respawn at a
/// checkpoint brings back the squads its stage still needs (<see cref="IsNeededAt"/>). See Docs/LiquidatorFeature.md.
/// </summary>
public sealed class LiquidatorPost : MonoBehaviour
{
	[SerializeField, Required] private LiquidatorConfig _config;
	[SerializeField, Tooltip("Appears when this stage begins. tutorial = from the start of the level.")]
	private DifficultyLevel _stage = DifficultyLevel.tutorial;
	[SerializeField, Tooltip("The last stage he may still be alive in: a checkpoint of a later one doesn't bring him back. Not after Stage = only Stage.")]
	private DifficultyLevel _until = DifficultyLevel.tutorial;
	[SerializeField, Tooltip("Comes for the player: knows where they are right away.")]
	private bool _alerted;

	public LiquidatorConfig Config => _config;
	public DifficultyLevel Stage => _stage;
	public bool Alerted => _alerted;

	public bool IsNeededAt(DifficultyLevel stage) => stage >= _stage && stage <= (_until > _stage ? _until : _stage);

	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(1f, 0.4f, 0f, 1f);
		Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(0.7f, 2f, 0.7f));
		Gizmos.DrawLine(transform.position + Vector3.up, transform.position + Vector3.up + transform.forward);
	}
}
