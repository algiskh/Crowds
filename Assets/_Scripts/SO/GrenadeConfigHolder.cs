using UnityEngine;

[CreateAssetMenu(fileName = "GrenadeConfigHolder", menuName = "Scriptable Objects/GrenadeConfigHolder")]
public class GrenadeConfigHolder : ScriptableObject
{
	[SerializeField] private GrenadeConfig[] _configs;
	[SerializeField, Min(0), Tooltip("Most grenades the player carries from pickups (0 = no limit). The GrenadeCapacity " +
	                                 "perk multiplies it (×2, ×4). Grenade loot at the limit stays on the ground.")]
	private int _maxCarried = 3;

	public int MaxCarried => _maxCarried;

	/// <summary>First config - the default for starting grenades without an explicit Id.</summary>
	public GrenadeConfig Default => _configs != null && _configs.Length > 0 ? _configs[0] : null;

	public GrenadeConfig GetConfig(string id)
	{
		if (_configs != null)
		{
			foreach (var config in _configs)
			{
				if (config != null && config.Id == id)
					return config;
			}
		}
		Debug.LogError($"GrenadeConfig with ID {id} not found. Falling back to default.");
		return Default;
	}
}
