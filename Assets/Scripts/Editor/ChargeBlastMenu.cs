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

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredEditMode) return;
        if (SessionState.GetString(LevelSpawner.TestLevelKey, "") == "") return;
        SessionState.EraseString(LevelSpawner.TestLevelKey);
        PlayerPrefs.SetInt("level", SessionState.GetInt(SavedLevelKey, 1));
        PlayerPrefs.Save();
    }
}
