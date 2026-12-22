using UnityEngine;

/// <summary>
/// What the first launch needs without the main menu (<see cref="Preloader"/>): the intro level alone, and later the campaign
/// library. The library references every level prefab, so it is loaded only while the intro ends (ECS.IntroSystem).
/// Docs/LoadingScreenFeature.md.
/// </summary>
public static class BootAssets
{
	public const string IntroPath = "Boot/Intro";
	public const string CampaignPath = "Boot/Campaign";

	private static ResourceRequest s_campaign;

	public static ResourceRequest LoadIntroAsync() => Resources.LoadAsync<BootAssetRef>(IntroPath);

	public static T Target<T>(ResourceRequest request) where T : Object
	{
		var reference = request.asset as BootAssetRef;
		return reference != null ? reference.Target as T : null;
	}

	// A campaign level started past the menu: GameSession doesn't know what comes after it.
	private static bool NeedsCampaign =>
		GameSession.SelectedLevel != null && GameSession.SelectedLibrary == null && GameSession.SelectedMode == GameMode.Campaign;

	/// <summary>Starts loading the campaign library if the session has none. Repeated calls do nothing.</summary>
	public static void BeginCampaign()
	{
		if (NeedsCampaign && s_campaign == null)
			s_campaign = Resources.LoadAsync<BootAssetRef>(CampaignPath);
	}

	/// <summary>True once <see cref="GameSession"/> knows the campaign order (or it can't be loaded).</summary>
	public static bool CampaignReady()
	{
		if (!NeedsCampaign)
			return true;
		BeginCampaign();
		if (!s_campaign.isDone)
			return false;
		var library = Target<LevelLibrary>(s_campaign);
		s_campaign = null;
		if (library != null)
			GameSession.AttachLibrary(library);
		else
			Debug.LogWarning($"[Boot] Resources/{CampaignPath} not found: run Tools ▸ Crowds ▸ Content ▸ Build Preloader.");
		return true;
	}
}
