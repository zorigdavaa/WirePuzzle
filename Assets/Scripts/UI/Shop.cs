using System;
using System.Linq;
using UnityEngine;
using ZKitSDK;
using ZPackage;

/// <summary>
/// Real-money products (Resources/Shop). Each needs a product with the same ID in Google Play / App Store Connect,
/// and has to be listed in ZKitSettings.
/// </summary>
public static class Shop
{
    static CkProduct[] products;

    /// <summary>After a purchase was delivered.</summary>
    public static event Action<CkProduct> Granted;

    public static CkProduct[] Products =>
        products ??= Resources.LoadAll<CkProduct>("Shop").OrderBy(p => p.order).ToArray();

    public static bool Available(CkProduct product) =>
        !(product.isRemoveADS && ZKit.IsNoAds()) && !(product.once && PlayerPrefs.GetInt("bought_" + product.ID, 0) == 1);

    public static string Price(CkProduct product)
    {
        if (Application.isEditor) return product.suggestedPrice;
        string price = ZKit.m_IAPManager != null ? ZKit.m_IAPManager.GetProductPrice(product.ID) : "";
        return string.IsNullOrEmpty(price) || price == "N/A" ? "BUY" : price;
    }

    public static void Buy(CkProduct product, Action<bool> done) => ZKit.BuyProduct(product.ID, success => done(success));

    /// <summary>
    /// Gives what was paid for. Registered with ZKit before it starts, so a purchase that was interrupted is
    /// delivered on the next launch, even before the game scene is open.
    /// </summary>
    public static bool Grant(string productId, string transactionId)
    {
        CkProduct product = Products.FirstOrDefault(p => p.ID == productId);
        if (product == null)
        {
            Debug.LogError("Unknown product: " + productId);
            return false;
        }
        if (product.isRemoveADS)
        {
            PlayerPrefs.SetInt(ZkConstants.PremiumUserPref, 1);
            ZKit.DisableAds();
        }
        if (product.coin > 0)
        {
            if (Z.GM != null) Z.GM.Coin += product.coin;
            else PlayerPrefs.SetInt("coin", PlayerPrefs.GetInt("coin", GameManager.StartCoins) + product.coin);
        }
        if (product.endlessLivesHours > 0) Lives.AddEndless(product.endlessLivesHours);
        if (product.boosters > 0)
        {
            foreach (Booster booster in Enum.GetValues(typeof(Booster))) Boosters.Add(booster, product.boosters);
        }
        if (product.once) PlayerPrefs.SetInt("bought_" + product.ID, 1);
        PlayerPrefs.Save();
        Granted?.Invoke(product);
        return true;
    }
}
