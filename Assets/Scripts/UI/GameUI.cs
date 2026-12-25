using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZKitSDK;
using ZPackage;
using Random = UnityEngine.Random;

/// <summary>Every screen of the game: menu, level map, top bar, boosters, shop and popups. Lives in GameUI.prefab.</summary>
public class GameUI : GenericSingleton<GameUI>
{
    const int RevivePrice = 100, RefillPrice = 150, FreeCoins = 50, DailyCoins = 50;
    const float IntroTime = 0.8f; // cards wait until the level has built itself up
    const string DailyKey = "daily_gift";

    [Header("Screens")]
    public GameObject menu;
    public GameObject hud;
    public GameObject loading;
    public GameObject[] popups;

    [Header("Shared")]
    public TMP_Text[] coinTexts;
    public TMP_Text[] lifeCounts;
    public TMP_Text[] lifeTimers;
    public GameObject[] endlessIcons;
    public CanvasGroup toast;
    public TMP_Text toastText;

    [Header("Menu")]
    public Button playButton;
    public TMP_Text playText;
    public Button menuShopButton, menuLevelsButton, menuSettingsButton, menuNoAdsButton, dailyButton, menuLivesButton, menuCoinsButton;
    public GameObject dailyDot;
    public RectTransform[] pathNodes;
    public Image[] heroDevices;

    [Header("Top bar")]
    public Button pauseButton;
    public Button hudCoinsButton;
    public TMP_Text levelText;
    public TMP_Text movesText;
    public RectTransform movesBox;
    public Transform goals;
    public Image goalTemplate;

    [Header("Boosters")]
    public Button[] boosterButtons;
    public TMP_Text[] boosterCounts;
    public GameObject[] boosterLocks;
    public TMP_Text[] boosterLockTexts;
    public GameObject bombHint;

    [Header("Level map")]
    public GameObject levelsPopup;
    public Button levelTemplate;
    public ScrollRect levelsScroll;

    [Header("Win")]
    public GameObject winPopup;
    public TMP_Text winLevelText, winCoinsText;
    public Image[] winStars;
    public Button nextButton, doubleButton, winHomeButton;

    [Header("Lose")]
    public GameObject losePopup;
    public TMP_Text loseTitle, loseDetails;
    public Button reviveCoinsButton, reviveAdButton, tryAgainButton;

    [Header("No lives")]
    public GameObject livesPopup;
    public Button refillButton, lifeAdButton;

    [Header("Shop")]
    public GameObject shopPopup;
    public Button freeCoinsButton;
    public ShopCard wideCard, smallCard;
    public Transform wideCards, smallCards;

    [Header("Settings")]
    public GameObject settingsPopup;
    public Button soundButton, musicButton, vibrationButton, restoreButton, homeButton, restartButton;
    public GameObject inGameButtons;
    public TMP_Text versionText;

    [Header("Buy a booster")]
    public GameObject boosterPopup;
    public Image boosterIcon;
    public TMP_Text boosterTitle, boosterDetails;
    public Button boosterCoinsButton, boosterAdButton;

    [Header("Cards")]
    public GameObject tipPopup;
    public TMP_Text tipTitle, tipDetails;
    public Transform tipIcons;
    public Image tipIconTemplate;
    public GameObject rewardPopup;
    public Image rewardIcon;
    public TMP_Text rewardTitle, rewardDetails;

    static bool startAtOnce; // skip the menu after the scene reloads

    readonly List<Image> goalIcons = new();
    string[] goalSprites = Array.Empty<string>();
    Booster shownBooster;
    int playedLevel, winCoins, movesAtStart;
    int shownCoins = -1;
    Tween coinCount, winCount;
    bool revivedWithAd;

    /// <summary>True while something covers the board.</summary>
    public static bool PopupOpen =>
        Instance != null && (Instance.loading.activeSelf || Instance.popups.Any(p => p.activeSelf));

    #region Start

    void OnEnable()
    {
        GameManager.Instance.GameStart += OnLevelReady;
        GameManager.Instance.StateChanged += OnStateChanged;
        Shop.Granted += OnGranted;
    }

    void OnDisable()
    {
        Shop.Granted -= OnGranted;
        if (GameManager.Instance == null) return;
        GameManager.Instance.GameStart -= OnLevelReady;
        GameManager.Instance.StateChanged -= OnStateChanged;
    }

