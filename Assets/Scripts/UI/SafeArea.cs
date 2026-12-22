using UnityEngine;

/// <summary>Keeps its content clear of notches and rounded corners.</summary>
public class SafeArea : MonoBehaviour
{
    Rect applied;

    void Update()
    {
        Rect safe = Screen.safeArea;
        if (safe == applied || Screen.width == 0 || Screen.height == 0) return;
        applied = safe;
        var rect = (RectTransform)transform;
        rect.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        rect.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
