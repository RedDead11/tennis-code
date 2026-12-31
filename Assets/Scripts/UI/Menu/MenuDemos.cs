using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Little live illustrations for the Controls page:
///   ShotArc  - side view of each shot's flight over the net (arc height matches PlayerHit)
///   AimDemo  - top-down court where the target wanders the way WASD aims a charged shot
/// They draw into elements that already exist in Menu.uxml.
/// </summary>
public static class MenuDemos
{
    static readonly Color Ground = new Color32(44, 62, 92, 255);
    static readonly Color NetC = new Color32(150, 165, 190, 255);
    static readonly Color Line = new Color32(70, 95, 135, 255);
    static readonly Color CourtC = new Color32(24, 62, 108, 255);
    static readonly Color Yellow = new Color32(214, 240, 60, 255);
    static readonly Color Player = new Color32(238, 243, 250, 255);

    // ─────────────────────────────────────────
    // Shot arc icon
    // ─────────────────────────────────────────

    /// <param name="height01">0 = skims the net, 1 = sky-high lob.</param>
    /// <param name="bounceAt01">Where the ball lands, as a fraction of the width.</param>
    /// <param name="kick01">How high it jumps off the bounce (topspin kicks, slice stays low).</param>
    /// <param name="peakAt01">Where along the flight the peak sits: early = dips (topspin), late = floats (slice).</param>
    public static void ShotArc(VisualElement el, Color color, float height01, float bounceAt01, float kick01 = 0.25f, float peakAt01 = 0.5f)
    {
        if (el == null) return;

        float progress = 0f; // animates the ball along the arc
        el.generateVisualContent += mgc =>
        {
            Rect r = el.contentRect;
            if (r.width < 4f) return;
            var p = mgc.painter2D;

            float groundY = r.height - 6f;
            float netX = r.width * 0.45f;
            float startX = 8f, endX = r.width * bounceAt01;
            float startY = groundY - r.height * 0.18f;
            // Low shots barely clear the net post; the lob nearly touches the top
            float peakY = Mathf.Lerp(groundY - r.height * 0.36f, 3f, height01 * height01 * 0.6f + height01 * 0.4f);

            // Ground + net
            p.lineCap = LineCap.Round;
            p.strokeColor = Ground;
            p.lineWidth = 3f;
            p.BeginPath(); p.MoveTo(new Vector2(0, groundY)); p.LineTo(new Vector2(r.width, groundY)); p.Stroke();
            p.strokeColor = NetC;
            p.lineWidth = 3f;
            p.BeginPath(); p.MoveTo(new Vector2(netX, groundY)); p.LineTo(new Vector2(netX, groundY - r.height * 0.3f)); p.Stroke();

            // Flight path (quadratic: start -> control -> landing)
            Vector2 a = new Vector2(startX, startY);
            Vector2 c = new Vector2(Mathf.Lerp(startX, endX, peakAt01), 2f * peakY - (startY + groundY) * 0.5f);
            Vector2 b = new Vector2(endX, groundY);
            p.strokeColor = color;
            p.lineWidth = 3.5f;
            p.BeginPath(); p.MoveTo(a); p.QuadraticCurveTo(c, b); p.Stroke();

            // After the bounce: a short hop whose height shows the kick
            Vector2 k2 = new Vector2(r.width - 2f, groundY - r.height * 0.1f);
            Vector2 kc = new Vector2((b.x + k2.x) * 0.5f, groundY - r.height * (0.15f + 1.3f * kick01));
            p.lineWidth = 2.5f;
            p.BeginPath(); p.MoveTo(b); p.QuadraticCurveTo(kc, k2); p.Stroke();

            // Ball travelling along the flight, then the hop
            Vector2 pos;
            if (progress <= 1f)
            {
                float t = progress;
                pos = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;
            }
            else
            {
                float t = Mathf.Min((progress - 1f) / 0.35f, 1f); // rests at the end during the pause
                pos = (1 - t) * (1 - t) * b + 2 * (1 - t) * t * kc + t * t * k2;
            }
            p.fillColor = Yellow;
            p.BeginPath(); p.Arc(pos, 6f, 0f, 360f); p.Fill();
        };

        el.schedule.Execute(ts =>
        {
            progress += ts.deltaTime / 1000f / 1.4f;
            if (progress > 1.6f) progress = 0f; // flight, hop, short pause
            el.MarkDirtyRepaint();
        }).Every(16);
    }

    // ─────────────────────────────────────────
    // Aim demo
    // ─────────────────────────────────────────

    public static void AimDemo(VisualElement el)
    {
        if (el == null) return;

        float time = 0f;
        el.generateVisualContent += mgc =>
        {
            Rect r = el.contentRect;
            if (r.width < 10f) return;
            var p = mgc.painter2D;

            // Court seen from above, your side at the bottom
            float w = r.width * 0.62f, h = r.height * 0.86f;
            float x0 = (r.width - w) * 0.5f, y0 = (r.height - h) * 0.5f;
            float midY = y0 + h * 0.5f;

            p.fillColor = CourtC;
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0)); p.LineTo(new Vector2(x0 + w, y0));
            p.LineTo(new Vector2(x0 + w, y0 + h)); p.LineTo(new Vector2(x0, y0 + h));
            p.ClosePath(); p.Fill();

            p.strokeColor = Line;
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0)); p.LineTo(new Vector2(x0 + w, y0));
            p.LineTo(new Vector2(x0 + w, y0 + h)); p.LineTo(new Vector2(x0, y0 + h));
            p.ClosePath(); p.Stroke();

            p.strokeColor = NetC;
            p.lineWidth = 3f;
            p.BeginPath(); p.MoveTo(new Vector2(x0 - 6, midY)); p.LineTo(new Vector2(x0 + w + 6, midY)); p.Stroke();

            // Target wanders over the opponent's half (like holding WASD)
            float tx = x0 + w * (0.5f + 0.36f * Mathf.Sin(time * 1.1f));
            float ty = y0 + h * (0.24f + 0.13f * Mathf.Sin(time * 1.7f + 1f)); // stays beyond the net
            Vector2 target = new Vector2(tx, ty);
            Vector2 player = new Vector2(x0 + w * 0.5f, y0 + h * 0.86f);

            // Dotted aim line
            p.strokeColor = Yellow;
            p.lineWidth = 2.5f;
            const int dashes = 12;
            for (int i = 0; i < dashes; i += 2)
            {
                p.BeginPath();
                p.MoveTo(Vector2.Lerp(player, target, i / (float)dashes));
                p.LineTo(Vector2.Lerp(player, target, (i + 1) / (float)dashes));
                p.Stroke();
            }

            // Landing marker rings + player
            p.lineWidth = 3f;
            p.BeginPath(); p.Arc(target, 11f, 0f, 360f); p.Stroke();
            p.fillColor = Yellow;
            p.BeginPath(); p.Arc(target, 4f, 0f, 360f); p.Fill();
            p.fillColor = Player;
            p.BeginPath(); p.Arc(player, 8f, 0f, 360f); p.Fill();
        };

        el.schedule.Execute(ts =>
        {
            time += ts.deltaTime / 1000f;
            el.MarkDirtyRepaint();
        }).Every(16);
    }
}
