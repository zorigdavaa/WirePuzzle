using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using ZPackage;
using Random = UnityEngine.Random;

/// <summary>
/// Charge & Blast rules. Devices sit outside the grid, each plugged into one edge cell. When blocks join a
/// device with its source, it wakes up, is collected, and the shortest path between them bursts. Full lines
/// also burst. A burst cracks the ice next to it and picks up bonus moves under it. Collect every device
/// before the moves run out. Added by Level when LevelData.ChargeMode is on.
/// </summary>
public class ChargeBlast : MonoBehaviour
{
    class Target
    {
        public GridNode Cell;
        public Vector3 Position;
        public SpriteRenderer Device;
        public LineRenderer Cord;
        public SpriteRenderer Socket;
        public string Sprite;
        public int Index;
        public bool Collected;
    }

    class Link
    {
        public LinkInfo Info;
        public GridNode Entry;
        public Vector3 Position;
        public SpriteRenderer Device;
        public SpriteRenderer Socket;
        public readonly List<Target> Targets = new();
        public Dictionary<GridNode, GridNode> Parents = new(); // live cell -> previous cell towards the source
        public readonly List<LineRenderer> Wires = new();
        public bool Done => Targets.All(t => t.Collected);
    }

    const float GrowTime = 0.25f;       // power runs from the source to the device
    const float PathShowTime = 0.45f;   // then the blocks start bursting, source first
    const float BurstSpread = 0.35f;    // from the first block to the last
    const float DeviceShowTime = 0.55f; // the device is happy before it flies off
    const float FlyTime = 0.5f;
    const int BlockColors = 5;
    const int BonusMoves = 2;

    // Layout in canvas units (the UI is 1080 wide, or 1920 tall on wide screens).
    const float TopSpace = 350, BottomSpace = 370, TrayHeight = 270;

    public bool Won { get; private set; }
    /// <summary>True while the last move plays out, so nothing more can be placed.</summary>
    public bool Locked => Won || level.MoveCount <= 0;
    public int Collected { get; private set; }
    public int TargetCount { get; private set; }
    public float CellPixels { get; private set; }
    public IEnumerable<string> TargetSprites => links.SelectMany(l => l.Targets).OrderBy(t => t.Index).Select(t => t.Sprite);

    Level level;
    GridController grid;
    Transform[] traySlots;
    SpriteRenderer background;
    float fittedAspect;
    int lastColor = -1;
    int landed;

    readonly List<Link> links = new();
    readonly Dictionary<GridNode, SpriteRenderer> ice = new();
    readonly Dictionary<GridNode, int> iceLeft = new();
    readonly Dictionary<GridNode, SpriteRenderer> bonuses = new();
    readonly HashSet<GridNode> stones = new();
    readonly List<SpriteRenderer> ghosts = new();

    #region Setup

    public void Init(Level owner)
    {
        level = owner;
        grid = owner.gridController;
        LevelData data = owner.Data;

        background = Art.Create("bg", transform, Vector3.down, 1, -100);
        SpriteRenderer board = Art.Create("board", transform, BoardCenter(), 1, -20);
        board.drawMode = SpriteDrawMode.Sliced;
        board.size = new Vector2(grid.X + 0.3f, grid.Y + 0.3f);

        foreach (Slot slot in grid.Slots)
        {
            foreach (var old in slot.GetComponentsInChildren<Renderer>(true)) old.enabled = false;
            foreach (var old in slot.GetComponentsInChildren<Canvas>(true)) old.enabled = false;
            Art.Create("cell", slot.transform, slot.transform.position, 0.98f, -15);
        }
        foreach (ChargeCell cell in data.Cells ?? Array.Empty<ChargeCell>()) CreateCell(cell);
        foreach (ChargeLink link in data.Links) CreateLink(link);
        TargetCount = links.Sum(l => l.Targets.Count);

        GameObject tray = Z.PieceController.SlotsParent[data.PieceCount - 3];
        traySlots = tray.transform.Cast<Transform>().ToArray();
        foreach (Transform slot in traySlots)
        {
            foreach (var old in slot.GetComponentsInChildren<Renderer>(true)) old.enabled = false;
            Art.Create("box", slot, slot.position, 1.4f, -10, new Color(1, 1, 1, 0.75f));
        }
        Layout();
        gameObject.AddComponent<ChargeInput>().Init(level, this);
    }

