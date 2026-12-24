using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A button that squeezes under the finger and springs back. Can also breathe to ask for a tap.</summary>
[RequireComponent(typeof(Button))]
public class PressFeel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    Button button;
    Vector3 size;
    bool breathing;

    public static PressFeel On(Button button) =>
        button.TryGetComponent(out PressFeel feel) ? feel : button.gameObject.AddComponent<PressFeel>();

    void Awake()
    {
        button = GetComponent<Button>();
        size = transform.localScale;
    }

    void OnEnable() => Breathe();

    void OnDisable()
    {
        transform.DOKill();
        transform.localScale = size;
    }

    public void StartBreathing()
    {
        breathing = true;
        if (isActiveAndEnabled) Breathe();
    }

    void Breathe()
    {
        if (!breathing) return;
        transform.DOKill();
        transform.localScale = size;
        transform.DOScale(size * 1.05f, 0.8f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(gameObject);
    }

    public void OnPointerDown(PointerEventData data)
    {
        if (!button.IsInteractable()) return;
        transform.DOKill();
        transform.DOScale(size * 0.88f, 0.07f).SetEase(Ease.OutQuad).SetLink(gameObject);
    }

    public void OnPointerUp(PointerEventData data)
    {
        transform.DOKill();
        transform.DOScale(size, 0.3f).SetEase(Ease.OutBack, 3).SetLink(gameObject).OnComplete(Breathe);
    }
}
