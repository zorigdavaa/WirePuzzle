#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZPackage;
using Random = UnityEngine.Random;

/// <summary>One level inside a creative video, and how it is played.</summary>
public class CreativeScene
{
    /// <summary>A level of the game, or 0 to play Plan.</summary>
    public int Level;
    /// <summary>A board made for the video, as LevelPlan text.</summary>
    public string Plan;
    /// <summary>Piece ids to deal first, split by dots as in LevelData.SequencePreset.</summary>
    public string Pieces;
    /// <summary>Moves to play. Null = the bot plays.</summary>
    public CreativeMove[] Moves;
    public int Seed = 1;
    /// <summary>Seconds of one drag.</summary>
    public float Drag = 0.6f;
    /// <summary>Rest between two moves.</summary>
    public float Rest = 0.3f;
    /// <summary>Cuts to the next scene after this long, even if the level is not over.</summary>
    public float MaxTime = 60;
}

/// <summary>Puts the piece with this id on the board, its lowest left corner at X, Y.</summary>
public class CreativeMove
{
    public int Piece, X, Y;
    /// <summary>First holds the piece over this spot for a moment, then changes its mind.</summary>
    public Vector2Int? Tease;
    public float Drag;
}

public class Creative
{
    public string Name;
    public CreativeScene[] Scenes;

    /// <summary>The videos of batch 01.</summary>
    public static readonly Creative[] All =
    {
        // The piece that saves the day waits in the tray, but the player puts everything somewhere else.
        new()
        {
            Name = "Fail1",
            Scenes = new[]
            {
                new CreativeScene
                {
                    Plan = "0;6;6;10;0,-1,2,6,2;12,3,3,7", Pieces = "0.0.7.3.0.7.1.0.12.2", Drag = 0.75f, Rest = 0.35f,
                    Moves = new CreativeMove[]
                    {
                        new() { Piece = 0, X = 0, Y = 2 },
                        new() { Piece = 0, X = 2, Y = 2 },
                        new() { Piece = 7, X = 0, Y = 4 },
                        new() { Piece = 3, X = 0, Y = 0 },
                        new() { Piece = 0, X = 2, Y = 5, Tease = new Vector2Int(4, 2) },
                        new() { Piece = 7, X = 4, Y = 0 },
                        new() { Piece = 0, X = 4, Y = 3, Drag = 1.3f }
                    }
                }
            }
        },
        new() { Name = "Win1", Scenes = new[] { new CreativeScene { Level = 40, Seed = 3, Drag = 0.42f, Rest = 0.12f } } },
        new() { Name = "Normal1", Scenes = new[] { new CreativeScene { Level = 21, Seed = 2, Drag = 0.8f, Rest = 0.4f } } },
        new()
        {
            Name = "DifferentLevels1",
            Scenes = new[]
            {
                new CreativeScene
                {
                    Level = 1, Pieces = "2.7.0.3.2", Drag = 0.6f, Rest = 0.2f,
                    Moves = new CreativeMove[] { new() { Piece = 2, X = 0, Y = 2 }, new() { Piece = 0, X = 3, Y = 2 } }
                },
                new CreativeScene
                {
                    // A heart
                    Plan = "0;9;8;30;2,-1,5,9,5|0,1,8,7,8;" + Stones("#..###..#", "....#....", ".........", ".........", "#.......#", "##.....##", "###...###", "####.####"),
                    Pieces = "3.1.3.1.2.0.7.2.0", Drag = 0.55f, Rest = 0.18f,
                    Moves = new CreativeMove[]
                    {
                        new() { Piece = 3, X = 1, Y = 5 },
                        new() { Piece = 3, X = 7, Y = 5 },
                        new() { Piece = 1, X = 0, Y = 4 },
                        new() { Piece = 1, X = 8, Y = 4 },
                        new() { Piece = 2, X = 2, Y = 5 },
                        new() { Piece = 0, X = 5, Y = 5 }
                    }
                },
                new CreativeScene { Level = 150, Seed = 5, Drag = 0.4f, Rest = 0.1f, MaxTime = 12 }
            }
        }
    };

    // Rows from top to bottom, # is a stone.
    static string Stones(params string[] rows) => string.Join("|", rows.SelectMany((row, r) =>
        row.Select((c, x) => (c, x)).Where(i => i.c == '#').Select(i => $"{(int)ChargeCellType.Stone},{i.x},{rows.Length - 1 - r}")));
}

/// <summary>
/// Plays a level by itself for an ad video: a hand cursor drags the pieces, every screen of the game is hidden, and
/// only a plain "Level Completed" or "Level Failed" card is shown at the end. Started by CreativeRecorder.
/// </summary>
public class CreativeDirector : MonoBehaviour
{
    const string SceneKey = "CreativeName";
    const float HandSize = 250;

