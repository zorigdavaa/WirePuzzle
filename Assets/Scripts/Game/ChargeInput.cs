using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using ZPackage;

/// <summary>Dragging pieces in Charge & Blast, picking a cell for the bomb, and the helping hand.</summary>
public class ChargeInput : MonoBehaviour
{
    const float IdleTime = 9f; // then a good spot is shown

    Level level;
    ChargeBlast charge;
    Piece held;
    Vector3 heldPosition;
    List<GridNode> spot;
    bool choosingCell;
    float lastAction;
    SpriteRenderer hand;

    // Hard levels are meant to be puzzled out.
    bool Hints => level.Data.Difficulty <= Difficulty.Normal;

    // Level 1 shows the hand for every piece until the first bulb is on.
    bool Teaching => Z.GM.Current == 1 && charge.Collected == 0;

    public void Init(Level owner, ChargeBlast rules)
    {
        level = owner;
        charge = rules;
        hand = Art.Create("hand", transform, Vector3.zero, 1.2f, 60);
        hand.enabled = false;
        lastAction = Time.time;
    }

    /// <summary>The next tap on the board places the bomb.</summary>
    public bool ChoosingCell
    {
        get => choosingCell;
        set
        {
            choosingCell = value;
            GameUI.Instance?.ShowBombHint(value);
        }
    }

    void Update()
    {
        if (!Mb.IsPlaying || charge.Locked || GameUI.PopupOpen)
        {
            if (held != null) Return();
            HideHand();
            lastAction = Time.time;
            return;
        }
        if (Mb.IsDown)
        {
            Vector3 point = ChargeBlast.ToBoard(Mb.MP);
            if (ChoosingCell) ChooseCell(point);
            else Pick(point);
        }
        if (held != null) Drag();
        if (Mb.IsUp && held != null) Drop();
        if (Hints && held == null && !hand.enabled && !ChoosingCell && Time.time - lastAction > (Teaching ? 0.6f : IdleTime)) ShowHand();
    }

    void ChooseCell(Vector3 point)
    {
        GridNode cell = level.gridController.Grid.GetGridObject(point.SwitchYZ());
        if (cell == null) return;
        ChoosingCell = false;
        lastAction = Time.time;
        Boosters.Spend(Booster.Bomb);
        charge.Bomb(cell);
    }

    void Pick(Vector3 point)
    {
        foreach (Transform slot in Z.PieceController.pieceSlots)
        {
            float half = slot.localScale.x * 0.8f;
            if (Mathf.Abs(point.x - slot.position.x) > half || Mathf.Abs(point.z - slot.position.z) > half) continue;
            held = Z.PieceController.GetPieceBySlot(slot);
            if (held == null) return;
            HideHand();
            held.transform.DOKill();
            held.transform.DOScale(1, 0.18f).SetEase(Ease.OutBack).SetLink(held.gameObject);
            foreach (Node node in held.GetNodes()) node.SetOrder(30);
            Sfx.Play("pick", 0.6f);
            Haptics.Light();
            return;
        }
    }

    void Drag()
    {
        // The piece floats above the finger, so it is never hidden by it.
        Bounds bounds = ChargeBlast.PieceBounds(held);
        Vector3 lift = Vector3.forward * (bounds.extents.z + 1.1f);
        heldPosition = ChargeBlast.ToBoard(Mb.MP) + lift - bounds.center;
        held.transform.position = Vector3.Lerp(held.transform.position, heldPosition, 1 - Mathf.Exp(-30 * Time.deltaTime));
        // It leans into the way it is dragged. Only for show: spots are found from heldPosition.
        float lean = Mathf.Clamp((heldPosition.x - held.transform.position.x) * 22, -12, 12);
        held.transform.rotation = Quaternion.Slerp(held.transform.rotation, Quaternion.Euler(0, lean, 0), 1 - Mathf.Exp(-18 * Time.deltaTime));
        List<GridNode> next = FindSpot();
        if (next == null ? spot == null : spot != null && next.SequenceEqual(spot)) return;
        spot = next;
        charge.ShowGhost(spot);
        if (spot == null) return;
        Sfx.Play("pick", 0.18f, 1.7f);
        Haptics.Tick();
    }

