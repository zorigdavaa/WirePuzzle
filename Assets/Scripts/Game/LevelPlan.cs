using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum Difficulty { Easy, Normal, Hard, VeryHard }

/// <summary>A generated level. Saved as one line of text in Resources/Levels/Generated.txt.</summary>
public class LevelPlan
{
    public Difficulty Difficulty;
    public int X, Y, Moves;
    public ChargeLink[] Links;
    public ChargeCell[] Cells;

    /// <summary>difficulty;x;y;moves;kind,source,targets|...;type,position[,rail end or timer]|...</summary>
    public override string ToString()
    {
        string links = string.Join("|", Links.Select(l => $"{(int)l.Kind},{Text(l.Source)},{string.Join(",", l.Targets.Select(Text))}"));
        string cells = string.Join("|", Cells.Select(c => $"{(int)c.Type},{Text(c.Position)}{(c.Type == ChargeCellType.Mover ? "," + Text(c.To) : c.Type == ChargeCellType.Bomb ? "," + c.Timer : "")}"));
        return $"{(int)Difficulty};{X};{Y};{Moves};{links};{cells}";
    }

    static string Text(Vector2Int at) => $"{at.x},{at.y}";

    public static LevelPlan Parse(string line)
    {
        string[] parts = line.Trim().Split(';');
        return new LevelPlan
        {
            Difficulty = (Difficulty)int.Parse(parts[0]),
            X = int.Parse(parts[1]),
            Y = int.Parse(parts[2]),
            Moves = int.Parse(parts[3]),
            Links = Items(parts[4]).Select(n => new ChargeLink
            {
                Kind = (LinkKind)n[0],
                Source = new Vector2Int(n[1], n[2]),
                Targets = Enumerable.Range(0, (n.Length - 3) / 2).Select(i => new Vector2Int(n[3 + i * 2], n[4 + i * 2])).ToArray()
            }).ToArray(),
            Cells = Items(parts[5]).Select(n => new ChargeCell
            {
                Type = (ChargeCellType)n[0],
                Position = new Vector2Int(n[1], n[2]),
                To = n.Length == 5 ? new Vector2Int(n[3], n[4]) : default,
                Timer = n.Length == 4 ? n[3] : 0
            }).ToArray()
        };
    }

    static IEnumerable<int[]> Items(string text) =>
        text.Split('|').Where(t => t != "").Select(t => t.Split(',').Select(int.Parse).ToArray());
}