    /// <summary>Set by the recorder. Stop gets the length of the video in seconds.</summary>
    public static Action StartRecording;
    public static Action<int> StopRecording;
    /// <summary>Asset path of the board made from CreativeScene.Plan.</summary>
    public static string PlanPath(string creative, int scene) => $"Assets/LevelData/CreativesTemp/{creative}_{scene}.asset";

    Creative creative;
    int index;
    Level level;
    ChargeBlast charge;
    ChargeInput input;
    Canvas canvas;
    Image hand, holdRing, curtain;
    RectTransform pointer;
    Vector2 finger;
    Piece held;
    float recordedFrom;

    static CreativeScene Current(Creative c, int i) => c.Scenes[i];

    /// <summary>The creative to play when entering play mode. Empty = play normally.</summary>
    public static string Requested
    {
        get => UnityEditor.SessionState.GetString(SceneKey, "");
        set => UnityEditor.SessionState.SetString(SceneKey, value);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        Creative wanted = Creative.All.FirstOrDefault(c => c.Name == Requested);
        if (wanted == null) return;
        Application.runInBackground = true;
        ChargeBlast.TopSpace = 200; // no top bar and boosters, so the board can be bigger
        ChargeBlast.BottomSpace = 200;
        var director = new GameObject("CreativeDirector").AddComponent<CreativeDirector>();
        DontDestroyOnLoad(director.gameObject);
        director.creative = wanted;
        director.Choose(0);
    }

    // Tells LevelSpawner what to load with the scene.
    void Choose(int scene)
    {
        index = scene;
        CreativeScene next = Current(creative, scene);
        GameManager.ReplayLevel = Mathf.Max(1, next.Level);
        UnityEditor.SessionState.SetString(LevelSpawner.TestLevelKey, next.Level > 0 ? "" : PlanPath(creative.Name, scene));
    }

    IEnumerator Start()
    {
        CreateOverlay();
        for (int i = 0; i < creative.Scenes.Length; i++)
        {
            if (i > 0)
            {
                yield return Fade(1);
                Choose(i);
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                yield return null;
            }
            yield return Prepare();
            if (i == 0)
            {
                StartRecording();
                recordedFrom = Time.time;
            }
            else yield return Fade(0);
            yield return Play(Current(creative, i), i == creative.Scenes.Length - 1);
        }
        // Up to a whole second, and at least 15 of them.
        float end = Mathf.Max(15, Mathf.Ceil(Time.time - recordedFrom));
        while (Time.time - recordedFrom < end) yield return null;
        StopRecording(Mathf.RoundToInt(end));
    }

    IEnumerator Prepare()
    {
        while (Z.LS == null || Z.LS.CurrentLevel == null || !Z.LS.CurrentLevel.isInitialized || GameUI.Instance == null) yield return null;
        yield return null;
        level = Z.LS.CurrentLevel;
        charge = level.Charge;
        input = level.GetComponent<ChargeInput>();
        input.enabled = false; // the director drags instead of the mouse
        foreach (Canvas other in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (other == canvas || !other.isRootCanvas || other.renderMode == RenderMode.WorldSpace) continue;
            // Invisible instead of off, so the devices still know where to fly.
            if (!other.TryGetComponent(out CanvasGroup group)) group = other.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
        }
        GameUI.Instance.menu.SetActive(false);
        GameUI.Instance.hud.SetActive(true);
        Z.GM.PlayGame(); // not the play button: no tips, banners or lives
        yield return null;

        CreativeScene scene = Current(creative, index);
        Random.InitState(scene.Seed);
        Z.PieceController.StringToPiecesSeq(scene.Pieces);
        Z.PieceController.Reroll();
        MoveTo(ToScreen(Z.PieceController.pieceSlots[1].position) + new Vector2(200, -330));
        yield return new WaitForSeconds(0.5f);
    }

