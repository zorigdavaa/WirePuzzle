using System;
using UnityEngine;
using ZKitSDK;

/// <summary>When ads are shown and what they give. Removing ads keeps the optional rewarded ones.</summary>
public static class Ads
{
    const int FirstLevel = 5;           // no forced ads before this level
    const float SecondsBetween = 100;   // at least, between two full-screen ads
    static float lastFullScreen = -SecondsBetween;

    /// <summary>Shows a rewarded ad; calls back only if the reward was earned.</summary>
    public static void Reward(string placement, Action onEarned)
    {
        if (!ZKit.IsRewardedAdReady())
        {
#if UNITY_EDITOR
            // There are no ads in the Editor, so the reward is given straight away.
            GameUI.Instance.Toast("Editor: ad skipped, reward given");
            onEarned();
            return;
#else
            ZKit.ShowRewardedVideo(placement, _ => { }); // starts loading the next one
            GameUI.Instance.Toast("No ad available. Try again soon!");
            return;
#endif
        }
        ZKit.ShowRewardedVideo(placement, earned =>
        {
            lastFullScreen = Time.realtimeSinceStartup;
            if (earned) onEarned();
        });
    }

    /// <summary>Between levels. Always continues, with or without an ad.</summary>
    public static void Between(string placement, int level, Action next)
    {
        if (level < FirstLevel || ZKit.IsNoAds() || Time.realtimeSinceStartup - lastFullScreen < SecondsBetween)
        {
            next();
            return;
        }
        lastFullScreen = Time.realtimeSinceStartup;
        ZKit.ShowInterstitial(placement, () => next());
    }

    public static void Banner(bool show, int level)
    {
        if (show && level >= FirstLevel && !ZKit.IsNoAds()) ZKit.ShowBanner();
        else ZKit.HideBanner();
    }
}
