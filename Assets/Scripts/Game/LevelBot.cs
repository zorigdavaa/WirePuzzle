using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Small random numbers that are the same everywhere, so a level number always gives the same level.</summary>
public class SeededRandom
{
    uint state;

    public SeededRandom(int seed)
    {
        state = (uint)seed * 2654435769u ^ 0x5bd1e995u;
        if (state == 0) state = 1;
        for (int i = 0; i < 4; i++) Next(2);
    }

    /// <summary>From 0 up to, but not including, max.</summary>
    public int Next(int max)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (int)(state % (uint)max);
    }

    public int Range(int min, int maxIncluded) => min + Next(maxIncluded - min + 1);
}

/// <summary>
/// Knows a Charge & Blast board without any graphics. The game asks it for hints; the level generator lets it
/// play whole games to see whether a level can be won and in how many moves. Play follows ChargeBlast.Resolve and
/// PieceController.Populate: keep them in step. Cells are numbered y * width + x.
/// </summary>
public class LevelBot
{
    /// <summary>Moves lost when a bomb goes off.</summary>
    public const int BombMoves = 5;
    const int TraySize = 3, BonusMoves = 2, Far = 1000;

    class Wire
    {
        public int Entry;
        public int[] Targets;
        public int[] FromEntry;    // cost of joining each cell with the source
        public int[][] FromTarget; // and with each device
    }

    // The board now. The game fills these in before asking for a hint.
    public readonly bool[] Filled;
    public readonly int[] Ice;
    public readonly int[] Timers; // moves left on each bomb, 0 = no bomb
    public readonly bool[] Opened = new bool[2]; // locks, by colour
    public readonly bool[][] Collected;
    public readonly Barriers Barriers;

    readonly int width, height, size;
    readonly int[][] beside;
    readonly Wire[] wires;
    readonly bool[] stone, bonusAtStart, bonus, queued, burst;
    readonly int[] iceAtStart, timersAtStart, lockOf, keyOf, cost, queue, parent;
    readonly int[] keyCells = { -1, -1 };
    readonly int[][] fromKey;
    readonly List<int> bombCells = new();
    readonly List<int[]> fromBomb = new();

    public LevelBot(int width, int height, ChargeLink[] links, ChargeCell[] cells)
    {
        this.width = width;
        this.height = height;
        size = width * height;
        Filled = new bool[size];
        Ice = new int[size];
        Barriers = new Barriers(width, height, cells);
        stone = new bool[size];
        bonusAtStart = new bool[size];
        bonus = new bool[size];
        queued = new bool[size];
        burst = new bool[size];
        iceAtStart = new int[size];
        timersAtStart = new int[size];
        Timers = new int[size];
        lockOf = new int[size];
        keyOf = new int[size];
        cost = new int[size];
        queue = new int[size + 1];
        parent = new int[size];
        fromKey = new[] { new int[size], new int[size] };

        foreach (ChargeCell cell in cells)
        {
            int at = cell.Position.y * width + cell.Position.x;
            switch (cell.Type)
            {
                case ChargeCellType.Stone: stone[at] = true; break;
                case ChargeCellType.Ice: iceAtStart[at] = 1; break;
                case ChargeCellType.ThickIce: iceAtStart[at] = 2; break;
                case ChargeCellType.Bonus: bonusAtStart[at] = true; break;
                case ChargeCellType.Lock: lockOf[at] = 1; break;
                case ChargeCellType.Lock2: lockOf[at] = 2; break;
                case ChargeCellType.Key: keyOf[at] = 1; keyCells[0] = at; break;
                case ChargeCellType.Key2: keyOf[at] = 2; keyCells[1] = at; break;
                case ChargeCellType.Bomb:
                    timersAtStart[at] = Timers[at] = cell.Timer;
                    bombCells.Add(at);
                    fromBomb.Add(new int[size]);
                    break;
            }
        }
        wires = Array.ConvertAll(links, l => new Wire
        {
            Entry = CellBeside(l.Source),
            Targets = Array.ConvertAll(l.Targets, CellBeside),
            FromEntry = new int[size],
            FromTarget = Array.ConvertAll(l.Targets, _ => new int[size])
        });
        Collected = Array.ConvertAll(wires, w => new bool[w.Targets.Length]);

        beside = new int[size][];
        for (int i = 0; i < size; i++)
        {
            int x = i % width, y = i / width;
            var near = new List<int>(4); // same order as ChargeBlast.Beside
            if (x > 0) near.Add(i - 1);
            if (x < width - 1) near.Add(i + 1);
            if (y < height - 1) near.Add(i + width);
            if (y > 0) near.Add(i - width);
            beside[i] = near.ToArray();
        }
    }

