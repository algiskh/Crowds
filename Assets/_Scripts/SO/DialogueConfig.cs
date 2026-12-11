using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A dialogue: lines shown one by one at the bottom of the screen. Start it with <c>world.StartDialogue(config)</c>.
/// See Docs/DialogueFeature.md.
/// </summary>
[CreateAssetMenu(menuName = "Crowds/Dialogue/Dialogue")]
public sealed class DialogueConfig : ScriptableObject
{
	[Serializable]
	public struct Line
	{
		public DialogueSpeaker Speaker;
		[TextArea(2, 4)] public string Text;
	}

	[SerializeField] private List<Line> _lines = new();

	public IReadOnlyList<Line> Lines => _lines;
}
