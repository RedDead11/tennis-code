using System.Collections.Generic;
using DG.Tweening;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// Main menu (UI Toolkit). Layout is in Assets/UI/Menu/Menu.uxml and the styles in Menu.uss.
/// Pages: main buttons, How to Play (overlay "controls") and Controls / rebinding (overlay "bindings").
/// Works with mouse, keyboard (arrows/WASD + Enter, Esc = back) and controller (stick/D-pad + A, B = back).
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class MenuUI : MonoBehaviour
{
    VisualElement root, menu, multiRow, controls, controlsCard, bindings, fader, powerFill, powerKey;
    VisualElement setup, setupCard, settings, join, joinCard;
    TextField joinCode;
    Label joinStatus;
    bool joinOpen, connecting;
    Label toast, multiHint;
    RebindPanel rebind;
    SettingsPanel settingsPanel;
    UINav nav;
    bool controlsOpen, bindingsOpen, multiOpen, leaving, setupOpen, settingsOpen;
    float powerT;

    void OnEnable()
    {
        DOTween.Init(); // init first: DOTween applies its settings asset on init and would reset the next line
        DOTween.defaultTimeScaleIndependent = true; // menus keep animating even if timeScale is 0
        GameInput.EnsureBuilt();
        GameInput.SetGameplayEnabled(true);

        root = GetComponent<UIDocument>().rootVisualElement.Q("root");
        if (root == null) { Debug.LogError("MenuUI: Menu.uxml is not assigned to the UIDocument."); return; }

        menu = root.Q("menu");
        multiRow = root.Q("multi-row");
        multiHint = root.Q<Label>("multi-hint");
        controls = root.Q("controls");
        controlsCard = root.Q("controls-card");
        bindings = root.Q("bindings");
        setup = root.Q("setup");
        setupCard = root.Q("setup-card");
        settings = root.Q("settings");
        join = root.Q("join");
        joinCard = root.Q("join-card");
        joinCode = root.Q<TextField>("join-code");
        joinStatus = root.Q<Label>("join-status");
        fader = root.Q("fader");
        toast = root.Q<Label>("toast");
        powerFill = root.Q("power-fill");
        powerKey = root.Q("power-key");

        root.Q("court-host").Add(new MenuCourtArt());
        root.Q("shade").style.backgroundImage = new StyleBackground(MakeShadeTexture());

        nav = new UINav
        {
            Scope = () => joinOpen ? join : setupOpen ? setup : settingsOpen ? settings : bindingsOpen ? bindings : controlsOpen ? controls : menu,
            DefaultFocus = () => joinOpen ? root.Q("btn-join-go") : setupOpen ? root.Q("btn-start") : settingsOpen ? settingsPanel.BackButton
                               : bindingsOpen ? rebind.BackButton : controlsOpen ? root.Q("btn-close") : root.Q("btn-play"),
            OnCancel = Back,
        };

        Click("btn-play", OpenSetup);
        Click("btn-practice", StartPractice);
        Click("btn-settings", OpenSettings);
        Click("btn-setup-back", CloseSetup);
        Click("btn-start", StartMatch);
        Click("btn-diff-easy", () => PickDifficulty(AIDifficulty.Easy));
        Click("btn-diff-normal", () => PickDifficulty(AIDifficulty.Normal));
        Click("btn-diff-hard", () => PickDifficulty(AIDifficulty.Hard));
        Click("btn-len-1", () => PickLength(1));
        Click("btn-len-2", () => PickLength(2));
        Click("btn-len-3", () => PickLength(3));
        Click("btn-multi", ToggleMultiplayer);
        Click("btn-host", Host);
        Click("btn-join", OpenJoin);
        Click("btn-join-back", CloseJoin);
        Click("btn-join-go", Join);
        // Codes are capitals: show them that way as you type
        joinCode?.RegisterValueChangedCallback(e => joinCode.SetValueWithoutNotify((e.newValue ?? "").ToUpperInvariant()));
        joinCode?.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Join();
        }, TrickleDown.TrickleDown);
        Click("btn-controls", OpenHowToPlay);
        Click("btn-bindings", OpenBindings);
        Click("btn-close", CloseHowToPlay);
        Click("btn-quit", Quit);
