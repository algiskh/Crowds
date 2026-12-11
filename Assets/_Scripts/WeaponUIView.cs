using LightSide;
using UnityEngine;
using UnityEngine.UI;

public class WeaponUIView : MonoBehaviour
{
	[SerializeField] private Image _weaponView;
	[SerializeField] private UniText _ammoText;
	[SerializeField] private UniText _weaponTitle;
	[SerializeField] private UniText _caliberText; // optional: the current weapon's ammo type

	public void SetWeaponView(GunConfig config, int ammo)
	{
		_weaponView.sprite = config.Preview;
		_ammoText.Text = $"{config.MagazineCapacity} / {Reserve(ammo)}";
		_weaponTitle.Text = config.Id;
		if (_caliberText != null)
			_caliberText.Text = config.Caliber.ToDisplay();
	}

	public void UpdateMagazine(int currentAmmo, int maxAmmo)
	{
		_ammoText.Text = $"{currentAmmo} / {Reserve(maxAmmo)}";
	}

	// The reload spends from the reserve before it is topped up again: anything close to Infinite is infinite.
	private static string Reserve(int ammo) => ammo >= AmmoInventoryComponent.Infinite / 2 ? "∞" : ammo.ToString();

	public void ShowReloading(float progress)
	{
		_weaponView.fillAmount = progress;
	}
}
