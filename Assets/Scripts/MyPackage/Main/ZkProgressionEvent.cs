using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ZKitSDK;
using ZPackage;
using System;

public class ZkProgressionEvent : MonoBehaviour
{
    GameManager gm;
    bool ended;   // a level is won or lost once; the scene (and this) is new for every run
    bool playing; // the run has begun (not just the menu)
    int playedLevel;

    // Awake, not Start: GameManager raises Starting in its own Start, which may run before this one's.
    void Awake()
    {
        gm = GameManager.Instance;
        gm.StateChanged += OnGameStateChange;
    }

    void OnDestroy()
    {
        if (gm != null) gm.StateChanged -= OnGameStateChange;
        // Left mid-run (Home in the pause menu reloads the scene): TinySauce wants a finish for that too.
        if (playing && !ended) TinySauce.OnGameFinished(false, gm.Score, playedLevel);
    }

    void OnApplicationQuit() => ended = true;   // closing the app is not a finished level

    void OnGameStateChange(object sender, GameState state)
    {
        int level = gm.Level;   // read now: completing a level raises it right after this
        if (state is GameState.LevelCompleted or GameState.GameOver)
        {
            if (ended) return;
            ended = true;
        }
        switch (state)
        {
            case GameState.Starting:
                // Send("start", level, () => ZKit.NotifyLevelStarted(level));   // sends level zero too, once
                TinySauce.OnGameStarted(level);
                break;
            case GameState.Playing:
                playing = true;
                playedLevel = level;
                break;
            case GameState.LevelCompleted:
                // Send("complete", level, () => ZKit.NotifyLevelCompleted(level, null));
                TinySauce.OnGameFinished(true, gm.Score, level);
                break;
            case GameState.GameOver:
                // Send("fail", level, () => ZKit.NotifyLevelFailed(level, null));
                TinySauce.OnGameFinished(false, gm.Score, level);
                break;
        }
    }
}
