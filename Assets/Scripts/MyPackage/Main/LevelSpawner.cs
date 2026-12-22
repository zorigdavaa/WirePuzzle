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
        public void InitializeLevelWithData()
        {
            // LevelDatas = Resources.LoadAll<LevelData>("LevelData").ToList();
            PieceController = FindAnyObjectByType<PieceController>();
            int levelIndex = (GameManager.Instance.Level - 1) % LevelDatas.Count;
            LevelData levelData = LevelDatas[levelIndex];
#if UNITY_EDITOR
            string testLevel = UnityEditor.SessionState.GetString(TestLevelKey, "");
            if (testLevel != "") levelData = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelData>(testLevel);
#endif
            // CurrentLevel = Instantiate(level, transform.position, Quaternion.identity, transform).GetComponent<Level>();
            CurrentLevel = Instantiate(BaseLevel, transform.position, Quaternion.identity, transform).GetComponent<Level>();
            PieceController.SetLevelPieces(levelData.Pieces);
            PieceController.StringToPiecesSeq(levelData.SequencePreset);
            CurrentLevel.SetData(levelData);
            Camera.main.transform.position = new Vector3(0, levelData.CamDistance, 0);
        }
    }
}

