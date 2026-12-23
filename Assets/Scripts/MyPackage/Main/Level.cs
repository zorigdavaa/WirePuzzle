using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ZPackage;

public class Level : MonoBehaviour
{
    public LevelData Data;
    public GridController gridController;
    public List<Slot> ChargerPoses;
    public List<Slot> ConnectPoses;
    // public List<Slot> Blocked;
    public bool isInitialized = false;
    public int DataIndex = 0;
    public int MoveCount = 0;
    public ChargeBlast Charge { get; private set; }
    // Cache for connect path to avoid expensive recalculation
    private List<GridNode> cachedConnectPath = null;
    private bool connectPathNeedsUpdate = true;

    // public slot
    void Start()
    {

    }

    private void SetGridByData()
    {
        SetGridByData(DataIndex);
        DataIndex++;
    }
    public void SetGridByData(int Index)
    {
        if (Index >= Data.LevelConnectDatas.Count)
        {
            if (Z.IsPlaying)
            {
                Z.GM.LevelComplete(this, 0);
            }
            return;
        }
        gridController.ResetSlotTypes();
        ConnectPoses.Clear();
        ChargerPoses.Clear();
        // Blocked.Clear();
        foreach (var item in Data.LevelConnectDatas[Index].cellDatas)
        {
            GridNode node = gridController.Grid.GetGridObject(item.Position.x, item.Position.y);
            node.GetComponent<Slot>().SetType(item.Type);
            if (item.Type == SlotType.Power)
            {
                ChargerPoses.Add(node.GetComponent<Slot>());
            }
            else if (item.Type == SlotType.Light)
            {
                ConnectPoses.Add(node.GetComponent<Slot>());
            }
            // ChargerPoses.Add(node.GetComponent<Slot>());
        }
        // Invalidate cache when grid changes
        connectPathNeedsUpdate = true;
        ClearCurrentPath();
    }
    public void CheckColumnsRows()
    {
        if (Charge != null)
        {
            Charge.Resolve();
            return;
        }
        StartCoroutine(NewMethod());

        IEnumerator NewMethod()
        {
            yield return gridController.ColumnRowCheck();
            CheckConnected();
        }
    }
    public bool CheckColumnsRows(List<GridNode> placeAbleNodes)
    {
        return gridController.WillTheseMakesFullThenDestroy(placeAbleNodes);
    }

    public void CheckConnected()
    {
        List<List<GridNode>> paths = FindConnection();
        // print($"found {paths.Count}");
        foreach (var path in paths)
        {
            foreach (var node in path)
            {
                if (node.Slot.type == SlotType.Light)
                {
                    ConnectPoses.Remove(node.Slot);
                }
                node.GetComponent<Slot>().DestoyObjWithShine();

            }
            Prefabs.Instance.ConnectAnimation(path);
        }

        if (paths.Count > 0 && ConnectPoses.Count == 0)
        {
            Invoke(nameof(SetGridByData), 1.5f);
            // SetGridByData();
        }
    }

    public void ClearCurrentPath()
    {
        gridController.ColumnRowCheck();
        List<List<GridNode>> paths = FindConnection();
        // print($"found {paths.Count}");
        foreach (var path in paths)
        {
            foreach (var node in path)
            {
                node.Slot.DestroyWithNoCoin();
            }
        }
    }
    public void DestroyAll()
    {
        StartCoroutine(gridController.ClearRowAndColumns());
    }

    public const int ReviveMoves = 5;

    /// <summary>Continue after a loss.</summary>
    public void ResetMoveCount()
    {
        if (Charge != null) Charge.Revive(ReviveMoves);
        else MoveCount = 10;
        ShowMoveCount();
    }

    /// <summary>Updates the counter. Bonus moves count once they have landed on it.</summary>
    public void ShowMoveCount(bool celebrate = false)
    {
        int shown = Charge != null ? MoveCount - Charge.MovesOnTheWay : MoveCount;
        if (GameUI.Instance != null) GameUI.Instance.SetMoves(shown, celebrate);
        if (CanvasManager.Instance != null) CanvasManager.Instance.UpdateMoveCountText(shown);
    }

    public bool IsTutorialLevel()
    {
        if (Data != null && Data.ChargeMode) return false;
        int tutorialLevelCount = Mathf.Max(1, GameConfig.Instance != null ? GameConfig.Instance.TutorialLevelCount : 1);
        return GameManager.Instance != null && GameManager.Instance.Level <= tutorialLevelCount;
    }
    public List<GridNode> GetConnectPath()
    {
        // Return cached result if available
        if (!connectPathNeedsUpdate && cachedConnectPath != null)
        {
            return cachedConnectPath;
        }

        List<List<GridNode>> paths = new List<List<GridNode>>();
        foreach (var Light in ConnectPoses)
        {
            foreach (var charger in ChargerPoses)
            {
                GridNode start = Light.GetComponent<GridNode>();
                GridNode end = charger.GetComponent<GridNode>();

                // Use FindPath for tutorial (faster) instead of FindSafePath
                // since this is just for visualization, not actual gameplay logic
                var foundPath = gridController.FindSafePath(start, end);
                if (foundPath.Count > 0)
                {
                    paths.Add(foundPath);
                }
            }
        }
        Debug.Log($"Found {paths.Count} paths");

        // Cache the result
        cachedConnectPath = paths.Count > 0 ? paths[paths.Count - 1] : new List<GridNode>();
        connectPathNeedsUpdate = false;

        return cachedConnectPath;
    }

