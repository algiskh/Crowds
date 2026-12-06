using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

public enum DailyBonusCategory
{
	Weapon,
	Shooting,
	Enemies,
	Defence,
	Mobility,
	Utility,
}

/// <summary>
/// One daily login bonus ("+5 rounds in the SMG magazine"). A bundle of <see cref="DailyBonusEffect"/>s plus
/// presentation. Lives in <see cref="DailyBonusConfigHolder"/>. SKELETON — see Docs/DailyBonusFeature.md.
/// </summary>
[CreateAssetMenu(fileName = "DailyBonus", menuName = "Scriptable Objects/Daily Bonus/Daily Bonus")]
public class DailyBonusConfig : ScriptableObject
{
	[Title("Identity")]
	[PreviewField(60, ObjectFieldAlignment.Left), HideLabel, HorizontalGroup("Top", 70)]
	[SerializeField] private Sprite _icon;

	[VerticalGroup("Top/Right"), LabelText("ID"), Delayed]
	[Tooltip("Stable id: saved in PlayerPrefs and sent to analytics. Never rename after release.")]
	[SerializeField] private string _id;

	[VerticalGroup("Top/Right")]
	[SerializeField] private DailyBonusCategory _category;

	[VerticalGroup("Top/Right"), MinValue(0), Tooltip("Relative roll weight. 0 = never rolled (kept for old saves).")]
	[SerializeField] private float _weight = 1f;

	[Title("Text (LocalizationHolder keys)")]
	[SerializeField] private string _titleKey;
	[SerializeField] private string _descriptionKey;

	[Title("Effects")]
	[SerializeReference] private List<DailyBonusEffect> _effects = new();

	public string Id => _id;
	public Sprite Icon => _icon;
	public DailyBonusCategory Category => _category;
	public float Weight => _weight;
	public string TitleKey => _titleKey;
	public string DescriptionKey => _descriptionKey;
	public IReadOnlyList<DailyBonusEffect> Effects => _effects;
}
