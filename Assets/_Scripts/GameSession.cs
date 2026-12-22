// Passes the mode and level chosen in the menu to the gameplay scene.
// static survives SceneManager.LoadScene (incl. restart on player death), so
// EntryPoint sees the same level even after the scene reloads. The value is reset only
// on application exit / domain reload (entering Play Mode).
public static class GameSession
{
	public static LevelDefinition SelectedLevel { get; private set; }
	public static GameMode SelectedMode { get; private set; } = GameMode.Campaign;
	// Position of SelectedLevel in its menu library (campaign order), -1 = unknown. For analytics.
	public static int SelectedLevelIndex { get; private set; } = -1;
	// The menu library SelectedLevel came from (campaign order): the win window's "next level" reads it.
	public static LevelLibrary SelectedLibrary { get; private set; }

	// Compatibility with the old call: select only the level, don't touch the mode.
	public static void Select(LevelDefinition level) => SelectedLevel = level;

	// Select mode and level at the same time (from the main menu).
	public static void Select(GameMode mode, LevelDefinition level, int levelIndex = -1, LevelLibrary library = null)
	{
		SelectedMode = mode;
		SelectedLevel = level;
		SelectedLevelIndex = levelIndex;
		SelectedLibrary = library;
	}

	/// <summary>The campaign level after the current one, or null (not a campaign run, last level, unknown order).</summary>
	public static LevelDefinition NextCampaignLevel =>
		SelectedMode == GameMode.Campaign && SelectedLibrary != null && SelectedLevelIndex >= 0
			? SelectedLibrary.Get(SelectedLevelIndex + 1)
			: null;

	/// <summary>Switch the session to <see cref="NextCampaignLevel"/>; false if there is none.</summary>
	public static bool AdvanceCampaign()
	{
		var next = NextCampaignLevel;
		if (next == null)
			return false;
		Select(GameMode.Campaign, next, SelectedLevelIndex + 1, SelectedLibrary);
		return true;
	}

	/// <summary>The library of a level that was started without the menu (<see cref="BootAssets"/>).</summary>
	public static void AttachLibrary(LevelLibrary library)
	{
		int index = -1;
		for (int i = 0; i < library.Count && index < 0; i++)
			if (library.Get(i) == SelectedLevel)
				index = i;
		Select(SelectedMode, SelectedLevel, index, library);
	}

	public static void Clear() => SelectedLevel = null;
}
