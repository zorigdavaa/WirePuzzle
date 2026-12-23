using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ZPackage;

/// <summary>Plays the LevelData selected in the Project window without changing saved progress.</summary>
[InitializeOnLoad]
public static class ChargeBlastMenu
{
    const string SavedLevelKey = "ChargeBlastSavedLevel";

    static ChargeBlastMenu()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("ConnectWire/Play Selected Level", true)]
    static bool CanPlay() => Selection.activeObject is LevelData;

    [MenuItem("ConnectWire/Play Selected Level")]
    public static void Play()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        SessionState.SetInt(SavedLevelKey, PlayerPrefs.GetInt("level", 1));
        SessionState.SetString(LevelSpawner.TestLevelKey, path);
        EditorApplication.EnterPlaymode();
    }

    const int GeneratedLevels = 460;

    /// <summary>Makes the levels after the hand-made ones again, after a change to LevelGenerator or the rules.</summary>
    [MenuItem("ConnectWire/Generate Levels")]
    public static void GenerateLevels()
    {
        if (!EditorUtility.DisplayDialog("Generate Levels", $"Make all {GeneratedLevels} generated levels again? This replaces Resources/Levels/Generated.txt and takes a few minutes.", "Generate", "Cancel")) return;
        PiecesPreset preset = AssetDatabase.LoadAssetAtPath<PiecesPreset>("Assets/LevelPiecePresets/HardPieces.asset");
        List<Vector2Int[]> shapes = LevelGenerator.Shapes(preset);
        var lines = new string[GeneratedLevels];
        int done = 0;
        Task work = Task.Run(() => Parallel.For(0, lines.Length, i =>
        {
            lines[i] = LevelGenerator.Make(i + 1, shapes)?.ToString();
            Interlocked.Increment(ref done);
        }));
        while (!work.Wait(200)) EditorUtility.DisplayProgressBar("Generate Levels", $"{done} of {lines.Length}", done / (float)lines.Length);
        EditorUtility.ClearProgressBar();
        if (lines.Contains(null))
        {
            Debug.LogError($"No fair board for level {System.Array.IndexOf(lines, null) + 1}. Nothing was changed.");
            return;
        }
        File.WriteAllLines("Assets/Resources/Levels/Generated.txt", lines);
        AssetDatabase.Refresh();
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredEditMode) return;
        if (SessionState.GetString(LevelSpawner.TestLevelKey, "") == "") return;
        SessionState.EraseString(LevelSpawner.TestLevelKey);
        PlayerPrefs.SetInt("level", SessionState.GetInt(SavedLevelKey, 1));
        PlayerPrefs.Save();
    }
}
