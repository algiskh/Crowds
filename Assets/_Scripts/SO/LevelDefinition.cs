using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

// One level for the menu: content prefab + display metadata.
// The gameplay config (LevelConfig) lives on the LevelRoot inside the prefab - a single source
// of truth, so the prefab is self-contained. Here only what the menu needs before instantiation.
[CreateAssetMenu(fileName = "LevelDefinition", menuName = "Scriptable Objects/LevelDefinition")]
public class LevelDefinition : ScriptableObject
{
	[Title("Content")]
	[SerializeField, Required,
	 ValidateInput(nameof(HasLevelRoot), "The prefab root must have a LevelRoot component"),
	 Tooltip("Level prefab: FloorSectors + placed loot/spawn points, with LevelRoot on the root.")]
	private GameObject _levelPrefab;

	[SerializeField, Tooltip("Cutscene scene shown before the level (LevelLauncher): the first time it is entered, and every time the " +
	         "campaign gets here from the previous level. Empty = none. The scene must be in the build settings (AndroidBuild.Scenes).")]
	private string _cutsceneBefore;
	[SerializeField, Tooltip("A cutscene that ends the previous level: plays before the one above. Empty scene = none.")] private Cutscene _cutsceneEarlier;
	[SerializeField, Tooltip("Name of the cutscene in the campaign list (CutsceneRow).")] private string _cutsceneTitle;
	[SerializeField, Tooltip("The same in English. Empty = the Russian one.")] private string _cutsceneTitleEn;
	[SerializeField, ReadOnly, Tooltip("Length of the cutscene, s. Written by CutsceneListing when its scene is saved.")] private float _cutsceneSeconds;

	[Title("Menu")]
	[SerializeField] private string _displayName;
	[SerializeField, PreviewField(60)] private Sprite _icon;

	public GameObject LevelPrefab => _levelPrefab;
	/// <summary>Stable key of the level (asset name): LevelProgress stats are stored under it.</summary>
	public string Id => name;
	public string DisplayName => string.IsNullOrEmpty(_displayName) ? name : _displayName;
	public Sprite Icon => _icon;
	public string CutsceneBefore => _cutsceneBefore;

	/// <summary>Everything that plays before the level, in this order; fields without a scene are left out.</summary>
	public IEnumerable<Cutscene> Cutscenes
	{
		get
		{
			if (!string.IsNullOrEmpty(_cutsceneEarlier.Scene))
				yield return _cutsceneEarlier;
			if (!string.IsNullOrEmpty(_cutsceneBefore))
				yield return new Cutscene { Scene = _cutsceneBefore, TitleRu = _cutsceneTitle, TitleEn = _cutsceneTitleEn, Seconds = _cutsceneSeconds };
		}
	}

	[Serializable]
	public struct Cutscene
	{
		public string Scene;
		[Tooltip("Name in the campaign list (CutsceneRow).")] public string TitleRu;
		[Tooltip("The same in English. Empty = the Russian one.")] public string TitleEn;
		[ReadOnly, Tooltip("Length, s. Written by CutsceneListing when its scene is saved.")] public float Seconds;

		/// <summary>In the language picked in the menu; without a title the name of the scene.</summary>
		public string Title
		{
			get
			{
				string title = GameLanguage.Current == "en" && !string.IsNullOrEmpty(TitleEn) ? TitleEn : TitleRu;
				return string.IsNullOrEmpty(title) ? Scene : title;
			}
		}
	}

	private bool HasLevelRoot(GameObject prefab) =>
		prefab == null || prefab.GetComponent<LevelRoot>() != null;
}
