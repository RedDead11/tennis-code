using UnityEngine;

/// <summary>
/// Dresses the court so it reads as a real stadium (all generated, no model files):
///   · LED ad boards on the walls: scrolling messages, the last serve speed, flashes on aces / games
///   · a big screen above the far stand with the live score
///   · the umpire's chair at the net with a seated umpire
///   · ball kids crouched at the net posts and the back corners, watching the ball
/// Purely visual: nothing here has a collider. Added by MatchFX.
/// </summary>
public class CourtDressing : MonoBehaviour
{
    // Court geometry (metres) — matches NightSessionLook / the court model
    const float WallX = 9.3f, WallZ = 18.3f, WallThick = 0.35f, WallH = 1.1f;
    const float DoublesHalfX = 5.485f;

    [Header("LED boards")]
    public float scrollSpeed = 2.2f; // LED cells per second
    public int dot = 6;              // texels per LED

    Material boardMat, screenMat;
    Texture2D boardTex, screenTex;
    int stripCols;
    const int BoardRows = 9;
    float scroll, flashUntil;
    string lastServe = "";
    Transform ball;
    Transform[] watchers;

    static readonly Color32 Yellow = new Color32(214, 240, 60, 255);
    static readonly Color32 White = new Color32(238, 243, 250, 255);
    static readonly Color32 Blue = new Color32(80, 195, 247, 255);
    static readonly Color32 Red = new Color32(255, 82, 82, 255);
    static readonly Color32 Off = new Color32(16, 26, 46, 255);

    void Start()
    {
        BuildBoards();
        BuildScreen();
        BuildUmpireChair();
        BuildBallKids();
        RebuildStrip();
        RedrawScreen();
    }

    void OnEnable()
    {
        MatchEvents.Hit += OnHit;
        MatchEvents.PointWon += OnPoint;
        MatchEvents.ScoreChanged += RedrawScreen;
        MatchEvents.Call += OnCall;
    }

    void OnDisable()
    {
        MatchEvents.Hit -= OnHit;
        MatchEvents.PointWon -= OnPoint;
        MatchEvents.ScoreChanged -= RedrawScreen;
        MatchEvents.Call -= OnCall;
    }

    void Update()
    {
        if (boardMat != null)
        {
            scroll += Time.deltaTime * scrollSpeed / Mathf.Max(1, stripCols);
            boardMat.SetTextureOffset("_BaseMap", new Vector2(scroll % 1f, 0f));
            // Flash: the whole board pulses brighter for a moment
            float f = Time.time < flashUntil ? 1.6f + 0.8f * Mathf.Abs(Mathf.Sin(Time.time * 14f)) : 1.4f;
            boardMat.SetColor("_BaseColor", Color.white * f);
            if (Time.time >= flashUntil && flashUntil > 0f) { flashUntil = 0f; RebuildStrip(); }
        }

        // Ball kids turn their heads to follow the ball
        if (ball == null && GameManager.Instance != null && GameManager.Instance.Ball != null) ball = GameManager.Instance.Ball.transform;
        if (ball != null && watchers != null)
            foreach (var w in watchers)
            {
                Vector3 to = ball.position - w.position; to.y *= 0.3f;
                if (to.sqrMagnitude < 0.01f) continue;
                w.rotation = Quaternion.Slerp(w.rotation, Quaternion.LookRotation(to), Time.deltaTime * 6f);
            }
    }

