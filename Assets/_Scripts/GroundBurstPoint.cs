using UnityEngine;

/// <summary>
/// A place a pack of mobs can burst out of (a grave): the intact look is swapped for the torn-open one at the blast.
/// Used once per run. Picked by <c>ECS.GroundBurstSystem</c>; see Docs/LevelEventsFeature.md (mob bursts).
/// </summary>
public class GroundBurstPoint : MonoBehaviour
{
	[SerializeField, Tooltip("Shown until the burst (a mound).")]
	private GameObject _intact;
	[SerializeField, Tooltip("Shown after the burst (a pit with clods around it).")]
	private GameObject _open;

	public bool IsUsed { get; private set; }

	/// <summary>Reserves the point for a burst that is about to happen.</summary>
	public void Reserve() => IsUsed = true;

	public void Open()
	{
		if (_intact != null)
			_intact.SetActive(false);
		if (_open != null)
			_open.SetActive(true);
	}
}