    void Awake()
    {
        // Normally set in the Preload scene; this covers playing Main directly in the Editor.
        if (ZKit.PurchaseHandler == null) ZKit.SetPurchaseHandler(Shop.Grant);

        On(playButton, Play);
        On(menuShopButton, OpenShop);
        On(menuCoinsButton, OpenShop);
        On(hudCoinsButton, OpenShop);
        On(menuNoAdsButton, () => Buy(Shop.Products.First(p => p.isRemoveADS)));
        On(menuLevelsButton, OpenLevels);
        On(menuSettingsButton, OpenSettings);
        On(pauseButton, OpenSettings);
        On(menuLivesButton, () => { if (Lives.Endless || Lives.Count == Lives.Max) Toast("You have all your lives!"); else Open(livesPopup); });
        On(dailyButton, ClaimDaily);

        On(nextButton, Next);
        On(winHomeButton, () => Leave("level_complete", false, 0));
        On(doubleButton, () => Ads.Reward("double_coins", DoubleCoins));
        On(reviveCoinsButton, () => { if (Spend(RevivePrice)) Revive(); });
        On(reviveAdButton, () => Ads.Reward("revive", () => { revivedWithAd = true; Revive(); }));
        On(tryAgainButton, () => { Lives.Lose(); Leave("level_failed", Lives.CanPlay, GameManager.ReplayLevel); });
        On(refillButton, () => { if (Spend(RefillPrice)) GiveLives(Lives.Max); });
        On(lifeAdButton, () => Ads.Reward("free_life", () => GiveLives(1)));
        On(freeCoinsButton, () => Ads.Reward("free_coins", () => GiveCoins(FreeCoins)));

        On(soundButton, () => { Sfx.SoundOn = !Sfx.SoundOn; RefreshSettings(); });
        On(musicButton, () => { Sfx.MusicOn = !Sfx.MusicOn; RefreshSettings(); });
        On(vibrationButton, () => { Haptics.On = !Haptics.On; RefreshSettings(); Haptics.Medium(); });
        On(restoreButton, () => { ZKit.RestorePurchase(); Toast("Checking your purchases..."); });
        On(homeButton, () => Quit(false));
        On(restartButton, () => Quit(true));

        for (int i = 0; i < boosterButtons.Length; i++)
        {
            var booster = (Booster)i;
            On(boosterButtons[i], () => UseBooster(booster));
        }
        On(boosterCoinsButton, () => { if (Spend(Boosters.Price)) GiveBooster(); });
        On(boosterAdButton, () => Ads.Reward("free_booster", GiveBooster));

        foreach (GameObject popup in popups)
        {
            popup.SetActive(false);
            foreach (Button close in popup.GetComponentsInChildren<Button>(true).Where(b => b.name == "Close")) On(close, () => Close(popup));
        }
        menu.SetActive(true);
        hud.SetActive(false);
        loading.SetActive(false);
        toast.alpha = 0;
        goalTemplate.gameObject.SetActive(false);
        levelTemplate.gameObject.SetActive(false);
        tipIconTemplate.gameObject.SetActive(false);
        wideCard.gameObject.SetActive(false);
        smallCard.gameObject.SetActive(false);
        bombHint.SetActive(false);
    }

