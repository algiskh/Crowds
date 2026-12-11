using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Parent of the <see cref="AllySoldier"/>s placed on a level. They wait in idle until the squad joins the player:
/// when the player walks up (<see cref="JoinOnApproach"/>), or from code — <c>AllySystem.Join(world, squad)</c>: the
/// hook for the future cutscene (switch JoinOnApproach off, call it after the dialogue).
/// See Docs/AllySoldierFeature.md.
/// </summary>
public sealed class AllySquad : MonoBehaviour
{
	[BoxGroup("Join"), Tooltip("Join when the player comes within Join Radius of any soldier. Off = only AllySystem.Join (cutscene).")]
	[SerializeField] private bool _joinOnApproach = true;
	[BoxGroup("Join"), MinValue(0.5f), ShowIf(nameof(_joinOnApproach))]
	[SerializeField] private float _joinRadius = 3.5f;
	[BoxGroup("Join"), Tooltip("UI log line when they join. Empty = none.")]
	[SerializeField] private string _joinMessage = "Солдаты идут с тобой";

	public bool JoinOnApproach => _joinOnApproach;
	public float JoinRadius => _joinRadius;
	public string JoinMessage => _joinMessage;
}