    IEnumerator Play(CreativeScene scene, bool last)
    {
        float start = Time.time;
        for (int i = 0; Z.IsPlaying && !charge.Locked && Time.time - start < scene.MaxTime; i++)
        {
            Piece piece;
            List<GridNode> cells;
            CreativeMove move = null;
            if (scene.Moves != null)
            {
                if (i >= scene.Moves.Length) break;
                move = scene.Moves[i];
                piece = Z.PieceController.pieceSlots.Select(s => Z.PieceController.GetPieceBySlot(s)).First(p => p != null && p.ID == move.Piece);
                cells = Cells(piece, move.X, move.Y);
            }
            else if (!charge.FindHint(out piece, out cells))
            {
                Debug.LogError($"Creative {creative.Name}: the bot is stuck");
                break;
            }
            int collected = charge.Collected;
            yield return DragPiece(piece, cells, move, move != null && move.Drag > 0 ? move.Drag : scene.Drag);
            // Let the viewer enjoy a connection.
            yield return new WaitForSeconds(scene.Rest + (charge.Collected > collected ? 0.45f : 0));
        }
        while (scene.Moves != null && Z.IsPlaying && charge.Locked) yield return null;
        while (charge.Won && Z.IsPlaying) yield return null;
        Debug.Log($"Creative {creative.Name} scene {index}: {Z.GM.State} after {Time.time - start:0.0}s, {charge.Collected}/{charge.TargetCount}, moves left {level.MoveCount}");
        if (!last || Z.IsPlaying) yield break;
        yield return new WaitForSeconds(0.15f);
        yield return ShowCard(charge.Won);
    }

    #region Hand

    IEnumerator DragPiece(Piece piece, List<GridNode> cells, CreativeMove move, float time)
    {
        Transform slot = Z.PieceController.CurrentSlotObj.First(s => s.Value == piece).Key;
        yield return Glide(ToScreen(slot.position), time * 0.55f);
        Press(true);
        held = piece;
        piece.transform.DOKill();
        piece.transform.DOScale(1, 0.12f).SetLink(piece.gameObject);
        foreach (Node node in piece.GetNodes()) node.SetOrder(30);
        Sfx.Play("pick", 0.6f);
        yield return new WaitForSeconds(0.08f);
        if (move?.Tease != null)
        {
            Vector2 near = FingerFor(piece, Cells(piece, move.Tease.Value.x, move.Tease.Value.y));
            yield return Glide(near, time);
            yield return new WaitForSeconds(0.35f);
            yield return Glide(near + new Vector2(-60, 25), 0.22f);
            yield return Glide(near + new Vector2(20, 0), 0.22f);
            yield return new WaitForSeconds(0.25f);
        }
        yield return Glide(FingerFor(piece, cells), time);
        yield return new WaitForSeconds(0.07f);
        held = null;
        Press(false);
        charge.ShowGhost(null);
        input.Place(piece, cells);
    }

    // The same as ChargeInput.Drag: the piece floats above the finger.
    void LateUpdate()
    {
        HideMoveTexts();
        if (held == null) return;
        Vector3 at = ChargeBlast.ToBoard(finger) + Lift(held);
        held.transform.position = Vector3.Lerp(held.transform.position, at, 1 - Mathf.Exp(-30 * Time.deltaTime));
        var cells = held.GetNodes().Select(n => level.gridController.Grid.GetGridObject((at + n.transform.localPosition).SwitchYZ())).ToList();
        charge.ShowGhost(cells.All(c => c != null && c.Slot.IsFree()) ? cells : null);
    }

    static Vector3 Lift(Piece piece)
    {
        Bounds bounds = ChargeBlast.PieceBounds(piece);
        return Vector3.forward * (bounds.extents.z + 1.1f) - bounds.center;
    }

    static Vector2 FingerFor(Piece piece, List<GridNode> cells) =>
        ToScreen(cells[0].transform.position - piece.GetNodes()[0].transform.localPosition - Lift(piece));

    // The cells of a piece whose lowest left corner is at x, y.
    List<GridNode> Cells(Piece piece, int x, int y)
    {
        List<Vector3> at = piece.GetNodes().Select(n => n.transform.localPosition).ToList();
        float left = at.Min(p => p.x), low = at.Min(p => p.z);
        return at.Select(p => level.gridController.Grid.GetGridObject(x + Mathf.RoundToInt(p.x - left), y + Mathf.RoundToInt(p.z - low))).ToList();
    }

    static Vector2 ToScreen(Vector3 world) => Camera.main.WorldToScreenPoint(world);

    // A slightly curved way, as a real thumb moves.
    IEnumerator Glide(Vector2 to, float time)
    {
        Vector2 from = finger, side = Vector2.Perpendicular(to - from) * 0.07f;
        for (float t = 0; t < time;)
        {
            t += Time.deltaTime;
            float k = DOVirtual.EasedValue(0, 1, Mathf.Clamp01(t / time), Ease.InOutSine);
            MoveTo(Vector2.Lerp(from, to, k) + side * Mathf.Sin(k * Mathf.PI));
            yield return null;
        }
        MoveTo(to);
    }

    void MoveTo(Vector2 screen)
    {
        finger = screen;
        pointer.position = screen;
    }

