using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using ZPackage;

/// <summary>
/// Charge & Blast rules. The battery and the bulbs sit outside the grid, each plugged into one edge cell.
/// Blocks connected to the battery are live. When a live block reaches a bulb's cell, the bulb lights up,
/// is collected, and the shortest path to it bursts. Full lines also clear. Collect every bulb before the
/// moves run out. Added by Level when LevelData.ChargeMode is on.
/// </summary>
public class ChargeBlast : MonoBehaviour
{
    class BulbGoal
    {
        public Bulb Bulb;
        public GameObject Plug;
        public GridNode Cell;
        public bool Collected;
    }

    const float GrowTime = 0.25f;       // power runs from the battery to the bulb
    const float PathShowTime = 0.45f;   // then the blocks start bursting, battery first
    const float BurstSpread = 0.35f;    // from the first block to the last
    const float BulbShowTime = 0.4f;    // bulb shines before it flies off
    const float BulbFlyTime = 0.5f;
    const float TrayShift = 0.97f;      // room for bulbs under the grid
    const float SideMargin = 1.15f;     // room for the battery and bulbs beside the grid
    const float WireHeight = 0.9f;      // above the blocks

    public bool Won { get; private set; }
    public int Collected { get; private set; }
    public int BulbCount => goals.Count;

    Level level;
    GridController grid;
    GridNode entry; // cell the battery is plugged into
    Vector3 batteryPosition;
    SpriteRenderer entryHint;
    Material flatMaterial;
    Sprite square;
    Sprite glow;
    Texture2D glowTexture;
    Transform counterBulb;
    TextMeshPro counterText;
    int landed;
    float fittedAspect;

    readonly List<BulbGoal> goals = new();
    readonly Dictionary<GridNode, GridNode> parents = new(); // live cell -> previous cell towards the battery
    readonly Dictionary<GridNode, int> depths = new();       // live cell -> steps from the battery
    readonly HashSet<GridNode> lastFilled = new();
    readonly List<LineRenderer> wires = new();
    readonly List<(Transform Item, Vector3 Ground)> flatItems = new(); // re-aligned when the camera moves

    public void Init(Level owner)
    {
        level = owner;
        grid = owner.gridController;
        LevelData data = owner.Data;
        flatMaterial = new Material(Shader.Find("Sprites/Default"));
        Texture2D white = Texture2D.whiteTexture;
        square = Sprite.Create(white, new Rect(0, 0, white.width, white.height), Vector2.one * 0.5f, white.width);

        glow = CreateGlow();

        entry = CellBeside(data.BatteryPort);
        batteryPosition = PortPosition(data.BatteryPort);
        GameObject model = entry.Slot.TypeModels[(int)SlotType.Power];
        GameObject battery = Instantiate(model, batteryPosition, model.transform.rotation, transform);
        battery.SetActive(true);
        CreatePlug(data.BatteryPort);

        foreach (Vector2Int port in data.BulbPorts)
        {
            goals.Add(new BulbGoal
            {
                Bulb = Instantiate(data.BulbPF, PortPosition(port), Quaternion.identity, transform).GetComponent<Bulb>(),
                Plug = CreatePlug(port),
                Cell = CellBeside(port)
            });
        }

        entryHint = CreateSquare(entry.transform.position, Vector2.one * 0.9f, new Color(0, 0.85f, 1f, 0.6f));
        entryHint.DOFade(0.15f, 0.7f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(entryHint.gameObject);

        CreateCounter(data.BulbPF);
        if (data.BulbPorts.Any(p => p.y < 0))
        {
            Z.PieceController.SlotsParent[data.PieceCount - 3].transform.position += Vector3.back * TrayShift;
        }
    }

    // Ports are written as grid positions one step outside the board.
    GridNode CellBeside(Vector2Int port) =>
        grid.Grid.GetGridObject(Mathf.Clamp(port.x, 0, grid.X - 1), Mathf.Clamp(port.y, 0, grid.Y - 1));

    Vector3 PortPosition(Vector2Int port)
    {
        GridNode cell = CellBeside(port);
        return cell.transform.position + new Vector3(port.x - cell.X, 0, port.y - cell.Y) * 1.08f;
    }

    GameObject CreatePlug(Vector2Int port)
    {
        GridNode cell = CellBeside(port);
        Vector3 direction = new Vector3(port.x - cell.X, 0, port.y - cell.Y);
        Vector2 size = direction.x != 0 ? new Vector2(0.14f, 0.42f) : new Vector2(0.42f, 0.14f);
        return CreateSquare(cell.transform.position + direction * 0.55f, size,
            new Color(0.55f, 0.6f, 0.65f)).gameObject;
    }

    SpriteRenderer CreateSquare(Vector3 position, Vector2 size, Color color)
    {
        SpriteRenderer sprite = CreateSprite(square, position, size, color);
        flatItems.Add((sprite.transform, position));
        return sprite;
    }

    SpriteRenderer CreateSprite(Sprite image, Vector3 position, Vector2 size, Color color)
    {
        var sprite = new GameObject("ChargeSprite").AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(transform);
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
        sprite.transform.localScale = new Vector3(size.x, size.y, 1);
        sprite.sprite = image;
        sprite.color = color;
        return sprite;
    }

    // Soft round spot, so the bulbs can shine without an extra art file.
    Sprite CreateGlow()
    {
        const int size = 64;
        glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            var offset = new Vector2(i % size + 0.5f, i / size + 0.5f) / size * 2 - Vector2.one;
            float strength = Mathf.Clamp01(1 - offset.magnitude);
            pixels[i] = new Color(1, 1, 1, strength * strength);
        }
        glowTexture.SetPixels(pixels);
        glowTexture.Apply();
        return Sprite.Create(glowTexture, new Rect(0, 0, size, size), Vector2.one * 0.5f, size);
    }

