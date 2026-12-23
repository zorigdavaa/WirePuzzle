#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using ZPackage;

/// <summary>
/// Keys for testing: + next level, - previous level, * complete this level.
/// Only in the Editor and development builds; release builds do not contain this.
/// </summary>
public class Cheats : MonoBehaviour
{
    const float Pause = 0.4f; // so a held key does not race through the levels

    Keyboard keyboard;
    float lastTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create() => DontDestroyOnLoad(new GameObject("Cheats", typeof(Cheats)));

    void Update()
    {
        if (keyboard == Keyboard.current) return;
        Listen(Keyboard.current);
    }

    void OnDestroy() => Listen(null);

    void Listen(Keyboard next)
    {
        if (keyboard != null) keyboard.onTextInput -= OnText;
        keyboard = next;
        if (keyboard != null) keyboard.onTextInput += OnText;
    }

    // Characters instead of keys, so it works on every keyboard layout and on the number pad.
    void OnText(char typed)
    {
        if (GameUI.Instance == null || Z.GM == null || Time.unscaledTime - lastTime < Pause) return;
        switch (typed)
        {
            case '+':
            case '=': // + without shift
                Go(Z.GM.Current + 1);
                break;
            case '-':
                if (Z.GM.Current > 1) Go(Z.GM.Current - 1);
                break;
            case '*':
                if (!Z.IsPlaying) return;
                Z.GM.LevelComplete(this, 0);
                break;
            default:
                return;
        }
        lastTime = Time.unscaledTime;
    }

    // Going back replays an old level, as from the level map, so progress is never lost.
    static void Go(int level)
    {
        if (level > Z.GM.Level) Z.GM.Level = level;
        GameUI.Instance.GoToLevel(level);
    }
}
#endif
