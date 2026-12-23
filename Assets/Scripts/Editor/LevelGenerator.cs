using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Makes the levels after the hand-made ones: Normal, Hard, and very big Very Hard ones. LevelBot plays every
/// board many times; boards it gets stuck on are thrown away, and its games set the move limit.
/// Runs in the Editor only (menu ConnectWire/Generate Levels); the game reads the saved result.
/// </summary>
public static class LevelGenerator
{
    const int QuickGames = 12, Games = 100, MaxTries = 3000;

    class Recipe
    {
        public Difficulty Difficulty;
        public int X, Y, Walls, Doors, Links, Targets, Movers, Stones, Ice, Bonuses, LockedDevices, Bombs, BombTime;
        public bool Gates, Locks, Gaps;
        public int ShortestGame, LongestGame; // moves the bot needs in a middling game
        public int WinPercent;                // how often the bot wins with the move limit
        public int MostMoves;
    }

    // One phone or robot calls one other; the rest can power several devices.
    static readonly LinkKind[] singles = { LinkKind.PhoneBlue, LinkKind.PhonePink, LinkKind.PhoneGreen, LinkKind.Robot };
    static readonly LinkKind[] multis = { LinkKind.Bulb, LinkKind.Wifi, LinkKind.Fan, LinkKind.Flower, LinkKind.Car, LinkKind.Rocket };

    // Wires that look alike are never on the same board.
    static int ColorGroup(LinkKind kind) => kind switch
    {
        LinkKind.PhoneBlue or LinkKind.Wifi or LinkKind.Flower => 0,
        LinkKind.PhonePink or LinkKind.Robot => 1,
        LinkKind.PhoneGreen or LinkKind.Car => 2,
        _ => 3 + (int)kind
    };

    /// <summary>Normal, Normal, Hard, Normal, Very Hard, and again.</summary>
    public static Difficulty DifficultyOf(int number) => (number % 5) switch
    {
        0 => Difficulty.VeryHard,
        3 => Difficulty.Hard,
        _ => Difficulty.Normal
    };