    int CellBeside(Vector2Int port) =>
        Mathf.Clamp(port.y, 0, height - 1) * width + Mathf.Clamp(port.x, 0, width - 1);

    /// <summary>Every way to put a shape on the empty board.</summary>
    public int[][] Placements(Vector2Int[] shape)
    {
        var spots = new List<int[]>();
        for (int i = 0; i < size; i++)
        {
            int x = i % width, y = i / width;
            var spot = new int[shape.Length];
            bool fits = true;
            for (int c = 0; c < spot.Length && fits; c++)
            {
                int cx = x + shape[c].x, cy = y + shape[c].y;
                fits = cx >= 0 && cy >= 0 && cx < width && cy < height && !stone[cy * width + cx];
                spot[c] = cy * width + cx;
            }
            if (fits) spots.Add(spot);
        }
        return spots.ToArray();
    }

    bool Locked(int cell) => lockOf[cell] > 0 && !Opened[lockOf[cell] - 1];

    bool Free(int cell) => !Filled[cell] && Ice[cell] == 0 && !stone[cell] && !Barriers.Closed[cell] && Timers[cell] == 0 && !Locked(cell);

    bool Fits(int[] spot)
    {
        foreach (int cell in spot) if (!Free(cell)) return false;
        return true;
    }

    #region Choosing a move

    /// <summary>The placement that brings the devices and keys closest to their sources. Takes the placements of each waiting piece.</summary>
    public bool FindBest(int[][][] pieces, out int bestPiece, out int[] bestSpot)
    {
        bestPiece = 0;
        bestSpot = null;
        for (int i = 0; i < size; i++)
        {
            // Ice, locks and barriers count as extra work.
            cost[i] = Filled[i] ? 0 : Locked(i) ? 10 : Barriers.Closed[i] ? 2 : Timers[i] > 0 ? 4 : 1 + Ice[i] * 2;
        }
        for (int w = 0; w < wires.Length; w++)
        {
            if (Done(w)) continue;
            Spread(wires[w].Entry, wires[w].FromEntry);
            for (int t = 0; t < wires[w].Targets.Length; t++)
                if (!Collected[w][t]) Spread(wires[w].Targets[t], wires[w].FromTarget[t]);
        }
        for (int k = 0; k < 2; k++) if (KeyWaits(k)) Spread(keyCells[k], fromKey[k]);
        for (int b = 0; b < bombCells.Count; b++) if (Timers[bombCells[b]] > 0) Spread(bombCells[b], fromBomb[b]);

        int bestScore = int.MinValue;
        for (int p = 0; p < pieces.Length; p++)
        {
            foreach (int[] spot in pieces[p])
            {
                if (!Fits(spot)) continue;
                int score = Score(spot);
                if (score <= bestScore) continue;
                bestScore = score;
                bestPiece = p;
                bestSpot = spot;
            }
        }
        return bestSpot != null;
    }

    bool KeyWaits(int color) => keyCells[color] >= 0 && !Opened[color];

    bool Done(int wire) => Array.TrueForAll(Collected[wire], done => done);

