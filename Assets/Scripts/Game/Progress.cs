using System;
using System.Collections.Generic;
using UnityEngine;
using ZPackage;

/// <summary>Stars per level.</summary>
public static class Progress
{
    public static int Stars(int level) => PlayerPrefs.GetInt($"stars_{level}", 0);

    public static void SaveStars(int level, int stars)
    {
        if (stars > Stars(level)) PlayerPrefs.SetInt($"stars_{level}", stars);
    }

    /// <summary>Three stars for a third of the moves left, two for a tenth.</summary>
    public static int Rate(int movesLeft, int moves)
    {
        float left = movesLeft / (float)Mathf.Max(1, moves);
        return left >= 0.33f ? 3 : left >= 0.1f ? 2 : 1;
    }
}

/// <summary>Five lives; one comes back every half hour.</summary>
public static class Lives
{
    public const int Max = 5;
    const long RefillSeconds = 1800;
    const string CountKey = "lives", TimeKey = "livesTime", EndlessKey = "livesEndlessUntil";

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static long Load(string key) => long.TryParse(PlayerPrefs.GetString(key, "0"), out long value) ? value : 0;
    static void Save(string key, long value) => PlayerPrefs.SetString(key, value.ToString());

    public static bool Endless => Load(EndlessKey) > Now;

    /// <summary>Lives now, after adding the ones that came back since last time.</summary>
    public static int Count
    {
        get
        {
            int count = PlayerPrefs.GetInt(CountKey, Max);
            if (count >= Max) return count;
            long since = Load(TimeKey);
            if (since > Now) Save(TimeKey, since = Now); // clock was turned back
            int back = (int)Math.Min(Max - count, (Now - since) / RefillSeconds);
            if (back == 0) return count;
            Save(TimeKey, since + back * RefillSeconds);
            PlayerPrefs.SetInt(CountKey, count + back);
            return count + back;
        }
    }

    public static bool CanPlay => Endless || Count > 0;

    public static void Lose()
    {
        if (Endless) return;
        int count = Count;
        if (count == 0) return;
        if (count >= Max) Save(TimeKey, Now);
        PlayerPrefs.SetInt(CountKey, count - 1);
        PlayerPrefs.Save();
    }

    public static void Add(int lives)
    {
        PlayerPrefs.SetInt(CountKey, Mathf.Min(Max, Count + lives));
        PlayerPrefs.Save();
    }

    public static void AddEndless(int hours)
    {
        Save(EndlessKey, Math.Max(Now, Load(EndlessKey)) + hours * 3600L);
        PlayerPrefs.Save();
    }

    /// <summary>"FULL", the time to the next life, or what is left of endless lives.</summary>
    public static string Status()
    {
        if (Endless)
        {
            long left = Load(EndlessKey) - Now;
            return left >= 3600 ? $"{left / 3600}h {left % 3600 / 60:00}m" : $"{left / 60:00}:{left % 60:00}";
        }
        if (Count >= Max) return "FULL";
        long next = Load(TimeKey) + RefillSeconds - Now;
        return $"{next / 60:00}:{next % 60:00}";
    }
}

public enum Booster { Bomb, Shuffle, Moves }

/// <summary>How many of each booster the player owns, and when they unlock.</summary>
public static class Boosters
{
    public const int Price = 100;
    public const int ExtraMoves = 5;
    const int Gift = 2; // free ones when it unlocks

    public static readonly string[] Icons = { "bomb", "shuffle", "moves" };
    public static readonly string[] Titles = { "BOMB", "SHUFFLE", "EXTRA MOVES" };
    public static readonly string[] Details = { "Blasts blocks and ice in a 3x3 area", "Swaps your pieces for new ones", "Adds 5 moves" };
    public static readonly int[] UnlockLevels = { 4, 8, 12 };

    // The bomb keeps the key it always had, so nobody loses theirs.
    static string Key(Booster booster) => booster == Booster.Bomb ? "Bomb-count" : $"booster_{booster}";

    public static bool Unlocked(Booster booster) => Z.GM.Level >= UnlockLevels[(int)booster];

    public static int Count(Booster booster) => PlayerPrefs.GetInt(Key(booster), 0);

    public static void Add(Booster booster, int count)
    {
        PlayerPrefs.SetInt(Key(booster), Count(booster) + count);
        PlayerPrefs.Save();
        GameUI.Instance?.RefreshBoosters();
    }

    public static void Spend(Booster booster) => Add(booster, -1);

    /// <summary>True the first time a booster is available; its free ones are added.</summary>
    public static bool ClaimGift(Booster booster)
    {
        string key = $"booster_gift_{booster}";
        if (!Unlocked(booster) || PlayerPrefs.GetInt(key, 0) == 1) return false;
        PlayerPrefs.SetInt(key, 1);
        Add(booster, Gift);
        return true;
    }
}
