/// <summary>
/// The "who killed you" line of the fail window from a damage cause (RequestDamageComponent.Cause: a mob id, "bullet",
/// "poison", …). An unknown cause gives no line.
/// </summary>
public static class DeathCauseText
{
	public const string OwnGrenade = "own_grenade";

	public static string Describe(string cause)
	{
		if (cause == OwnGrenade)
			return "Вас убила своя граната";
		string name = Name(cause);
		return name != null ? $"Вас убил: {name}" : null;
	}

	private static string Name(string cause) => cause switch
	{
		"Slow" => "зомби",
		"SlowRotten" => "гнилой зомби",
		"SlowStrong" => "крепкий зомби",
		"SlowSoldier" or "ZombieSoldier" => "зомби-солдат",
		"NbcZombie" => "зомби в химзащите",
		"Fast" => "быстрый зомби",
		"Toxic" or "FastToxic" => "токсичный зомби",
		"ToxicHelmet" => "токсичный зомби в каске",
		"CheerZombie" => "зомби-чирлидер",
		"Fatman" => "толстяк",
		"FatmanStrong" => "громила",
		"GunnerMob" or "GunnerBare" or "bullet" => "стрелок",
		"Grenadier" => "гренадёр",
		"GrenadierElite" => "элитный гренадёр",
		"MoldBlob" or "MoldBlobSmall" => "ком плесени",
		"BloodBlob" or "BloodBlobSmall" => "кровавый ком",
		"Tick" => "клещ",
		"boss" => "босс",
		"poison" => "яд",
		"explosion" => "взрыв",
		_ => null,
	};
}
