using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One product in the shop.</summary>
public class ShopCard : MonoBehaviour
{
    public Image icon;
    public TMP_Text title;
    public TMP_Text details;
    public TMP_Text price;
    public GameObject badge;
    public TMP_Text badgeText;
    public Button button;

    public void Show(CkProduct product)
    {
        icon.sprite = Art.Get(product.icon);
        title.text = product.title;
        if (details != null) details.text = product.details;
        price.text = Shop.Price(product);
        badge.SetActive(!string.IsNullOrEmpty(product.badge));
        badgeText.text = product.badge;
    }
}