    // Pressed: the hand shrinks a little and a ring stays under the finger until it lets go.
    void Press(bool down)
    {
        hand.rectTransform.DOKill();
        hand.rectTransform.DOScale(down ? 0.84f : 1, 0.12f).SetLink(hand.gameObject);
        holdRing.DOKill();
        holdRing.rectTransform.DOKill();
        if (down) holdRing.rectTransform.localScale = Vector3.one * 0.4f;
        holdRing.rectTransform.DOScale(down ? 1 : 1.6f, 0.2f).SetEase(Ease.OutCubic).SetLink(holdRing.gameObject);
        holdRing.DOFade(down ? 0.9f : 0, 0.2f).SetLink(holdRing.gameObject);
    }

    #endregion

    #region Overlay

    void CreateOverlay()
    {
        canvas = new GameObject("CreativeCanvas").AddComponent<Canvas>();
        canvas.transform.SetParent(transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        pointer = new GameObject("Pointer", typeof(RectTransform)).GetComponent<RectTransform>();
        pointer.SetParent(canvas.transform, false);
        holdRing = Picture(pointer, "ring", Vector2.zero, Vector2.one * 170);
        holdRing.color = new Color(1, 1, 1, 0);
        hand = Picture(pointer, "hand", Vector2.zero, Vector2.one * HandSize);
        hand.rectTransform.pivot = new Vector2(0.46f, 0.9f); // the finger tip
        hand.rectTransform.anchoredPosition = Vector2.zero;
        curtain = Picture(canvas.transform, null, Vector2.zero, Vector2.one * 4000);
        curtain.color = new Color(0.16f, 0.09f, 0.42f, 0);
    }

    static Image Picture(Transform parent, string sprite, Vector2 position, Vector2 size)
    {
        var image = new GameObject(sprite ?? "Fill", typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        if (sprite != null) image.sprite = Art.Get(sprite);
        image.rectTransform.anchoredPosition = position;
        image.rectTransform.sizeDelta = size;
        return image;
    }

    static TMP_Text Label(Transform parent, string message, Vector2 position, Vector2 size, float fontSize, Color color)
    {
        var text = new GameObject("Label").AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = size;
        text.font = Art.Font;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.outlineWidth = 0.25f;
        text.outlineColor = new Color32(42, 23, 89, 255);
        text.text = message;
        return text;
    }

    IEnumerator Fade(float alpha)
    {
        curtain.transform.SetAsLastSibling();
        yield return curtain.DOFade(alpha, 0.2f).SetLink(curtain.gameObject).WaitForCompletion();
    }

    // Nothing but the title and one button, which the hand taps.
    IEnumerator ShowCard(bool won)
    {
        Image dim = Picture(canvas.transform, null, Vector2.zero, Vector2.one * 4000);
        dim.color = new Color(0.08f, 0.04f, 0.22f, 0);
        dim.DOFade(0.78f, 0.25f).SetLink(dim.gameObject);
        TMP_Text title = Label(canvas.transform, won ? "LEVEL\nCOMPLETED" : "LEVEL\nFAILED", new Vector2(0, 230), new Vector2(1060, 480), won ? 170 : 200,
            won ? new Color(1f, 0.85f, 0.23f) : new Color(1f, 0.42f, 0.48f));
        Image button = Picture(canvas.transform, won ? "btn_green" : "btn_orange", new Vector2(0, -230), new Vector2(560, 190));
        button.type = Image.Type.Sliced;
        button.pixelsPerUnitMultiplier = 72f / 190;
        Label(button.transform, won ? "CONTINUE" : "RETRY", new Vector2(0, 8), new Vector2(520, 150), 88, Color.white);
        pointer.SetAsLastSibling();
        foreach (Transform item in new[] { title.transform, button.transform })
        {
            item.localScale = Vector3.zero;
            item.DOScale(1, 0.4f).SetEase(Ease.OutBack).SetDelay(item == title.transform ? 0.1f : 0.35f).SetLink(item.gameObject);
        }
        yield return new WaitForSeconds(0.9f);
        yield return Glide((Vector2)button.rectTransform.position + new Vector2(60, -30), 0.6f);
        yield return new WaitForSeconds(0.1f);
        Press(true);
        button.rectTransform.DOPunchScale(Vector3.one * -0.12f, 0.3f, 1).SetLink(button.gameObject);
        Sfx.Play("button");
        yield return new WaitForSeconds(0.15f);
        Press(false);
        yield return new WaitForSeconds(0.4f);
    }

    // "+2" and "-5 moves" mean nothing without the moves counter.
    void HideMoveTexts()
    {
        if (level == null) return;
        foreach (TextMeshPro text in level.GetComponentsInChildren<TextMeshPro>())
            if (text.text.Length > 0 && text.text[0] is '+' or '-') text.renderer.enabled = false;
    }

    #endregion
}
#endif
