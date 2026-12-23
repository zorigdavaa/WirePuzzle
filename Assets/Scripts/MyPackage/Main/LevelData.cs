using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "LevelData", menuName = "ScripableObjects/LevelData")]
public class LevelData : ScriptableObject
{
    [TextArea(5, 20)]
    public string LevelString;
    public List<LevelConnectData> LevelConnectDatas;
    public string SequencePreset;
    public int X;
    public int Y;
    public PiecesPreset Pieces;
    public float CamDistance;
    public float PieceScale;
    public int PieceCount;
    public int MoveCount = 25;
    public Difficulty Difficulty;

    [Header("Charge & Blast")]
    [Tooltip("Devices sit outside the grid; connect them with blocks to light them up.")]
    public bool ChargeMode;
    public ChargeLink[] Links;
    [Tooltip("Stone, ice and bonus cells on the board.")]
    public ChargeCell[] Cells;
    [Tooltip("Shown on a card the first time the level is opened. Empty = no card.")]
    public string TipTitle;
    [TextArea] public string Tip;
    [Tooltip("Sprite names from Resources/Art for the card.")]
    public string[] TipIcons;

    public void DefaultValues()
    {
        LevelConnectDatas = new();
        // LevelConnectDatas = new List<LevelConnectData>()
        // {
        //     new LevelConnectData()
        //     {
        //         ChargerPoses = new List<Vector2>()
        //         {
        //             new Vector2(0,0)
        //         },
        //         ConnectPoses = new List<Vector2>()
        //         {
        //             new Vector2(1,0)
        //         },
        //         Blocked = new List<Vector2>()
        //     }
        // };
        X = 3;
        Y = 3;
        Pieces = new();
        CamDistance = 10;
        PieceScale = 0.5f;
        PieceCount = 3;
    }
    [ContextMenu("Text To Level")]
    public void TextToLevel()
    {
        if (LevelString == String.Empty || LevelString.Length == 0)
        {
            Debug.LogError("No Text");
            return;
        }
        string[] rows = LevelString.Split('\n');
        int rowNumber = rows.Length;
        int colNumber = rows[0].Length;
        X = colNumber;
        Y = rowNumber;
        LevelConnectDatas.Clear();
        LevelConnectData lcd = new LevelConnectData(new List<CellData>());
        for (int y = 0; y < rowNumber; y++)
        {
            string row = rows[y];
            for (int x = 0; x < colNumber; x++)
            {
                char c = row[x];
                SlotType type = SlotType.Empty;
                if (c == 'P')
                {
                    type = SlotType.Power;
                }
                else if (c == 'L')
                {
                    type = SlotType.Light;
                }
                else if (c == 'X' || c == 'B')
                {
                    type = SlotType.Blocked;
                }
                else if (c == 'I')
                {
                    type = SlotType.Ice;
                }
                else if (c == 'H')
                {
                    type = SlotType.Hidden;
                }
                else if (c == 'O')
                {
                    type = SlotType.Box;
                }
                else if (c == 'Q')
                {
                    type = SlotType.Filled;
                }
                if (type != SlotType.Empty)
                {
                    CellData cellData = new CellData();
                    cellData.Position = new Vector2Int(x, rowNumber - y - 1);
                    cellData.Type = type;
                    // LevelConnectData lcd = new LevelConnectData();
                    lcd.cellDatas.Add(cellData);
                }
            }
        }
        LevelConnectDatas.Add(lcd);

    }
}

/// <summary>One source and the devices to connect it with. Positions are one step outside the board,
/// e.g. (-1, 3) is left of row 3.</summary>
[Serializable]
public class ChargeLink
{
    public LinkKind Kind;
    public Vector2Int Source;
    public Vector2Int[] Targets;
}

/// <summary>The order is saved in level files: only add to the end. Lock and Key belong together, Lock2 and Key2 too.</summary>
public enum ChargeCellType { None, Stone, Ice, ThickIce, Bonus, GateClosed, GateOpen, Mover, Lock, Lock2, Key, Key2, Bomb }

[Serializable]
public class ChargeCell
{
    public Vector2Int Position;
    public ChargeCellType Type;
    [Tooltip("Mover only: the other end of its rail, in the same row or column.")]
    public Vector2Int To;
    [Tooltip("Bomb only: explodes after this many moves.")]
    public int Timer;
}
