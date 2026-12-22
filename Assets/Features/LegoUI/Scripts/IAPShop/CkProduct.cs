using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "IAP - ", menuName = "IAP/Shop Product", order = 1)]
public class CkProduct : ZkProduct
{

    public bool isRemoveADS;
    public int coin;
    internal int healthTimeHour;

    [Header("Shop")]
    public int order;
    public string title;
    [TextArea] public string details;
    [Tooltip("Sprite name in Resources/Art.")]
    public string icon;
    [Tooltip("Small label on the card, e.g. BEST VALUE. Empty = none.")]
    public string badge;
    [Tooltip("Shown in the Editor only; players see the store's own price.")]
    public string suggestedPrice;
    [Tooltip("Of each booster.")]
    public int boosters;
    public int endlessLivesHours;
    [Tooltip("Hidden after it was bought.")]
    public bool once;
}