    // Fewer blocks are better, and each device or key is worth more the closer it gets.
    int Score(int[] spot)
    {
        int score = -120 * spot.Length;
        int key0 = Far, key1 = Far;
        for (int w = 0; w < wires.Length; w++)
        {
            if (Done(w)) continue;
            Wire wire = wires[w];
            int near = Near(spot, wire.FromEntry);
            for (int t = 0; t < wire.Targets.Length; t++)
            {
                if (!Collected[w][t]) score += Worth(Mathf.Min(wire.FromEntry[wire.Targets[t]], near + Near(spot, wire.FromTarget[t])));
            }
            if (KeyWaits(0)) key0 = Mathf.Min(key0, Mathf.Min(wire.FromEntry[keyCells[0]], near + Near(spot, fromKey[0])));
            if (KeyWaits(1)) key1 = Mathf.Min(key1, Mathf.Min(wire.FromEntry[keyCells[1]], near + Near(spot, fromKey[1])));
        }
        if (KeyWaits(0)) score += Worth(key0);
        if (KeyWaits(1)) score += Worth(key1);
        // A wire next to a bomb defuses it when it bursts. Worth less than a device, more when time runs out.
        for (int b = 0; b < bombCells.Count; b++)
        {
            int bomb = bombCells[b];
            if (Timers[bomb] == 0) continue;
            int left = Far;
            for (int w = 0; w < wires.Length; w++)
            {
                if (!Done(w)) left = Mathf.Min(left, Mathf.Min(wires[w].FromEntry[bomb], Near(spot, wires[w].FromEntry) + Near(spot, fromBomb[b])));
            }
            score += Worth(Mathf.Max(1, left - cost[bomb])) / (Timers[bomb] > 6 ? 4 : 2);
        }
        return score;
    }

    // What is still missing between the shape and the start. Inside the shape the way is free.
    int Near(int[] spot, int[] from)
    {
        int near = Far;
        foreach (int cell in spot) near = Mathf.Min(near, from[cell] - cost[cell]);
        return near;
    }

    static int Worth(int left)
    {
        left = Mathf.Min(50, left);
        return left == 0 ? 20000 : 8000 / left - left * 500;
    }

    void Spread(int start, int[] result)
    {
        for (int i = 0; i < size; i++) result[i] = Far;
        result[start] = cost[start];
        int head = 0, tail = 0;
        queue[tail++] = start;
        while (head != tail)
        {
            int cell = queue[head];
            if (++head == queue.Length) head = 0;
            queued[cell] = false;
            foreach (int next in beside[cell])
            {
                if (stone[next]) continue;
                int total = result[cell] + cost[next];
                if (result[next] <= total) continue;
                result[next] = total;
                if (queued[next]) continue;
                queued[next] = true;
                queue[tail] = next;
                if (++tail == queue.Length) tail = 0;
            }
        }
    }

    #endregion

    #region Playing

    /// <summary>Plays one game with the placements of every shape. Returns the moves it cost after taking off the
    /// ones won back, or -1 if it got stuck or needed too many.</summary>
    public int Play(int[][][] shapes, SeededRandom random, int maxMoves)
    {
        Array.Clear(Filled, 0, size);
        Array.Copy(bonusAtStart, bonus, size);
        Array.Copy(iceAtStart, Ice, size);
        Array.Copy(timersAtStart, Timers, size);
        Opened[0] = Opened[1] = false;
        foreach (bool[] done in Collected) Array.Clear(done, 0, done.Length);
        Barriers.Reset();

        var tray = new int[TraySize][][];
        for (int i = 0; i < TraySize; i++) tray[i] = Deal(shapes, random, i < 2);
        int wonBack = 0;
        for (int move = 1; move <= maxMoves + wonBack; move++)
        {
            if (!FindBest(tray, out int piece, out int[] spot)) return -1;
            foreach (int cell in spot) Filled[cell] = true;
            wonBack += Resolve();
            if (Won) return Mathf.Max(1, move - wonBack);
            tray[piece] = Deal(shapes, random, true);
        }
        return -1;
    }

