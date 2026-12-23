using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The barriers that change after every move. Gates open and close in turn; a block on an open gate keeps it
/// open. Movers slide one cell along their rail and turn round at its ends and at blocks.
/// Used by the game and by LevelBot, so both always agree. Cells are numbered y * width + x.
/// </summary>
public class Barriers
{
    public class Mover
    {
        public int[] Rail;
        public int At;      // index in Rail
        public int Way = 1; // 1 or -1
        public int Cell => Rail[At];
    }

    public readonly List<int> Gates = new();
    public readonly List<Mover> Movers = new();
    /// <summary>Cells under a closed gate or a mover right now.</summary>
    public readonly bool[] Closed;

    readonly List<bool> closedFirst = new();
    bool switched;

    public Barriers(int width, int height, ChargeCell[] cells)
    {
        Closed = new bool[width * height];
        foreach (ChargeCell cell in cells)
        {
            int at = cell.Position.y * width + cell.Position.x;
            if (cell.Type == ChargeCellType.GateClosed || cell.Type == ChargeCellType.GateOpen)
            {
                Gates.Add(at);
                closedFirst.Add(cell.Type == ChargeCellType.GateClosed);
            }
            else if (cell.Type == ChargeCellType.Mover)
            {
                Vector2Int way = cell.To - cell.Position;
                int length = Mathf.Abs(way.x) + Mathf.Abs(way.y), step = way.x != 0 ? (way.x > 0 ? 1 : -1) : way.y > 0 ? width : -width;
                var rail = new int[length + 1];
                for (int i = 0; i <= length; i++) rail[i] = at + i * step;
                Movers.Add(new Mover { Rail = rail });
            }
        }
        Reset();
    }

    public void Reset()
    {
        System.Array.Clear(Closed, 0, Closed.Length);
        switched = false;
        for (int i = 0; i < Gates.Count; i++) Closed[Gates[i]] = closedFirst[i];
        foreach (Mover mover in Movers)
        {
            mover.At = 0;
            mover.Way = 1;
            Closed[mover.Cell] = true;
        }
    }

    /// <summary>After each move, once blocks have burst.</summary>
    public void Step(bool[] filled)
    {
        switched = !switched;
        for (int i = 0; i < Gates.Count; i++) Closed[Gates[i]] = closedFirst[i] != switched && !filled[Gates[i]];
        foreach (Mover mover in Movers)
        {
            mover.Way = NextWay(mover, filled);
            if (!CanGo(mover, mover.Way, filled)) continue;
            Closed[mover.Cell] = false;
            mover.At += mover.Way;
            Closed[mover.Cell] = true;
        }
    }

    /// <summary>Which way the mover will go next, if nothing changes.</summary>
    public int NextWay(Mover mover, bool[] filled) =>
        CanGo(mover, mover.Way, filled) || !CanGo(mover, -mover.Way, filled) ? mover.Way : -mover.Way;

    public bool CanGo(Mover mover, int way, bool[] filled)
    {
        int next = mover.At + way;
        return next >= 0 && next < mover.Rail.Length && !filled[mover.Rail[next]] && !Closed[mover.Rail[next]];
    }
}
