using UnityEngine;

/// <summary>
/// A door leaf on its hinge (the transform turns about its own Y). Nothing moves it in the game; a cutscene filmed on the
/// level opens it (NightShiftCutsceneBuilder). Being a component it also keeps the leaf out of the static merge of
/// LevelRenderOptimizer. <see cref="Opens"/>: the sign of the yaw that opens it outward.
/// </summary>
public sealed class DoorLeaf : MonoBehaviour
{
	[SerializeField] private float _opens = 1f;

	public float Opens => _opens;

	public void Set(float opens) => _opens = opens;
}