    Vector3 BoardCenter() =>
        (grid.Slots[0].transform.position + grid.Slots[^1].transform.position) * 0.5f;

    void CreateCell(ChargeCell cell)
    {
        GridNode node = grid.Grid.GetGridObject(cell.Position.x, cell.Position.y);
        Vector3 position = node.transform.position;
        switch (cell.Type)
        {
            case ChargeCellType.Stone:
                node.Slot.SetType(SlotType.Blocked);
                stones.Add(node);
                Art.Create("stone", transform, position, 0.98f, -5);
                break;
            case ChargeCellType.Ice:
            case ChargeCellType.ThickIce:
                node.Slot.SetType(SlotType.Ice);
                iceLeft[node] = cell.Type == ChargeCellType.Ice ? 1 : 2;
                ice[node] = Art.Create("ice" + iceLeft[node], transform, position, 0.98f, -5);
                break;
            case ChargeCellType.Bonus:
                bonuses[node] = Art.Create("bonus", transform, position, 0.8f, -12);
                bonuses[node].transform.DOScale(0.88f, 0.7f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine)
                    .SetLink(bonuses[node].gameObject);
                break;
        }
    }

    void CreateLink(ChargeLink data)
    {
        var link = new Link { Info = LinkInfo.Of(data.Kind), Entry = CellBeside(data.Source), Position = PortPosition(data.Source) };
        link.Device = CreateDevice(link.Info.Source, link.Position);
        CreateCord(link.Position, link.Entry, link.Info.Color);
        link.Socket = CreateSocket(link.Entry, link.Info.Color, 0.85f);
        for (int i = 0; i < data.Targets.Length; i++)
        {
            Vector2Int port = data.Targets[i];
            var target = new Target
            {
                Cell = CellBeside(port),
                Position = PortPosition(port),
                Sprite = link.Info.Targets[i % link.Info.Targets.Length],
                Index = links.Sum(l => l.Targets.Count) + i
            };
            target.Device = CreateDevice(target.Sprite + "_off", target.Position);
            target.Cord = CreateCord(target.Position, target.Cell, Color.Lerp(link.Info.Color, new Color(0.2f, 0.12f, 0.45f), 0.55f));
            target.Socket = CreateSocket(target.Cell, link.Info.Color, 0.3f);
            link.Targets.Add(target);
        }
        links.Add(link);
    }

    SpriteRenderer CreateDevice(string sprite, Vector3 position)
    {
        SpriteRenderer device = Art.Create(sprite, transform, position, 1.06f, 15);
        device.transform.DOScale(1.12f, 0.9f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine)
            .SetDelay(Random.value * 0.8f).SetLink(device.gameObject);
        return device;
    }

    LineRenderer CreateCord(Vector3 port, GridNode cell, Color color)
    {
        LineRenderer cord = Art.Line(transform, 0.2f, 5, color);
        cord.positionCount = 2;
        cord.SetPositions(new[] { port, Vector3.Lerp(cell.transform.position, port, 0.42f) });
        return cord;
    }

