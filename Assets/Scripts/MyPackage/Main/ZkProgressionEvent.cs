using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ZKitSDK;
using ZPackage;
using System;

public class ZkProgressionEvent : MonoBehaviour
{
    bool isInited = false;
    public void Init()
    {
        // Debug.LogError("Delete this and uncomment code");
        if (!isInited)
        {
            GameManager.Instance.StateChanged += OnGameStateChange;
            isInited = true;
        }
    }

    private void OnGameStateChange(object sender, GameState state)
    {
        if (!ZKit.IsInitialized())
        {
            Debug.Log("ZKit not ready");
            return;
        }

        if (state == GameState.Starting)
        {
            ZKit.NotifyLevelZero();
            Debug.Log("Progression Level Starting " + GameManager.Instance.Current);
        }
        if (state == GameState.Playing)
        {
            ZKit.NotifyLevelStarted(GameManager.Instance.Current);
            Debug.Log("Progression Level Start " + GameManager.Instance.Current);
        }
        else if (state == GameState.LevelCompleted)
        {
            ZKit.NotifyLevelCompleted(GameManager.Instance.Current);
            Debug.Log("Progression Level Complete " + GameManager.Instance.Current);
        }
        else if (state == GameState.GameOver)
        {
            ZKit.NotifyLevelFailed(GameManager.Instance.Current);
            Debug.Log("Progression Game Over " + GameManager.Instance.Current);
        }
        // else if (state == GameState.Revive)
        // {
        //     ZKit.NotifyLevelFailed(GameManager.Instance.Current);
        //     Debug.Log("Progression Level Revive " + GameManager.Instance.Current);
        // }
    }


    // void OnGameStateChange(GameState state)
    // {

    // }


    void OnDestroy()
    {
        if (isInited && GameManager.Instance != null)
        {
            GameManager.Instance.StateChanged -= OnGameStateChange;
            isInited = false;
        }
    }
}
