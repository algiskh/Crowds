using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Catalogue + rules of the daily login bonus. Planned to sit on <see cref="MainHolder"/> (gameplay) and be
/// reachable from the main menu (claim popup) — see Docs/tasks/T-004.md. SKELETON.
/// </summary>
[CreateAssetMenu(fileName = "DailyBonusConfigHolder", menuName = "Scriptable Objects/Daily Bonus/Holder")]
public class DailyBonusConfigHolder : ScriptableObject
{
	[Title("Catalogue")]
	[SerializeField, Required] private List<DailyBonusConfig> _bonuses = new();

	[Title("Rules")]
	[SerializeField, Range(0, 23), Tooltip("Local hour when a new day starts (0 = midnight).")]
	private int _rolloverHourLocal = 4;

	[SerializeField, MinValue(0), Tooltip("A bonus can't repeat within this many days.")]
	private int _noRepeatDays = 7;

	[SerializeField, Tooltip("No two bonuses of the same category on consecutive days.")]
	private bool _avoidSameCategoryTwice = true;

	[SerializeField, Tooltip("Off = the bonus is never applied in Tutorial levels (LevelDefinition ids below).")]
	private string[] _disabledLevelIds = { "Level_Tunnel", "Level_Tutorial", "Level_Tutorial2" };

	[Title("Conditions")]
	[SerializeField, MinValue(0), Tooltip("Radius (m) for DailyBonusCrowdCondition.")]
	private float _crowdRadius = 5f;

	public IReadOnlyList<DailyBonusConfig> Bonuses => _bonuses;
	public int RolloverHourLocal => _rolloverHourLocal;
	public int NoRepeatDays => _noRepeatDays;
	public bool AvoidSameCategoryTwice => _avoidSameCategoryTwice;
	public IReadOnlyList<string> DisabledLevelIds => _disabledLevelIds;
	public float CrowdRadius => _crowdRadius;

	public DailyBonusConfig Find(string id)
	{
		// TODO(T-004): lookup by Id (cache into a dictionary on first use).
		throw new System.NotImplementedException();
	}
}