    void CreateCounter(GameObject bulbPrefab)
    {
        Vector3 top = (grid.Grid.GetGridObject(0, grid.Y - 1).transform.position +
                       grid.Grid.GetGridObject(grid.X - 1, grid.Y - 1).transform.position) * 0.5f + Vector3.forward * 2.25f;
        Bulb icon = Instantiate(bulbPrefab, top + Vector3.left * 0.45f, Quaternion.identity, transform).GetComponent<Bulb>();
        icon.TurnOn(true);
        counterBulb = icon.transform;
        counterBulb.localScale *= 0.6f;
        counterText = CreateText(top + new Vector3(0.45f, 0.1f, 0), 4.5f);
        counterText.text = $"0/{goals.Count}";
    }

    TextMeshPro CreateText(Vector3 position, float size)
    {
        var text = new GameObject("ChargeText").AddComponent<TextMeshPro>();
        text.transform.SetParent(transform);
        text.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
        text.rectTransform.sizeDelta = new Vector2(5, 1);
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.color = Color.yellow;
        return text;
    }

    void LateUpdate()
    {
        if (grid == null) return;
        FitCamera();
        // Placing, clearing and the bomb all change the board, so watch it instead of hooking each one.
        var filled = grid.Slots.Where(s => s != null && s.IsFilled()).Select(s => s.GetComponent<GridNode>());
        if (!lastFilled.SetEquals(filled)) RefreshLive();
        PulseWires();
    }

