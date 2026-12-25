using System.Collections.Generic;
using UnityEngine;

/// <summary>Sound effects and music from Resources/Sfx, with the player's on/off switches.</summary>
public static class Sfx
{
    static readonly Dictionary<string, AudioClip> clips = new();
    static AudioSource[] voices;
    static AudioSource music;
    static int next;

    public static bool SoundOn
    {
        get => PlayerPrefs.GetInt("sound", 1) == 1;
        set => PlayerPrefs.SetInt("sound", value ? 1 : 0);
    }

    public static bool MusicOn
    {
        get => PlayerPrefs.GetInt("music", 1) == 1;
        set
        {
            PlayerPrefs.SetInt("music", value ? 1 : 0);
            PlayMusic();
        }
    }

    static void Prepare()
    {
        if (music != null) return;
        var host = new GameObject("Sfx");
        Object.DontDestroyOnLoad(host);
        voices = new AudioSource[16];
        for (int i = 0; i < voices.Length; i++) voices[i] = Source(host);
        music = Source(host);
        music.loop = true;
        music.volume = 0.35f;
        music.clip = Clip("music");
    }

    static AudioSource Source(GameObject host)
    {
        var source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        return source;
    }

    static AudioClip Clip(string name)
    {
        if (clips.TryGetValue(name, out AudioClip clip) && clip != null) return clip;
        clip = Resources.Load<AudioClip>("Sfx/" + name);
        if (clip == null) Debug.LogError($"Missing sound Resources/Sfx/{name}");
        return clips[name] = clip;
    }

    public static void Play(string name, float volume = 1, float pitch = 1)
    {
        if (!SoundOn) return;
        Prepare();
        AudioSource voice = voices[next++ % voices.Length];
        voice.clip = Clip(name);
        voice.volume = volume;
        voice.pitch = pitch;
        voice.Play();
    }

    public static void PlayMusic()
    {
        Prepare();
        if (!MusicOn) music.Stop();
        else if (!music.isPlaying) music.Play();
    }
}

/// <summary>Short vibrations. Android only: iOS has no short vibration without a plugin.</summary>
public static class Haptics
{
    public static bool On
    {
        get => PlayerPrefs.GetInt("haptics", 1) == 1;
        set => PlayerPrefs.SetInt("haptics", value ? 1 : 0);
    }

    /// <summary>The held piece snaps to another spot.</summary>
    public static void Tick() => Play(6);
    public static void Light() => Play(12);
    public static void Medium() => Play(30);
    public static void Heavy() => Play(60);

    static void Play(long milliseconds)
    {
        if (!On) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        Vibration.Vibrate(milliseconds);
#elif UNITY_IOS && !UNITY_EDITOR
        if (milliseconds >= 60) Handheld.Vibrate(); // iPhones only offer one strength here
#endif
    }
}