    // ─────────────────────────────────────────
    // Reactions
    // ─────────────────────────────────────────

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        if (shot != ShotType.Serve) return;
        lastServe = $"{(who == HitBy.Player ? "YOUR" : MatchSides.Opponent)} SERVE {Mathf.RoundToInt(speed * 3.6f)} KM/H";
        if (flashUntil <= 0f) RebuildStrip();
    }

    void OnPoint(bool playerScored, PointReason reason)
    {
        if (reason == PointReason.Ace) Flash("ACE!", Yellow);
        else if (reason == PointReason.Winner && playerScored) Flash("WINNER!", Blue);
        RedrawScreen();
    }

    void OnCall(string text, CallKind kind, bool forPlayer)
    {
        if (kind >= CallKind.Game) Flash(text.Replace('–', '-'), forPlayer ? Yellow : Blue);
    }

    void Flash(string text, Color32 color)
    {
        flashUntil = Time.time + 3f;
        DrawStrip(new[] { (text, color), (" * ", White), (text, color), (" * ", White), (text, color), (" * ", White) });
    }

    // ─────────────────────────────────────────
    // LED boards
    // ─────────────────────────────────────────

    void BuildBoards()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        boardMat = new Material(shader) { name = "LED Board" };
        boardMat.SetColor("_BaseColor", Color.white * 1.4f); // a little over 1 so bloom catches it

        float h = WallH * 0.78f, y = WallH * 0.5f;
        float zFace = WallZ - WallThick * 0.5f - 0.01f, xFace = WallX - WallThick * 0.5f - 0.01f;
        // Far wall (the one in view), near wall, and both sides; tiling keeps LED dots square
        Board("LED N", new Vector3(0f, y, zFace), Quaternion.identity, WallX * 2f - 0.6f, h);
        Board("LED S", new Vector3(0f, y, -zFace), Quaternion.Euler(0f, 180f, 0f), WallX * 2f - 0.6f, h);
        Board("LED E", new Vector3(xFace, y, 0f), Quaternion.Euler(0f, 90f, 0f), WallZ * 2f - 0.6f, h);
        Board("LED W", new Vector3(-xFace, y, 0f), Quaternion.Euler(0f, -90f, 0f), WallZ * 2f - 0.6f, h);
    }

    void Board(string name, Vector3 pos, Quaternion rot, float width, float height)
    {
        var go = Prims.Create(PrimitiveType.Quad);
        go.name = name;
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = new Vector3(width, height, 1f);
        var r = go.GetComponent<MeshRenderer>();
        // Each board shows as many LED columns as fit its width at square dots; the shared material's
        // tiling is per-board via a property block
        r.sharedMaterial = boardMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var mpb = new MaterialPropertyBlock();
        float cellsAcross = width / (height / BoardRows);
        mpb.SetVector("_BaseMap_ST", new Vector4(cellsAcross / 600f, 1f, 0f, 0f)); // strip is 600 cells wide
        r.SetPropertyBlock(mpb);
    }

    void RebuildStrip()
    {
        string serve = lastServe.Length > 0 ? lastServe : "PLAY STARTS SOON";
        DrawStrip(new[] {
            ("CENTER COURT", White), (" * ", Yellow), ("NIGHT SESSION", Blue), (" * ", Yellow),
            (serve, Yellow), (" * ", White), ("CHARGE IT. AIM IT. SMASH IT.", White), (" * ", Yellow),
        });
    }

    // Lays the messages out along a 600-cell strip (repeated to fill it), bakes it to the texture
    void DrawStrip((string text, Color32 color)[] parts)
    {
        if (boardMat == null) return;
        stripCols = 600;
        var cells = new Color32[stripCols * BoardRows];
        int x = 0;
        while (x < stripCols)
        {
            int before = x;
            foreach (var (text, color) in parts)
            {
                LedText.Draw(cells, stripCols, BoardRows, text, x, 1, color);
                x += LedText.Measure(text) + 2;
                if (x >= stripCols) break;
            }
            if (x == before) break;
        }
        if (boardTex == null)
        {
            boardTex = new Texture2D(stripCols * dot, BoardRows * dot, TextureFormat.RGBA32, true) { name = "LED Strip", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            boardMat.SetTexture("_BaseMap", boardTex);
        }
        LedText.Bake(boardTex, cells, stripCols, BoardRows, dot, Off);
        boardTex.Apply(true);
    }

    // ─────────────────────────────────────────
    // Big screen (live score) above the far stand
    // ─────────────────────────────────────────

    const int ScreenCols = 64, ScreenRows = 20;

    void BuildScreen()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var steel = Lit(Palette.Steel, 0.4f);
        if (shader == null) return;
        screenMat = new Material(shader) { name = "Big Screen" };
        screenMat.SetColor("_BaseColor", Color.white * 1.3f);
        screenTex = new Texture2D(ScreenCols * dot, ScreenRows * dot, TextureFormat.RGBA32, true) { name = "Big Screen", anisoLevel = 4 };
        screenMat.SetTexture("_BaseMap", screenTex);

        var root = new GameObject("Big Screen").transform;
        root.SetParent(transform, false);
        // Just behind the far wall, low enough to sit in the gameplay camera's view
        root.position = new Vector3(0f, 3.3f, WallZ + 2.4f);
        root.rotation = Quaternion.Euler(-12f, 0f, 0f); // tipped slightly towards the court
        float w = 7.8f, h = w * ScreenRows / ScreenCols;

        var face = Prims.Create(PrimitiveType.Quad);
        face.name = "Screen";
        face.transform.SetParent(root, false);
        face.transform.localScale = new Vector3(w, h, 1f);
        face.GetComponent<MeshRenderer>().sharedMaterial = screenMat;

        Part(root, PrimitiveType.Cube, "Frame", new Vector3(0f, 0f, 0.2f), new Vector3(w + 0.5f, h + 0.5f, 0.35f), steel);
        Part(root, PrimitiveType.Cylinder, "Leg L", new Vector3(-w * 0.3f, -h * 0.5f - 1.2f, 0.3f), new Vector3(0.3f, 1.2f, 0.3f), steel);
        Part(root, PrimitiveType.Cylinder, "Leg R", new Vector3(w * 0.3f, -h * 0.5f - 1.2f, 0.3f), new Vector3(0.3f, 1.2f, 0.3f), steel);
    }

    void RedrawScreen()
    {
        if (screenTex == null) return;
        var cells = new Color32[ScreenCols * ScreenRows];
        var sm = ScoreManager.Instance;
        string Pts(int mine, int theirs)
        {
            if (sm == null) return "0";
            if (sm.InTiebreak) return mine.ToString();
            if (mine >= 3 && theirs >= 3) return mine == theirs ? "40" : mine > theirs ? "AD" : "40";
            return new[] { "0", "15", "30", "40" }[Mathf.Min(mine, 3)];
        }
        int pp = sm == null ? 0 : sm.InTiebreak ? sm.tiebreakPlayer : sm.playerPoints;
        int ap = sm == null ? 0 : sm.InTiebreak ? sm.tiebreakAi : sm.aiPoints;
        bool youServe = ServeController.Active && ServeController.Instance.PlayerServing;

        Row(cells, 1, 2, "YOU", sm?.playerSets ?? 0, sm?.playerGames ?? 0, Pts(pp, ap), youServe);
        Row(cells, 1, 11, MatchSides.Opponent, sm?.aiSets ?? 0, sm?.aiGames ?? 0, Pts(ap, pp), !youServe && ServeController.Active);
        LedText.Bake(screenTex, cells, ScreenCols, ScreenRows, dot, Off);
        screenTex.Apply(true);
    }

    void Row(Color32[] cells, int x, int y, string name, int sets, int games, string pts, bool serving)
    {
        if (serving) LedText.Draw(cells, ScreenCols, ScreenRows, "*", x, y, Yellow);
        // name up to 5 letters (YOU / AI / RIVAL), then sets, games, points
        LedText.Draw(cells, ScreenCols, ScreenRows, name, x + 6, y, White);
        LedText.Draw(cells, ScreenCols, ScreenRows, sets.ToString(), x + 37, y, Blue);
        LedText.Draw(cells, ScreenCols, ScreenRows, games.ToString(), x + 44, y, White);
        LedText.Draw(cells, ScreenCols, ScreenRows, pts, x + 51, y, Yellow);
    }

    // ─────────────────────────────────────────
    // Umpire's chair (beside the net, on the west side)
    // ─────────────────────────────────────────

    void BuildUmpireChair()
    {
        var root = new GameObject("Umpire Chair").transform;
        root.SetParent(transform, false);
        root.position = new Vector3(-(DoublesHalfX + 1.5f), 0f, 0f);
        root.rotation = Quaternion.Euler(0f, 90f, 0f); // facing the court

        var frame = Lit(new Color32(36, 52, 80, 255), 0.5f);
        var seat = Lit(Palette.CourtBlue, 0.3f);
        var blazer = Lit(new Color32(20, 30, 52, 255), 0.2f);
        var shirt = Lit(new Color32(230, 235, 245, 255), 0.2f);
        var skin = Lit(new Color32(196, 150, 118, 255), 0.3f);

        const float top = 1.9f;
        foreach (var (lx, lz) in new[] { (-0.45f, -0.45f), (0.45f, -0.45f), (-0.45f, 0.45f), (0.45f, 0.45f) })
            Part(root, PrimitiveType.Cylinder, "Leg", new Vector3(lx, top * 0.5f, lz), new Vector3(0.08f, top * 0.5f, 0.08f), frame);
        for (int i = 1; i <= 5; i++) // ladder rungs at the back
            Part(root, PrimitiveType.Cube, "Rung", new Vector3(0f, i * top / 6f, -0.45f), new Vector3(0.9f, 0.05f, 0.06f), frame);
        Part(root, PrimitiveType.Cube, "Platform", new Vector3(0f, top, 0f), new Vector3(1.05f, 0.08f, 1.05f), frame);
        Part(root, PrimitiveType.Cube, "Seat", new Vector3(0f, top + 0.45f, -0.1f), new Vector3(0.6f, 0.08f, 0.55f), seat);
        Part(root, PrimitiveType.Cube, "Back", new Vector3(0f, top + 0.8f, -0.38f), new Vector3(0.6f, 0.65f, 0.06f), seat);
        Part(root, PrimitiveType.Cube, "Desk", new Vector3(0f, top + 0.7f, 0.42f), new Vector3(0.9f, 0.06f, 0.3f), frame);
        Part(root, PrimitiveType.Cube, "Front Panel", new Vector3(0f, top + 0.35f, 0.55f), new Vector3(1.05f, 0.7f, 0.05f), seat);
        // Pole + parasol shade over the chair
        Part(root, PrimitiveType.Cylinder, "Shade Pole", new Vector3(0f, top + 1.3f, -0.45f), new Vector3(0.05f, 0.6f, 0.05f), frame);
        Part(root, PrimitiveType.Cube, "Shade", new Vector3(0f, top + 1.9f, -0.1f), new Vector3(1.2f, 0.05f, 1.0f), seat);

        // The umpire, seated
        Part(root, PrimitiveType.Cube, "Legs", new Vector3(0f, top + 0.55f, 0.15f), new Vector3(0.4f, 0.14f, 0.45f), blazer);
        Part(root, PrimitiveType.Capsule, "Body", new Vector3(0f, top + 0.88f, -0.12f), new Vector3(0.42f, 0.36f, 0.3f), blazer);
        Part(root, PrimitiveType.Cube, "Shirt", new Vector3(0f, top + 1.0f, 0.02f), new Vector3(0.14f, 0.22f, 0.04f), shirt);
        var head = Part(root, PrimitiveType.Sphere, "Head", new Vector3(0f, top + 1.38f, -0.1f), Vector3.one * 0.24f, skin);
        watchersBuffer.Add(head.transform);
    }

    // ─────────────────────────────────────────
    // Ball kids
    // ─────────────────────────────────────────

    readonly System.Collections.Generic.List<Transform> watchersBuffer = new System.Collections.Generic.List<Transform>();

    void BuildBallKids()
    {
        var kit = Lit(new Color32(124, 77, 255, 255), 0.25f);   // purple kit
        var shorts = Lit(new Color32(30, 34, 60, 255), 0.2f);
        var cap = Lit(Palette.BallYellow, 0.3f);
        var skin = Lit(new Color32(205, 160, 125, 255), 0.3f);

        // Net posts (east side: the umpire has the west) and the four back corners
        var spots = new[] {
            new Vector3(DoublesHalfX + 1.1f, 0f, 0.6f), new Vector3(DoublesHalfX + 1.1f, 0f, -0.6f),
            new Vector3(-(DoublesHalfX + 2.6f), 0f, 1.2f),
            new Vector3(7.6f, 0f, 16.9f), new Vector3(-7.6f, 0f, 16.9f),
            new Vector3(7.6f, 0f, -16.9f), new Vector3(-7.6f, 0f, -16.9f),
        };
        foreach (var p in spots)
        {
            var kid = new GameObject("Ball Kid").transform;
            kid.SetParent(transform, false);
            kid.position = p;
            kid.rotation = Quaternion.LookRotation(new Vector3(-p.x, 0f, -p.z * 0.3f));
            // Crouched, hands on knees: low body, folded legs
            Part(kid, PrimitiveType.Cube, "Legs", new Vector3(0f, 0.25f, 0f), new Vector3(0.34f, 0.5f, 0.3f), shorts);
            Part(kid, PrimitiveType.Capsule, "Body", new Vector3(0f, 0.72f, 0.05f), new Vector3(0.36f, 0.3f, 0.28f), kit).transform.localRotation = Quaternion.Euler(25f, 0f, 0f);
            var head = new GameObject("Head").transform;
            head.SetParent(kid, false);
            head.localPosition = new Vector3(0f, 1.08f, 0.16f);
            Part(head, PrimitiveType.Sphere, "Face", Vector3.zero, Vector3.one * 0.22f, skin);
            Part(head, PrimitiveType.Cube, "Cap", new Vector3(0f, 0.09f, 0.04f), new Vector3(0.23f, 0.07f, 0.28f), cap);
            watchersBuffer.Add(head);
        }
        watchers = watchersBuffer.ToArray();
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    static Material Lit(Color c, float smooth)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }

    static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = Prims.Create(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }
}