#if UNITY_WEBGL && !UNITY_EDITOR
        // In a browser tab there's nothing to quit to
        var quit = root.Q("btn-quit"); if (quit != null) quit.style.display = DisplayStyle.None;
#endif

        rebind = new RebindPanel(nav, CloseBindings);
        bindings.Add(rebind.Root);
        settingsPanel = new SettingsPanel(nav, CloseSettings);
        settings.Add(settingsPanel.Root);
        setup.RegisterCallback<PointerDownEvent>(e => { if (e.target == setup) CloseSetup(); });
        settings.RegisterCallback<PointerDownEvent>(e => { if (e.target == settings) CloseSettings(); });
        RefreshSetupChoices();

        // Click outside a card closes it
        controls.RegisterCallback<PointerDownEvent>(e => { if (e.target == controls) CloseHowToPlay(); });
        bindings.RegisterCallback<PointerDownEvent>(e => { if (e.target == bindings && !nav.Busy) CloseBindings(); });

        // How to Play illustrations: arc height, landing spot, bounce kick and where the peak sits
        // follow the shot's spin (BallFlight): topspin dips early and kicks, slice floats and stays low
        MenuDemos.ShotArc(root.Q("arc-flat"), MatchEvents.ShotColor(ShotType.Flat), 0.25f, 0.74f, kick01: 0.22f, peakAt01: 0.5f);
        MenuDemos.ShotArc(root.Q("arc-slice"), MatchEvents.ShotColor(ShotType.Slice), 0.12f, 0.8f, kick01: 0.06f, peakAt01: 0.62f);
        MenuDemos.ShotArc(root.Q("arc-topspin"), MatchEvents.ShotColor(ShotType.Topspin), 0.55f, 0.66f, kick01: 0.5f, peakAt01: 0.38f);
        MenuDemos.ShotArc(root.Q("arc-lob"), MatchEvents.ShotColor(ShotType.Lob), 1f, 0.76f, kick01: 0.3f, peakAt01: 0.46f);
        MenuDemos.AimDemo(root.Q("aim-demo"));
        root.schedule.Execute(TickPowerDemo).Every(16);

        UIFx.InstallPressFeel(root);
        UIFx.Shine(root.Q("btn-play"), every: 3.5f, delay: 1.2f, alpha: 0.5f);

        GameInput.DeviceChanged += RefreshPrompts;
        GameInput.BindingsChanged += RefreshPrompts;
        RefreshPrompts();

        UnityEngine.Cursor.visible = true;
        UnityEngine.Cursor.lockState = CursorLockMode.None;

        PlayIntro();
        if (!string.IsNullOrEmpty(GameManager.PendingMenuMessage))
        {
            string message = GameManager.PendingMenuMessage;
            GameManager.PendingMenuMessage = null;
            DOVirtual.DelayedCall(0.6f, () => ShowToast(message));
        }
    }

    void OnDisable()
    {
        GameInput.DeviceChanged -= RefreshPrompts;
        GameInput.BindingsChanged -= RefreshPrompts;
        if (root == null) return;
        rebind?.CancelRebind();
        UIFx.StopShine(root.Q("btn-play"));
        DOTween.Kill(this);
    }

    void Click(string name, System.Action action)
    {
        var b = root.Q<Button>(name);
        if (b != null) nav.Bind(b, action);
        else Debug.LogWarning($"MenuUI: button '{name}' not found");
    }

    void Update()
    {
        if (root == null || leaving) return;
        nav.Tick();
    }

    void Back()
    {
        if (joinOpen) CloseJoin();
        else if (setupOpen) CloseSetup();
        else if (settingsOpen) CloseSettings();
        else if (bindingsOpen) CloseBindings();
        else if (controlsOpen) CloseHowToPlay();
        else if (multiOpen) ToggleMultiplayer();
    }

    // ─────────────────────────────────────────
    // Actions
    // ─────────────────────────────────────────

    void Play()
    {
        if (leaving) return;
        LeaveThen(() =>
        {
            if (GameManager.Instance != null) GameManager.Instance.StartSingleplayer();
            else SceneManager.LoadScene("Singleplayer");
        });
    }

    // ─────────────────────────────────────────
    // Match setup
    // ─────────────────────────────────────────

    bool AnyPageOpen => setupOpen || settingsOpen || bindingsOpen || controlsOpen || joinOpen;

    void OpenSetup()
    {
        if (AnyPageOpen || leaving) return;
        setupOpen = true;
        RefreshSetupChoices();
        ShowOverlay(setup, setupCard);
        UIFx.StaggerIn(setupCard.Query(className: "choice").ToList(), step: 0.04f, startDelay: 0.08f, offsetY: 24f);
    }

    void CloseSetup()
    {
        if (!setupOpen) return;
        setupOpen = false;
        HideOverlay(setup, setupCard);
    }

    void PickDifficulty(AIDifficulty d) { MatchSettings.Difficulty = d; RefreshSetupChoices(); }
    void PickLength(int sets) { MatchSettings.SetsToWin = sets; RefreshSetupChoices(); }

    void RefreshSetupChoices()
    {
        var d = MatchSettings.Difficulty;
        root.Q("btn-diff-easy")?.EnableInClassList("choice--on", d == AIDifficulty.Easy);
        root.Q("btn-diff-normal")?.EnableInClassList("choice--on", d == AIDifficulty.Normal);
        root.Q("btn-diff-hard")?.EnableInClassList("choice--on", d == AIDifficulty.Hard);
        int s = MatchSettings.SetsToWin;
        for (int i = 1; i <= 3; i++) root.Q("btn-len-" + i)?.EnableInClassList("choice--on", s == i);
    }

    void StartMatch()
    {
        MatchSettings.Practice = false;
        MatchSettings.Save();
        Play();
    }

    void StartPractice()
    {
        if (AnyPageOpen || leaving) return;
        MatchSettings.Practice = true;
        Play();
    }

    // ─────────────────────────────────────────
    // Settings
    // ─────────────────────────────────────────

    void OpenSettings()
    {
        if (AnyPageOpen || leaving) return;
        settingsOpen = true;
        settingsPanel.Refresh();
        ShowOverlay(settings, settingsPanel.Root);
    }

    void CloseSettings()
    {
        if (!settingsOpen) return;
        settingsOpen = false;
        HideOverlay(settings, settingsPanel.Root);
    }

    void ToggleMultiplayer()
    {
        multiOpen = !multiOpen;
        multiRow.EnableInClassList("multi-row--hidden", !multiOpen);
        multiHint.text = multiOpen ? "Choose one" : "Online vs a friend";
    }

    // ── Online ──

    async void Host()
    {
        if (!NetworkReady() || connecting) return;
        connecting = true;
        ShowToast("Creating your match...");
        try
        {
            // The court opens; the join code is shown there until your friend arrives
            await GameManager.Instance.HostOnlineAsync();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Online] host failed: " + e);
            ShowToast("Couldn't create a match: " + OnlineSession.Explain(e));
            await OnlineSession.LeaveAsync();
        }
        connecting = false;
    }

    void OpenJoin()
    {
        if (AnyPageOpen || leaving) return;
        joinOpen = true;
        joinStatus.text = "";
        ShowOverlay(join, joinCard);
        joinCode.schedule.Execute(() => joinCode.Focus()).ExecuteLater(120);
    }

    void CloseJoin()
    {
        if (!joinOpen || connecting) return;
        joinOpen = false;
        HideOverlay(join, joinCard);
    }

    async void Join()
    {
        if (!joinOpen || connecting || !NetworkReady()) return;
        string code = (joinCode.value ?? "").Trim().ToUpperInvariant();
        if (code.Length < 4) { joinStatus.text = "Type the code first"; return; }
        connecting = true;
        joinStatus.text = "Joining " + code + "...";
        try
        {
            await GameManager.Instance.JoinOnlineAsync(code);
            joinStatus.text = "Connected  ·  walking onto court...";
            // the host's game moves us onto the court
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Online] join failed: " + e);
            joinStatus.text = OnlineSession.Explain(e);
            await OnlineSession.LeaveAsync();
        }
        connecting = false;
    }

    bool NetworkReady()
    {
        if (leaving) return false;
        if (GameManager.Instance == null || NetworkManager.Singleton == null)
        {
            ShowToast("Multiplayer isn't set up in this scene");
            return false;
        }
        if (NetworkManager.Singleton.IsListening)
        {
            ShowToast("Already connecting...");
            return false;
        }
        return true;
    }

    void Quit()
    {
        LeaveThen(() =>
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        });
    }

    // ─────────────────────────────────────────
    // How to Play page
    // ─────────────────────────────────────────

    void OpenHowToPlay()
    {
        if (AnyPageOpen || leaving) return;
        controlsOpen = true;
        RefreshPrompts();
        ShowOverlay(controls, controlsCard);
        UIFx.StaggerIn(controlsCard.Query(className: "section-anim").ToList(), step: 0.07f, startDelay: 0.08f, offsetY: 40f);
        UIFx.StaggerIn(controlsCard.Query(className: "shot").ToList(), step: 0.06f, startDelay: 0.2f, offsetY: 24f);
        powerT = 0f;
    }

    void CloseHowToPlay()
    {
        if (!controlsOpen) return;
        controlsOpen = false;
        HideOverlay(controls, controlsCard);
    }

    // ─────────────────────────────────────────
    // Controls (rebinding) page
    // ─────────────────────────────────────────

    void OpenBindings()
    {
        if (AnyPageOpen || leaving) return;
        bindingsOpen = true;
        rebind.Refresh();
        ShowOverlay(bindings, rebind.Root);
        UIFx.StaggerIn(rebind.Root.Query(className: "bind-row").ToList(), step: 0.03f, startDelay: 0.08f, offsetY: 20f, maxAnimated: 14);
    }

    void CloseBindings()
    {
        if (!bindingsOpen || nav.Busy) return;
        bindingsOpen = false;
        HideOverlay(bindings, rebind.Root);
    }

    void ShowOverlay(VisualElement overlay, VisualElement card)
    {
        overlay.RemoveFromClassList("overlay--hidden");
        UITween.SetOpacity(overlay, 0f);
        UITween.Fade(overlay, 1f, 0.25f).SetEase(Ease.OutQuad);
        UITween.SetScale(card, 0.94f);
        UITween.ScaleTo(card, 1f, 0.45f).SetEase(Ease.OutBack);
    }

    void HideOverlay(VisualElement overlay, VisualElement card)
    {
        UITween.ScaleTo(card, 0.96f, 0.18f).SetEase(Ease.InQuad);
        UITween.Fade(overlay, 0f, 0.18f).SetEase(Ease.InQuad)
            .OnComplete(() => overlay.AddToClassList("overlay--hidden"));
    }

    // ─────────────────────────────────────────
    // Button prompts follow the bindings and the device in use
    // ─────────────────────────────────────────

    void RefreshPrompts()
    {
        if (root == null) return;
        bool pad = GameInput.UsingGamepad;
        string g = pad ? GameInput.GamepadGroup : GameInput.KeyboardGroup;

        SetText("key-flat", GameInput.Label(GameInput.Flat, g));
        SetText("key-slice", GameInput.Label(GameInput.Slice, g));
        SetText("key-topspin", GameInput.Label(GameInput.Topspin, g));
        SetText("key-lob", GameInput.Label(GameInput.Lob, g));
        SetText("key-serve", GameInput.Label(GameInput.Serve, g));
        SetText("key-next", GameInput.Label(GameInput.NextPoint, g));
        SetText("power-key", GameInput.Label(GameInput.Flat, g));

        // Movement cluster: WASD keys, or the stick on a controller
        root.Q("wasd-bottom").style.display = pad ? DisplayStyle.None : DisplayStyle.Flex;
        SetText("key-w", pad ? "L-STICK" : GameInput.Label(GameInput.Move, g, "up"));
        root.Q("key-w").style.width = pad ? new StyleLength(StyleKeyword.Auto) : new StyleLength(StyleKeyword.Null);
        root.Q("key-w").EnableInClassList("key--wide", pad);
        SetText("key-a", GameInput.Label(GameInput.Move, g, "left"));
        SetText("key-s", GameInput.Label(GameInput.Move, g, "down"));
        SetText("key-d", GameInput.Label(GameInput.Move, g, "right"));
        SetText("move-note", pad ? "or the D-Pad. Run to the ball before it bounces twice."
                                 : "or the Arrow Keys. Run to the ball before it bounces twice.");
        SetText("aim-note", pad ? "While charging, the left stick moves your target around the other half. Watch the landing marker."
                                : "While charging, your move keys move the target around the other half. Watch the landing marker.");

        SetText("foot-move", pad ? "L-STICK" : "ARROWS");
        SetText("foot-select", pad ? "A" : "ENTER");
        SetText("foot-back", pad ? "B" : "ESC");
    }

    void SetText(string name, string text)
    {
        var l = root.Q<Label>(name);
        if (l != null) l.text = text;
    }

    // Power bar: charge for 1.3s with the key held, release, short pause, repeat
    void TickPowerDemo(TimerState ts)
    {
        if (!controlsOpen || powerFill == null) return;

        const float charge = 1.3f, rest = 0.7f;
        powerT += ts.deltaTime / 1000f;
        if (powerT > charge + rest) powerT = 0f;

        bool holding = powerT < charge;
        float fill = holding ? Mathf.SmoothStep(0f, 1f, powerT / charge) : 0f;

        powerFill.style.width = Length.Percent(fill * 100f);
        // green -> yellow -> red (a straight green->red blend goes muddy brown in the middle)
        Color green = new Color32(0, 200, 80, 255), yellow = new Color32(240, 210, 40, 255), red = new Color32(240, 60, 50, 255);
        powerFill.style.backgroundColor = fill < 0.5f ? Color.Lerp(green, yellow, fill * 2f) : Color.Lerp(yellow, red, fill * 2f - 1f);
        powerKey.EnableInClassList("key--down", holding);
    }

    // ─────────────────────────────────────────
    // Intro / outro
    // ─────────────────────────────────────────

    void PlayIntro()
    {
        var items = new List<VisualElement>(menu.Query(className: "anim").ToList());
        UIFx.StaggerIn(items, step: 0.07f, startDelay: 0.15f, offsetY: 50f);

        UITween.SetOpacity(fader, 1f);
        UITween.Fade(fader, 0f, 0.6f).SetEase(Ease.OutQuad);
    }

    void LeaveThen(System.Action action)
    {
        if (leaving) return;
        leaving = true;
        fader.pickingMode = PickingMode.Position; // block clicks while fading out
        UITween.Fade(fader, 1f, 0.35f).SetEase(Ease.InQuad).OnComplete(() =>
        {
            action();
            // Quit in a build / cancelled scene load: let the menu be used again
            leaving = false;
            fader.pickingMode = PickingMode.Ignore;
        });
    }

    void ShowToast(string message)
    {
        toast.text = message;
        UITween.Kill(toast, "opacity");
        UITween.SetOpacity(toast, 0f);
        var seq = DOTween.Sequence().SetTarget(this);
        seq.Append(DOTween.To(() => toast.resolvedStyle.opacity, v => UITween.SetOpacity(toast, v), 1f, 0.2f));
        seq.AppendInterval(2f);
        seq.Append(DOTween.To(() => toast.resolvedStyle.opacity, v => UITween.SetOpacity(toast, v), 0f, 0.3f));
        UITween.Run(toast, "opacity", seq);
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    // Left-to-right fade from the background colour, so the menu text sits on a calm area
    static Texture2D MakeShadeTexture()
    {
        const int w = 256;
        var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "MenuShade" };
        Color bg = new Color32(9, 16, 30, 255);
        for (int x = 0; x < w; x++)
        {
            float t = x / (w - 1f);
            bg.a = 1f - Mathf.SmoothStep(0.35f, 1f, t);
            tex.SetPixel(x, 0, bg);
        }
        tex.Apply();
        return tex;
    }
}