    // Number 1 is the first level after the hand-made ones. Everything gets a little harder up to number 100.
    static Recipe RecipeFor(int number, SeededRandom random)
    {
        int growth = Mathf.Min(number, 100); // 1 to 100
        var recipe = new Recipe { Difficulty = DifficultyOf(number) };
        bool Chance(int percent) => random.Next(100) < percent;
        switch (recipe.Difficulty)
        {
            case Difficulty.Normal:
                recipe.X = random.Range(7, 8);
                recipe.Y = random.Range(recipe.X, 8);
                recipe.Walls = Chance(20 + growth / 2) ? 1 : 0;
                recipe.Doors = 3;
                recipe.Gaps = true;
                recipe.Links = random.Range(1, 3);
                recipe.Targets = random.Range(4, 6);
                recipe.Stones = random.Range(2, 5);
                recipe.Ice = random.Range(0, 3);
                recipe.Bonuses = random.Range(1, 2);
                int element = random.Next(4), second = Chance(40) ? random.Next(4) : element;
                recipe.Gates = element == 0 || second == 0;
                recipe.Locks = element == 1 || second == 1;
                recipe.Movers = element == 2 || second == 2 ? random.Range(1, 2) : 0;
                recipe.Bombs = element == 3 || second == 3 ? random.Range(1, 2) : 0;
                recipe.BombTime = 9;
                (recipe.ShortestGame, recipe.LongestGame) = (11, 19);
                recipe.WinPercent = 85 - growth / 10;
                recipe.MostMoves = 32;
                break;
            case Difficulty.Hard:
                recipe.X = random.Range(8, 9);
                recipe.Y = 9;
                recipe.Walls = 1;
                recipe.Doors = random.Range(2, 3);
                recipe.Gaps = Chance(50);
                recipe.Links = random.Range(2, 3);
                recipe.Targets = random.Range(5, 7);
                recipe.Stones = random.Range(3, 6);
                recipe.Ice = random.Range(2, 5);
                recipe.Bonuses = random.Range(1, 2);
                recipe.Gates = Chance(75);
                recipe.Locks = Chance(75) || !recipe.Gates;
                recipe.Movers = random.Range(1, 2);
                recipe.LockedDevices = recipe.Locks ? random.Range(0, 1) : 0;
                recipe.Bombs = Chance(65) ? random.Range(1, 2) : 0;
                recipe.BombTime = 10;
                (recipe.ShortestGame, recipe.LongestGame) = (18, 29);
                recipe.WinPercent = 58 - growth / 10;
                recipe.MostMoves = 38;
                break;
            default:
                recipe.X = number <= 5 ? 9 : 10;
                recipe.Y = number <= 5 ? 10 : random.Range(10, 11);
                recipe.Walls = 2;
                recipe.Doors = random.Range(2, 3);
                recipe.Links = random.Range(3, 4);
                recipe.Targets = random.Range(7, 8);
                recipe.Stones = random.Range(3, 7);
                recipe.Ice = random.Range(4, 8);
                recipe.Bonuses = random.Range(2, 3);
                recipe.Gates = recipe.Locks = true;
                recipe.Movers = random.Range(2, 3);
                recipe.LockedDevices = random.Range(1, 2);
                recipe.Bombs = Chance(75) ? random.Range(2, 3) : 0;
                recipe.BombTime = 12;
                (recipe.ShortestGame, recipe.LongestGame) = (27, 48);
                recipe.WinPercent = 38 - growth / 10;
                recipe.MostMoves = 48;
                break;
        }
        // The first levels show the new things one at a time.
        if (number == 1) (recipe.Gates, recipe.Locks, recipe.Movers, recipe.Walls) = (true, false, 0, 0);
        if (number == 2) (recipe.Gates, recipe.Locks, recipe.Movers, recipe.Walls) = (false, true, 0, 0);
        if (number == 3) (recipe.Gates, recipe.Locks, recipe.Movers, recipe.LockedDevices) = (true, true, 0, 0);
        if (number == 4) (recipe.Gates, recipe.Locks, recipe.Movers, recipe.Walls) = (false, false, 2, 0);
        if (number == 6) (recipe.Gates, recipe.Locks, recipe.Movers, recipe.Walls, recipe.Bombs, recipe.BombTime) = (false, false, 0, 0, 1, 16);
        if (number < 6) recipe.Bombs = 0;
        return recipe;
    }

#if UNITY_EDITOR
    /// <summary>The shapes of a preset as cells next to their first block.</summary>
    public static List<Vector2Int[]> Shapes(PiecesPreset preset) => preset.Pieces.Select(piece =>
    {
        Vector3 first = piece.transform.GetChild(0).localPosition;
        return piece.transform.Cast<Transform>().Select(cell => cell.localPosition - first)
            .Select(p => new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z))).ToArray();
    }).ToList();
