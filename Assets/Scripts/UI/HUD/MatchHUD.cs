using DG.Tweening;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// In-game HUD (UI Toolkit, Assets/UI/Menu/Hud.uxml):
///   TV scoreboard · umpire call banner (+ flash and confetti for game/set/match)
///   power meter over the player while charging · shot popup with speed · serve / next-point prompt.
/// Reads gameplay through MatchEvents and the Ball / PlayerHit state; never drives gameplay.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class MatchHUD : MonoBehaviour
{
    [Header("Timing (seconds)")]
    public float callHold = 1.4f;
    public float popRise = 90f;
    [Tooltip("Height above the player's feet where the power meter sits.")]
    public float powerMeterHeight = 2.3f;

    VisualElement root, flash, call, power, powerFill, prompt, fxLayer;
    Label callText, callReason, powerShot, promptKey, promptText;
    PlayerHit playerHit;
    Camera cam;
    PointReason? pendingReason;
    bool pendingWin;
    float powerShown;
    float serveVerdictUntil, lastServeCharge;
    string lastPrompt = "";

    static readonly Color Yellow = new Color32(214, 240, 60, 255);
    static readonly Color White = new Color32(250, 252, 255, 255);
    static readonly Color Blue = new Color32(30, 86, 148, 255);

    void OnEnable()
    {
        DOTween.Init();
        DOTween.defaultTimeScaleIndependent = true;

        root = GetComponent<UIDocument>().rootVisualElement.Q("hud");
        if (root == null) { Debug.LogError("MatchHUD: Hud.uxml is not assigned to the UIDocument."); return; }

        flash = root.Q("flash");
        call = root.Q("call");
        callText = root.Q<Label>("call-text");
        callReason = root.Q<Label>("call-reason");
        power = root.Q("power");
        powerFill = root.Q("power-fill");
        powerShot = root.Q<Label>("power-shot");
        prompt = root.Q("prompt");
        promptKey = root.Q<Label>("prompt-key");
        promptText = root.Q<Label>("prompt-text");
        fxLayer = root.Q("fx-layer");

        // Online the other side is a person, not the AI
        var names = root.Query<Label>(className: "sb-name").ToList();
        if (names.Count >= 2) names[names.Count - 1].text = MatchSides.Opponent;

        MatchEvents.Hit += OnHit;
        MatchEvents.PointWon += OnPointWon;
        MatchEvents.Call += OnCall;
        MatchEvents.ScoreChanged += RefreshScore;
        MatchEvents.ServeCall += OnServeCall;
        MatchEvents.Verdict += OnVerdict;
        RefreshScore();
    }

    void OnDisable()
    {
        MatchEvents.Hit -= OnHit;
        MatchEvents.PointWon -= OnPointWon;
        MatchEvents.Call -= OnCall;
        MatchEvents.ScoreChanged -= RefreshScore;
        MatchEvents.ServeCall -= OnServeCall;
        MatchEvents.Verdict -= OnVerdict;
    }

    // Practice: verdict banner (green chip when it went in)
    void OnVerdict(bool good, string headline, string detail)
    {
        OnServeCall(headline, detail, HitBy.None);
        callReason.EnableInClassList("call__reason--win", good);
    }

    void Update()
    {
        if (root == null) return;
        if (cam == null) cam = Camera.main;
        if (playerHit == null && GameManager.Instance != null && GameManager.Instance.Player != null)
            playerHit = GameManager.Instance.Player.GetComponentInChildren<PlayerHit>();

        // Hidden behind the pause menu
        root.style.display = PauseMenu.IsPaused ? DisplayStyle.None : DisplayStyle.Flex;

        UpdatePowerMeter();
        UpdatePrompt();
        UpdateServeDot();
    }

    // ─────────────────────────────────────────
    // Scoreboard
    // ─────────────────────────────────────────

    void RefreshScore()
    {
        var s = ScoreManager.Instance;
        if (s == null || root == null) return;

        bool deuce = s.playerPoints >= 3 && s.aiPoints >= 3;
        string P(int mine, int theirs) => deuce ? (mine > theirs ? "AD" : "40") : new[] { "0", "15", "30", "40" }[Mathf.Min(mine, 3)];

        // Tiebreak points are plain numbers
        SetAnimated("pts-you", s.InTiebreak ? s.tiebreakPlayer.ToString() : P(s.playerPoints, s.aiPoints));
        SetAnimated("pts-ai", s.InTiebreak ? s.tiebreakAi.ToString() : P(s.aiPoints, s.playerPoints));
        SetAnimated("games-you", s.playerGames.ToString());
        SetAnimated("games-ai", s.aiGames.ToString());
        SetAnimated("sets-you", s.playerSets.ToString());
        SetAnimated("sets-ai", s.aiSets.ToString());
    }

    // Numbers never just snap: changed cells pop
    void SetAnimated(string name, string value)
    {
        var l = root.Q<Label>(name);
        if (l == null || l.text == value) return;
        l.text = value;
        UITween.Punch(l, 0.35f, 0.35f);
    }

    // ─────────────────────────────────────────
    // Umpire call
    // ─────────────────────────────────────────

    void OnPointWon(bool playerScored, PointReason reason)
    {
        pendingReason = reason;
        pendingWin = playerScored;
    }

    void OnCall(string text, CallKind kind, bool forPlayer)
    {
        bool big = kind >= CallKind.Game;

        callText.text = text;
        callText.EnableInClassList("call__text--big", big);

        // Reason chip: why the point ended (green for you, red for the AI)
        bool showReason = pendingReason.HasValue && !big;
        callReason.style.display = showReason ? DisplayStyle.Flex : DisplayStyle.None;
        if (showReason)
        {
            string detail = string.IsNullOrEmpty(MatchEvents.LastPointDetail) ? "" : "  ·  " + MatchEvents.LastPointDetail.ToUpperInvariant();
            callReason.text = (pendingWin ? "POINT YOU  ·  " : "POINT AI  ·  ") + MatchEvents.ReasonText(pendingReason.Value).ToUpperInvariant() + detail;
            callReason.EnableInClassList("call__reason--win", pendingWin);
        }
        pendingReason = null;

        // Banner: scale 0 -> 1 (OutBack overshoot), hold, fade
        UITween.Kill(call, "opacity");
        UITween.SetOpacity(call, 1f);
        UITween.SetScale(call, 0.4f);
        UITween.ScaleTo(call, 1f, 0.35f).SetEase(Ease.OutBack);
        UITween.Fade(call, 0f, 0.3f).SetDelay(callHold + (big ? 0.8f : 0f)).SetEase(Ease.InQuad);

        if (big) Milestone(forPlayer);
    }

    // FAULT / LET: same banner, neutral chip, no score change
    void OnServeCall(string headline, string detail, HitBy server)
    {
        callText.text = headline;
        callText.EnableInClassList("call__text--big", false);
        callReason.style.display = DisplayStyle.Flex;
        callReason.text = detail.ToUpperInvariant();
        callReason.EnableInClassList("call__reason--win", headline == "LET");

        UITween.Kill(call, "opacity");
        UITween.SetOpacity(call, 1f);
        UITween.SetScale(call, 0.4f);
        UITween.ScaleTo(call, 1f, 0.35f).SetEase(Ease.OutBack);
        UITween.Fade(call, 0f, 0.3f).SetDelay(callHold * 0.8f).SetEase(Ease.InQuad);
    }

    // The yellow dot marks who is serving this game
    void UpdateServeDot()
    {
        if (!ServeController.Active) return;
        bool you = ServeController.Instance.PlayerServing;
        root.Q("serve-you")?.EnableInClassList("sb-serve--off", !you);
        root.Q("serve-ai")?.EnableInClassList("sb-serve--off", you);
    }

    // Game / set / match: flash -> banner (above) -> confetti
    void Milestone(bool forPlayer)
    {
        flash.style.backgroundColor = forPlayer ? Yellow : Blue;
        UITween.Kill(flash, "opacity");
        UITween.SetOpacity(flash, 0.55f);
        UITween.Fade(flash, 0f, 0.25f).SetEase(Ease.OutCubic);

        var colors = forPlayer ? new[] { Yellow, White, (Color)new Color32(105, 240, 174, 255) } : new[] { Blue, White };
        DOVirtual.DelayedCall(0.05f, () => UIFx.Burst(callText, fxLayer, colors, 40, 320f, 420f));
    }

    // ─────────────────────────────────────────
    // Power meter (over the player while charging)
    // ─────────────────────────────────────────

    void UpdatePowerMeter()
    {
        var me = GameManager.Instance != null ? GameManager.Instance.Player : null;
        bool serving = me != null && me.ServeInProgress;
        if (serving) serveVerdictUntil = Time.unscaledTime + 0.9f; // keep the verdict up just after the hit
        bool showServe = serving || Time.unscaledTime < serveVerdictUntil;
        bool holding = playerHit != null && (playerHit.IsHolding || showServe) && cam != null;
        powerShown = Mathf.MoveTowards(powerShown, holding ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        UITween.SetOpacity(power, powerShown);
        if (!holding) return;

        // Serve: same meter, with the sweet zone and the red overhit end marked
        root.Q("power-sweet").style.display = showServe ? DisplayStyle.Flex : DisplayStyle.None;
        root.Q("power-over").style.display = showServe ? DisplayStyle.Flex : DisplayStyle.None;
        if (showServe && me != null)
        {
            if (serving) lastServeCharge = me.ServeCharge;
            float c = lastServeCharge;
            Vector3 w = me.transform.position + Vector3.up * powerMeterHeight;
            Vector2 sp = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, w, cam);
            power.style.left = sp.x - 110f;
            power.style.top = sp.y - 50f;
            powerFill.style.width = Length.Percent(c / ServeController.MaxCharge * 100f);
            bool sweet = ServeController.InSweetZone(c), over = ServeController.Overhit(c);
            powerFill.style.backgroundColor = over ? (Color)new Color32(240, 60, 50, 255)
                                             : sweet ? (Color)new Color32(214, 240, 60, 255)
                                             : Color.Lerp(new Color32(0, 200, 80, 255), new Color32(240, 210, 40, 255), c / ServeController.SweetMin);
            bool decided = me.ServeLocked || !serving;
            powerShot.text = !decided ? (me.KickServe ? "KICK SERVE" : "SERVE") : over ? "OVERHIT!" : sweet ? "PERFECT" : c < 0.4f ? "SOFT" : "GOOD";
            powerShot.style.color = !decided ? (Color)new Color32(238, 243, 250, 255)
                                   : over ? (Color)new Color32(240, 60, 50, 255)
                                   : sweet ? (Color)new Color32(214, 240, 60, 255) : (Color)new Color32(125, 145, 175, 255);
            return;
        }

        Vector3 world = playerHit.transform.root.position + Vector3.up * powerMeterHeight;
        Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, world, cam);
        power.style.left = p.x - 110f;
        power.style.top = p.y - 50f;

        float fill = playerHit.PowerPercent;
        powerFill.style.width = Length.Percent(fill * 100f);
        Color green = new Color32(0, 200, 80, 255), yellow = new Color32(240, 210, 40, 255), red = new Color32(240, 60, 50, 255);
        powerFill.style.backgroundColor = fill < 0.5f ? Color.Lerp(green, yellow, fill * 2f) : Color.Lerp(yellow, red, fill * 2f - 1f);

        powerShot.text = playerHit.CurrentShot.ToString().ToUpperInvariant();
        powerShot.style.color = MatchEvents.ShotColor(playerHit.CurrentShot);
    }

    // ─────────────────────────────────────────
    // Shot popup: rises ~90px and fades over 0.8 s
    // ─────────────────────────────────────────

    void OnHit(HitBy who, ShotType shot, float power01, Vector3 pos, float speed)
    {
        if (who != HitBy.Player || cam == null || root.panel == null) return;

        var pop = new VisualElement { pickingMode = PickingMode.Ignore };
        pop.AddToClassList("shot-pop");
        var name = new Label(shot.ToString().ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
        name.AddToClassList("shot-pop__name");
        name.style.color = MatchEvents.ShotColor(shot);
        var kmh = new Label($"{Mathf.RoundToInt(speed * 3.6f)} km/h") { pickingMode = PickingMode.Ignore };
        kmh.AddToClassList("shot-pop__speed");
        var pill = new VisualElement { pickingMode = PickingMode.Ignore };
        pill.AddToClassList("shot-pop__pill");
        pill.style.borderBottomColor = MatchEvents.ShotColor(shot); // colour accent under the pill
        pill.style.borderBottomWidth = 4f;
        pill.Add(name);
        pill.Add(kmh);
        pop.Add(pill);
        fxLayer.Add(pop);

        Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, pos + Vector3.up * 0.6f, cam);
        pop.style.left = p.x - 150f;
        pop.style.top = p.y - 40f;

        UITween.SetScale(pop, 0.6f);
        UITween.ScaleTo(pop, 1f + 0.2f * power01, 0.25f).SetEase(Ease.OutBack);
        UITween.TranslateYTo(pop, -popRise, 0.8f).SetEase(Ease.OutCubic);
        UITween.Fade(pop, 0f, 0.35f).SetDelay(0.45f).OnComplete(() => { UITween.KillAll(pop); pop.RemoveFromHierarchy(); });
    }

    // ─────────────────────────────────────────
    // Prompt: serve, or next point countdown
    // ─────────────────────────────────────────

    void UpdatePrompt()
    {
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        string key = "", text = "";

        if (MatchSettings.Practice) ball = null; // practice has its own panel; no serve prompts

        // Online: until the rival is on court
        var net = MatchSides.Online ? NetMatch.Instance : null;
        if (MatchSides.Online && (net == null || !net.Ready))
        {
            ball = null;
            if (net != null && net.IsServer)
                text = (net.RivalLeft ? "Your rival left  ·  waiting for a new one" : "Waiting for your rival")
                       + (OnlineSession.Code.Length > 0 ? "  ·  join code  " + OnlineSession.Code : "");
            else text = "Connecting to the match...";
        }

        if (ball != null)
        {
            var serve = ServeController.Active ? ServeController.Instance : null;
            if (ball.WaitingForReset)
            {
                key = GameInput.Prompt(GameInput.NextPoint);
                string what = serve != null && serve.Replaying ? serve.ReplayLabel : "Next point";
                text = ball.autoAdvance ? $"{what} in {Mathf.CeilToInt(ball.AutoResetRemaining)}  ·  skip" : what;
            }
            else if (!ball.ballInPlay && !(GameManager.Instance.Player != null && GameManager.Instance.Player.ServeInProgress))
            {
                string court = serve == null ? "" : (serve.DeuceCourt ? "  ·  deuce court" : "  ·  ad court");
                string which = serve != null && serve.Faults >= 1 ? "Second serve" : "Serve";
                if (serve == null || serve.PlayerServing)
                {
                    key = GameInput.Prompt(GameInput.Serve);
                    text = which + court + (serve != null ? "  ·  hold for power  ·  " + GameInput.Prompt(GameInput.Topspin) + " kick serve  ·  aim with " + (GameInput.UsingGamepad ? "stick" : "move keys") : "");
                }
                else
                {
                    text = (MatchSides.Online ? "Rival" : "AI") + " to serve" + (serve.Faults >= 1 ? "  ·  second serve" : "") + court;
                }
            }
        }

        // A high ball is dropping near you: cue the overhead
        if (text.Length == 0 && ball != null && playerHit != null && playerHit.SmashComing)
        {
            key = GameInput.Prompt(GameInput.Flat);
            text = "SMASH!  ·  any shot as it drops (lob to play safe)";
        }

        bool show = text.Length > 0;
        string sig = key + text;
        if (sig != lastPrompt)
        {
            bool wasShown = lastPrompt.Length > 0;
            lastPrompt = sig;
            if (show)
            {
                promptKey.style.display = key.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                promptKey.text = key;
                promptText.text = text;
                if (!wasShown)
                {
                    UITween.Fade(prompt, 1f, 0.2f);
                    UITween.SetTranslateY(prompt, 20f);
                    UITween.TranslateYTo(prompt, 0f, 0.3f).SetEase(Ease.OutCubic);
                }
            }
            else UITween.Fade(prompt, 0f, 0.15f);
        }
    }
}
