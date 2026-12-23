using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;
using ZPackage.Utility;

namespace ZPackage
{
    public class LevelSpawner : GenericSingleton<LevelSpawner>
    {
        [SerializeField] List<GameObject> Levels;
        [SerializeField] List<LevelData> LevelDatas;
        public PieceController PieceController;
        public Level BaseLevel;
        public Level CurrentLevel;
#if UNITY_EDITOR
        /// <summary>SessionState key: path of a LevelData to play instead of the saved level.</summary>
        public const string TestLevelKey = "ConnectWireTestLevel";
#endif

        public void InitializeLevel()
        {
            PieceController = FindAnyObjectByType<PieceController>();
            int levelIndex = (GameManager.Instance.Level - 1) % Levels.Count;
            GameObject level = Levels[levelIndex];
            // CurrentLevel = Instantiate(level, transform.position, Quaternion.identity, transform).GetComponent<Level>();
            CurrentLevel = Instantiate(BaseLevel, transform.position, Quaternion.identity, transform).GetComponent<Level>();
        }
        /// <summary>Levels to show on the map: the hand-made ones, then the others as far as the player got.</summary>
        public int LevelCount => Mathf.Max(LevelDatas.Count, GameManager.Instance.Level);

        static LevelPlan[] plans;

        // Made by the menu ConnectWire/Generate Levels.
        static LevelPlan[] Plans => plans ??= Resources.Load<TextAsset>("Levels/Generated").text
            .Split('\n').Where(line => line.Trim() != "").Select(LevelPlan.Parse).ToArray();

        /// <summary>The level to play: hand-made up to the last one, then the generated ones.</summary>
        LevelData GetLevelData(int level)
        {
            if (level <= LevelDatas.Count) return LevelDatas[level - 1];
            int index = level - LevelDatas.Count - 1;
            // After the last one the harder half comes round again.
            int half = Plans.Length / 2;
            if (index >= Plans.Length) index = half + (index - Plans.Length) % (Plans.Length - half);
            LevelPlan plan = Plans[index];

            var data = ScriptableObject.CreateInstance<LevelData>();
            data.name = "Generated_" + level;
            data.LevelConnectDatas = new List<LevelConnectData> { new(new List<CellData>()) };
            data.X = plan.X;
            data.Y = plan.Y;
            data.Pieces = LevelDatas[^1].Pieces;
            data.CamDistance = 13;
            data.PieceScale = 0.4f;
            data.PieceCount = 3;
            data.MoveCount = plan.Moves;
            data.Difficulty = plan.Difficulty;
            data.ChargeMode = true;
            data.Links = plan.Links;
            data.Cells = plan.Cells;
            if (level == LevelDatas.Count + 1 + index) AddTip(data, index);
            return data;
        }

        // A card explains each new thing on the first level that has it.
        static void AddTip(LevelData data, int index)
        {
            bool New(params ChargeCellType[] types) =>
                System.Array.FindIndex(Plans, p => p.Cells.Any(c => types.Contains(c.Type))) == index;

            if (New(ChargeCellType.GateClosed, ChargeCellType.GateOpen))
                (data.TipTitle, data.Tip, data.TipIcons) = ("SWITCHING BARRIERS", "They open and close after every move. A block placed on an open one keeps it open!", new[] { "gate_on", "gate_off" });
            else if (New(ChargeCellType.Key))
                (data.TipTitle, data.Tip, data.TipIcons) = ("LOCK AND KEY", "Run a wire to the key to open all locks of its color.", new[] { "key0", "lock0" });
            else if (New(ChargeCellType.Mover))
                (data.TipTitle, data.Tip, data.TipIcons) = ("MOVING BARRIER", "It slides one step after every move and turns around at blocks.", new[] { "barrier" });
            else if (New(ChargeCellType.Bomb))
                (data.TipTitle, data.Tip, data.TipIcons) = ("TIME BOMB", $"Burst a block next to it before it hits 0, or you lose {LevelBot.BombMoves} moves!", new[] { "timebomb" });
            else if (System.Array.FindIndex(Plans, p => p.Difficulty == Difficulty.VeryHard) == index)
                (data.TipTitle, data.Tip, data.TipIcons) = ("VERY HARD LEVEL", "A huge board with everything on it. Good luck!", new[] { "bomb" });
        }

        public void InitializeLevelWithData()
        {
            // LevelDatas = Resources.LoadAll<LevelData>("LevelData").ToList();
            PieceController = FindAnyObjectByType<PieceController>();
            LevelData levelData = GetLevelData(GameManager.Instance.Current);
#if UNITY_EDITOR
            string testLevel = UnityEditor.SessionState.GetString(TestLevelKey, "");
            if (testLevel != "") levelData = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelData>(testLevel);
#endif
            // CurrentLevel = Instantiate(level, transform.position, Quaternion.identity, transform).GetComponent<Level>();
            CurrentLevel = Instantiate(BaseLevel, transform.position, Quaternion.identity, transform).GetComponent<Level>();
            PieceController.SetLevelPieces(levelData.Pieces);
            PieceController.StringToPiecesSeq(levelData.SequencePreset);
            CurrentLevel.SetData(levelData);
            // Charge & Blast places the camera itself, to fit the screen.
            if (!levelData.ChargeMode) Camera.main.transform.position = new Vector3(0, levelData.CamDistance, 0);
        }
    }
}

