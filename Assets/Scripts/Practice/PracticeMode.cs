using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Practice with a ball machine instead of the AI (MatchSettings.Practice, started from the menu).
///   · the machine on the far baseline feeds a ball every couple of seconds into your half
///   · no score: each ball gets a verdict (GOOD SHOT / OUT / NET / MISSED) and the panel counts
///     returns, the current streak and the best streak
///   · the Next point button (R / LB) cycles the drill: Mixed, Topspin, Slice, Lob
/// Added by ScoreManager when practice is on. Serve rules and the AI are switched off.
/// </summary>
public class PracticeMode : MonoBehaviour
{
    public static PracticeMode Instance { get; private set; }

    public enum Drill { Mixed, Topspin, Slice, Lob }

    [Header("Feeding")]
    public float feedDelay = 1.1f;
    public Vector2 feedSpeed = new Vector2(13f, 17f);  // horizontal m/s
    public Vector2 targetX = new Vector2(-3.6f, 3.6f);
    public Vector2 targetZ = new Vector2(-10.2f, -5.5f);

    public Drill CurrentDrill { get; private set; } = Drill.Mixed;
    public int Fed { get; private set; }
    public int Returned { get; private set; }
    public int Streak { get; private set; }
    public int BestStreak { get; private set; }
    public Vector3 Mouth => machine != null ? machine.position + new Vector3(0f, 1.05f, -0.6f) : new Vector3(0f, 1.05f, 11f);

    Transform machine;
    float feedTimer = -1f;
    Ball ball;
    Rigidbody rb;
    Label returnedLabel, streakLabel, bestLabel, drillLabel;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        // The AI steps aside; its place is taken by the machine
        var ai = FindAnyObjectByType<AIOpponent>();
        if (ai != null) ai.gameObject.SetActive(false);
        BuildMachine();
        BuildPanel();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (ball == null && GameManager.Instance != null && GameManager.Instance.Ball != null)
        {
            ball = GameManager.Instance.Ball;
            rb = ball.GetComponent<Rigidbody>();
            ball.ResetBall();
        }
        if (ball == null || PauseMenu.IsPaused) return;

        if (GameInput.NextPoint.enabled && GameInput.NextPoint.WasPressedThisFrame())
        {
            CurrentDrill = (Drill)(((int)CurrentDrill + 1) % 4);
            RefreshPanel();
        }

