#if !STORE_GOOGLEPLAY // the Google Play build has no Yandex SDK (AndroidStoreBuild)
using System;
using UnityEngine;
using YandexMobileAds;
using YandexMobileAds.Base;

/// <summary>One cached video for the existing perk and checkpoint placements.</summary>
public sealed class YandexRewarded : MonoBehaviour, IRewardedAdsProvider
{
    private const string ProductionId = "";
    private static string Unit => Debug.isDebugBuild ? "demo-rewarded-yandex" : ProductionId;
    private RewardedAdLoader loader;
    private RewardedAd cached;
    private float expires;
    private int failures;

#if UNITY_ANDROID && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (string.IsNullOrWhiteSpace(Unit)) return;
        var go = new GameObject("Yandex rewarded");
        DontDestroyOnLoad(go);
        RewardedAds.SetProvider(go.AddComponent<YandexRewarded>());
    }
#endif
    private void Start()
    {
        YandexAds.SetLocationTracking(false);
        loader = new RewardedAdLoader();
        Load();
    }

    private void Load()
    {
        try
        {
            loader.LoadAd(new AdRequest(Unit), ad =>
            {
                if (!this) { ad.Destroy(); return; }
                cached = ad;
                failures = 0;
                expires = Time.realtimeSinceStartup + 2700;
                if (Debug.isDebugBuild) Debug.Log("[Ads] Demo video ready");
            }, error => Retry(error.ToString()));
        }
        catch (Exception e) { Retry(e.Message); }
    }

    private async void Retry(string reason)
    {
        if (!this) return;
        Debug.LogWarning("[Ads] " + reason);
        await System.Threading.Tasks.Task.Delay(1000 * (2 << Mathf.Min(5, failures++)));
        if (this) Load();
    }

    private void Update()
    {
        if (cached == null || Time.realtimeSinceStartup < expires) return;
        cached.Destroy();
        cached = null;
        Load();
    }

    public bool IsReady(string placement) => cached != null && Time.realtimeSinceStartup < expires;

    public void Show(string placement, Action<bool> onDone)
    {
        if (!IsReady(placement)) { onDone(false); return; }
        var ad = cached;
        cached = null;
        bool earned = false, closed = false;
        void Finish(bool ok)
        {
            if (closed) return;
            closed = true;
            try { ad.Destroy(); }
            finally
            {
                if (this) Load();
                onDone(ok);
            }
        }
        ad.OnRewarded += (_, _) => earned = true;
        ad.OnAdDismissed += (_, _) => Finish(earned);
        ad.OnAdFailedToShow += (_, _) => Finish(false);
        try { ad.Show(); }
        catch (Exception e) { Debug.LogException(e); Finish(false); }
    }

    #if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
    // Only the isolated -adsTest package exposes shortcuts. Never modifies the main app's progress.
    private string result = "DEMO";
    private LevelLibrary campaign;
    private void OnGUI()
    {
        if (Application.identifier != "com.misharee.crowds.adtest" ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MainMenu") return;
        float unit = Screen.height / 12f;
        var style = new GUIStyle(GUI.skin.button) {fontSize = Mathf.RoundToInt(unit * .37f)};
        var box = new Rect(Screen.width * .31f, unit * .15f, Screen.width * .38f, unit);
        GUI.enabled = RewardedAds.IsReady("demo");
        if (GUI.Button(box, GUI.enabled ? result + " | Play rewarded" : "RSYA | Loading...", style))
            RewardedAds.Show("demo", ok =>
            {
                result = ok ? "REWARDED" : "CLOSED";
                Debug.Log("[Ads] Demo " + result);
            });
        GUI.enabled = true;
        if (!campaign && Event.current.type == EventType.Repaint)
            foreach (var library in Resources.FindObjectsOfTypeAll<LevelLibrary>())
                if (library.name == "CampaignLevelLibrary") campaign = library;
        if (!campaign) return;
        box.y += unit;
        box.width *= .5f;
        for (int i = 0; i < campaign.Levels.Count; i++)
        {
            var level = campaign.Levels[i];
            if (!level || (level.name != "Level_Convoy" && level.name != "Level_Baseball")) continue;
            if (GUI.Button(box, level.DisplayName, style))
            {
                GameSession.Select(GameMode.Campaign, level, i, campaign);
                LevelLauncher.Load();
                return;
            }
            box.x += box.width;
        }
    }
#endif

    private void OnDestroy()
    {
        loader?.CancelLoading();
        cached?.Destroy();
    }
}
#endif
