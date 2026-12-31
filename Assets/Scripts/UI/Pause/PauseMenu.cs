using DG.Tweening;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// In-game pause menu (UI Toolkit, Assets/UI/Menu/Pause.uxml). Opens with the Pause binding
/// (Esc / controller Menu button). Singleplayer freezes time and audio; in multiplayer the
/// match keeps running and only your input is paused.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class PauseMenu : MonoBehaviour
{
    public static bool IsPaused { get; private set; }

    [Tooltip("Scene loaded by Main Menu.")]
    public string menuScene = "Menu";

    VisualElement root, panel, bindings, fader, settings, end, endCard;
    RebindPanel rebind;
    SettingsPanel settingsPanel;
    UINav nav;
    bool bindingsOpen, settingsOpen, endShown, leaving;

    void OnEnable()
    {
        DOTween.Init(); // init first: DOTween applies its settings asset on init and would reset the next line
        DOTween.defaultTimeScaleIndependent = true; // UI tweens must run while timeScale is 0
        GameInput.EnsureBuilt();

        var doc = GetComponent<UIDocument>();
        root = doc.rootVisualElement.Q("pause-root");
        if (root == null) { Debug.LogError("PauseMenu: Pause.uxml is not assigned to the UIDocument."); return; }

        panel = root.Q("pause-panel");
        bindings = root.Q("bindings");
        settings = root.Q("settings");
        end = root.Q("end");
        endCard = root.Q("end-card");
        fader = root.Q("fader");

        nav = new UINav
        {
            Scope = () => endShown ? end : settingsOpen ? settings : bindingsOpen ? bindings : panel,
            DefaultFocus = () => endShown ? root.Q("btn-rematch") : settingsOpen ? settingsPanel.BackButton
                               : bindingsOpen ? rebind.BackButton : root.Q("btn-resume"),
            OnCancel = Back,
        };

        Bind("btn-resume", Resume);
        Bind("btn-bindings", OpenBindings);
        Bind("btn-restart", Restart);
        Bind("btn-menu", MainMenu);
        Bind("btn-settings", OpenSettings);
        Bind("btn-rematch", Restart);
        Bind("btn-end-menu", MainMenu);
        if (MatchSides.Online)
        {
            // No restarting a shared match from one side; the score chip names the rival
            var restart = root.Q("btn-restart"); if (restart != null) restart.style.display = DisplayStyle.None;
            var rematch = root.Q("btn-rematch"); if (rematch != null) rematch.style.display = DisplayStyle.None;
            foreach (var l in root.Query<Label>(className: "score-chip__label").ToList()) if (l.text == "AI") l.text = MatchSides.Opponent;
        }

        settingsPanel = new SettingsPanel(nav, CloseSettings);
        settings.Add(settingsPanel.Root);
        MatchEvents.Call += OnCall;

        rebind = new RebindPanel(nav, CloseBindings);
        bindings.Add(rebind.Root);
        bindings.RegisterCallback<PointerDownEvent>(e => { if (e.target == bindings && !nav.Busy) CloseBindings(); });

        UIFx.InstallPressFeel(root);
        GameInput.DeviceChanged += RefreshPrompts;
        RefreshPrompts();
    }

    void OnDisable()
    {
        GameInput.DeviceChanged -= RefreshPrompts;
        MatchEvents.Call -= OnCall;
        rebind?.CancelRebind();
        if (IsPaused) SetPaused(false);
    }

    void Bind(string name, System.Action action)
    {
        var b = root.Q<Button>(name);
        if (b != null) nav.Bind(b, action);
        else Debug.LogWarning($"PauseMenu: button '{name}' not found");
    }

    void Update()
    {
        if (root == null || leaving) return;

        if (endShown) { nav.Tick(); return; }

        if (!IsPaused)
        {
            if (GameInput.Pause.WasPressedThisFrame()) Open();
            return;
        }

        // Pause button (Esc / Menu) also resumes, unless a sub-page or a rebind is open
        if (!nav.Busy && !bindingsOpen && !settingsOpen && GameInput.Pause.WasPressedThisFrame() && !GameInput.Cancel.WasPressedThisFrame())
        {
            Resume();
            return;
        }
        nav.Tick();
    }

    // ─────────────────────────────────────────
    // Open / close
    // ─────────────────────────────────────────

    void Open()
    {
        SetPaused(true);
        RefreshScore();
        RefreshPrompts();

        root.RemoveFromClassList("pause-root--hidden");
        UITween.SetOpacity(root, 0f);
        UITween.Fade(root, 1f, 0.2f).SetEase(Ease.OutQuad);
        UIFx.StaggerIn(panel.Query(className: "anim").ToList(), step: 0.05f, startDelay: 0.03f, offsetY: 36f);
        nav.IgnoreInputFor(2); // the key that opened the menu must not also press a button
    }

    void Resume()
    {
        if (!IsPaused || leaving) return;
        if (bindingsOpen) { bindingsOpen = false; bindings.AddToClassList("overlay--hidden"); }
        if (settingsOpen) { settingsOpen = false; settings.AddToClassList("overlay--hidden"); MatchSettings.Save(); }

        UITween.Fade(root, 0f, 0.15f).SetEase(Ease.InQuad)
            .OnComplete(() => root.AddToClassList("pause-root--hidden"));
        SetPaused(false);
    }

    void Back()
    {
        if (endShown) return; // pick Rematch or Main Menu
        if (settingsOpen) CloseSettings();
        else if (bindingsOpen) CloseBindings();
        else Resume();
    }

    // ─────────────────────────────────────────
    // Settings
    // ─────────────────────────────────────────

    void OpenSettings()
    {
        if (settingsOpen || bindingsOpen) return;
        settingsOpen = true;
        settingsPanel.Refresh();
        settings.RemoveFromClassList("overlay--hidden");
        UITween.SetOpacity(settings, 0f);
        UITween.Fade(settings, 1f, 0.2f).SetEase(Ease.OutQuad);
        UITween.SetScale(settingsPanel.Root, 0.94f);
        UITween.ScaleTo(settingsPanel.Root, 1f, 0.4f).SetEase(Ease.OutBack);
    }

    void CloseSettings()
    {
        if (!settingsOpen) return;
        settingsOpen = false;
        UITween.Fade(settings, 0f, 0.15f).SetEase(Ease.InQuad)
            .OnComplete(() => settings.AddToClassList("overlay--hidden"));
    }

    // ─────────────────────────────────────────
    // End of match
    // ─────────────────────────────────────────

    void OnCall(string text, CallKind kind, bool forPlayer)
    {
        if (kind != CallKind.Match || endShown) return;
        // Let "GAME, SET & MATCH" and the confetti play, then show the result
        DOVirtual.DelayedCall(2.6f, ShowEnd).SetUpdate(true);
    }

    void ShowEnd()
    {
        if (endShown || root == null) return;
        endShown = true;
        if (IsPaused) { if (bindingsOpen) bindings.AddToClassList("overlay--hidden"); if (settingsOpen) settings.AddToClassList("overlay--hidden"); }
        bindingsOpen = settingsOpen = false;
        SetPaused(true);

        var sm = ScoreManager.Instance;
        var st = MatchStats.Instance;
        bool won = sm != null && sm.PlayerWonMatch;
        root.Q<Label>("end-title").text = won ? "You win!" : "AI wins";
        root.Q<Label>("end-eyebrow").text = $"MATCH COMPLETE  ·  {MatchSettings.DifficultyLabel(MatchSettings.Difficulty).ToUpperInvariant()}  ·  {MatchSettings.LengthLabel(MatchSettings.SetsToWin).ToUpperInvariant()}";

        // Set scores, e.g. [6-4] [6-7(5)] [7-6(3)]
        var sets = root.Q("end-sets");
        sets.Clear();
        if (sm != null)
            foreach (var s in sm.SetScores)
            {
                var chip = new Label(s);
                chip.AddToClassList("end-set");
                string[] g = s.Split('(')[0].Split('-');
                if (g.Length == 2 && int.TryParse(g[0], out int a) && int.TryParse(g[1], out int b) && a > b)
                    chip.AddToClassList("end-set--won");
                sets.Add(chip);
            }

        // Stats table: label | you | AI
        var table = root.Q("end-stats");
        table.Clear();
        StatRow(table, "", "YOU", MatchSides.Opponent, header: true);
        if (st != null)
        {
            StatRow(table, "Points won", st.You.points.ToString(), st.Ai.points.ToString());
            StatRow(table, "Aces", st.You.aces.ToString(), st.Ai.aces.ToString());
            StatRow(table, "Double faults", st.You.doubleFaults.ToString(), st.Ai.doubleFaults.ToString());
            StatRow(table, "Winners", st.You.winners.ToString(), st.Ai.winners.ToString());
            StatRow(table, "Errors", st.You.errors.ToString(), st.Ai.errors.ToString());
            StatRow(table, "Fastest serve", Kmh(st.You.fastestServe), Kmh(st.Ai.fastestServe));
            StatRow(table, "Fastest shot", Kmh(st.You.fastestShot), Kmh(st.Ai.fastestShot));
            int mins = Mathf.Max(1, Mathf.RoundToInt(st.MatchSeconds / 60f));
            StatRow(table, "Longest rally", st.LongestRally + " shots", $"{mins} min match", last: true);
        }

        root.RemoveFromClassList("pause-root--hidden");
        panel.style.display = DisplayStyle.None; // the end card replaces the pause buttons
        var footer = root.Q(className: "footer");
        if (footer != null) footer.style.display = DisplayStyle.None; // no "Esc Resume" here
        UITween.SetOpacity(root, 1f);
        end.RemoveFromClassList("overlay--hidden");
        UITween.SetOpacity(end, 0f);
        UITween.Fade(end, 1f, 0.3f).SetEase(Ease.OutQuad);
        UITween.SetScale(endCard, 0.9f);
        UITween.ScaleTo(endCard, 1f, 0.5f).SetEase(Ease.OutBack);
        UIFx.StaggerIn(table.Query(className: "end-row").ToList(), step: 0.05f, startDelay: 0.2f, offsetY: 18f);
        nav.IgnoreInputFor(3);
    }

    static string Kmh(float v) => v > 0f ? Mathf.RoundToInt(v) + " km/h" : "-";

    static void StatRow(VisualElement table, string label, string you, string ai, bool header = false, bool last = false)
    {
        var row = new VisualElement();
        row.AddToClassList("end-row");
        if (header) row.AddToClassList("end-row--head");
        if (last) row.AddToClassList("end-row--last");
        var l = new Label(label); l.AddToClassList("end-row__label");
        var y = new Label(you); y.AddToClassList("end-row__you");
        var a = new Label(ai); a.AddToClassList("end-row__ai");
        row.Add(l); row.Add(y); row.Add(a);
        table.Add(row);
    }

    // uGUI HUD canvases draw on top of UI Toolkit, so hide them while the menu is up
    readonly System.Collections.Generic.List<Canvas> hiddenCanvases = new System.Collections.Generic.List<Canvas>();

    void SetHudVisible(bool visible)
    {
        if (!visible)
        {
            hiddenCanvases.Clear();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c.enabled && c.isRootCanvas) { c.enabled = false; hiddenCanvases.Add(c); }
        }
        else
        {
            foreach (var c in hiddenCanvases) if (c != null) c.enabled = true;
            hiddenCanvases.Clear();
        }
    }

    void SetPaused(bool paused)
    {
        IsPaused = paused;
        SetHudVisible(!paused);
        bool singleplayer = GameManager.Instance == null || GameManager.Instance.currentMode == GameMode.Singleplayer;
        if (singleplayer)
        {
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }
        GameInput.SetGameplayEnabled(!paused);
    }

    // ─────────────────────────────────────────
    // Pages / actions
    // ─────────────────────────────────────────

    void OpenBindings()
    {
        if (bindingsOpen) return;
        bindingsOpen = true;
        rebind.Refresh();
        bindings.RemoveFromClassList("overlay--hidden");
        UITween.SetOpacity(bindings, 0f);
        UITween.Fade(bindings, 1f, 0.2f).SetEase(Ease.OutQuad);
        UITween.SetScale(rebind.Root, 0.94f);
        UITween.ScaleTo(rebind.Root, 1f, 0.4f).SetEase(Ease.OutBack);
    }

    void CloseBindings()
    {
        if (!bindingsOpen || nav.Busy) return;
        bindingsOpen = false;
        UITween.Fade(bindings, 0f, 0.15f).SetEase(Ease.InQuad)
            .OnComplete(() => bindings.AddToClassList("overlay--hidden"));
        RefreshPrompts();
    }

    void Restart()
    {
        if (MatchSides.Online) return; // an online match restarts when a new rival joins
        LeaveTo(SceneManager.GetActiveScene().name);
    }

    void MainMenu()
    {
        if (MatchSides.Online)
        {
            // Leave the online match properly (the session and the connection), then the menu
            if (leaving) return;
            leaving = true;
            SetPaused(false);
            GameManager.Instance.LeaveOnlineToMenu();
            return;
        }
        LeaveTo(menuScene);
    }

    void LeaveTo(string scene)
    {
        if (leaving) return;
        leaving = true;
        fader.pickingMode = PickingMode.Position;
        UITween.SetOpacity(fader, 0f);
        UITween.Fade(fader, 1f, 0.3f).SetEase(Ease.InQuad).OnComplete(() =>
        {
            SetPaused(false);
            SceneManager.LoadScene(scene);
        });
    }

    // ─────────────────────────────────────────
    // Display
    // ─────────────────────────────────────────

    void RefreshScore()
    {
        var s = ScoreManager.Instance;
        if (s == null) return;

        bool deuce = s.playerPoints >= 3 && s.aiPoints >= 3;
        string P(int mine, int theirs) =>
            deuce ? (mine > theirs ? "AD" : "40") : new[] { "0", "15", "30", "40" }[Mathf.Min(mine, 3)];

        SetText("score-you", s.InTiebreak ? s.tiebreakPlayer.ToString() : P(s.playerPoints, s.aiPoints));
        SetText("score-ai", s.InTiebreak ? s.tiebreakAi.ToString() : P(s.aiPoints, s.playerPoints));
        SetText("score-games", $"{s.playerGames}-{s.aiGames}");
        SetText("score-sets", $"{s.playerSets}-{s.aiSets}");
    }

    void RefreshPrompts()
    {
        if (root == null) return;
        bool pad = GameInput.UsingGamepad;
        SetText("foot-move", pad ? "L-STICK" : "ARROWS");
        SetText("foot-select", pad ? "A" : "ENTER");
        SetText("foot-back", pad ? "B" : "ESC");
    }

    void SetText(string name, string text)
    {
        var l = root.Q<Label>(name);
        if (l != null) l.text = text;
    }
}