#endif

    /// <summary>The same number always gives the same level. Null if no fair board turned up.</summary>
    public static LevelPlan Make(int number, List<Vector2Int[]> shapes)
    {
        var random = new SeededRandom(number);
        for (int attempt = 0; attempt < MaxTries; attempt++)
        {
            Recipe recipe = RecipeFor(number, random);
            LevelPlan plan = new Board(recipe, random).Draw();
            if (plan != null && SetMoves(plan, recipe, shapes, random)) return plan;
        }
        return null;
    }

    // Lets the bot play. False if the board is unfair, too short or too long.
    static bool SetMoves(LevelPlan plan, Recipe recipe, List<Vector2Int[]> shapes, SeededRandom random)
    {
        var bot = new LevelBot(plan.X, plan.Y, plan.Links, plan.Cells);
        int[][][] placements = shapes.Select(bot.Placements).ToArray();
        var results = new List<int>();
        int limit = recipe.LongestGame * 2;
        for (int i = 0; i < Games; i++)
        {
            int moves = bot.Play(placements, random, limit);
            results.Add(moves > 0 ? moves : limit);
            if (i == 2 && results.TrueForAll(r => r >= limit)) return false; // no way through
            if (i != QuickGames - 1) continue;
            // Most boards are clearly off after a few games already.
            results.Sort();
            if (results[QuickGames / 2] < recipe.ShortestGame - 3 || results[QuickGames / 2] > recipe.LongestGame + 3) return false;
        }
        results.Sort();
        if (results[Games / 2] < recipe.ShortestGame || results[Games / 2] > recipe.LongestGame) return false;
        if (results[Games * 9 / 10] >= limit) return false; // dead ends
        plan.Moves = results[Games * recipe.WinPercent / 100 - 1];
        return plan.Moves <= recipe.MostMoves;
    }

    /// <summary>Draws one random board.</summary>
    class Board
    {
        readonly Recipe recipe;
        readonly SeededRandom random;
        readonly int X, Y;
        readonly HashSet<Vector2Int> taken = new();
        readonly List<ChargeCell> cells = new();
        readonly List<ChargeCellType> locks = new(); // colours in use

        public Board(Recipe recipe, SeededRandom random)
        {
            this.recipe = recipe;
            this.random = random;
            (X, Y) = (recipe.X, recipe.Y);
        }

        public LevelPlan Draw()
        {
            bool across = random.Next(2) == 0;
            for (int i = 0; i < recipe.Walls; i++)
            {
                int width = across ? Y : X; // room the wall can wander in
                int from = 2 + i * (width - 3) / recipe.Walls, to = 1 + (i + 1) * (width - 3) / recipe.Walls;
                DrawWall(across, from, Mathf.Max(from + 1, to));
            }
            ChargeLink[] links = DrawLinks();
            if (links == null) return null;

            var ports = links.SelectMany(l => l.Targets.Append(l.Source)).Select(Beside).ToList();
            taken.UnionWith(ports);
            List<Vector2Int> devices = Shuffled(links.SelectMany(l => l.Targets).Select(Beside));
            for (int i = 0; i < recipe.LockedDevices; i++) cells.Add(Cell(devices[i], LockColor()));

            if (recipe.Movers > 0 && !DrawMovers()) return null;
            if (recipe.Gates && Count(ChargeCellType.GateClosed) + Count(ChargeCellType.GateOpen) == 0) DrawGates();
            if (recipe.Locks && locks.Count == 0) Scatter(random.Range(2, 4), () => LockColor());
            foreach (ChargeCellType color in locks.ToArray()) Scatter(1, () => color + 2); // the key
            DrawBombs();
            Scatter(recipe.Bonuses, () => ChargeCellType.Bonus);
            Scatter(recipe.Stones, () => ChargeCellType.Stone);
            Scatter(recipe.Ice, () => recipe.Difficulty != Difficulty.Normal && random.Next(2) == 0 ? ChargeCellType.ThickIce : ChargeCellType.Ice);
            return new LevelPlan { Difficulty = recipe.Difficulty, X = X, Y = Y, Links = links, Cells = cells.ToArray() };
        }

        int Count(ChargeCellType type) => cells.Count(c => c.Type == type);

        static ChargeCell Cell(Vector2Int at, ChargeCellType type) => new ChargeCell { Position = at, Type = type };

        bool Inside(Vector2Int at) => at.x >= 0 && at.y >= 0 && at.x < X && at.y < Y;

        void Add(Vector2Int at, ChargeCellType type)
        {
            if (taken.Add(at)) cells.Add(Cell(at, type));
        }

        ChargeCellType LockColor()
        {
            int colors = recipe.Difficulty == Difficulty.VeryHard ? 2 : 1;
            ChargeCellType color = ChargeCellType.Lock + random.Next(colors);
            if (!locks.Contains(color)) locks.Add(color);
            return color;
        }

        // A zigzag wall from edge to edge. It touches itself at corners only, so rows and columns keep free
        // cells: a straight wall would count as a full line as soon as its door is filled.
        void DrawWall(bool across, int from, int to)
        {
            int length = across ? X : Y, at = random.Range(from, to), way = random.Next(2) == 0 ? 1 : -1;
            var wall = new List<Vector2Int>();
            for (int i = 0; i < length; i++)
            {
                wall.Add(across ? new Vector2Int(i, at) : new Vector2Int(at, i));
                if (random.Next(4) == 0) way = -way;
                if (at + way < from || at + way > to) way = -way;
                at += way;
            }
            var doors = Shuffled(Enumerable.Range(1, length - 2)).Take(recipe.Doors).ToList();
            for (int i = 0; i < doors.Count; i++)
            {
                Vector2Int door = wall[doors[i]];
                bool gap = recipe.Gaps && i == 0 || !recipe.Gates && !recipe.Locks;
                if (gap) continue;
                bool gate = recipe.Gates && (!recipe.Locks || random.Next(2) == 0);
                Add(door, gate ? GateType() : LockColor());
            }
            for (int i = 0; i < length; i++) if (!doors.Contains(i)) Add(wall[i], ChargeCellType.Stone);
        }

        ChargeCellType GateType() => random.Next(2) == 0 ? ChargeCellType.GateClosed : ChargeCellType.GateOpen;

        // Short rows of gates that open in turn.
        void DrawGates()
        {
            int groups = random.Range(2, 3);
            for (int tries = 0; tries < 60 && groups > 0; tries++)
            {
                Vector2Int step = random.Next(2) == 0 ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
                var start = new Vector2Int(random.Next(X), random.Next(Y));
                var row = Enumerable.Range(0, random.Range(2, 3)).Select(i => start + step * i).ToList();
                if (row.Any(c => !Inside(c) || taken.Contains(c))) continue;
                ChargeCellType type = GateType();
                foreach (Vector2Int cell in row)
                {
                    Add(cell, type);
                    type = type == ChargeCellType.GateClosed ? ChargeCellType.GateOpen : ChargeCellType.GateClosed;
                }
                groups--;
            }
        }


        void DrawBombs()
        {
            int first = cells.Count;
            Scatter(recipe.Bombs, () => ChargeCellType.Bomb);
            for (int i = first; i < cells.Count; i++) cells[i].Timer = recipe.BombTime + random.Next(6) + (i - first) * 5;
        }

        bool DrawMovers()
        {
            int left = recipe.Movers;
            for (int tries = 0; tries < 80 && left > 0; tries++)
            {
                Vector2Int step = random.Next(2) == 0 ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
                if (random.Next(2) == 0) step *= -1;
                var start = new Vector2Int(random.Next(X), random.Next(Y));
                var rail = Enumerable.Range(0, random.Range(4, 6)).Select(i => start + step * i).ToList();
                if (rail.Any(c => !Inside(c) || taken.Contains(c))) continue;
                taken.UnionWith(rail);
                cells.Add(new ChargeCell { Type = ChargeCellType.Mover, Position = rail[0], To = rail[^1] });
                left--;
            }
            return left == 0;
        }

        void Scatter(int count, Func<ChargeCellType> type)
        {
            for (int tries = 0; tries < 80 && count > 0; tries++)
            {
                var at = new Vector2Int(random.Next(X), random.Next(Y));
                if (taken.Contains(at)) continue;
                Add(at, type());
                count--;
            }
        }

        ChargeLink[] DrawLinks()
        {
            // The first link takes several devices, so there is always one that can.
            var kinds = new List<LinkKind> { multis[random.Next(multis.Length)] };
            foreach (LinkKind kind in Shuffled(singles.Concat(multis)))
            {
                if (kinds.Count == recipe.Links) break;
                if (kinds.All(k => ColorGroup(k) != ColorGroup(kind))) kinds.Add(kind);
            }
            int[] counts = kinds.Select(_ => 1).ToArray();
            for (int left = recipe.Targets - kinds.Count; left > 0;)
            {
                int i = random.Next(kinds.Count);
                if (singles.Contains(kinds[i])) continue;
                counts[i]++;
                left--;
            }

            var ports = new List<Vector2Int>();
            for (int y = 0; y < Y; y++) ports.AddRange(new[] { new Vector2Int(-1, y), new Vector2Int(X, y) });
            for (int x = 0; x < X; x++) ports.AddRange(new[] { new Vector2Int(x, -1), new Vector2Int(x, Y) });
            ports = Shuffled(ports.Where(p => !taken.Contains(Beside(p))));
            var result = new List<ChargeLink>();
            for (int i = 0; i < kinds.Count; i++)
            {
                if (ports.Count == 0) return null;
                Vector2Int source = ports[0];
                Take(ports, source);
                var found = new List<Vector2Int>();
                while (found.Count < counts[i])
                {
                    // Far enough apart that no single shape can join them.
                    int at = ports.FindIndex(p => Distance(Beside(p), Beside(source)) >= Mathf.Min(X, Y) - 1);
                    if (at < 0) return null;
                    found.Add(ports[at]);
                    Take(ports, ports[at]);
                }
                result.Add(new ChargeLink { Kind = kinds[i], Source = source, Targets = found.ToArray() });
            }
            return result.ToArray();
        }

        // Every device gets an edge cell of its own, and no neighbour on its side, so pictures never touch.
        void Take(List<Vector2Int> ports, Vector2Int port) =>
            ports.RemoveAll(p => Beside(p) == Beside(port) || Distance(p, port) <= 1);

        Vector2Int Beside(Vector2Int port) => new Vector2Int(Mathf.Clamp(port.x, 0, X - 1), Mathf.Clamp(port.y, 0, Y - 1));

        static int Distance(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

        List<T> Shuffled<T>(IEnumerable<T> items)
        {
            var list = items.ToList();
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }
    }
}