    // Frame on the edge cell that has to be filled.
    SpriteRenderer CreateSocket(GridNode cell, Color color, float alpha)
    {
        color.a = alpha;
        SpriteRenderer socket = Art.Create("frame", transform, cell.transform.position, 0.94f, -8, color);
        socket.DOFade(alpha * 0.35f, 0.7f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(socket.gameObject);
        return socket;
    }

    // Ports are written as grid positions one step outside the board.
    GridNode CellBeside(Vector2Int port) =>
        grid.Grid.GetGridObject(Mathf.Clamp(port.x, 0, grid.X - 1), Mathf.Clamp(port.y, 0, grid.Y - 1));

    Vector3 PortPosition(Vector2Int port)
    {
        GridNode cell = CellBeside(port);
        return cell.transform.position + new Vector3(port.x - cell.X, 0, port.y - cell.Y) * 1.14f;
    }

    #endregion

    #region Layout

    void LateUpdate()
    {
        if (grid == null) return;
        if (!Mathf.Approximately(Camera.main.aspect, fittedAspect)) Layout();
        PulseWires();
    }

    // Fits the board between the top bar and the piece tray on any screen shape.
    void Layout()
    {
        Camera cam = Camera.main;
        fittedAspect = cam.aspect;
        float canvasHeight = Mathf.Max(1920, 1080 / cam.aspect), canvasWidth = canvasHeight * cam.aspect;
        // Notches push the top bar and the boosters inwards, see SafeArea.
        float notch = (Screen.height - Screen.safeArea.yMax) / Mathf.Max(1, Screen.height) * canvasHeight;
        float bottom = BottomSpace + Screen.safeArea.yMin / Mathf.Max(1, Screen.height) * canvasHeight;
        float room = canvasHeight - TopSpace - notch - bottom - TrayHeight;
        CellPixels = Mathf.Min(canvasWidth / (grid.X + 2.55f), room / (grid.Y + 2.55f));
        float viewHeight = canvasHeight / CellPixels;
        float cameraHeight = viewHeight / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
        Vector3 center = BoardCenter();
        float ToWorld(float fromBottom) => (fromBottom - canvasHeight * 0.5f) / CellPixels;
        float cameraZ = center.z - ToWorld(bottom + TrayHeight + room * 0.5f);
        cam.transform.position = new Vector3(center.x, cameraHeight, cameraZ);

        float width = Mathf.Min(canvasWidth, 1080);
        for (int i = 0; i < traySlots.Length; i++)
        {
            float x = (i - (traySlots.Length - 1) * 0.5f) * width / traySlots.Length / CellPixels;
            traySlots[i].position = new Vector3(center.x + x, 0, cameraZ + ToWorld(bottom + TrayHeight * 0.5f));
            traySlots[i].localScale = Vector3.one * (width / traySlots.Length * 0.86f / 1.4f / CellPixels);
            Piece piece = Z.PieceController.GetPieceBySlot(traySlots[i]);
            if (piece != null) PlaceInTray(piece, traySlots[i]);
        }

        // 1080x2400 picture at 256 pixels per unit, cropped to cover the screen. It lies one unit lower.
        float cover = Mathf.Max(viewHeight * cam.aspect / (1080 / 256f), viewHeight / (2400 / 256f)) * (cameraHeight + 1) / cameraHeight;
        background.transform.position = new Vector3(center.x, -1, cameraZ);
        background.transform.localScale = Vector3.one * (cover * 1.01f);
        foreach (Link link in links) DrawWires(link);
    }

    /// <summary>Small and centred in its tray slot, whatever its shape.</summary>
    public void PlaceInTray(Piece piece, Transform slot, float time = 0)
    {
        Bounds bounds = PieceBounds(piece);
        float slotSize = slot.localScale.x * 1.4f;
        float scale = Mathf.Min(slotSize * 0.23f, slotSize * 0.84f / Mathf.Max(bounds.size.x, bounds.size.z));
        Vector3 position = slot.position - bounds.center * scale;
        piece.transform.DOKill();
        if (time <= 0)
        {
            piece.transform.localScale = Vector3.one * scale;
            piece.transform.position = position;
            return;
        }
        piece.transform.DOScale(scale, time).SetEase(Ease.OutBack).SetLink(piece.gameObject);
        piece.transform.DOMove(position, time).SetEase(Ease.OutCubic).SetLink(piece.gameObject);
    }

    /// <summary>Around all its cells at full size, relative to the piece.</summary>
    public static Bounds PieceBounds(Piece piece)
    {
        var bounds = new Bounds(piece.GetNodes()[0].transform.localPosition, Vector3.one);
        foreach (Node node in piece.GetNodes()) bounds.Encapsulate(new Bounds(node.transform.localPosition, Vector3.one));
        return bounds;
    }

    /// <summary>Gives a new piece its look and drops it into the tray.</summary>
    public void DressPiece(Piece piece, Transform slot)
    {
        int color = Random.Range(0, BlockColors - 1);
        if (color >= lastColor) color++;
        lastColor = color % BlockColors;
        foreach (Node node in piece.GetNodes()) node.ApplySkin("block" + lastColor);
        PlaceInTray(piece, slot);
        Vector3 scale = piece.transform.localScale;
        piece.transform.localScale = Vector3.zero;
        piece.transform.DOScale(scale, 0.3f).SetEase(Ease.OutBack).SetLink(piece.gameObject);
    }

    #endregion

    #region Connections

    HashSet<GridNode> FilledCells() =>
        new(grid.Slots.Where(s => s.IsFilled()).Select(s => s.GetComponent<GridNode>()));

    // Every filled cell joined to the link's source, with the way back.
    Dictionary<GridNode, GridNode> Flood(Link link, HashSet<GridNode> filled)
    {
        var parents = new Dictionary<GridNode, GridNode>();
        if (!filled.Contains(link.Entry)) return parents;
        parents[link.Entry] = null;
        var queue = new Queue<GridNode>();
        queue.Enqueue(link.Entry);
        while (queue.Count > 0)
        {
            GridNode cell = queue.Dequeue();
            foreach (GridNode next in Beside(cell))
            {
                if (filled.Contains(next) && parents.TryAdd(next, cell)) queue.Enqueue(next);
            }
        }
        return parents;
    }

    static readonly (int X, int Y)[] sides = { (-1, 0), (1, 0), (0, 1), (0, -1) };

    IEnumerable<GridNode> Beside(GridNode cell)
    {
        foreach (var (x, y) in sides)
        {
            int nx = cell.X + x, ny = cell.Y + y;
            if (nx >= 0 && ny >= 0 && nx < grid.X && ny < grid.Y) yield return grid.Grid.GetGridObject(nx, ny);
        }
    }

    List<List<GridNode>> FullLines(HashSet<GridNode> filled) =>
        grid.GetFullLines().Where(line => line.Any(filled.Contains)).ToList();

    void RefreshLive()
    {
        HashSet<GridNode> filled = FilledCells();
        foreach (Link link in links)
        {
            link.Parents = link.Done ? new() : Flood(link, filled);
            link.Socket.enabled = !link.Done && !filled.Contains(link.Entry);
            DrawWires(link);
        }
        foreach (GridNode cell in filled)
        {
            Link live = links.FirstOrDefault(l => l.Parents.ContainsKey(cell));
            cell.Slot.Obj.SetWired(live != null, live?.Info.Color ?? Color.white);
        }
    }

    /// <summary>Wakes every device its source now reaches and bursts paths and full lines. Call after a piece is placed.</summary>
    public void Resolve()
    {
        ShowGhost(null);
        RefreshLive();
        // Everything is read before anything is removed, so one piece can complete several paths and lines.
        var reached = links.SelectMany(l => l.Targets.Where(t => !t.Collected && l.Parents.ContainsKey(t.Cell)).Select(t => (Link: l, Target: t))).ToList();
        List<List<GridNode>> lines = FullLines(FilledCells());
        if (reached.Count == 0 && lines.Count == 0) return;

        var delays = new Dictionary<GridNode, float>();
        foreach (var (link, target) in reached)
        {
            var path = new List<GridNode>();
            for (GridNode cell = target.Cell; cell != null; cell = link.Parents[cell]) path.Add(cell);
            path.Reverse(); // source first
            for (int i = 0; i < path.Count; i++) delays.TryAdd(path[i], PathShowTime + BurstSpread * i / path.Count);
            FlashPath(path.Select(c => c.transform.position).Prepend(link.Position).Append(target.Position).ToArray(), link.Info.Color);
            Collect(link, target);
        }
        foreach (var line in lines)
        {
            for (int i = 0; i < line.Count; i++)
            {
                if (line[i].Slot.IsFilled()) delays.TryAdd(line[i], 0.04f * i);
            }
            FlashLine(line);
        }
        Burst(delays);

        if (reached.Count > 0) { Sfx.Play("connect"); Haptics.Medium(); }
        if (reached.Count > 1)
        {
            // Waking several devices with one piece gives a move back for each extra one.
            AddMoves(reached.Count - 1);
            ShowPopup($"COMBO x{reached.Count}!", $"+{reached.Count - 1} move{(reached.Count > 2 ? "s" : "")}");
        }
        else if (reached.Count == 0) ShowPopup(lines.Count > 1 ? "DOUBLE CLEAR!" : "CLEAR!", null);

        RefreshLive();
        if (!Won && links.All(l => l.Done))
        {
            Won = true;
            DOVirtual.DelayedCall(GrowTime + DeviceShowTime + FlyTime + 0.6f, () =>
            {
                if (Z.IsPlaying) Z.GM.LevelComplete(this, 0);
            }, false).SetLink(gameObject);
        }
    }

    void AddMoves(int count)
    {
        level.MoveCount += count;
        GameUI.Instance?.SetMoves(level.MoveCount, true);
    }

    // Cells are free at once; each block stays visible until its turn to pop.
    void Burst(Dictionary<GridNode, float> delays)
    {
        var cracked = new Dictionary<GridNode, float>();
        foreach (var (cell, delay) in delays)
        {
            Node block = cell.Slot.Obj;
            cell.Slot.Obj = null;
            Vector3 position = cell.transform.position;
            DOVirtual.DelayedCall(delay, () =>
            {
                Color color = block.BurstColor;
                block.Pop();
                Shards(position, color);
                Sfx.Play("pop", 0.55f, Random.Range(0.92f, 1.25f));
            }, false).SetLink(block.gameObject);

            if (bonuses.Remove(cell, out SpriteRenderer bonus))
            {
                level.MoveCount += BonusMoves;
                DOVirtual.DelayedCall(delay, () =>
                {
                    Rise(position, $"+{BonusMoves} moves", new Color(1f, 0.87f, 0.25f));
                    Destroy(bonus.gameObject);
                    Sfx.Play("coin");
                    GameUI.Instance?.SetMoves(level.MoveCount, true);
                }, false).SetLink(gameObject);
            }
            foreach (GridNode next in Beside(cell))
            {
                if (iceLeft.ContainsKey(next) && (!cracked.TryGetValue(next, out float at) || at > delay)) cracked[next] = delay;
            }
        }
        foreach (var (cell, delay) in cracked) CrackIce(cell, 1, delay);
    }

    void CrackIce(GridNode cell, int damage, float delay)
    {
        int left = iceLeft[cell] -= damage;
        SpriteRenderer sprite = ice[cell];
        if (left <= 0)
        {
            iceLeft.Remove(cell);
            ice.Remove(cell);
            cell.Slot.SetType(SlotType.Empty);
        }
        DOVirtual.DelayedCall(delay + 0.05f, () =>
        {
            Sfx.Play("ice", 0.7f);
            Shards(cell.transform.position, new Color(0.75f, 0.95f, 1f));
            if (left <= 0) Destroy(sprite.gameObject);
            else
            {
                sprite.sprite = Art.Get("ice" + left);
                sprite.transform.DOPunchScale(Vector3.one * 0.15f, 0.25f).SetLink(sprite.gameObject);
            }
        }, false).SetLink(gameObject);
    }

    void Collect(Link link, Target target)
    {
        target.Collected = true;
        Collected++;
        Transform device = target.Device.transform;
        bool rocket = target.Sprite == "rocket";
        device.DOKill();
        Sequence show = DOTween.Sequence().SetLink(device.gameObject)
            .AppendInterval(GrowTime)
            .AppendCallback(() =>
            {
                target.Device.sprite = Art.Get(target.Sprite + "_on");
                target.Device.sortingOrder = 25;
                target.Socket.enabled = false;
                Flare(target.Position, 4.5f, link.Info.Color, 0.5f);
                Ring(target.Position, link.Info.Color);
                Rise(target.Position, link.Info.Cheer, Color.white);
                Sfx.Play(link.Info.Sound);
                if (link.Done)
                {
                    link.Device.sprite = Art.Get(link.Info.SourceOn);
                    link.Device.transform.DOPunchRotation(new Vector3(0, 0, 12), 0.6f, 8).SetLink(link.Device.gameObject);
                }
            })
            .Append(device.DOPunchScale(Vector3.one * 0.5f, DeviceShowTime, 5));
        Vector3 goal = GoalPosition(target.Index);
        if (rocket) show.Join(device.DOShakePosition(DeviceShowTime, new Vector3(0.08f, 0, 0.08f), 20));
        show.Append(device.DOMove(goal, FlyTime).SetEase(rocket ? Ease.InCubic : Ease.InOutQuad))
            .Join(device.DOScale(0.6f, FlyTime))
            .OnComplete(() =>
            {
                landed++;
                GameUI.Instance?.GoalReached(target.Index);
                Flare(goal, 1.8f, link.Info.Color, 0.35f);
                Sfx.Play("star", 0.6f, 1 + landed * 0.08f);
                target.Cord.enabled = false;
                Destroy(device.gameObject);
            });
    }

    // The device's place in the top bar, as a point on the board's plane.
    Vector3 GoalPosition(int index)
    {
        if (GameUI.Instance == null) return BoardCenter() + Vector3.forward * (grid.Y * 0.5f + 2);
        return ToBoard(GameUI.Instance.GoalScreenPosition(index));
    }

    /// <summary>The point of the board's plane under a screen position.</summary>
    public static Vector3 ToBoard(Vector2 screen)
    {
        Camera cam = Camera.main;
        return Vector3.Scale(cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, cam.transform.position.y)), new Vector3(1, 0, 1));
    }

    #endregion

    #region Boosters and revive

    /// <summary>Clears a 3x3 area, ice included. Stones stay.</summary>
    public void Bomb(GridNode center)
    {
        SpriteRenderer bomb = Art.Create("bomb", transform, center.transform.position, 0.2f, 30);
        DOTween.Sequence().SetLink(bomb.gameObject)
            .Append(bomb.transform.DOScale(1.5f, 0.45f).SetEase(Ease.OutBack))
            .Append(bomb.transform.DOScale(1.1f, 0.12f))
            .OnComplete(() =>
            {
                Destroy(bomb.gameObject);
                Sfx.Play("bomb");
                Haptics.Heavy();
                Flare(center.transform.position, 7, new Color(1f, 0.75f, 0.3f), 0.45f);
                Ring(center.transform.position, Color.white);
                Shake();
                var area = grid.Slots.Select(s => s.GetComponent<GridNode>())
                    .Where(c => Mathf.Abs(c.X - center.X) <= 1 && Mathf.Abs(c.Y - center.Y) <= 1).ToList();
                foreach (GridNode cell in area.Where(iceLeft.ContainsKey)) CrackIce(cell, 9, 0);
                Burst(area.Where(c => c.Slot.IsFilled()).ToDictionary(c => c, c => 0.03f * (Mathf.Abs(c.X - center.X) + Mathf.Abs(c.Y - center.Y))));
                RefreshLive();
                Z.PieceController.CheckGameOver();
            });
    }

    /// <summary>More moves after a loss, and an empty board if nothing fits any more.</summary>
    public void Revive(int moves)
    {
        AddMoves(moves);
        if (!AnyPieceFits())
        {
            Burst(FilledCells().ToDictionary(c => c, c => 0.03f * (c.X + c.Y)));
            RefreshLive();
        }
    }

    public bool AnyPieceFits() => Z.PieceController.GetPieces().Any(p => grid.IsPlaceAbleSomeWhere(p, out _));

    #endregion

    #region Hints

    /// <summary>Marks where a piece would land; brighter when that connects a device. Null hides it.</summary>
    public void ShowGhost(List<GridNode> cells)
    {
        int count = cells?.Count ?? 0;
        Color color = new Color(1, 1, 1, 0.4f);
        if (count > 0)
        {
            HashSet<GridNode> filled = FilledCells();
            filled.UnionWith(cells);
            foreach (Link link in links.Where(l => !l.Done))
            {
                var parents = Flood(link, filled);
                if (!link.Targets.Any(t => !t.Collected && parents.ContainsKey(t.Cell))) continue;
                color = link.Info.Color;
                color.a = 0.8f;
                break;
            }
        }
        while (ghosts.Count < count) ghosts.Add(Art.Create("live", transform, Vector3.zero, 0.94f, -3));
        for (int i = 0; i < ghosts.Count; i++)
        {
            ghosts[i].enabled = i < count;
            if (i >= count) continue;
            ghosts[i].transform.position = cells[i].transform.position;
            ghosts[i].color = color;
        }
    }

    /// <summary>The placement that brings the devices closest to their sources.</summary>
    public bool FindHint(out Piece bestPiece, out List<GridNode> bestCells)
    {
        bestPiece = null;
        bestCells = null;
        float best = float.MinValue;
        HashSet<GridNode> filled = FilledCells();
        foreach (Piece piece in Z.PieceController.GetPieces())
        {
            List<Vector2> offsets = piece.GetNodesAsOffset();
            foreach (Slot slot in grid.Slots)
            {
                var start = slot.GetComponent<GridNode>();
                var cells = new List<GridNode> { start };
                cells.AddRange(offsets.Select(o => grid.Grid.GetGridObject(start.X + (int)o.x, start.Y + (int)o.y)));
                if (cells.Any(c => c == null || !c.Slot.IsFree())) continue;
                var after = new HashSet<GridNode>(filled);
                after.UnionWith(cells);
                float score = -after.Count * 0.12f;
                foreach (Link link in links.Where(l => !l.Done))
                {
                    var missing = Missing(link.Entry, after);
                    foreach (Target target in link.Targets.Where(t => !t.Collected))
                    {
                        float left = missing.TryGetValue(target.Cell, out int m) ? m : 50;
                        score += left == 0 ? 20 : 8 / left - left * 0.5f;
                    }
                }
                if (score <= best) continue;
                best = score;
                bestPiece = piece;
                bestCells = cells;
            }
        }
        return bestPiece != null;
    }

    // Blocks still needed to join each cell with the start. Ice counts as extra work, stones are walls.
    Dictionary<GridNode, int> Missing(GridNode start, HashSet<GridNode> filled)
    {
        int Cost(GridNode cell) => filled.Contains(cell) ? 0 : iceLeft.TryGetValue(cell, out int left) ? 1 + left * 2 : 1;
        var missing = new Dictionary<GridNode, int> { [start] = Cost(start) };
        var queue = new Queue<GridNode>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            GridNode cell = queue.Dequeue();
            foreach (GridNode next in Beside(cell))
            {
                if (stones.Contains(next)) continue;
                int cost = missing[cell] + Cost(next);
                if (missing.TryGetValue(next, out int known) && known <= cost) continue;
                missing[next] = cost;
                queue.Enqueue(next);
            }
        }
        return missing;
    }

    #endregion

    #region Effects

    void DrawWires(Link link)
    {
        int used = 0;
        foreach (var (cell, parent) in link.Parents)
        {
            if (used == link.Wires.Count) link.Wires.Add(Art.Line(transform, 1, 10, Color.white));
            LineRenderer wire = link.Wires[used++];
            wire.enabled = true;
            wire.positionCount = 2;
            wire.SetPosition(0, parent == null ? Vector3.Lerp(cell.transform.position, link.Position, 0.4f) : parent.transform.position);
            wire.SetPosition(1, cell.transform.position);
        }
        for (int i = used; i < link.Wires.Count; i++) link.Wires[i].enabled = false;
    }

    void PulseWires()
    {
        foreach (Link link in links)
        {
            for (int i = 0; i < link.Wires.Count && link.Wires[i].enabled; i++)
            {
                LineRenderer wire = link.Wires[i];
                float from = Pulse(wire.GetPosition(0), link.Position), to = Pulse(wire.GetPosition(1), link.Position);
                wire.startWidth = Mathf.Lerp(0.1f, 0.26f, from);
                wire.endWidth = Mathf.Lerp(0.1f, 0.26f, to);
                wire.startColor = Color.Lerp(link.Info.Color * 0.8f + Color.black * 0.2f, Color.white, from);
                wire.endColor = Color.Lerp(link.Info.Color * 0.8f + Color.black * 0.2f, Color.white, to);
            }
        }
    }

    // 1 where a pulse is passing, 0 elsewhere. Pulses move away from the source.
    static float Pulse(Vector3 at, Vector3 source)
    {
        float steps = Mathf.Abs(at.x - source.x) + Mathf.Abs(at.z - source.z);
        float wave = Mathf.Cos((steps / 5f - Time.time * 1.4f) * Mathf.PI * 2) * 0.5f + 0.5f;
        return wave * wave * wave;
    }

    void Flare(Vector3 position, float size, Color color, float time)
    {
        SpriteRenderer flare = Art.Create("glow", transform, position, size * 0.4f, 24, color);
        flare.transform.DOScale(size, time).SetEase(Ease.OutQuad).SetLink(flare.gameObject);
        flare.DOFade(0, time).SetEase(Ease.InQuad).SetLink(flare.gameObject).OnComplete(() => Destroy(flare.gameObject));
    }

    void Ring(Vector3 position, Color color)
    {
        SpriteRenderer ring = Art.Create("ring", transform, position, 0.6f, 24, color);
        ring.transform.DOScale(3f, 0.5f).SetEase(Ease.OutCubic).SetLink(ring.gameObject);
        ring.DOFade(0, 0.5f).SetLink(ring.gameObject).OnComplete(() => Destroy(ring.gameObject));
    }

    void Shards(Vector3 position, Color color)
    {
        for (int i = 0; i < 6; i++)
        {
            SpriteRenderer shard = Art.Create("dot", transform, position, Random.Range(0.12f, 0.28f), 22, color);
            Vector2 way = Random.insideUnitCircle.normalized * Random.Range(0.6f, 1.3f);
            float time = Random.Range(0.3f, 0.5f);
            shard.transform.DOMove(position + new Vector3(way.x, 0, way.y), time).SetEase(Ease.OutCubic).SetLink(shard.gameObject);
            shard.transform.DOScale(0, time).SetEase(Ease.InQuad).SetLink(shard.gameObject).OnComplete(() => Destroy(shard.gameObject));
        }
    }

    void FlashLine(List<GridNode> line)
    {
        LineRenderer flash = Art.Line(transform, 0.9f, 21, new Color(1, 1, 1, 0.75f));
        flash.positionCount = 2;
        flash.SetPositions(new[] { line[0].transform.position, line[^1].transform.position });
        DOVirtual.Float(0.9f, 0, 0.35f, w => flash.widthMultiplier = w).SetLink(flash.gameObject).OnComplete(() => Destroy(flash.gameObject));
        Sfx.Play("connect", 0.6f, 1.2f);
    }

    void FlashPath(Vector3[] points, Color color)
    {
        LineRenderer glow = Art.Line(transform, 0.42f, 11, color);
        LineRenderer core = Art.Line(transform, 0.18f, 12, Color.white);
        foreach (LineRenderer flash in new[] { glow, core })
        {
            DOTween.Sequence().SetLink(flash.gameObject)
                .Append(DOVirtual.Float(0, points.Length - 1, GrowTime, t => ShowPart(flash, points, 0, t)).SetEase(Ease.Linear))
                .AppendInterval(PathShowTime - GrowTime)
                .Append(DOVirtual.Float(0, points.Length - 1, BurstSpread, t => ShowPart(flash, points, t, points.Length - 1)).SetEase(Ease.Linear))
                .OnComplete(() => Destroy(flash.gameObject));
        }
    }

    // Draws the line between two distances along the points, counted in points.
    static void ShowPart(LineRenderer line, Vector3[] points, float from, float to)
    {
        var part = new List<Vector3> { PointAt(points, from) };
        for (int i = Mathf.FloorToInt(from) + 1; i < to; i++) part.Add(points[i]);
        part.Add(PointAt(points, to));
        line.positionCount = part.Count;
        line.SetPositions(part.ToArray());
    }

    static Vector3 PointAt(Vector3[] points, float at)
    {
        int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, points.Length - 2);
        return Vector3.Lerp(points[i], points[i + 1], at - i);
    }

    // Small text that floats up, kept inside the screen.
    void Rise(Vector3 position, string message, Color color)
    {
        float half = grid.X * 0.5f;
        position.x = Mathf.Clamp(position.x, BoardCenter().x - half, BoardCenter().x + half);
        position.z = Mathf.Min(position.z, BoardCenter().z + grid.Y * 0.5f - 1); // clear of the goals at the top
        TextMeshPro text = Art.Text(transform, position + Vector3.forward * 0.6f, message, 5, color, 41);
        text.transform.localScale = Vector3.zero;
        text.transform.DOScale(1, 0.25f).SetEase(Ease.OutBack).SetLink(text.gameObject);
        text.transform.DOMove(position + Vector3.forward * 1.3f, 1).SetLink(text.gameObject);
        text.DOFade(0, 0.3f).SetDelay(0.75f).SetLink(text.gameObject).OnComplete(() => Destroy(text.gameObject));
    }

    void ShowPopup(string title, string detail)
    {
        Vector3 center = BoardCenter();
        ShowLine(title, center + Vector3.forward * (detail == null ? 0 : 0.45f), 9.5f, new Color(1f, 0.85f, 0.23f));
        if (detail != null) ShowLine(detail, center + Vector3.back * 0.75f, 6.5f, Color.white);

        void ShowLine(string message, Vector3 position, float size, Color color)
        {
            TextMeshPro text = Art.Text(transform, position, message, size, color, 40);
            text.transform.localScale = Vector3.one * 0.4f;
            text.transform.DOScale(1, 0.35f).SetEase(Ease.OutBack).SetLink(text.gameObject);
            text.DOFade(0, 0.3f).SetDelay(1).SetLink(text.gameObject).OnComplete(() => Destroy(text.gameObject));
        }
    }

    void Shake()
    {
        Transform cam = Camera.main.transform;
        cam.DOComplete();
        cam.DOShakePosition(0.35f, new Vector3(0.25f, 0, 0.25f), 25).SetLink(cam.gameObject);
    }

    #endregion
}
