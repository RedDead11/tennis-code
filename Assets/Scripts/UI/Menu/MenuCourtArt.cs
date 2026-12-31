using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Menu backdrop: a hard court drawn in perspective with Painter2D, plus a ball that
/// plays an endless rally across it (with a ground shadow and a short trail).
/// Court space: u = -1..1 across (doubles sidelines), v = 0 (near baseline) .. 1 (far
/// baseline), h = height above the court.
/// </summary>
public class MenuCourtArt : VisualElement
{
    // Real court proportions (metres): 10.97 wide, 23.77 long, service line 6.40 from net
    const float SINGLES_U = 8.23f / 10.97f;
    const float NEAR_SERVICE_V = (11.885f - 6.40f) / 23.77f;
    const float FAR_SERVICE_V = 1f - NEAR_SERVICE_V;
    const float NET_H = 0.11f;

    const float Z_NEAR = 1f;
    const float Z_FAR = 2.5f;

    static readonly Color Surround = new Color32(20, 52, 92, 255);
    static readonly Color CourtBlue = new Color32(30, 86, 148, 255);
    static readonly Color LineColor = new Color32(222, 232, 244, 255);
    static readonly Color NetColor = new Color32(14, 24, 40, 255);
    static readonly Color NetMesh = new Color32(40, 58, 86, 255);
    static readonly Color BallYellow = new Color32(214, 240, 60, 255);

    readonly VisualElement ball;
    readonly VisualElement shadow;
    readonly VisualElement[] trail = new VisualElement[7];
    readonly Vector2[] trailPos = new Vector2[7];
    readonly float[] trailSize = new float[7];

    // Current shot: from hit point A, bounce at B, carry on to hit point C
    Vector3 shotA, shotB, shotC;
    float shotPeak, carryPeak, shotTime, carryTime, t;
    bool towardFar = true;

    public MenuCourtArt()
    {
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = 0; style.top = 0; style.right = 0; style.bottom = 0;

        generateVisualContent += DrawCourt;
        RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());

        shadow = MakeDot(new Color32(8, 20, 38, 255));
        for (int i = 0; i < trail.Length; i++)
        {
            // Trail fades toward the court colour (opaque, no alpha blending needed)
            float k = (i + 1f) / (trail.Length + 1f);
            trail[i] = MakeDot(Color.Lerp(BallYellow, CourtBlue, 0.25f + 0.7f * k));
        }
        ball = MakeDot(BallYellow);

