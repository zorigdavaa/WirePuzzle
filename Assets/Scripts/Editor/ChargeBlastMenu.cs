using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ZPackage;

/// <summary>Plays the Charge & Blast test level without changing the shipped level list or saved progress.</summary>
[InitializeOnLoad]
public static class ChargeBlastMenu
{
    const string LevelPath = "Assets/LevelData/Charge_001.asset";
    const string SavedLevelKey = "ChargeBlastSavedLevel";

    static ChargeBlastMenu()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("ConnectWire/Play Charge and Blast")]
    public static void Play()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        SessionState.SetInt(SavedLevelKey, PlayerPrefs.GetInt("level", 1));
        SessionState.SetString(LevelSpawner.TestLevelKey, LevelPath);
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
