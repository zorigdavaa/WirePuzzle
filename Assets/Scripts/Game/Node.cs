using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using Random = UnityEngine.Random;

public class Node : MonoBehaviour, ISlotObj
{
    [SerializeField] List<GameObject> Models;
    public bool IsUpgradeAble
    {
        get
        {
            return ModelIndex < Models.Count - 1;
        }
    }
    public int ModelIndex { get; set; }
    public Slot Slot { get; set; }
    // public Renderer Renderer { get; set; }
    // private void Awake()
    // {
    //     Renderer = transform.GetChild(0).GetComponent<Renderer>();
    // }

    public void Upgrade()
    {
        Models[ModelIndex].SetActive(false);
        ModelIndex++;
        Models[ModelIndex].SetActive(true);
    }
    // Charge & Blast blocks are flat sprites instead of the 3D model.
    SpriteRenderer skin;
    string skinName;
    static readonly Color[] skinColors =
    {
        new(1f, 0.45f, 0.53f), new(1f, 0.77f, 0.3f), new(0.33f, 0.89f, 0.66f), new(0.4f, 0.71f, 1f), new(1f, 0.59f, 0.84f)
    };

    /// <summary>What its pieces look like when it bursts.</summary>
    public Color BurstColor { get; private set; } = Color.white;

    public void ApplySkin(string sprite)
    {
        foreach (var old in GetComponentsInChildren<MeshRenderer>(true)) old.enabled = false;
        skinName = sprite;
        BurstColor = skinColors[sprite[^1] - '0'];
        skin = Art.Create(sprite, transform, transform.position, 0.98f, 0);
    }

    /// <summary>Glows in the wire's color while connected to a source; back to its own look when cut off.</summary>
    public void SetWired(bool wired, Color color)
    {
        skin.sprite = Art.Get(wired ? "live" : skinName);
        skin.color = wired ? Color.Lerp(color, Color.white, 0.25f) : Color.white;
        BurstColor = wired ? color : skinColors[skinName[^1] - '0'];
    }

    public void SetOrder(int order) => skin.sortingOrder = order;

    public void Pop()
    {
        DOTween.Kill(transform);
        DOTween.Sequence().SetLink(gameObject)
            .Append(transform.DOScale(1.18f, 0.07f))
            .Append(transform.DOScale(0, 0.13f).SetEase(Ease.InBack))
            .OnComplete(() => Destroy(gameObject));
    }

    public void Shine()
    {
        MeshRenderer render = transform.GetChild(0).GetComponent<MeshRenderer>();

        render.material.EnableKeyword("_EMISSION");

        Color glowColor = Color.cyan * 1.2f;
        render.material.SetColor("_EmissionColor", glowColor);
        render.material.SetColor("_Color", glowColor);
        // Color initColor = render.material.color;
        // StartCoroutine(LocalCor());
        // IEnumerator LocalCor()
        // {
        //     // float t = 0f;
        //     // float time = 0f;
        //     // float duration = 1.0f;
        //     // Color initColor = Color.white;
        //     // Color toColor = Color.yellow;
        //     // while (time < duration)
        //     // {
        //     //     time += Time.deltaTime;
        //     //     t = time / duration;
        //     //     render.material.color = Color.Lerp(initColor, toColor, t);
        //     //     yield return null;
        //     // }
        // }
    }


    internal void Scale()
    {
        StartCoroutine(LocalCor());
        IEnumerator LocalCor()
        {
            float t = 0f;
            float time = 0f;
            float duration = 0.3f;
            Vector3 initScale = transform.localScale;
            Vector3 toScale = initScale * 0.05f;
            Vector3 initPos = transform.position;
            Vector3 toPos = initPos + new Vector3(Random.value, 0, Random.value).normalized * Random.value * 3;

            while (time < duration)
            {
                time += Time.deltaTime;
                t = time / duration;
                transform.position = Vector3.Lerp(transform.position, toPos, t);
                transform.localScale = Vector3.Lerp(transform.localScale, toScale, t);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
