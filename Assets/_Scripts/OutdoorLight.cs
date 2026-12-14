using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A level that is partly under the open sky: crossing the line of this object the player takes the light of the whole level
/// (<see cref="NightLighting"/>) from the indoor look to this one and back. The object's +Z points outside. Used at the mouth of the
/// road tunnel (Docs/TutorialLevelFeature.md ▸ Tunnel).
/// </summary>
public sealed class OutdoorLight : MonoBehaviour
{
	[SerializeField, Required] private NightLighting _lighting;
	[SerializeField] private NightLighting.Look _look;
	[SerializeField, Tooltip("Unlit transparent cover over the indoor part, seen from outside only: fades away on the way in. Optional.")]
	private Renderer _roof;
	[SerializeField, MinValue(0.1f), Tooltip("Metres over which the light changes, centred on the line.")] private float _width = 7f;

	private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

	private Transform _player;
	private MaterialPropertyBlock _roofBlock;
	private float _share = -1f;

	private void LateUpdate()
	{
		if (_player == null)
		{
			var player = FindFirstObjectByType<Player>();
			if (player == null)
				return;
			_player = player.transform;
		}
		float d = Vector3.Dot(_player.position - transform.position, transform.forward);
		float share = Mathf.SmoothStep(0f, 1f, d / _width + 0.5f);
		if (Mathf.Approximately(share, _share))
			return;
		_share = share;
		_lighting.SetOutdoor(_look, share);
		if (_roof == null)
			return;
		_roof.enabled = share > 0f;
		_roofBlock ??= new MaterialPropertyBlock();
		var color = _roof.sharedMaterial.GetColor(BaseColorId);
		color.a = share;
		_roofBlock.SetColor(BaseColorId, color);
		_roof.SetPropertyBlock(_roofBlock);
	}
}
