using System.Collections;
using System.Collections.Generic;
using ZKitSDK;
using UnityEngine;
using UnityEngine.SceneManagement;

// #if SW_STAGE_STAGE10_OR_ABOVE
// using SupersonicWisdomSDK;
// #endif

public class Initializer : MonoBehaviour
{
    const float SecondsToWait = 3f;

    // float timer = 0f;
    bool mainSceneLoaded = false;

    void Awake()
    {
        MigrateCandyKitPrefs();
        ZKit.SetPurchaseHandler(Shop.Grant);
        ZKit.Initialize(LoadMainScene);
    }



    // Players updating from a CandyKit build keep their No Ads purchase and install date.
    static void MigrateCandyKitPrefs()
    {
        if (PlayerPrefs.GetInt("CkIsPremium", 0) == 1)
            PlayerPrefs.SetInt(ZkConstants.PremiumUserPref, 1);
        if (PlayerPrefs.HasKey("CkFirstTime") && !PlayerPrefs.HasKey(ZkConstants.FirstTime))
            PlayerPrefs.SetString(ZkConstants.FirstTime, PlayerPrefs.GetString("CkFirstTime"));
        if (PlayerPrefs.GetInt("CkFirstIAP", 0) == 1)
            PlayerPrefs.SetInt(ZkConstants.FirstIAP, 1);
    }

    void LoadMainScene()
    {
        if (mainSceneLoaded) return;
        SceneManager.LoadScene("Main");

        mainSceneLoaded = true;
        enabled = false;
    }

}

// Ideas for future blocks:

// Blocks can have different collectable items that they are levels requirements;
// E.G **** block can be [star, marble, block, Coin] and star marble coins are collected when the that one is destroed in a level.

// Battery Matching: Perhaps a bulb that only lights up if two batteries are connected to it.

// Color Matching: Perhaps a blue battery can only power a blue bulb, or paths can cross if they are different colors.

// One-Way Diodes: Blocks that only allow electricity to flow in one direction.