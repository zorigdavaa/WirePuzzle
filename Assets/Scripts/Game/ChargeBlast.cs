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
/// also burst. A burst cracks the ice next to it and picks up bonus moves under it. A wire that reaches a key
/// opens the locks of its colour. Gates and movers change after every move, see Barriers. A bomb counts down
/// every move; a burst next to it defuses it, or it goes off and costs moves. Collect every device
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
    const float TrayHeight = 270;
    /// <summary>Room kept free for the top bar and the boosters. CreativeDirector hides those and needs less.</summary>
    public static float TopSpace = 350, BottomSpace = 370;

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
    int streak; // moves in a row that cleared something
    Juice juice;
    readonly List<Transform> tiles = new(); // what pops up when the level starts
    readonly List<SpriteRenderer> lineGhosts = new();
    readonly List<LineRenderer> previewWires = new();
    readonly HashSet<Target> previewed = new();
    static readonly string[] praise = { "NICE!", "GREAT!", "AMAZING!", "UNSTOPPABLE!" };

    readonly List<Link> links = new();
    readonly Dictionary<GridNode, SpriteRenderer> ice = new();
    readonly Dictionary<GridNode, int> iceLeft = new();
    readonly Dictionary<GridNode, SpriteRenderer> bonuses = new();
    readonly Dictionary<GridNode, int> keyColors = new();
    readonly Dictionary<GridNode, SpriteRenderer> keys = new();
    readonly List<(GridNode Cell, int Color, SpriteRenderer Sprite)> locks = new();
    readonly List<(GridNode Cell, SpriteRenderer Open, SpriteRenderer Closed)> gates = new();
    readonly List<(SpriteRenderer Block, SpriteRenderer Arrow)> movers = new();
    readonly Dictionary<GridNode, int> bombLeft = new();
    readonly Dictionary<GridNode, (SpriteRenderer Block, TextMeshPro Number)> bombs = new();
    LevelBot bot; // knows the barriers and finds hints
    readonly List<SpriteRenderer> ghosts = new();

    #region Setup

    public void Init(Level owner)
    {
        level = owner;
        grid = owner.gridController;
        LevelData data = owner.Data;
        juice = new GameObject("Juice").AddComponent<Juice>();
        juice.transform.SetParent(transform, false);

        background = Art.Create("bg", transform, Vector3.down, 1, -100);
        SpriteRenderer board = Art.Create("board", transform, BoardCenter(), 1, -20);
        board.drawMode = SpriteDrawMode.Sliced;
        board.size = new Vector2(grid.X + 0.3f, grid.Y + 0.3f);

        foreach (Slot slot in grid.Slots)
        {
            foreach (var old in slot.GetComponentsInChildren<Renderer>(true)) old.enabled = false;
            foreach (var old in slot.GetComponentsInChildren<Canvas>(true)) old.enabled = false;
            tiles.Add(Art.Create("cell", slot.transform, slot.transform.position, 0.98f, -15).transform);
        }
        ChargeCell[] cells = data.Cells ?? Array.Empty<ChargeCell>();
        bot = new LevelBot(grid.X, grid.Y, data.Links, cells);
        foreach (ChargeCell cell in cells) CreateCell(cell);
        ShowBarriers(null);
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
                tiles.Add(Art.Create("stone", transform, position, 0.98f, -5).transform);
                break;
            case ChargeCellType.Ice:
            case ChargeCellType.ThickIce:
                node.Slot.SetType(SlotType.Ice);
                iceLeft[node] = cell.Type == ChargeCellType.Ice ? 1 : 2;
                ice[node] = Art.Create("ice" + iceLeft[node], transform, position, 0.98f, -5);
                tiles.Add(ice[node].transform);
                break;
            case ChargeCellType.Bonus:
                // Above the blocks: it still waits there until its block bursts.
                bonuses[node] = Art.Create("bonus", transform, position, 0.66f, 12);
                bonuses[node].transform.DOScale(0.74f, 0.7f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine)
                    .SetLink(bonuses[node].gameObject);
                break;
            case ChargeCellType.GateClosed:
            case ChargeCellType.GateOpen:
                gates.Add((node, Art.Create("gate_off", transform, position, 0.96f, -13), Art.Create("gate_on", transform, position, 0.98f, -5)));
                break;
            case ChargeCellType.Mover:
                CreateMover(position, grid.Grid.GetGridObject(cell.To.x, cell.To.y).transform.position);
                break;
            case ChargeCellType.Lock:
            case ChargeCellType.Lock2:
                node.Slot.SetType(SlotType.Blocked);
                int color = cell.Type - ChargeCellType.Lock;
                locks.Add((node, color, Art.Create("lock" + color, transform, position, 0.98f, -5)));
                tiles.Add(locks[^1].Sprite.transform);
                break;
            case ChargeCellType.Bomb:
                node.Slot.SetType(SlotType.Blocked);
                bombLeft[node] = cell.Timer;
                SpriteRenderer block = Art.Create("timebomb", transform, position, 0.98f, -5);
                bombs[node] = (block, Art.Text(block.transform, position + new Vector3(-0.03f, 0, -0.03f), cell.Timer.ToString(), 5.5f, Color.white, -4));
                break;
            case ChargeCellType.Key:
            case ChargeCellType.Key2:
                keyColors[node] = cell.Type - ChargeCellType.Key;
                // Above the blocks, so it is never forgotten under one.
                keys[node] = Art.Create("key" + keyColors[node], transform, position, 0.8f, 12);
                keys[node].transform.DORotate(new Vector3(90, 0, 12), 0.6f).From(new Vector3(90, 0, -12)).SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine).SetLink(keys[node].gameObject);
                break;
        }
    }

    // A rail with a stop at each end, and the block that slides on it.
    void CreateMover(Vector3 from, Vector3 to)
    {
        Color railColor = new Color(1f, 0.62f, 0.18f, 0.55f);
        LineRenderer rail = Art.Line(transform, 0.1f, -12, railColor);
        rail.positionCount = 2;
        rail.SetPositions(new[] { from, to });
        Art.Create("dot", transform, from, 0.26f, -12, railColor);
        Art.Create("dot", transform, to, 0.26f, -12, railColor);
        SpriteRenderer block = Art.Create("barrier", transform, from, 0.98f, -4);
        SpriteRenderer arrow = Art.Create("arrow", block.transform, from, 0.5f, -3);
        movers.Add((block, arrow));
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
        juice.CenterOn(new Vector3(center.x, -0.5f, cameraZ));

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
        List<GridNode> dark = FilledCells().Where(c => !c.Slot.Obj.Wired).ToList();
        RefreshLive();
        // Everything is read before anything is removed, so one piece can complete several paths and lines.
        var reached = links.SelectMany(l => l.Targets.Where(t => !t.Collected && l.Parents.ContainsKey(t.Cell)).Select(t => (Link: l, Target: t))).ToList();
        List<List<GridNode>> lines = FullLines(FilledCells());
        List<GridNode> wiredKeys = keys.Keys.Where(k => links.Any(l => l.Parents.ContainsKey(k))).ToList();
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
        AddLines(lines, delays);
        bool cleared = delays.Count > 0;
        streak = cleared ? streak + 1 : 0;
        if (!cleared) ShowPower(dark.Where(c => c.Slot.Obj.Wired).ToList());
        Burst(delays);
        foreach (GridNode key in wiredKeys) CollectKey(key, GrowTime);

        if (reached.Count > 0) Sfx.Play("connect", 1, Mathf.Pow(2, Mathf.Min(streak - 1, 5) / 12f));
        if (reached.Count > 2) Haptics.Heavy();
        else if (cleared) Haptics.Medium();
        if (reached.Count + lines.Count > 1)
        {
            float strength = 0.05f * Mathf.Min(reached.Count + lines.Count, 4);
            DOVirtual.DelayedCall(reached.Count > 0 ? GrowTime : 0, () => Shake(strength), false).SetLink(gameObject);
        }
        if (reached.Count > 1)
        {
            // Waking several devices with one piece gives a move back for each extra one.
            AddMoves(reached.Count - 1);
            ShowPopup($"COMBO x{reached.Count}!", $"+{reached.Count - 1} move{(reached.Count > 2 ? "s" : "")}");
            Cheer(6 + 6 * reached.Count);
        }
        else if (streak > 1)
        {
            ShowPopup(praise[Mathf.Min(streak - 2, praise.Length - 1)], $"{streak} in a row");
            if (streak > 2) Cheer(4 * Mathf.Min(streak, 6));
        }
        else if (reached.Count == 0 && lines.Count > 0) ShowPopup(lines.Count > 1 ? "DOUBLE CLEAR!" : "CLEAR!", null);

        bool finished = links.All(l => l.Done);
        if (!finished)
        {
            TickBombs();
            MoveBarriers(delays);
        }
        RefreshLive();
        if (!Won && finished)
        {
            Won = true;
            float home = GrowTime + DeviceShowTime + FlyTime;
            DOVirtual.DelayedCall(home + 0.05f, Celebrate, false).SetLink(gameObject);
            DOVirtual.DelayedCall(home + 1.1f, () =>
            {
                if (Z.IsPlaying) Z.GM.LevelComplete(this, 0);
            }, false).SetLink(gameObject);
        }
    }

    void AddLines(List<List<GridNode>> lines, Dictionary<GridNode, float> delays)
    {
        foreach (var line in lines)
        {
            for (int i = 0; i < line.Count; i++)
            {
                if (line[i].Slot.IsFilled()) delays.TryAdd(line[i], 0.04f * i);
            }
            FlashLine(line);
        }
    }

    void AddMoves(int count)
    {
        level.MoveCount += count;
        level.ShowMoveCount(true);
    }

    // Cells are free at once; each block stays visible until its turn to pop.
    void Burst(Dictionary<GridNode, float> delays)
    {
        var cracked = new Dictionary<GridNode, float>();
        // Blocks that pop later sound higher, and a streak starts higher.
        List<float> order = delays.Values.Distinct().OrderBy(d => d).ToList();
        int key = Mathf.Clamp(streak - 1, 0, 5);
        foreach (var (cell, delay) in delays)
        {
            int step = order.BinarySearch(delay);
            if (order.Count > 10) step = step * 9 / (order.Count - 1);
            Node block = cell.Slot.Obj;
            cell.Slot.Obj = null;
            Vector3 position = cell.transform.position;
            DOVirtual.DelayedCall(delay, () =>
            {
                Color color = block.BurstColor;
                block.Pop();
                Shards(position, color);
                Sfx.Play("pop", 0.55f, Juice.Note(step, key));
            }, false).SetLink(block.gameObject);

            if (bonuses.Remove(cell, out SpriteRenderer bonus))
            {
                level.MoveCount += BonusMoves;
                MovesOnTheWay += BonusMoves;
                DOVirtual.DelayedCall(delay, () =>
                {
                    Destroy(bonus.gameObject);
                    FlyToMoves(position);
                }, false).SetLink(gameObject);
            }
            CollectKey(cell, delay);
            foreach (GridNode next in Beside(cell))
            {
                if (iceLeft.ContainsKey(next) && (!cracked.TryGetValue(next, out float at) || at > delay)) cracked[next] = delay;
                DefuseBomb(next, delay);
            }
        }
        foreach (var (cell, delay) in cracked) CrackIce(cell, 1, delay);
    }

    /// <summary>Bonus moves that are won but still flying to the counter.</summary>
    public int MovesOnTheWay { get; private set; }

    // "+2" pops out of the block and flies to the moves counter, which goes up when it lands.
    void FlyToMoves(Vector3 position)
    {
        Color gold = new Color(1f, 0.87f, 0.25f);
        TextMeshPro text = Art.Text(transform, position, $"+{BonusMoves}", 9, gold, 42);
        text.transform.localScale = Vector3.zero;
        Flare(position, 2.5f, gold, 0.35f);
        Sfx.Play("coin");
        Vector3 goal = GameUI.Instance != null ? ToBoard(GameUI.Instance.MovesScreenPosition) : position;
        DOTween.Sequence().SetLink(text.gameObject)
            .Append(text.transform.DOScale(1.2f, 0.25f).SetEase(Ease.OutBack))
            .AppendInterval(0.15f)
            .Append(text.transform.DOMove(goal, 0.55f).SetEase(Ease.InQuad))
            .Join(text.transform.DOScale(0.8f, 0.55f))
            .OnComplete(() =>
            {
                MovesOnTheWay -= BonusMoves;
                level.ShowMoveCount(true);
                Sfx.Play("star", 0.7f);
                Destroy(text.gameObject);
            });
    }

    void CollectKey(GridNode cell, float delay)
    {
        if (!keys.Remove(cell, out SpriteRenderer key)) return;
        int color = keyColors[cell];
        bot.Opened[color] = true;
        Color shine = color == 0 ? new Color(1f, 0.8f, 0.25f) : new Color(0.35f, 0.82f, 1f);
        key.transform.DOKill();
        key.sortingOrder = 26;
        key.transform.DOScale(1.3f, 0.25f).SetDelay(delay).SetEase(Ease.OutBack).SetLink(key.gameObject);
        DOVirtual.DelayedCall(delay, () =>
        {
            Sfx.Play("star");
            Ring(cell.transform.position, shine);
            Rise(cell.transform.position, "Unlocked!", shine);
        }, false).SetLink(key.gameObject);
        key.DOFade(0, 0.25f).SetDelay(delay + 0.4f).SetLink(key.gameObject).OnComplete(() => Destroy(key.gameObject));
        foreach (var item in locks.Where(l => l.Color == color).ToList())
        {
            locks.Remove(item);
            item.Cell.Slot.SetType(SlotType.Empty);
            DOVirtual.DelayedCall(delay + 0.35f, () =>
            {
                Shards(item.Cell.transform.position, shine);
                Destroy(item.Sprite.gameObject);
            }, false).SetLink(item.Sprite.gameObject);
        }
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

    #endregion

    #region Bombs

    void DefuseBomb(GridNode cell, float delay)
    {
        if (!bombs.Remove(cell, out var bomb)) return;
        bombLeft.Remove(cell);
        cell.Slot.SetType(SlotType.Empty);
        bomb.Block.transform.DOKill();
        DOVirtual.DelayedCall(delay + 0.05f, () =>
        {
            Vector3 position = cell.transform.position;
            Shards(position, new Color(0.79f, 0.74f, 1f));
            Rise(position, "Defused!", new Color(0.55f, 1f, 0.6f));
            Sfx.Play("star", 0.8f);
            Destroy(bomb.Block.gameObject);
        }, false).SetLink(bomb.Block.gameObject);
    }

    void TickBombs()
    {
        foreach (GridNode cell in bombs.Keys.ToList())
        {
            int left = --bombLeft[cell];
            var (block, number) = bombs[cell];
            if (left <= 0)
            {
                Explode(cell);
                continue;
            }
            number.text = left.ToString();
            if (left > 3) continue;
            number.color = new Color(1f, 0.45f, 0.5f);
            block.transform.DOKill(true);
            block.transform.DOPunchScale(Vector3.one * 0.25f, 0.4f, 5).SetLink(block.gameObject);
        }
    }

    void Explode(GridNode cell)
    {
        Vector3 position = cell.transform.position;
        Destroy(bombs[cell].Block.gameObject);
        bombs.Remove(cell);
        bombLeft.Remove(cell);
        cell.Slot.SetType(SlotType.Empty);
        // The move just made is still to be taken off, see Level.NotifyPiecePlaced.
        level.MoveCount = Mathf.Max(1, level.MoveCount - LevelBot.BombMoves);
        Flare(position, 5, new Color(1f, 0.55f, 0.2f), 0.45f);
        Ring(position, Color.white);
        Shards(position, new Color(1f, 0.6f, 0.2f));
        Rise(position, $"-{LevelBot.BombMoves} moves", new Color(1f, 0.45f, 0.5f));
        Shake();
        Sfx.Play("bomb");
        Haptics.Heavy();
    }

    #endregion

    #region Barriers

    int Number(GridNode cell) => cell.Y * grid.X + cell.X;
    GridNode CellAt(int number) => grid.Grid.GetGridObject(number % grid.X, number / grid.X);

    // Tells the bot what the board looks like now.
    void UpdateBot()
    {
        foreach (Slot slot in grid.Slots)
        {
            GridNode cell = slot.GetComponent<GridNode>();
            bot.Filled[Number(cell)] = slot.IsFilled();
            bot.Ice[Number(cell)] = iceLeft.TryGetValue(cell, out int left) ? left : 0;
            bot.Timers[Number(cell)] = bombLeft.TryGetValue(cell, out int time) ? time : 0;
        }
        for (int l = 0; l < links.Count; l++)
            for (int t = 0; t < links[l].Targets.Count; t++) bot.Collected[l][t] = links[l].Targets[t].Collected;
    }

    void MoveBarriers(Dictionary<GridNode, float> bursting)
    {
        if (gates.Count == 0 && movers.Count == 0) return;
        UpdateBot();
        bot.Barriers.Step(bot.Filled);
        ShowBarriers(bursting);
        // A barrier can close the last gap in a line.
        List<List<GridNode>> lines = FullLines(FilledCells());
        if (lines.Count == 0) return;
        var delays = new Dictionary<GridNode, float>();
        AddLines(lines, delays);
        Burst(delays);
        ShowBarriers(bursting); // the arrows may point elsewhere now
    }

    // Makes slots and pictures match the barriers. Those moving onto bursting blocks wait for them.
    void ShowBarriers(Dictionary<GridNode, float> bursting)
    {
        UpdateBot();
        Barriers barriers = bot.Barriers;
        bool first = bursting == null;
        float Wait(GridNode cell) => !first && bursting.TryGetValue(cell, out float delay) ? delay + 0.1f : 0.1f;
        foreach (Barriers.Mover mover in barriers.Movers)
            foreach (int number in mover.Rail) SetBlocked(CellAt(number), barriers.Closed[number]);
        foreach (var (cell, open, closed) in gates)
        {
            bool shut = barriers.Closed[Number(cell)];
            SetBlocked(cell, shut);
            closed.transform.DOKill();
            float size = shut ? 0.98f : 0;
            if (first) closed.transform.localScale = Vector3.one * size;
            else closed.transform.DOScale(size, 0.22f).SetDelay(shut ? Wait(cell) : 0).SetEase(shut ? Ease.OutBack : Ease.InBack).SetLink(closed.gameObject);
        }
        for (int i = 0; i < movers.Count; i++)
        {
            Barriers.Mover mover = barriers.Movers[i];
            GridNode cell = CellAt(mover.Cell);
            var (block, arrow) = movers[i];
            block.transform.DOKill();
            if (first) block.transform.position = cell.transform.position;
            else block.transform.DOMove(cell.transform.position, 0.25f).SetDelay(Wait(cell)).SetEase(Ease.InOutQuad).SetLink(block.gameObject);
            int way = barriers.NextWay(mover, bot.Filled);
            arrow.enabled = barriers.CanGo(mover, way, bot.Filled);
            if (!arrow.enabled) continue;
            Vector3 to = CellAt(mover.Rail[mover.At + way]).transform.position - cell.transform.position;
            arrow.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(to.z, to.x) * Mathf.Rad2Deg);
            arrow.transform.localPosition = new Vector3(to.x, to.z, 0).normalized * 0.52f;
        }
    }

    static void SetBlocked(GridNode cell, bool blocked)
    {
        SlotType type = blocked ? SlotType.Blocked : SlotType.Empty;
        if (cell.Slot.type != type) cell.Slot.SetType(type);
    }

    #endregion

    #region Collecting

    void Collect(Link link, Target target)
    {
        target.Collected = true;
        Collected++;
        Transform device = target.Device.transform;
        bool rocket = target.Sprite == "rocket";
        device.DOKill();
        device.SetPositionAndRotation(target.Position, Quaternion.Euler(90, 0, 0)); // it may still be moving in
        target.Device.DOKill();
        target.Device.color = Color.white;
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
                juice.Spark(target.Position, Color.Lerp(link.Info.Color, Color.white, 0.4f), 12, 7);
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

    /// <summary>Clears a 3x3 area, ice and bombs included, and picks up keys. Stones, locks and barriers stay.</summary>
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
                foreach (GridNode cell in area)
                {
                    CollectKey(cell, 0);
                    DefuseBomb(cell, 0);
                }
                if (movers.Count > 0) ShowBarriers(new());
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
        }
        RefreshLive(); // also brings the colors back, see GoDark
    }

    public bool AnyPieceFits() => Z.PieceController.GetPieces().Any(p => grid.IsPlaceAbleSomeWhere(p, out _));

    #endregion

    #region Hints

    /// <summary>Marks where a piece would land; brighter when that connects a device. Null hides it.</summary>
    public void ShowGhost(List<GridNode> cells)
    {
        int count = cells?.Count ?? 0;
        Color color = new Color(1, 1, 1, 0.4f);
        int wires = 0;
        var reached = new HashSet<Target>();
        var full = new List<GridNode>();
        if (count > 0)
        {
            HashSet<GridNode> filled = FilledCells();
            filled.UnionWith(cells);
            foreach (Link link in links.Where(l => !l.Done))
            {
                var parents = Flood(link, filled);
                foreach (Target target in link.Targets.Where(t => !t.Collected && parents.ContainsKey(t.Cell)))
                {
                    reached.Add(target);
                    color = link.Info.Color;
                    color.a = 0.8f;
                    PreviewWire(wires++, link, target, parents);
                }
            }
            full = LinesWith(cells);
        }
        for (int i = wires; i < previewWires.Count; i++) previewWires[i].enabled = false;
        // A device about to be connected gets excited.
        foreach (Target target in reached.Where(t => !previewed.Contains(t)))
        {
            Transform device = target.Device.transform;
            DOTween.Kill(target, true);
            device.DOPunchRotation(new Vector3(0, 0, 16), 0.5f, 8).SetId(target).SetLink(device.gameObject);
        }
        previewed.Clear();
        previewed.UnionWith(reached);
        while (lineGhosts.Count < full.Count) lineGhosts.Add(Art.Create("live", transform, Vector3.zero, 0.98f, 3, new Color(1, 1, 1, 0.55f)));
        for (int i = 0; i < lineGhosts.Count; i++)
        {
            lineGhosts[i].enabled = i < full.Count;
            if (i < full.Count) lineGhosts[i].transform.position = full[i].transform.position;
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

    // Blocks that would burst as full lines once these cells are filled.
    List<GridNode> LinesWith(List<GridNode> cells)
    {
        var placed = new HashSet<GridNode>(cells);
        var result = new HashSet<GridNode>();
        var columns = Enumerable.Range(0, grid.X).Select(x => Enumerable.Range(0, grid.Y).Select(y => grid.Grid.GetGridObject(x, y)));
        var rows = Enumerable.Range(0, grid.Y).Select(y => Enumerable.Range(0, grid.X).Select(x => grid.Grid.GetGridObject(x, y)));
        foreach (List<GridNode> line in columns.Concat(rows).Select(l => l.ToList()))
        {
            if (line.Any(placed.Contains) && line.All(c => placed.Contains(c) || !c.Slot.IsFree()))
                result.UnionWith(line.Where(c => placed.Contains(c) || c.Slot.IsFilled()));
        }
        return result.ToList();
    }

    // The way the power would take.
    void PreviewWire(int index, Link link, Target target, Dictionary<GridNode, GridNode> parents)
    {
        if (index == previewWires.Count) previewWires.Add(Art.Line(transform, 0.14f, 11, Color.white));
        var points = new List<Vector3> { target.Position };
        for (GridNode cell = target.Cell; cell != null; cell = parents[cell]) points.Add(cell.transform.position);
        points.Add(link.Position);
        LineRenderer wire = previewWires[index];
        wire.enabled = true;
        wire.startColor = wire.endColor = new Color(1, 1, 1, 0.75f);
        wire.positionCount = points.Count;
        wire.SetPositions(points.ToArray());
    }

    /// <summary>The placement that brings the devices and keys closest to their sources.</summary>
    public bool FindHint(out Piece bestPiece, out List<GridNode> bestCells)
    {
        bestPiece = null;
        bestCells = null;
        UpdateBot();
        List<Piece> pieces = Z.PieceController.GetPieces();
        int[][][] spots = pieces.Select(piece => bot.Placements(piece.GetNodesAsOffset()
            .Select(o => new Vector2Int((int)o.x, (int)o.y)).Prepend(Vector2Int.zero).ToArray())).ToArray();
        if (!bot.FindBest(spots, out int best, out int[] spot)) return false;
        bestPiece = pieces[best];
        bestCells = spot.Select(CellAt).ToList();
        return true;
    }

    #endregion

    #region Effects

    /// <summary>The level builds itself up: cells in a wave, then the devices, then the pieces.</summary>
    public void Intro()
    {
        Vector3 corner = grid.Slots[0].transform.position;
        foreach (Transform tile in tiles)
        {
            Vector3 size = tile.localScale, way = tile.position - corner;
            tile.localScale = Vector3.zero;
            tile.DOScale(size, 0.3f).SetDelay((Mathf.Abs(way.x) + Mathf.Abs(way.z)) * 0.025f).SetEase(Ease.OutBack).SetLink(tile.gameObject);
        }
        int number = 0;
        foreach (Link link in links)
        {
            Enter(link.Device, link.Position, link.Entry);
            foreach (Target target in link.Targets) Enter(target.Device, target.Position, target.Cell);
        }
        for (int i = 0; i < traySlots.Length; i++)
        {
            Piece piece = Z.PieceController.GetPieceBySlot(traySlots[i]);
            if (piece == null) continue;
            PlaceInTray(piece, traySlots[i]);
            Vector3 size = piece.transform.localScale;
            piece.transform.localScale = size * 0.01f;
            piece.transform.DOScale(size, 0.3f).SetDelay(0.2f + 0.08f * i).SetEase(Ease.OutBack).SetLink(piece.gameObject);
        }
        Sfx.Play("shuffle", 0.45f);

        void Enter(SpriteRenderer device, Vector3 position, GridNode cell)
        {
            float delay = 0.2f + 0.05f * number++;
            device.transform.position = position + (position - cell.transform.position).normalized * 1.2f;
            device.transform.DOMove(position, 0.35f).SetDelay(delay).SetEase(Ease.OutBack, 2.5f).SetLink(device.gameObject);
            device.color = new Color(1, 1, 1, 0);
            device.DOFade(1, 0.2f).SetDelay(delay).SetLink(device.gameObject);
        }
    }

    /// <summary>Placed blocks thump down, and the blocks around them give way for a moment.</summary>
    public void ShowLanding(List<GridNode> cells)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            Node block = cells[i].Slot.Obj;
            block.Slam(0.02f * i);
            juice.Spark(cells[i].transform.position, Color.Lerp(block.BurstColor, Color.white, 0.3f), 3, 4);
            foreach (GridNode next in Beside(cells[i]))
            {
                if (cells.Contains(next) || !next.Slot.IsFilled()) continue;
                next.Slot.Obj.Nudge((next.transform.position - cells[i].transform.position).normalized);
            }
        }
    }

    // Power runs through blocks that just joined a wire, with a note for each.
    void ShowPower(List<GridNode> cells)
    {
        for (int l = 0; l < links.Count; l++)
        {
            Link link = links[l];
            var joined = cells.Where(link.Parents.ContainsKey).Select(c => (Cell: c, Steps: Steps(link, c))).OrderBy(c => c.Steps).ToList();
            if (joined.Count == 0) continue;
            int first = joined[0].Steps, last = -1;
            foreach (var (cell, steps) in joined)
            {
                int step = steps - first;
                bool sound = step != last; // blocks at the same distance share a note
                last = step;
                Vector3 position = cell.transform.position;
                Node block = cell.Slot.Obj;
                DOVirtual.DelayedCall(0.08f + 0.05f * step, () =>
                {
                    block.Bump();
                    Flare(position, 1.9f, link.Info.Color, 0.35f);
                    juice.Spark(position, Color.Lerp(link.Info.Color, Color.white, 0.5f), 3, 3);
                    if (sound) Sfx.Play("star", 0.3f, Juice.Note(Mathf.Min(steps, 9)));
                }, false).SetLink(block.gameObject);
            }
        }

        static int Steps(Link link, GridNode cell)
        {
            int steps = 0;
            for (GridNode at = link.Parents[cell]; at != null; at = link.Parents[at]) steps++;
            return steps;
        }
    }

    // Confetti from both lower corners of the board.
    void Cheer(int count)
    {
        Color[] colors = links.Select(l => l.Info.Color).Append(new Color(1f, 0.85f, 0.23f)).Append(Color.white).ToArray();
        Vector3 center = BoardCenter() + Vector3.back * (grid.Y * 0.5f);
        juice.Fountain(center + Vector3.left * (grid.X * 0.5f), 1.5f, count / 2, colors);
        juice.Fountain(center + Vector3.right * (grid.X * 0.5f), -1.5f, count / 2, colors);
    }

    // Everything is connected: a wave runs over the board and the blocks left on it pop. Only for show.
    void Celebrate()
    {
        Vector3 center = BoardCenter();
        foreach (Transform tile in tiles.Where(t => t != null))
        {
            tile.DOKill(true);
            tile.DOPunchScale(tile.localScale * 0.22f, 0.4f, 2).SetDelay(Vector3.Distance(tile.position, center) * 0.06f).SetLink(tile.gameObject);
        }
        List<GridNode> left = FilledCells().OrderBy(c => Vector3.Distance(c.transform.position, center)).ToList();
        for (int i = 0; i < left.Count; i++)
        {
            Node block = left[i].Slot.Obj;
            Vector3 position = left[i].transform.position;
            int step = left.Count > 10 ? i * 9 / (left.Count - 1) : i;
            left[i].Slot.Obj = null;
            DOVirtual.DelayedCall(0.1f + 0.5f * i / left.Count, () =>
            {
                Shards(position, block.BurstColor);
                block.Pop();
                Sfx.Play("pop", 0.45f, Juice.Note(step));
            }, false).SetLink(block.gameObject);
        }
        foreach (Link link in links) link.Device.transform.DOPunchRotation(new Vector3(0, 0, 18), 0.8f, 6).SetLink(link.Device.gameObject);
        Ring(center, Color.white);
        Cheer(90);
        Haptics.Medium();
    }

    /// <summary>The level is lost: the blocks lose their color from top to bottom.</summary>
    public void GoDark()
    {
        ShowGhost(null);
        foreach (GridNode cell in FilledCells()) cell.Slot.Obj.Dim((grid.Y - 1 - cell.Y) * 0.05f);
    }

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
        juice.Shatter(position, color);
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
            text.transform.DOScale(1, 0.35f).SetEase(Ease.OutBack, 2.5f).SetLink(text.gameObject);
            text.transform.DORotate(new Vector3(90, 0, 0), 0.4f).From(new Vector3(90, 0, 9)).SetEase(Ease.OutBack, 3).SetLink(text.gameObject);
            text.transform.DOMove(position + Vector3.forward * 0.5f, 0.35f).SetDelay(0.95f).SetEase(Ease.InQuad).SetLink(text.gameObject);
            text.DOFade(0, 0.3f).SetDelay(1).SetLink(text.gameObject).OnComplete(() => Destroy(text.gameObject));
        }
    }

    void Shake(float strength = 0.25f)
    {
        Transform cam = Camera.main.transform;
        cam.DOComplete();
        cam.DOShakePosition(0.35f, new Vector3(strength, 0, strength), 25).SetLink(cam.gameObject);
    }

    #endregion
}
