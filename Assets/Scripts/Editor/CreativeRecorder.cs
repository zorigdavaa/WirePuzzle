using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using ZPackage;

/// <summary>
/// Records the ad videos of CreativeDirector as 1080x1920, 60 fps MP4 into Recordings/Creatives, one after another.
/// Use ConnectWire > Record Creatives, or start the Editor with
/// -executeMethod CreativeRecorder.FromCommandLine -creatives Fail1,Win1 (it closes when done).
/// </summary>
[InitializeOnLoad]
public static class CreativeRecorder
{
    const string App = "WireConnect", Batch = "01";
    const string Folder = "Recordings/Creatives", PlanFolder = "Assets/LevelData/CreativesTemp";
    const string QueueKey = "CreativeQueue", QuitKey = "CreativeQuit", PrefsKey = "CreativePrefs";

    static RecorderController controller;

    static CreativeRecorder()
    {
        CreativeDirector.StartRecording = StartRecording;
        CreativeDirector.StopRecording = StopRecording;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        // Keeps the frames coming while the Editor is in the background.
        EditorApplication.update += () => { if (controller != null && controller.IsRecording()) EditorApplication.QueuePlayerLoopUpdate(); };
    }

    [MenuItem("ConnectWire/Record Creatives", true)]
    static bool CanRecord() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem("ConnectWire/Record Creatives")]
    public static void RecordAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Begin(Creative.All.Select(c => c.Name));
    }

    public static void FromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-creatives");
        SessionState.SetBool(QuitKey, true);
        Begin(at < 0 ? Creative.All.Select(c => c.Name) : args[at + 1].Split(','));
    }

    static void Begin(IEnumerable<string> names)
    {
        SavePrefs();
        CreatePlans();
        SessionState.SetString(QueueKey, string.Join(",", names));
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        Next();
    }

    static void Next()
    {
        List<string> queue = SessionState.GetString(QueueKey, "").Split(',').Where(n => n != "").ToList();
        if (queue.Count > 0)
        {
            CreativeDirector.Requested = queue[0];
            SessionState.SetString(QueueKey, string.Join(",", queue.Skip(1)));
            EditorApplication.EnterPlaymode();
            return;
        }
        AssetDatabase.DeleteAsset(PlanFolder);
        LoadPrefs();
        if (SessionState.GetBool(QuitKey, false)) EditorApplication.Exit(0);
        else EditorUtility.RevealInFinder(Folder);
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (CreativeDirector.Requested == "" || change != PlayModeStateChange.EnteredEditMode) return;
        CreativeDirector.Requested = "";
        GameManager.ReplayLevel = 0;
        ChargeBlast.TopSpace = 350;
        ChargeBlast.BottomSpace = 370;
        SessionState.EraseString(LevelSpawner.TestLevelKey);
        EditorApplication.delayCall += Next;
    }

    #region Boards and saved progress

    // LevelSpawner loads test levels from assets, so the boards made for a video become assets while it is recorded.
    static void CreatePlans()
    {
        AssetDatabase.DeleteAsset(PlanFolder);
        AssetDatabase.CreateFolder(Path.GetDirectoryName(PlanFolder), Path.GetFileName(PlanFolder));
        foreach (Creative creative in Creative.All)
        {
            for (int i = 0; i < creative.Scenes.Length; i++)
            {
                if (creative.Scenes[i].Level > 0) continue;
                LevelPlan plan = LevelPlan.Parse(creative.Scenes[i].Plan);
                var data = ScriptableObject.CreateInstance<LevelData>();
                data.LevelConnectDatas = new List<LevelConnectData> { new(new List<CellData>()) };
                data.X = plan.X;
                data.Y = plan.Y;
                data.Pieces = AssetDatabase.LoadAssetAtPath<PiecesPreset>("Assets/LevelPiecePresets/HardPieces.asset");
                data.PieceScale = 0.4f;
                data.PieceCount = 3;
                data.MoveCount = plan.Moves;
                data.ChargeMode = true;
                data.Links = plan.Links;
                data.Cells = plan.Cells;
                AssetDatabase.CreateAsset(data, CreativeDirector.PlanPath(creative.Name, i));
            }
        }
        AssetDatabase.SaveAssets();
    }

    // Winning a level in a video must not count: remember what a win changes.
    static IEnumerable<string> PrefNames =>
        Creative.All.SelectMany(c => c.Scenes).Select(s => $"stars_{Mathf.Max(1, s.Level)}").Distinct().Prepend("coin").Prepend("level");

    static void SavePrefs() =>
        SessionState.SetString(PrefsKey, string.Join(",", PrefNames.Where(PlayerPrefs.HasKey).Select(n => $"{n}={PlayerPrefs.GetInt(n)}")));

    static void LoadPrefs()
    {
        foreach (string name in PrefNames) PlayerPrefs.DeleteKey(name);
        foreach (string pair in SessionState.GetString(PrefsKey, "").Split(',').Where(p => p != ""))
            PlayerPrefs.SetInt(pair.Split('=')[0], int.Parse(pair.Split('=')[1]));
        PlayerPrefs.Save();
    }

    #endregion

    #region Recording

    static string TempFile => $"{Folder}/{CreativeDirector.Requested}_recording";

    static void StartRecording()
    {
        Directory.CreateDirectory(Folder);
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Creative";
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
        };
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1080, OutputHeight = 1920 };
        movie.CaptureAudio = true;
        movie.OutputFile = Path.GetFullPath(TempFile);

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRate = 60;
        settings.CapFrameRate = false;
        controller = new RecorderController(settings);
        controller.PrepareRecording();
        if (!controller.StartRecording()) Debug.LogError("The recording did not start");
    }

    // The game has music and sounds, so the name ends in MIX.
    static void StopRecording(int seconds)
    {
        controller.StopRecording();
        string file = $"{Folder}/{App}_{Batch}_{CreativeDirector.Requested}_1080x1920_{seconds}s_MIX.mp4";
        File.Delete(file);
        File.Move(TempFile + ".mp4", file);
        Debug.Log("Creative saved: " + file);
        EditorApplication.ExitPlaymode();
    }

    #endregion
}