        // Feed when the ball is back in the machine
        if (!ball.ballInPlay && !ball.WaitingForReset)
        {
            if (feedTimer < 0f) feedTimer = feedDelay;
            feedTimer -= Time.deltaTime;
            if (feedTimer <= 0f) { feedTimer = -1f; Feed(); }
        }
    }

    // ─────────────────────────────────────────
    // Feeding
    // ─────────────────────────────────────────

    void Feed()
    {
        ShotType shot = CurrentDrill switch
        {
            Drill.Topspin => ShotType.Topspin,
            Drill.Slice => ShotType.Slice,
            Drill.Lob => ShotType.Lob,
            _ => Random.Range(0, 3) switch { 0 => ShotType.Flat, 1 => ShotType.Topspin, _ => ShotType.Slice },
        };
        float spin = shot == ShotType.Flat ? 0f : (shot == ShotType.Lob ? 0.8f : 0.6f);
        float speed = shot == ShotType.Lob ? 9f : Random.Range(feedSpeed.x, feedSpeed.y);

        Vector3 from = Mouth;
        Vector3 to = new Vector3(Random.Range(targetX.x, targetX.y), 0f, Random.Range(targetZ.x, targetZ.y));

        ball.Teleport(from);
        ball.lastHitBy = HitBy.AI;
        ball.SetBallInPlay();
        Vector3 v = BallFlightSolve.Solve(from, to, speed, shot, spin, ServeController.Instance != null ? ServeController.Instance.NetTop : 0.72f);
        ball.SetSpin(shot, spin, v);
        rb.linearVelocity = v;
        rb.angularVelocity = Vector3.zero;
        Fed++;
        MatchEvents.RaiseHit(HitBy.AI, shot, 0.5f, from, v.magnitude);
        RefreshPanel();
    }

    // ─────────────────────────────────────────
    // Verdicts (Ball.AwardPoint routes here in practice)
    // ─────────────────────────────────────────

    public void OnBallDead(bool playerScored, PointReason reason)
    {
        string headline, detail;
        bool good = playerScored && ball != null && ball.lastHitBy == HitBy.Player;
        if (good)
        {
            Returned++;
            Streak++;
            BestStreak = Mathf.Max(BestStreak, Streak);
            headline = Streak >= 3 ? $"{Streak} IN A ROW" : "GOOD SHOT";
            detail = "Landed in";
        }
        else
        {
            Streak = 0;
            bool yourShot = ball != null && ball.lastHitBy == HitBy.Player;
            headline = !yourShot ? "MISSED" : reason == PointReason.Out ? "OUT" : "NET";
            detail = !yourShot ? "Get to the ball earlier" : reason == PointReason.Out ? "Too long or wide" : "Didn't clear the net";
        }

        MatchEvents.RaiseVerdict(good, headline, detail);
        RefreshPanel();
    }

    // ─────────────────────────────────────────
    // Visuals: machine + panel
    // ─────────────────────────────────────────

    void BuildMachine()
    {
        var root = new GameObject("Ball Machine");
        machine = root.transform;
        machine.position = new Vector3(0f, 0f, 11.9f);
        machine.rotation = Quaternion.Euler(0f, 180f, 0f);

        var body = Part(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.9f, 0.9f), Palette.Steel);
        Part(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.92f, 0.06f, 0.92f), Palette.BallYellow);
        var barrel = Part(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.0f, 0.45f), new Vector3(0.28f, 0.35f, 0.28f), Palette.Stands);
        barrel.localRotation = Quaternion.Euler(70f, 0f, 0f);
        Part(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.2f, -0.1f), new Vector3(0.6f, 0.4f, 0.6f), Palette.BallYellow);
    }

    static Transform Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color color)
    {
        var go = Prims.Create(type);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        r.material.SetColor("_BaseColor", color);
        return go.transform;
    }

    void BuildPanel()
    {
        var hud = FindAnyObjectByType<MatchHUD>();
        var hudRoot = hud != null ? hud.GetComponent<UIDocument>().rootVisualElement.Q("hud") : null;
        if (hudRoot == null) return;

        var sb = hudRoot.Q("scoreboard");
        if (sb != null) sb.style.display = DisplayStyle.None;

        var panel = new VisualElement { pickingMode = PickingMode.Ignore };
        panel.AddToClassList("practice-panel");
        var head = new VisualElement();
        head.AddToClassList("practice-panel__head");
        head.Add(Lbl("PRACTICE  ·  BALL MACHINE", "practice-panel__title"));
        panel.Add(head);

        var stats = new VisualElement();
        stats.AddToClassList("practice-stats");
        returnedLabel = Stat(stats, "RETURNED");
        streakLabel = Stat(stats, "STREAK");
        bestLabel = Stat(stats, "BEST");
        panel.Add(stats);

        drillLabel = Lbl("", "practice-drill");
        panel.Add(drillLabel);
        hudRoot.Insert(1, panel);
        RefreshPanel();
    }

    Label Stat(VisualElement parent, string name)
    {
        var box = new VisualElement();
        box.AddToClassList("practice-stat");
        var v = Lbl("0", "practice-stat__value");
        box.Add(v);
        box.Add(Lbl(name, "practice-stat__label"));
        parent.Add(box);
        return v;
    }

    static Label Lbl(string text, string cls)
    {
        var l = new Label(text) { pickingMode = PickingMode.Ignore };
        l.AddToClassList(cls);
        return l;
    }

    void RefreshPanel()
    {
        if (returnedLabel == null) return;
        returnedLabel.text = $"{Returned}/{Fed}";
        streakLabel.text = Streak.ToString();
        bestLabel.text = BestStreak.ToString();
        drillLabel.text = $"Drill: {CurrentDrill}   ·   {GameInput.Prompt(GameInput.NextPoint)} to change";
    }

    /// <summary>Bottom prompt text for the HUD while practising.</summary>
    public string PromptText => "";
}
