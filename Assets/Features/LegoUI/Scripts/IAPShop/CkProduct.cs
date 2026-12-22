using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "IAP - ", menuName = "IAP/Shop Product", order = 1)]
public class CkProduct : ZkProduct
{

    public bool isRemoveADS;
    public int coin;
    internal int healthTimeHour;
}
