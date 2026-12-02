using Sirenix.OdinInspector;
using UnityEngine;

// Per-caliber ammo config: the projectile prefab fired for this caliber and the icon shown on
// ammo loot. The gun (GunConfig) defines ballistics (damage/speed/spread); the ammo defines the
// projectile visual and the loot icon.
[CreateAssetMenu(fileName = "AmmoConfig", menuName = "Scriptable Objects/AmmoConfig")]
public class AmmoConfig : ScriptableObject
{
	[Title("Identity")]
	[PreviewField(60, ObjectFieldAlignment.Left), HideLabel, HorizontalGroup("Top", 70)]
	[Tooltip("Icon shown on ammo loot of this caliber.")]
	[SerializeField] private Sprite _lootIcon;

	[VerticalGroup("Top/Right"), LabelText("Caliber")]
	[SerializeField] private Caliber _caliber;

	[VerticalGroup("Top/Right"), LabelText("Aura colour")]
	[Tooltip("Ground ring under this caliber's ammo loot (LootAura), matching the icon colour so calibers read apart. " +
	         "Alpha 0 = the shared ammo gold.")]
	[SerializeField] private Color _auraColor = new(0f, 0f, 0f, 0f);

	[Title("Projectile")]
	[Tooltip("Projectile prefab spawned per shot for this caliber.")]
	[PreviewField(50), HideLabel]
	[SerializeField] private Bullet _projectilePrefab;

	public Caliber Caliber => _caliber;
	public Sprite LootIcon => _lootIcon;
	public bool HasAuraColor => _auraColor.a > 0f;
	public Color AuraColor => _auraColor;
	public Bullet ProjectilePrefab => _projectilePrefab;
}