    public bool Won
    {
        get
        {
            for (int w = 0; w < wires.Length; w++) if (!Done(w)) return false;
            return true;
        }
    }

    // The game deals shapes that still fit somewhere, if there are any.
    int[][] Deal(int[][][] shapes, SeededRandom random, bool mustFit)
    {
        if (mustFit)
        {
            int count = 0;
            foreach (int[][] shape in shapes) if (Array.Exists(shape, Fits)) count++;
            if (count > 0)
            {
                int pick = random.Next(count);
                foreach (int[][] shape in shapes) if (Array.Exists(shape, Fits) && pick-- == 0) return shape;
            }
        }
        return shapes[random.Next(shapes.Length)];
    }

    /// <summary>Collects, bursts, cracks, defuses, unlocks and moves the barriers like the game. Returns the moves won back, less those lost to bombs.</summary>
    public int Resolve()
    {
        int reached = 0;
        bool key0 = false, key1 = false;
        Array.Clear(burst, 0, size);
        for (int w = 0; w < wires.Length; w++)
        {
            if (Done(w) || !Filled[wires[w].Entry]) continue;
            for (int i = 0; i < size; i++) parent[i] = -2;
            int head = 0, tail = 0;
            queue[tail++] = wires[w].Entry;
            parent[wires[w].Entry] = -1;
            while (head < tail)
            {
                int cell = queue[head++];
                key0 |= keyOf[cell] == 1;
                key1 |= keyOf[cell] == 2;
                foreach (int next in beside[cell])
                {
                    if (!Filled[next] || parent[next] != -2) continue;
                    parent[next] = cell;
                    queue[tail++] = next;
                }
            }
            for (int t = 0; t < wires[w].Targets.Length; t++)
            {
                if (Collected[w][t] || parent[wires[w].Targets[t]] == -2) continue;
                Collected[w][t] = true;
                reached++;
                for (int cell = wires[w].Targets[t]; cell != -1; cell = parent[cell]) burst[cell] = true;
            }
        }
        AddLines();
        int won = Mathf.Max(0, reached - 1) + Burst(ref key0, ref key1);
        Opened[0] |= key0;
        Opened[1] |= key1;
        if (Won) return won;

        foreach (int bomb in bombCells) if (Timers[bomb] > 0 && --Timers[bomb] == 0) won -= BombMoves;
        Barriers.Step(Filled);
        // A barrier can close the last gap in a line.
        Array.Clear(burst, 0, size);
        AddLines();
        won += Burst(ref key0, ref key1);
        Opened[0] |= key0;
        Opened[1] |= key1;
        return won;
    }

    int Burst(ref bool key0, ref bool key1)
    {
        int won = 0;
        for (int cell = 0; cell < size; cell++)
        {
            if (!burst[cell]) continue;
            Filled[cell] = false;
            key0 |= keyOf[cell] == 1;
            key1 |= keyOf[cell] == 2;
            if (!bonus[cell]) continue;
            bonus[cell] = false;
            won += BonusMoves;
        }
        for (int cell = 0; cell < size; cell++)
        {
            if (Ice[cell] == 0 && Timers[cell] == 0) continue;
            foreach (int next in beside[cell])
            {
                if (!burst[next]) continue;
                if (Ice[cell] > 0) Ice[cell]--;
                Timers[cell] = 0;
                break;
            }
        }
        return won;
    }

    void AddLines()
    {
        for (int x = 0; x < width; x++) AddLine(x, width, height);
        for (int y = 0; y < height; y++) AddLine(y * width, 1, width);
    }

    void AddLine(int start, int step, int count)
    {
        for (int i = 0; i < count; i++) if (Free(start + i * step)) return;
        for (int i = 0; i < count; i++) if (Filled[start + i * step]) burst[start + i * step] = true;
    }

    #endregion
}
