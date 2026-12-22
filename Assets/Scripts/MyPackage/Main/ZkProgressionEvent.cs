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
            Debug.Log("Progression Level Starting " + GameManager.Instance.Level);
        }
        if (state == GameState.Playing)
        {
            ZKit.NotifyLevelStarted(GameManager.Instance.Level);
            Debug.Log("Progression Level Start " + GameManager.Instance.Level);
        }
        else if (state == GameState.LevelCompleted)
        {
            ZKit.NotifyLevelCompleted(GameManager.Instance.Level);
            Debug.Log("Progression Level Complete " + GameManager.Instance.Level);
        }
        else if (state == GameState.GameOver)
        {
            ZKit.NotifyLevelFailed(GameManager.Instance.Level);
            Debug.Log("Progression Game Over " + GameManager.Instance.Level);
        }
        // else if (state == GameState.Revive)
        // {
        //     ZKit.NotifyLevelFailed(GameManager.Instance.Level);
        //     Debug.Log("Progression Level Revive " + GameManager.Instance.Level);
        // }
    }


    // void OnGameStateChange(GameState state)
    // {

    // }


    void OnDestroy()
    {
        if (isInited)
        {
            GameManager.Instance.StateChanged -= OnGameStateChange;
            isInited = false;
        }
    }
}