        NewShot(new Vector3(-0.3f, 0.06f, 0.1f));
        schedule.Execute(Tick).Every(16);
    }

    VisualElement MakeDot(Color c)
    {
        var e = new VisualElement { pickingMode = PickingMode.Ignore };
        e.style.position = Position.Absolute;
        e.style.backgroundColor = c;
        Add(e);
        return e;
    }

    // ─────────────────────────────────────────
    // Projection
    // ─────────────────────────────────────────

    Vector2 Project(float u, float v, float h = 0f)
    {
        Rect r = contentRect;
        float z = Mathf.Lerp(Z_NEAR, Z_FAR, v);
        float s = 1f / z;
        float horizon = r.height * 0.12f;
        float nearY = r.height * 0.97f;
        float cx = r.width * 0.665f;
        float halfW = r.width * 0.33f;
        float y = horizon + (nearY - horizon) * s - h * r.height * 0.55f * s;
        return new Vector2(cx + u * halfW * s, y);
    }

    float ScaleAt(float v) => 1f / Mathf.Lerp(Z_NEAR, Z_FAR, v);

    // ─────────────────────────────────────────
    // Court drawing
    // ─────────────────────────────────────────

    void DrawCourt(MeshGenerationContext mgc)
    {
        if (contentRect.width < 10f) return;
        var p = mgc.painter2D;

        FillQuad(p, Surround, -1.45f, 1.45f, -0.2f, 1.13f);
        FillQuad(p, CourtBlue, -1f, 1f, 0f, 1f);

        p.strokeColor = LineColor;
        p.lineCap = LineCap.Butt;

        // Baselines, sidelines (doubles + singles), service lines, centre line
        Line(p, -1f, 0f, 1f, 0f);
        Line(p, -1f, 1f, 1f, 1f);
        Line(p, -1f, 0f, -1f, 1f);
        Line(p, 1f, 0f, 1f, 1f);
        Line(p, -SINGLES_U, 0f, -SINGLES_U, 1f);
        Line(p, SINGLES_U, 0f, SINGLES_U, 1f);
        Line(p, -SINGLES_U, NEAR_SERVICE_V, SINGLES_U, NEAR_SERVICE_V);
        Line(p, -SINGLES_U, FAR_SERVICE_V, SINGLES_U, FAR_SERVICE_V);
        Line(p, 0f, NEAR_SERVICE_V, 0f, FAR_SERVICE_V);
        Line(p, 0f, 0f, 0f, 0.025f);
        Line(p, 0f, 1f, 0f, 0.975f);

        DrawNet(p);
    }

    void FillQuad(Painter2D p, Color c, float u0, float u1, float v0, float v1)
    {
        p.fillColor = c;
        p.BeginPath();
        p.MoveTo(Project(u0, v0));
        p.LineTo(Project(u1, v0));
        p.LineTo(Project(u1, v1));
        p.LineTo(Project(u0, v1));
        p.ClosePath();
        p.Fill();
    }

    void Line(Painter2D p, float u0, float v0, float u1, float v1)
    {
        float s = ScaleAt((v0 + v1) * 0.5f);
        p.lineWidth = Mathf.Max(1.2f, contentRect.height * 0.0055f * s);
        p.BeginPath();
        p.MoveTo(Project(u0, v0));
        p.LineTo(Project(u1, v1));
        p.Stroke();
    }

    void DrawNet(Painter2D p)
    {
        const float v = 0.5f, w = 1.12f;

        p.fillColor = NetColor;
        p.BeginPath();
        p.MoveTo(Project(-w, v));
        p.LineTo(Project(w, v));
        p.LineTo(Project(w, v, NET_H));
        p.LineTo(Project(-w, v, NET_H));
        p.ClosePath();
        p.Fill();

        // Mesh: a few vertical strands
        p.strokeColor = NetMesh;
        p.lineWidth = 1.2f;
        for (float u = -w + 0.08f; u < w; u += 0.08f)
        {
            p.BeginPath();
            p.MoveTo(Project(u, v, 0.005f));
            p.LineTo(Project(u, v, NET_H - 0.01f));
            p.Stroke();
        }

        // White tape + posts
        p.strokeColor = LineColor;
        p.lineWidth = Mathf.Max(2f, contentRect.height * 0.006f * ScaleAt(v));
        p.BeginPath();
        p.MoveTo(Project(-w, v, NET_H));
        p.LineTo(Project(w, v, NET_H));
        p.Stroke();

        p.strokeColor = new Color32(150, 165, 190, 255);
        p.lineWidth = Mathf.Max(3f, contentRect.height * 0.008f * ScaleAt(v));
        foreach (float u in new[] { -w, w })
        {
            p.BeginPath();
            p.MoveTo(Project(u, v));
            p.LineTo(Project(u, v, NET_H * 1.08f));
            p.Stroke();
        }
    }

    // ─────────────────────────────────────────
    // Rally
    // ─────────────────────────────────────────

    void NewShot(Vector3 from)
    {
        shotA = from;
        if (towardFar)
        {
            shotB = new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.66f, 0.9f), 0f);
            shotC = new Vector3(shotB.x + Random.Range(-0.25f, 0.25f), Random.Range(0.97f, 1.07f), 0.07f);
        }
        else
        {
            shotB = new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.12f, 0.34f), 0f);
            shotC = new Vector3(shotB.x + Random.Range(-0.25f, 0.25f), Random.Range(-0.08f, 0.04f), 0.07f);
        }
        shotPeak = Random.Range(0.16f, 0.3f);
        carryPeak = shotPeak * 0.45f;
        shotTime = Random.Range(0.95f, 1.25f);
        carryTime = shotTime * 0.38f;
        t = 0f;
    }

    void Tick(TimerState ts)
    {
        if (contentRect.width < 10f) return;

        t += Mathf.Min(ts.deltaTime / 1000f, 0.05f);

        Vector3 pos; // (u, v, h)
        if (t < shotTime)
        {
            float k = t / shotTime;
            pos = Vector3.Lerp(shotA, shotB, k);
            pos.z = Mathf.Lerp(shotA.z, 0f, k) + 4f * shotPeak * k * (1f - k);
        }
        else if (t < shotTime + carryTime)
        {
            float k = (t - shotTime) / carryTime;
            pos = Vector3.Lerp(shotB, shotC, k);
            pos.z = Mathf.Lerp(0f, shotC.z, k) + 4f * carryPeak * k * (1f - k);
        }
        else
        {
            towardFar = !towardFar;
            NewShot(shotC);
            pos = shotC;
        }

        float s = ScaleAt(pos.y);
        float size = contentRect.height * 0.034f * s;
        Vector2 screen = Project(pos.x, pos.y, pos.z);
        Vector2 ground = Project(pos.x, pos.y);

        // Trail (shift history)
        for (int i = trail.Length - 1; i > 0; i--)
        {
            trailPos[i] = trailPos[i - 1];
            trailSize[i] = trailSize[i - 1];
        }
        trailPos[0] = screen;
        trailSize[0] = size;
        for (int i = 0; i < trail.Length; i++)
            Place(trail[i], trailPos[i], trailSize[i] * (1f - 0.1f * (i + 1)));

        Place(ball, screen, size);

        float shadowW = size * Mathf.Lerp(1.25f, 0.8f, Mathf.Clamp01(pos.z * 3f));
        Place(shadow, ground, shadowW, shadowW * 0.38f);
    }

    static void Place(VisualElement e, Vector2 center, float w, float h = -1f)
    {
        if (h < 0f) h = w;
        e.style.left = center.x - w * 0.5f;
        e.style.top = center.y - h * 0.5f;
        e.style.width = w;
        e.style.height = h;
        var r = new Length(50, LengthUnit.Percent); // circle, or ellipse for the shadow
        e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
        e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
    }
}