    // The battery and side bulbs need more width than the board, so step back on narrow screens.
    void FitCamera()
    {
        Camera cam = Camera.main;
        if (cam == null || Mathf.Approximately(cam.aspect, fittedAspect)) return;
        fittedAspect = cam.aspect;
        float width = grid.X + SideMargin * 2;
        float needed = width / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect);
        cam.transform.position = new Vector3(0, Mathf.Max(level.Data.CamDistance, needed), 0);
        foreach (var (item, ground) in flatItems)
        {
            if (item != null) item.position = Raise(ground, 0.3f);
        }
        DrawWires();
    }

    // Lifts a point towards the camera, so it still appears exactly over the same spot on the board.
    static Vector3 Raise(Vector3 ground, float height)
    {
        Vector3 cam = Camera.main.transform.position;
        return Vector3.Lerp(ground, cam, height / (cam.y - ground.y));
    }

    // Where a wire meets the battery's or a bulb's plug.
    static Vector3 PlugEnd(Vector3 port, GridNode cell) => Vector3.Lerp(cell.transform.position, port, 0.52f);

    void RefreshLive()
    {
        lastFilled.Clear();
        parents.Clear();
        depths.Clear();
        foreach (var slot in grid.Slots)
        {
            if (slot.IsFilled()) lastFilled.Add(slot.GetComponent<GridNode>());
        }

        if (entry.Slot.IsFilled())
        {
            parents[entry] = null;
            depths[entry] = 1;
            var queue = new Queue<GridNode>();
            queue.Enqueue(entry);
            while (queue.Count > 0)
            {
                GridNode cell = queue.Dequeue();
                // GetNeighbors returns only filled neighbours by default.
                foreach (var next in grid.GetNeighbors(cell))
                {
                    if (!parents.TryAdd(next, cell)) continue;
                    depths[next] = depths[cell] + 1;
                    queue.Enqueue(next);
                }
            }
        }

        foreach (var node in lastFilled) node.Slot.Obj.SetLive(parents.ContainsKey(node));
        entryHint.enabled = !entry.Slot.IsFilled();
        DrawWires();
    }

    void DrawWires()
    {
        int used = 0;
        foreach (var (cell, parent) in parents)
        {
            if (used == wires.Count) wires.Add(CreateWire(0.09f, Color.white));
            LineRenderer wire = wires[used++];
            wire.enabled = true;
            wire.SetPositions(new[]
            {
                Raise(parent == null ? PlugEnd(batteryPosition, cell) : parent.transform.position, WireHeight),
                Raise(cell.transform.position, WireHeight)
            });
        }
        for (int i = used; i < wires.Count; i++) wires[i].enabled = false;
    }

    // Wires follow the order of parents, see DrawWires.
    void PulseWires()
    {
        int i = 0;
        foreach (var cell in parents.Keys)
        {
            if (i == wires.Count) break;
            LineRenderer wire = wires[i++];
            float from = Pulse(depths[cell] - 1), to = Pulse(depths[cell]);
            wire.startWidth = Mathf.Lerp(0.08f, 0.26f, from);
            wire.endWidth = Mathf.Lerp(0.08f, 0.26f, to);
            wire.startColor = Color.Lerp(new Color(0.75f, 0.97f, 1f), Color.white, from);
            wire.endColor = Color.Lerp(new Color(0.75f, 0.97f, 1f), Color.white, to);
        }
    }

    // 1 where a pulse is passing, 0 elsewhere. Pulses are 5 cells apart and move away from the battery.
    static float Pulse(int depth)
    {
        float wave = Mathf.Cos((depth / 5f - Time.time * 1.4f) * Mathf.PI * 2) * 0.5f + 0.5f;
        return wave * wave * wave;
    }

    LineRenderer CreateWire(float width, Color color)
    {
        var line = new GameObject("ChargeWire").AddComponent<LineRenderer>();
        line.transform.SetParent(transform);
        line.sharedMaterial = flatMaterial;
        line.widthMultiplier = width;
        line.startColor = line.endColor = color;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.positionCount = 2;
        return line;
    }

    /// <summary>Collects every bulb the battery now reaches and clears full lines. Call after a piece is placed.</summary>
    public void Resolve()
    {
        RefreshLive();
        // Both are read before anything is removed, so one piece can complete a path and a line.
        List<BulbGoal> reached = goals.Where(g => !g.Collected && parents.ContainsKey(g.Cell)).ToList();
        List<List<GridNode>> lines = grid.GetFullLines();
        if (reached.Count == 0 && lines.Count == 0) return;

        var pathCells = new HashSet<GridNode>();
        foreach (var goal in reached)
        {
            var points = new List<Vector3> { PlugEnd(goal.Bulb.transform.position, goal.Cell) };
            for (GridNode cell = goal.Cell; cell != null; cell = parents[cell])
            {
                pathCells.Add(cell);
                points.Add(cell.transform.position);
            }
            points.Add(PlugEnd(batteryPosition, entry));
            points.Reverse(); // battery to bulb
            FlashPath(points);
            Collect(goal);
        }

        int longest = pathCells.Count == 0 ? 1 : pathCells.Max(c => depths[c]);
        foreach (var cell in pathCells) BurstLater(cell.Slot, PathShowTime + BurstSpread * (depths[cell] - 1) / longest);
        foreach (var line in lines) Prefabs.Instance.LineEffect(line);
        foreach (var cell in lines.SelectMany(l => l).Distinct())
        {
            if (!pathCells.Contains(cell)) cell.Slot.ScaledDestroy();
        }

        if (reached.Count > 1)
        {
            // Lighting several bulbs with one piece gives a move back for each extra bulb.
            level.MoveCount += reached.Count - 1;
            ShowPopup($"x{reached.Count}!  +{reached.Count - 1} move{(reached.Count > 2 ? "s" : "")}");
        }
        RefreshLive();

        if (!Won && goals.All(g => g.Collected))
        {
            Won = true;
            DOVirtual.DelayedCall(GrowTime + BulbShowTime + BulbFlyTime + 0.6f, () =>
            {
                if (Z.IsPlaying) Z.GM.LevelComplete(this, 0);
            }, false).SetLink(gameObject);
        }
    }

    // The cell is free at once; the block stays visible until the lit path has been seen.
    void BurstLater(Slot slot, float delay)
    {
        Node block = slot.Obj;
        slot.Obj = null;
        Z.GM.Coin++;
        Vector3 position = slot.transform.position;
        DOVirtual.DelayedCall(delay, () =>
        {
            block.Scale();
            Flare(position, 2.2f, new Color(0.5f, 0.95f, 1f), 0.35f);
        }, false).SetLink(block.gameObject);
    }

    // A spot of light that grows and fades out.
    void Flare(Vector3 ground, float size, Color color, float time)
    {
        SpriteRenderer flare = CreateSprite(glow, Raise(ground, 1.2f), Vector2.one * size * 0.4f, color);
        flare.sortingOrder = 5;
        flare.transform.DOScale(Vector3.one * size, time).SetEase(Ease.OutQuad).SetLink(flare.gameObject);
        flare.DOFade(0, time).SetEase(Ease.InQuad).SetLink(flare.gameObject).OnComplete(() => Destroy(flare.gameObject));
    }

    void FlashPath(List<Vector3> ground)
    {
        Vector3[] points = ground.Select(p => Raise(p, WireHeight + 0.05f)).ToArray();
        LineRenderer flash = CreateWire(0.28f, new Color(1f, 0.92f, 0.35f));
        DOTween.Sequence().SetLink(flash.gameObject)
            .Append(DOVirtual.Float(0, points.Length - 1, GrowTime, t => ShowPart(flash, points, 0, t)).SetEase(Ease.Linear))
            .AppendInterval(PathShowTime - GrowTime)
            .Append(DOVirtual.Float(0, points.Length - 1, BurstSpread, t => ShowPart(flash, points, t, points.Length - 1)).SetEase(Ease.Linear))
            .OnComplete(() => Destroy(flash.gameObject));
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

    void Collect(BulbGoal goal)
    {
        goal.Collected = true;
        Collected++;
        Transform bulb = goal.Bulb.transform;
        DOTween.Sequence().SetLink(bulb.gameObject)
            .AppendInterval(GrowTime)
            .AppendCallback(() =>
            {
                goal.Bulb.TurnOn(true);
                Flare(bulb.position, 5f, new Color(1f, 0.95f, 0.6f), 0.5f);
                SpriteRenderer halo = CreateSprite(glow, bulb.position, Vector2.one * 2.6f, new Color(1f, 0.8f, 0.1f, 0.9f));
                halo.transform.SetParent(bulb, true); // flies along with the bulb
            })
            .Append(bulb.DOPunchScale(Vector3.one * 0.45f, BulbShowTime, 4))
            .Append(bulb.DOMove(counterBulb.position + Vector3.up * 0.5f, BulbFlyTime).SetEase(Ease.InOutQuad))
            .Join(bulb.DOScale(counterBulb.localScale, BulbFlyTime))
            .OnComplete(() =>
            {
                landed++;
                counterText.text = $"{landed}/{goals.Count}";
                counterText.transform.DOKill(true);
                counterText.transform.DOPunchScale(Vector3.one * 0.3f, 0.25f).SetLink(counterText.gameObject);
                Flare(counterBulb.position, 2.5f, new Color(1f, 0.85f, 0.2f), 0.4f);
                Destroy(goal.Plug);
                Destroy(bulb.gameObject);
            });
    }

    // Dark band across the board, so the text reads over any block color.
    void ShowPopup(string message)
    {
        Vector3 center = grid.Slots.Aggregate(Vector3.zero, (sum, slot) => sum + slot.transform.position) / grid.Slots.Count;
        SpriteRenderer band = CreateSprite(square, Raise(center, 1.4f), new Vector2(grid.X, 1.1f), new Color(0.03f, 0.05f, 0.1f, 0.88f));
        band.sortingOrder = 9;
        TextMeshPro text = CreateText(Raise(center, 1.5f), 6.5f);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.sortingOrder = 10;
        text.text = message;
        text.transform.DOPunchScale(Vector3.one * 0.25f, 0.35f, 5).SetLink(text.gameObject);
        band.DOFade(0, 0.3f).SetDelay(1.1f).SetLink(band.gameObject).OnComplete(() => Destroy(band.gameObject));
        text.DOFade(0, 0.3f).SetDelay(1.1f).SetLink(text.gameObject).OnComplete(() => Destroy(text.gameObject));
    }

    void OnDestroy()
    {
        Destroy(flatMaterial);
        Destroy(square);
        Destroy(glow);
        Destroy(glowTexture);
    }
}