    private List<List<GridNode>> FindConnection()
    {
        List<List<GridNode>> paths = new List<List<GridNode>>();
        foreach (var Light in ConnectPoses)
        {
            foreach (var charger in ChargerPoses)
            {
                GridNode start = Light.GetComponent<GridNode>();
                GridNode end = charger.GetComponent<GridNode>();
                // print($"Searching {Light.GetComponent<GridNode>().X} and {Light.GetComponent<GridNode>().Y} to {charger.GetComponent<GridNode>().X} {charger.GetComponent<GridNode>().Y}");
                var foundPaht = gridController.FindPath(start, end);
                if (foundPaht.Count > 0)
                {
                    paths.Add(foundPaht);
                }

            }
        }

        return paths;
    }

    internal void FillSlot(Vector3 position)
    {
        GridNode node = gridController.Grid.GetGridObject(position);
        if (node && node.Slot.IsFree())
        {
            // var instPiece = Instantiate(Z.LS.PieceController.GetSinglePiece(), node.transform.position, Quaternion.identity);
            var instPiece = Instantiate(GameConfig.Instance.SinglePiecePF, node.transform.position, Quaternion.identity);
            gridController.Place(instPiece.GetComponent<Piece>(), new List<GridNode> { node });
        }
    }

    internal void Block(Vector3 worldMouse)
    {
        GridNode node = gridController.Grid.GetGridObject(worldMouse);
        if (node)
        {
            node.Slot.SetType(SlotType.Blocked);
        }
    }

    public void SetData(LevelData levelData)
    {
        Data = levelData;
        MoveCount = levelData.MoveCount;
        ShowMoveCount();
        gridController = transform.GetComponentInChildren<GridController>();
        gridController.Init(Data.X, Data.Y);
        SetGridByData();
        if (Data.ChargeMode)
        {
            Charge = gameObject.AddComponent<ChargeBlast>();
            Charge.Init(this);
        }
        if (GameManager.Instance)
        {
            // Z.PieceController.SetLevelPieces(levelData.Pieces);
            Z.PieceController.Init();
        }
        isInitialized = true;
    }
    public LevelConnectData GetConnectData()
    {
        LevelConnectData levelConnectData = new LevelConnectData(new());
        foreach (var item in gridController.Slots)
        {
            GridNode node = item.GetComponent<GridNode>();
            if (item.type != SlotType.Empty)
            {
                CellData data = new CellData
                {
                    Position = new Vector2Int(node.X, node.Y),
                    Type = item.type
                };

                levelConnectData.cellDatas.Add(data);
            }
            // if (item.type == SlotType.Light)
            // {
            //     levelConnectData.ConnectPoses.Add(new Vector2(node.X, node.Y));
            // }
            // else if (item.type == SlotType.Power)
            // {
            //     levelConnectData.ChargerPoses.Add(new Vector2(node.X, node.Y));
            // }
            // else if (item.type == SlotType.Blocked)
            // {
            //     levelConnectData.Blocked.Add(new Vector2(node.X, node.Y));
            // }
        }
        return levelConnectData;
    }

    public void ClearConnects()
    {
        foreach (var item in gridController.Slots)
        {
            GridNode node = item.GetComponent<GridNode>();
            node.Slot.SetType(SlotType.Empty);
        }
    }

    internal void TestGrid(Vector3 worldMouse)
    {
        GridNode node = gridController.Grid.GetGridObject(worldMouse);
        if (node)
        {
            Prefabs.Instance.ShortCircuit(node.Y, RowCol.Column, gridController.Grid);
            // GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            // Destroy(cube, 3);
            // Vector3 position = gridController.Grid.GetWorldPosition(node.X, node.Y).SwitchYZ();
            // cube.transform.position = position;
        }
    }

    void OutOfMoves()
    {
        if (Z.IsPlaying && MoveCount <= 0) Z.GM.GameOver(this, EventArgs.Empty);
    }

    public void NotifyPiecePlaced(Piece selectedPiece)
    {
        if (IsTutorialLevel())
        {
            if (Z.Player != null)
            {
                Z.Player.TutorialPath(GetConnectPath());
            }
            return;
        }

        MoveCount--;
        ShowMoveCount();
        // In Charge & Blast the last move can win; the win is announced once its device lands.
        if (Charge != null && Charge.Won) return;
        if (MoveCount <= 0)
        {
            if (Charge == null) Z.GM.GameOver(this, EventArgs.Empty);
            else Invoke(nameof(OutOfMoves), 1f); // let the last burst play out
        }
    }
}
