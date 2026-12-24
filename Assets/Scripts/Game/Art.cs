using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Loads the game's sprites (Resources/Art) and builds simple world objects from them.</summary>
public static class Art
{
    static readonly Dictionary<string, Sprite> sprites = new();
    static readonly Dictionary<string, Material> particleMaterials = new();
    static TMP_FontAsset font;
    static Material lineMaterial;

    public static TMP_FontAsset Font => font != null ? font : font = Resources.Load<TMP_FontAsset>("Fonts/Title SDF");

    public static Sprite Get(string name)
    {
        if (sprites.TryGetValue(name, out Sprite sprite) && sprite != null) return sprite;
        sprite = Resources.Load<Sprite>("Art/" + name);
        if (sprite == null) Debug.LogError($"Missing sprite Resources/Art/{name}");
        return sprites[name] = sprite;
    }

    /// <summary>A sprite lying flat on the board, facing the camera. Size is in cells.</summary>
    public static SpriteRenderer Create(string image, Transform parent, Vector3 position, float size, int order, Color? color = null)
    {
        var sprite = new GameObject(image).AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(parent, false);
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
        sprite.transform.localScale = Vector3.one * size;
        sprite.sprite = Get(image);
        sprite.sortingOrder = order;
        sprite.color = color ?? Color.white;
        return sprite;
    }

    public static LineRenderer Line(Transform parent, float width, int order, Color color)
    {
        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));
        var line = new GameObject("Wire").AddComponent<LineRenderer>();
        line.transform.SetParent(parent, false);
        line.sharedMaterial = lineMaterial;
        line.widthMultiplier = width;
        line.startColor = line.endColor = color;
        line.numCapVertices = 6;
        line.numCornerVertices = 6;
        line.sortingOrder = order;
        line.positionCount = 0;
        return line;
    }

    /// <summary>Draws particles with one of the sprites.</summary>
    public static Material ParticleMaterial(string image)
    {
        if (particleMaterials.TryGetValue(image, out Material material) && material != null) return material;
        material = new Material(Shader.Find("Sprites/Default")) { mainTexture = Get(image).texture };
        return particleMaterials[image] = material;
    }

    public static TextMeshPro Text(Transform parent, Vector3 position, string message, float size, Color color, int order)
    {
        var text = new GameObject("Text").AddComponent<TextMeshPro>();
        text.transform.SetParent(parent, false);
        text.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
        text.rectTransform.sizeDelta = new Vector2(12, 2);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.font = Font;
        text.fontSize = size;
        text.color = color;
        text.outlineWidth = 0.28f;
        text.outlineColor = new Color32(42, 23, 89, 255);
        text.sortingOrder = order;
        text.text = message;
        return text;
    }
}