    void Start()
    {
        Sfx.PlayMusic();
        versionText.text = "v" + Application.version;
        InvokeRepeating(nameof(RefreshLives), 0, 0.5f);
        for (int i = 0; i < heroDevices.Length; i++)
        {
            heroDevices[i].rectTransform.DOLocalRotate(new Vector3(0, 0, i == 0 ? 6 : -6), 0.9f).SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine).SetLink(heroDevices[i].gameObject);
        }
        PressFeel.On(playButton).StartBreathing();
        PressFeel.On(nextButton).StartBreathing();
    }

    static void On(Button button, Action action)
    {
        PressFeel.On(button);
        button.onClick.AddListener(() =>
        {
            Sfx.Play("button");
            action();
        });
    }

    void OnLevelReady(object sender, EventArgs e)
    {
        playedLevel = Z.GM.Current;
        levelText.text = "LEVEL " + playedLevel;
        playText.text = "LEVEL " + Z.GM.Level;
        ShowDifficulty();
        if (Z.CurrentLevel.Charge != null) CreateGoals(Z.CurrentLevel.Charge.TargetSprites.ToArray());
        SetMoves(Z.CurrentLevel.MoveCount);
        RefreshCoins();
        RefreshBoosters();
        RefreshPath();
        RefreshNoAds();
        dailyDot.SetActive(DailyReady);
        dailyButton.interactable = DailyReady;
        Ads.Banner(false, 0);
        if (!startAtOnce) return;
        startAtOnce = false;
        Play();
    }

    #region Difficulty

    static Difficulty LevelDifficulty => Z.CurrentLevel.Data.Difficulty;
    static bool IsHard => LevelDifficulty >= Difficulty.Hard;
    static string HardName => LevelDifficulty == Difficulty.VeryHard ? "VERY HARD" : "HARD";
    static string HardButton => LevelDifficulty == Difficulty.VeryHard ? "btn_red" : "btn_orange";

    // Hard levels get a badge under the level number and on the play button. Easy ones show nothing.
    void ShowDifficulty()
    {
        if (LevelDifficulty == Difficulty.Normal) levelText.text += "\n<color=#7DF0FF>NORMAL</color>";
        if (!IsHard) return;
        CreateBadge(levelText.transform, new Vector2(0, -66), new Vector2(250, 58), HardName);
        if (playedLevel != Z.GM.Level) return; // the play button starts the newest level
        playButton.image.sprite = Art.Get(HardButton);
        CreateBadge(playButton.transform, new Vector2(0, 124), new Vector2(400, 78), HardName + " LEVEL");
    }

    void CreateBadge(Transform parent, Vector2 position, Vector2 size, string label)
    {
        Image badge = CreateImage(parent, HardButton, position, size);
        badge.type = Image.Type.Sliced;
        badge.pixelsPerUnitMultiplier = 72 / size.y;
        CreateImage(badge.transform, "skull", new Vector2(size.y * 0.45f - size.x * 0.5f, 0), Vector2.one * (size.y * 1.15f));
        CreateLabel(badge.transform, label, new Vector2(size.y * 0.32f, size.y * 0.04f), new Vector2(size.x - size.y * 1.35f, size.y * 0.72f), size.y * 0.6f);
    }

    // Slides in when a hard level starts, waits a moment and slides out.
    void ShowHardBanner()
    {
        Image banner = CreateImage(transform, null, Vector2.zero, new Vector2(0, 260));
        banner.name = "HardBanner";
        banner.rectTransform.anchorMin = new Vector2(0, 0.5f);
        banner.rectTransform.anchorMax = new Vector2(1, 0.5f);
        banner.color = LevelDifficulty == Difficulty.VeryHard ? new Color(0.75f, 0.1f, 0.27f, 0.96f) : new Color(0.88f, 0.45f, 0.05f, 0.96f);
        Image skull = CreateImage(banner.transform, "skull", new Vector2(-355, 0), Vector2.one * 230);
        CreateLabel(banner.transform, HardName + " LEVEL", new Vector2(110, 0), new Vector2(680, 200), 120);
        float width = ((RectTransform)transform).rect.width;
        RectTransform rect = banner.rectTransform;
        rect.anchoredPosition = new Vector2(-width, 0);
        DOTween.Sequence().SetLink(banner.gameObject)
            .Append(rect.DOAnchorPosX(0, 0.35f).SetEase(Ease.OutBack, 0.6f))
            .Append(skull.transform.DOPunchRotation(new Vector3(0, 0, 18), 0.7f, 6))
            .AppendInterval(0.25f)
            .Append(rect.DOAnchorPosX(width, 0.3f).SetEase(Ease.InCubic))
            .OnComplete(() => Destroy(banner.gameObject));
        Sfx.Play("bomb", 0.6f);
        Haptics.Medium();
    }

    // Neither pictures nor labels made here catch touches.
    static Image CreateImage(Transform parent, string sprite, Vector2 position, Vector2 size)
    {
        var image = new GameObject(sprite ?? "Image", typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        if (sprite != null) image.sprite = Art.Get(sprite);
        image.raycastTarget = false;
        image.rectTransform.anchoredPosition = position;
        image.rectTransform.sizeDelta = size;
        return image;
    }

    void CreateLabel(Transform parent, string message, Vector2 position, Vector2 size, float fontSize)
    {
        TMP_Text label = Instantiate(playText, parent);
        foreach (Transform child in label.transform) Destroy(child.gameObject);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = Vector2.one * 0.5f;
        label.rectTransform.anchoredPosition = position;
        label.rectTransform.sizeDelta = size;
        label.fontSizeMax = fontSize;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = message;
    }

    #endregion

    void OnStateChanged(object sender, GameState state)
    {
        if (state == GameState.LevelCompleted) ShowWin();
        else if (state == GameState.GameOver) ShowLose();
    }

    #endregion

    #region Popups

    // With a delay the popup already blocks touches, but shows up later.
    void Open(GameObject popup, float delay = 0)
    {
        popup.SetActive(true);
        CanvasGroup group = Group(popup);
        group.DOKill();
        group.alpha = 0;
        group.interactable = delay <= 0;
        group.DOFade(1, 0.15f).SetDelay(delay).OnStart(() => group.interactable = true).SetLink(popup);
        popup.transform.SetAsLastSibling();
        loading.transform.SetAsLastSibling();
        toast.transform.SetAsLastSibling();
        Transform frame = popup.transform.Find("Frame");
        if (frame == null) return;
        frame.DOKill();
        frame.localScale = Vector3.one * 0.7f;
        frame.DOScale(1, 0.3f).SetDelay(delay).SetEase(Ease.OutBack).SetLink(frame.gameObject);
    }

    static void Close(GameObject popup)
    {
        CanvasGroup group = Group(popup);
        if (!popup.activeSelf || !group.interactable) return; // already closing
        group.interactable = false; // no second tap on the way out
        group.DOKill();
        group.DOFade(0, 0.12f).SetLink(popup).OnComplete(() => popup.SetActive(false));
        Transform frame = popup.transform.Find("Frame");
        if (frame == null) return;
        frame.DOKill();
        frame.DOScale(0.85f, 0.12f).SetEase(Ease.InQuad).SetLink(frame.gameObject);
    }

    static CanvasGroup Group(GameObject popup) =>
        popup.TryGetComponent(out CanvasGroup group) ? group : popup.AddComponent<CanvasGroup>();

    public void Toast(string message)
    {
        toastText.text = message;
        toast.DOKill();
        toast.alpha = 1;
        toast.transform.DOKill(true);
        toast.transform.DOPunchScale(Vector3.one * 0.1f, 0.25f).SetLink(toast.gameObject);
        toast.DOFade(0, 0.4f).SetDelay(1.8f).SetLink(toast.gameObject);
    }

    void ShowReward(string icon, string title, string details, float delay = 0)
    {
        rewardIcon.sprite = Art.Get(icon);
        rewardTitle.text = title;
        rewardDetails.text = details;
        Open(rewardPopup, delay);
        DOVirtual.DelayedCall(delay, () =>
        {
            Sfx.Play("win", 0.7f);
            Confetti(rewardPopup.transform, 24);
        }).SetLink(gameObject);
    }

    void Confetti(Transform parent, int count)
    {
        Color[] colors = { new(1, 0.36f, 0.45f), new(1, 0.82f, 0.25f), new(0.3f, 0.85f, 0.55f), new(0.35f, 0.7f, 1), new(1, 0.5f, 0.8f) };
        Rect area = ((RectTransform)transform).rect;
        for (int i = 0; i < count; i++)
        {
            var piece = new GameObject("Confetti", typeof(Image)).GetComponent<Image>();
            piece.transform.SetParent(parent, false);
            piece.sprite = Art.Get("confetti");
            piece.color = colors[Random.Range(0, colors.Length)];
            piece.raycastTarget = false;
            RectTransform rect = piece.rectTransform;
            rect.sizeDelta = new Vector2(38, 38) * Random.Range(0.6f, 1.2f);
            rect.anchoredPosition = new Vector2(Random.Range(-0.5f, 0.5f) * area.width, area.height * 0.5f + Random.Range(40, 500));
            float time = Random.Range(1.6f, 2.8f);
            rect.DOAnchorPosY(-area.height * 0.5f - 60, time).SetEase(Ease.InSine).SetLink(piece.gameObject).OnComplete(() => Destroy(piece.gameObject));
            rect.DOLocalRotate(new Vector3(0, 0, Random.Range(-900, 900)), time, RotateMode.FastBeyond360).SetLink(piece.gameObject);
        }
    }

    #endregion

    #region Menu and level map

    void Play()
    {
        if (!Lives.CanPlay)
        {
            menu.SetActive(true);
            Open(livesPopup);
            return;
        }
        menu.SetActive(false);
        hud.SetActive(true);
        movesAtStart = Z.CurrentLevel.MoveCount;
        Z.GM.PlayGame();
        if (Z.CurrentLevel.Charge != null) Z.CurrentLevel.Charge.Intro();
        Ads.Banner(true, playedLevel);
        ShowTips();
        if (IsHard && !PopupOpen) DOVirtual.DelayedCall(IntroTime, ShowHardBanner).SetLink(gameObject);
    }

    // First what is new on the board, then boosters that just unlocked.
    void ShowTips()
    {
        LevelData data = Z.CurrentLevel.Data;
        string key = "tip_" + data.name;
        if (!string.IsNullOrEmpty(data.TipTitle) && PlayerPrefs.GetInt(key, 0) == 0)
        {
            PlayerPrefs.SetInt(key, 1);
            foreach (Transform old in tipIcons) if (old != tipIconTemplate.transform) Destroy(old.gameObject);
            foreach (string icon in data.TipIcons)
            {
                Image image = Instantiate(tipIconTemplate, tipIcons);
                image.sprite = Art.Get(icon);
                image.gameObject.SetActive(true);
            }
            tipTitle.text = data.TipTitle;
            tipDetails.text = data.Tip;
            Open(tipPopup, IntroTime);
            return;
        }
        foreach (Booster booster in Enum.GetValues(typeof(Booster)))
        {
            if (!Boosters.ClaimGift(booster)) continue;
            ShowReward(Boosters.Icons[(int)booster], "NEW BOOSTER!", $"{Boosters.Titles[(int)booster]} x2\n{Boosters.Details[(int)booster]}", IntroTime);
            return;
        }
    }

    void RefreshPath()
    {
        int first = Mathf.Max(1, Z.GM.Level - 2);
        for (int i = 0; i < pathNodes.Length; i++)
        {
            int level = first + i;
            bool current = level == Z.GM.Level;
            pathNodes[i].GetComponent<Image>().sprite = Art.Get(current ? "btn_orange" : level < Z.GM.Level ? "btn_green" : "btn_purple");
            pathNodes[i].localScale = Vector3.one * (current ? 1.25f : 0.9f);
            pathNodes[i].GetComponentInChildren<TMP_Text>().text = level.ToString();
        }
    }

    static bool DailyReady => PlayerPrefs.GetString(DailyKey, "") != DateTime.Now.ToString("yyyyMMdd");

    void ClaimDaily()
    {
        if (!DailyReady) return;
        PlayerPrefs.SetString(DailyKey, DateTime.Now.ToString("yyyyMMdd"));
        dailyDot.SetActive(false);
        dailyButton.interactable = false;
        Z.GM.Coin += DailyCoins;
        ShowReward("gift", "DAILY GIFT", $"+{DailyCoins} coins\nCome back tomorrow for more!");
    }

    void OpenLevels()
    {
        Transform list = levelTemplate.transform.parent;
        if (list.childCount == 1)
        {
            for (int i = 1; i <= Z.LS.LevelCount; i++)
            {
                int level = i;
                bool open = level <= Z.GM.Level;
                Button button = Instantiate(levelTemplate, list);
                button.gameObject.SetActive(true);
                button.interactable = open;
                button.image.sprite = Art.Get(level == Z.GM.Level ? "btn_orange" : open ? "btn_green" : "btn_gray");
                button.transform.Find("Number").GetComponent<TMP_Text>().text = open ? level.ToString() : "";
                button.transform.Find("Lock").gameObject.SetActive(!open);
                Transform stars = button.transform.Find("Stars");
                stars.gameObject.SetActive(level < Z.GM.Level);
                for (int s = 0; s < 3; s++) stars.GetChild(s).GetComponent<Image>().sprite = Art.Get(s < Progress.Stars(level) ? "star" : "star0");
                On(button, () => GoToLevel(level));
            }
        }
        Open(levelsPopup);
        Canvas.ForceUpdateCanvases();
        levelsScroll.verticalNormalizedPosition = 1 - Mathf.Clamp01((Z.GM.Level - 8f) / Mathf.Max(1, Z.LS.LevelCount - 16));
    }

    /// <summary>Starts a level the player has already reached.</summary>
    public void GoToLevel(int level) => Leave(null, true, level == Z.GM.Level ? 0 : level);

    /// <summary>Reloads the scene, with an ad on the way if one is due.</summary>
    void Leave(string placement, bool play, int replay)
    {
        startAtOnce = play;
        GameManager.ReplayLevel = replay;
        void Load() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        if (placement == null) Load();
        else Ads.Between(placement, playedLevel, Load);
    }

    #endregion

    #region Top bar

    void CreateGoals(string[] sprites)
    {
        goalSprites = sprites;
        foreach (Image old in goalIcons) Destroy(old.gameObject);
        goalIcons.Clear();
        foreach (string sprite in sprites)
        {
            Image icon = Instantiate(goalTemplate, goals);
            icon.sprite = Art.Get(sprite + "_off");
            icon.gameObject.SetActive(true);
            goalIcons.Add(icon);
        }
    }

    public Vector2 GoalScreenPosition(int index) => ScreenPosition(goalIcons[index].transform);

    public Vector2 MovesScreenPosition => ScreenPosition(movesText.transform);

    Vector2 ScreenPosition(Transform item)
    {
        Canvas canvas = GetComponent<Canvas>().rootCanvas;
        return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
            item.position);
    }

    public void GoalReached(int index)
    {
        Image icon = goalIcons[index];
        icon.sprite = Art.Get(goalSprites[index] + "_on");
        icon.transform.GetChild(0).gameObject.SetActive(true); // check mark
        icon.transform.DOPunchScale(Vector3.one * 0.5f, 0.3f, 4).SetLink(icon.gameObject);
    }

    public void SetMoves(int moves, bool celebrate = false)
    {
        movesText.text = Mathf.Max(0, moves).ToString();
        movesText.color = moves <= 3 ? new Color(1, 0.45f, 0.5f) : Color.white;
        movesBox.DOKill();
        movesBox.localScale = Vector3.one;
        movesBox.DOPunchScale(Vector3.one * (celebrate ? 0.3f : 0.08f), 0.3f, 4).SetLink(movesBox.gameObject);
        // The last moves beat like a heart, faster and faster.
        if (moves is > 0 and <= 3)
            movesBox.DOScale(1.12f, 0.14f + 0.09f * moves).SetDelay(0.32f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(movesBox.gameObject);
    }

    public void RefreshCoins()
    {
        int coins = Z.GM.Coin;
        coinCount?.Kill();
        if (shownCoins < 0 || shownCoins == coins)
        {
            Show(coins);
            return;
        }
        if (coins > shownCoins)
        {
            foreach (TMP_Text text in coinTexts)
            {
                text.transform.DOKill(true);
                text.transform.DOPunchScale(Vector3.one * 0.25f, 0.4f, 4).SetLink(text.gameObject);
            }
        }
        coinCount = DOVirtual.Int(shownCoins, coins, 0.5f, Show).SetEase(Ease.OutCubic).SetLink(gameObject);

        void Show(int value)
        {
            shownCoins = value;
            foreach (TMP_Text text in coinTexts) text.text = value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    void RefreshLives()
    {
        bool endless = Lives.Endless;
        string count = Lives.Count.ToString(), status = Lives.Status();
        foreach (TMP_Text text in lifeCounts) text.text = endless ? "" : count;
        foreach (TMP_Text text in lifeTimers) text.text = status;
        foreach (GameObject icon in endlessIcons) icon.SetActive(endless);
        if (livesPopup.activeSelf && (endless || Lives.Count == Lives.Max)) Close(livesPopup);
    }

    bool Spend(int coins)
    {
        if (Z.GM.Coin >= coins)
        {
            Z.GM.Coin -= coins;
            Sfx.Play("coin");
            return true;
        }
        Toast("Not enough coins");
        OpenShop();
        return false;
    }

    void GiveCoins(int coins)
    {
        Z.GM.Coin += coins;
        Sfx.Play("coin");
        ShowReward("pile2", "FREE COINS", $"+{coins} coins");
    }

    void GiveLives(int lives)
    {
        Lives.Add(lives);
        Sfx.Play("coin");
        RefreshLives();
        Close(livesPopup);
        Toast(lives == 1 ? "+1 life" : "Lives refilled!");
    }

    #endregion

    #region Boosters

    public void RefreshBoosters()
    {
        for (int i = 0; i < boosterButtons.Length; i++)
        {
            bool open = Boosters.Unlocked((Booster)i);
            int count = Boosters.Count((Booster)i);
            boosterLocks[i].SetActive(!open);
            boosterLockTexts[i].text = "LEVEL " + Boosters.UnlockLevels[i];
            boosterButtons[i].transform.Find("Icon").gameObject.SetActive(open);
            boosterButtons[i].transform.Find("Badge").gameObject.SetActive(open);
            boosterCounts[i].text = count > 0 ? count.ToString() : "+";
        }
    }

    void UseBooster(Booster booster)
    {
        if (!Z.IsPlaying || PopupOpen || Z.CurrentLevel.Charge.Locked) return;
        var input = Z.CurrentLevel.GetComponent<ChargeInput>();
        if (!Boosters.Unlocked(booster))
        {
            Toast("Unlocks at level " + Boosters.UnlockLevels[(int)booster]);
            return;
        }
        if (input.ChoosingCell)
        {
            input.ChoosingCell = false; // a second tap puts the bomb back
            return;
        }
        if (Boosters.Count(booster) <= 0)
        {
            shownBooster = booster;
            boosterIcon.sprite = Art.Get(Boosters.Icons[(int)booster]);
            boosterTitle.text = Boosters.Titles[(int)booster];
            boosterDetails.text = Boosters.Details[(int)booster];
            Open(boosterPopup);
            return;
        }
        switch (booster)
        {
            case Booster.Bomb:
                input.ChoosingCell = true; // spent once a cell is picked
                break;
            case Booster.Shuffle:
                Boosters.Spend(booster);
                Sfx.Play("shuffle");
                Z.PieceController.Reroll();
                break;
            case Booster.Moves:
                Boosters.Spend(booster);
                Sfx.Play("coin");
                Z.CurrentLevel.MoveCount += Boosters.ExtraMoves;
                SetMoves(Z.CurrentLevel.MoveCount, true);
                break;
        }
    }

    void GiveBooster()
    {
        Boosters.Add(shownBooster, 1);
        Close(boosterPopup);
        Toast($"+1 {Boosters.Titles[(int)shownBooster]}");
    }

    public void ShowBombHint(bool show) => bombHint.SetActive(show);

    #endregion

    #region Win and lose

    void ShowWin()
    {
        int left = Z.CurrentLevel.MoveCount;
        int stars = Progress.Rate(left, Z.CurrentLevel.Data.MoveCount);
        bool first = playedLevel == Z.GM.Level;
        winCoins = first ? 20 + 2 * Mathf.Min(left, 15) : 5;
        Progress.SaveStars(playedLevel, stars);
        Z.GM.Coin += winCoins; // saved at once, so closing the game here loses nothing
        winLevelText.text = "LEVEL " + playedLevel;
        winCoinsText.text = "+0";
        CountWinCoins(0, winCoins, 0.45f + stars * 0.35f);
        doubleButton.gameObject.SetActive(true);
        Ads.Banner(false, 0);
        Open(winPopup);
        Sfx.Play("win");
        Haptics.Heavy();
        Confetti(winPopup.transform, 45);
        for (int i = 0; i < winStars.Length; i++)
        {
            Image star = winStars[i];
            star.sprite = Art.Get("star0");
            if (i >= stars) continue;
            Vector3 size = star.transform.localScale;
            int step = i;
            DOVirtual.DelayedCall(0.45f + i * 0.35f, () =>
            {
                star.sprite = Art.Get("star");
                // Slams down from above, and the whole card feels it.
                star.transform.localScale = size * 2.4f;
                DOTween.Sequence().SetLink(star.gameObject)
                    .Append(star.transform.DOScale(size, 0.16f).SetEase(Ease.InQuad))
                    .AppendCallback(() => StarBurst(star.transform))
                    .Append(star.transform.DOPunchScale(size * 0.3f, 0.35f, 4));
                Sfx.Play("star", 1, 1 + step * 0.18f);
                Haptics.Light();
            }).SetLink(star.gameObject);
        }
    }

    void DoubleCoins()
    {
        doubleButton.gameObject.SetActive(false);
        Z.GM.Coin += winCoins;
        CountWinCoins(winCoins, winCoins * 2, 0);
        winCoinsText.transform.DOPunchScale(Vector3.one * 0.4f, 0.4f, 4).SetLink(winCoinsText.gameObject);
        Sfx.Play("coin");
    }

    void CountWinCoins(int from, int to, float delay)
    {
        int shown = from;
        winCount?.Kill();
        winCount = DOVirtual.Int(from, to, 0.6f, value =>
        {
            winCoinsText.text = "+" + value;
            if (value == shown) return;
            shown = value;
            if (value % 3 == 0) Sfx.Play("coin", 0.25f, 1 + 0.4f * Mathf.InverseLerp(from, to, value));
        }).SetDelay(delay).SetEase(Ease.OutQuad).SetLink(gameObject);
    }

    // A flash and small stars flying out of a star that just landed.
    void StarBurst(Transform star)
    {
        Transform frame = winPopup.transform.Find("Frame");
        if (frame != null)
        {
            DOTween.Kill("win_bump", true);
            ((RectTransform)frame).DOPunchAnchorPos(Vector2.down * 14, 0.2f, 6).SetId("win_bump").SetLink(frame.gameObject);
        }
        for (int i = 0; i < 9; i++)
        {
            bool flash = i == 0;
            Image piece = CreateImage(winPopup.transform, flash ? "glow" : "star", Vector2.zero, Vector2.one * (flash ? 420 : Random.Range(30, 54)));
            piece.transform.position = star.position;
            piece.color = new Color(1, 0.9f, 0.45f);
            float time = flash ? 0.35f : Random.Range(0.4f, 0.65f);
            piece.DOFade(0, time).SetEase(Ease.InQuad).SetLink(piece.gameObject).OnComplete(() => Destroy(piece.gameObject));
            if (flash) continue;
            Vector2 way = Quaternion.Euler(0, 0, i * 45 + Random.Range(-15, 15)) * Vector2.up * Random.Range(130, 230);
            piece.rectTransform.DOAnchorPos(piece.rectTransform.anchoredPosition + way, time).SetEase(Ease.OutCubic).SetLink(piece.gameObject);
            piece.rectTransform.DOLocalRotate(new Vector3(0, 0, Random.Range(-200, 200)), time, RotateMode.FastBeyond360).SetLink(piece.gameObject);
        }
    }

    // After an old level comes the one behind it, up to the newest.
    void Next()
    {
        int next = GameManager.ReplayLevel > 0 && GameManager.ReplayLevel + 1 < Z.GM.Level ? GameManager.ReplayLevel + 1 : 0;
        Leave("level_complete", true, next);
    }

    void ShowLose()
    {
        ChargeBlast charge = Z.CurrentLevel.Charge;
        int left = charge.TargetCount - charge.Collected;
        loseTitle.text = Z.CurrentLevel.MoveCount <= 0 ? "OUT OF MOVES" : "NO SPACE LEFT";
        loseDetails.text = left == 1 ? "Just 1 more to connect!" : $"{left} more to connect";
        reviveAdButton.gameObject.SetActive(!revivedWithAd);
        charge.GoDark(); // first the board, then the bad news
        Open(losePopup, 0.75f);
        Sfx.Play("lose");
    }

    void Revive()
    {
        Close(losePopup);
        Z.CurrentLevel.ResetMoveCount();
        Z.GM.Revive();
    }

    // Leaving a level that was started costs a life.
    void Quit(bool restart)
    {
        if (Z.IsPlaying && Z.CurrentLevel.MoveCount != movesAtStart) Lives.Lose();
        Leave(null, restart && Lives.CanPlay, restart ? GameManager.ReplayLevel : 0);
    }

    #endregion

    #region Shop and settings

    void OpenShop()
    {
        foreach (ShopCard card in shopPopup.GetComponentsInChildren<ShopCard>()) Destroy(card.gameObject);
        foreach (CkProduct product in Shop.Products.Where(Shop.Available))
        {
            bool wide = product.isRemoveADS || product.boosters > 0;
            ShopCard card = Instantiate(wide ? wideCard : smallCard, wide ? wideCards : smallCards);
            card.gameObject.SetActive(true);
            card.Show(product);
            On(card.button, () => Buy(product));
        }
        Open(shopPopup);
    }

    void Buy(CkProduct product)
    {
        loading.SetActive(true);
        loading.transform.SetAsLastSibling();
        Shop.Buy(product, success =>
        {
            if (this == null) return; // the scene changed while the store was open
            loading.SetActive(false);
            RefreshNoAds();
            if (!success)
            {
                Toast("Purchase not completed");
                return;
            }
            Close(shopPopup);
            ShowReward(product.icon, "THANK YOU!", product.title + "\n" + product.details);
        });
    }

    // Also runs for purchases delivered late, without the shop open.
    void OnGranted(CkProduct product)
    {
        RefreshNoAds();
        RefreshLives();
    }

    void RefreshNoAds()
    {
        menuNoAdsButton.gameObject.SetActive(!ZKit.IsNoAds());
    }

    void OpenSettings()
    {
        inGameButtons.SetActive(!menu.activeSelf);
        RefreshSettings();
        Open(settingsPopup);
    }

    void RefreshSettings()
    {
        Show(soundButton, Sfx.SoundOn);
        Show(musicButton, Sfx.MusicOn);
        Show(vibrationButton, Haptics.On);

        static void Show(Button button, bool on)
        {
            button.image.sprite = Art.Get(on ? "btn_green" : "btn_gray");
            button.transform.Find("State").GetComponent<TMP_Text>().text = on ? "ON" : "OFF";
        }
    }

    #endregion
}