    static readonly Vector3[] nudges =
    {
        Vector3.zero, new(0.35f, 0, 0), new(-0.35f, 0, 0), new(0, 0, 0.35f), new(0, 0, -0.35f),
        new(0.35f, 0, 0.35f), new(-0.35f, 0, 0.35f), new(0.35f, 0, -0.35f), new(-0.35f, 0, -0.35f)
    };

    // The cells under the piece, forgiving a miss of up to a third of a cell.
    List<GridNode> FindSpot()
    {
        foreach (Vector3 nudge in nudges)
        {
            var cells = held.GetNodes()
                .Select(n => level.gridController.Grid.GetGridObject((heldPosition + n.transform.localPosition + nudge).SwitchYZ())).ToList();
            if (cells.All(c => c != null && c.Slot.IsFree())) return cells;
        }
        return null;
    }

    void Drop()
    {
        spot = FindSpot();
        if (spot == null)
        {
            Return();
            return;
        }
        Place(held, spot);
        held = null;
        spot = null;
    }

    /// <summary>Puts a tray piece on the board and plays out the move.</summary>
    public void Place(Piece piece, List<GridNode> cells)
    {
        lastAction = Time.time;
        HideHand();
        piece.transform.DOKill();
        piece.transform.localScale = Vector3.one;
        piece.transform.rotation = Quaternion.identity;
        List<Node> nodes = piece.GetNodes().ToList();
        level.gridController.Place(piece, cells);
        foreach (Node node in nodes)
        {
            node.transform.localScale = Vector3.one;
            node.SetOrder(0);
        }
        charge.ShowLanding(cells);
        Sfx.Play("place", 1, Random.Range(0.94f, 1.06f));
        Haptics.Light();
        level.CheckColumnsRows();
        Z.PieceController.NotifyPlaced(piece);
        level.NotifyPiecePlaced(piece);
        Destroy(piece.gameObject);
    }

    void Return()
    {
        Piece piece = held;
        held = null;
        spot = null;
        lastAction = Time.time;
        charge.ShowGhost(null);
        foreach (Node node in piece.GetNodes()) node.SetOrder(0);
        Transform slot = Z.PieceController.CurrentSlotObj.First(s => s.Value == piece).Key;
        charge.PlaceInTray(piece, slot, 0.25f);
        piece.transform.DORotate(Vector3.zero, 0.2f).SetLink(piece.gameObject);
        Sfx.Play("back", 0.6f);
    }

    void ShowHand()
    {
        if (!charge.FindHint(out Piece piece, out List<GridNode> cells)) return;
        charge.ShowGhost(cells);
        Vector3 grip = new(0.25f, 0, -0.45f); // the finger tip points at the piece
        Vector3 from = Z.PieceController.CurrentSlotObj.First(s => s.Value == piece).Key.position;
        Vector3 to = cells.Aggregate(Vector3.zero, (sum, c) => sum + c.transform.position) / cells.Count;
        hand.enabled = true;
        hand.color = Color.white;
        hand.transform.position = from + grip;
        DOTween.Sequence().SetId(this).SetLink(hand.gameObject)
            .Append(hand.transform.DOScale(1, 0.25f))
            .Append(hand.transform.DOMove(to + grip, 0.9f).SetEase(Ease.InOutSine))
            .Append(hand.transform.DOScale(1.2f, 0.25f))
            .AppendInterval(0.35f)
            .SetLoops(Teaching ? -1 : 2, LoopType.Restart)
            .OnComplete(HideHand);
    }

    void HideHand()
    {
        if (!hand.enabled) return;
        DOTween.Kill(this);
        hand.enabled = false;
        lastAction = Time.time;
        charge.ShowGhost(null);
    }
}
