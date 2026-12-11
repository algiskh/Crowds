using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>Who talks in a dialogue: name, face, accent colour. See Docs/DialogueFeature.md.</summary>
[CreateAssetMenu(menuName = "Crowds/Dialogue/Speaker")]
public sealed class DialogueSpeaker : ScriptableObject
{
	[SerializeField] private string _name;
	[SerializeField, PreviewField(96), Tooltip("Square portrait. Empty = the first letter of the name on the accent colour.")]
	private Sprite _portrait;
	[SerializeField, Tooltip("Portrait frame and the name.")] private Color _color = Color.white;
	[SerializeField, Tooltip("The face is on the right side of the screen.")] private bool _onTheRight;

	public string Name => _name;
	public Sprite Portrait => _portrait;
	public Color Color => _color;
	public bool OnTheRight => _onTheRight;
}
