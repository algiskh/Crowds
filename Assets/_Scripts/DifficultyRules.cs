using Game.Settings;

/// <summary>Difficulty the player picks in Settings ▸ Gameplay (not the level stage, DifficultyLevel).</summary>
public enum GameDifficulty
{
	Easy,
	Normal,
	Hard,
}

/// <summary>
/// What each <see cref="GameDifficulty"/> changes: the one place to ask, so the grades stay readable as a table
/// (Docs/DifficultyFeature.md). Read live: a change in the settings acts at once.
/// </summary>
public static class DifficultyRules
{
	private static bool Easy => GameSettings.Difficulty == GameDifficulty.Easy;

	/// <summary>Circles on the floor where enemy grenades land and ticks leap to.</summary>
	public static bool EnemyLandingMarkers => Easy;

	/// <summary>With auto-aim on, the player's grenade flies to the locked enemy; otherwise the hold sets the distance.</summary>
	public static bool GrenadeAutoAim => Easy;

	/// <summary>A liquidator sniper's hit takes the smaller share of the player's health (LiquidatorConfig).</summary>
	public static bool SoftSniper => Easy;

	public static string Title(GameDifficulty difficulty) => difficulty switch
	{
		GameDifficulty.Easy => "Лёгкая",
		GameDifficulty.Normal => "Средняя",
		_ => "Высокая",
	};
}
