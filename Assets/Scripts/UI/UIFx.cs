using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Reusable "premium feel" effects for UI Toolkit, built on DOTween:
///   - Shine:      a soft light streak that sweeps across a button every few seconds
///   - Shimmer:    moving highlight on an image placeholder while the picture loads
///   - Burst:      little particles + a ring flying out of an element (celebrations)
///   - StaggerIn:  items slide up and fade in one after another
///   - PressFeel:  every button shrinks slightly while held and springs back on release
/// Textures are generated in code (USS can't draw gradients), so there are no extra image files.
/// </summary>
public static class UIFx
{
    // ---------- Generated textures ----------

    static Texture2D band;
    static Texture2D dot;

    /// <summary>White horizontal band, transparent at both edges (for shine/shimmer).</summary>
    static Texture2D Band
    {
        get
        {
            if (band != null) return band;
            const int w = 128;
            band = new Texture2D(w, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FxBand" };
            for (int x = 0; x < w; x++)
            {
                float t = Mathf.Sin(Mathf.PI * x / (w - 1));
                var c = new Color(1f, 1f, 1f, t * t);
                band.SetPixel(x, 0, c);
                band.SetPixel(x, 1, c);
            }
            band.Apply();
            return band;
        }
    }

    /// <summary>Soft white dot (for particles).</summary>
    static Texture2D Dot
    {
        get
        {
            if (dot != null) return dot;
            const int s = 32;
            dot = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FxDot" };
            float r = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r)) / r;
                float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.55f, 1f, d));
                dot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            dot.Apply();
            return dot;
        }
    }

    static VisualElement MakeBand(float alpha)
    {
        var e = new VisualElement { pickingMode = PickingMode.Ignore };
        e.style.position = Position.Absolute;
        e.style.backgroundImage = new StyleBackground(Band);
        e.style.unityBackgroundImageTintColor = new Color(1f, 1f, 1f, alpha);
        e.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));   // stretch: keep the soft edges
        return e;
    }

    // ---------- Shine (sweeping light streak) ----------

    /// <summary>
    /// Sweeps a diagonal light streak across <paramref name="host"/> every <paramref name="every"/> seconds.
    /// Kill the returned tween to stop it.
    /// </summary>
    public static Tween Shine(VisualElement host, float every = 3f, float delay = 1f, float alpha = 0.45f)
    {
        StopShine(host);
        host.style.overflow = Overflow.Hidden;
        var streak = MakeBand(alpha);
        streak.name = "fx-shine";
        streak.style.top = Length.Percent(-60);
        streak.style.height = Length.Percent(220);
        streak.style.width = Length.Percent(28);
        streak.style.rotate = new Rotate(new Angle(20f, AngleUnit.Degree));
        streak.style.left = Length.Percent(-40);
        host.Add(streak);

        float x = -40f;
        var seq = DOTween.Sequence();
        seq.AppendInterval(delay);
        seq.AppendCallback(() => x = -40f);
        seq.Append(DOTween.To(() => x, v => { x = v; streak.style.left = Length.Percent(v); }, 115f, 0.85f).SetEase(Ease.InOutSine));
        seq.AppendInterval(Mathf.Max(0f, every - delay));
        seq.SetLoops(-1);
        return UITween.Run(host, "shine", seq);
    }

    public static void StopShine(VisualElement host)
    {
        UITween.Kill(host, "shine");
        host.Q("fx-shine")?.RemoveFromHierarchy();
    }

    // ---------- Shimmer (loading placeholder) ----------

    const string ShimmerName = "fx-shimmer";

    /// <summary>Moving highlight over an image placeholder. Safe to call repeatedly.</summary>
    public static void StartShimmer(VisualElement target)
    {
        if (target == null || target.Q(ShimmerName) != null) return;
        target.style.overflow = Overflow.Hidden;

        var band = MakeBand(0.09f);
        band.name = ShimmerName;
        band.style.top = 0;
        band.style.bottom = 0;
        band.style.width = Length.Percent(60);
        band.style.left = Length.Percent(-60);
        target.Insert(0, band);

        float x = -60f;
        var seq = DOTween.Sequence();
        seq.Append(DOTween.To(() => x, v => { x = v; band.style.left = Length.Percent(v); }, 110f, 1.1f).SetEase(Ease.InOutSine));
        seq.AppendInterval(0.2f);
        seq.OnStepComplete(() => x = -60f);
        seq.SetLoops(-1);
        UITween.Run(band, "shimmer", seq);

        // A placeholder that leaves the screen for good must not keep a tween running
        band.RegisterCallback<DetachFromPanelEvent>(_ => UITween.Kill(band, "shimmer"));
    }

    public static void StopShimmer(VisualElement target)
    {
        var band = target?.Q(ShimmerName);
        if (band == null) return;
        UITween.Kill(band, "shimmer");
        band.RemoveFromHierarchy();
    }

    // ---------- Burst (celebration particles) ----------

    /// <summary>
    /// Particles and a ring fly out from the centre of <paramref name="origin"/>, drawn on
    /// <paramref name="layer"/> (a full-screen, non-clipping overlay).
    /// </summary>
    public static void Burst(VisualElement origin, VisualElement layer, Color[] colors, int count = 14,
        float distance = 140f, float ringSize = 220f)
    {
        if (origin == null || layer == null || origin.panel == null) return;
        Vector2 c = layer.WorldToLocal(origin.worldBound.center);

        // Ring
        var ring = new VisualElement { pickingMode = PickingMode.Ignore };
        ring.style.position = Position.Absolute;
        ring.style.width = ringSize;
        ring.style.height = ringSize;
        ring.style.left = c.x - ringSize * 0.5f;
        ring.style.top = c.y - ringSize * 0.5f;
        SetRadius(ring, ringSize * 0.5f);
        SetBorder(ring, 6f, colors[0]);
        layer.Add(ring);
        UITween.SetScale(ring, 0.2f);
        UITween.SetOpacity(ring, 0.9f);
        UITween.ScaleTo(ring, 1f, 0.5f).SetEase(Ease.OutCubic);
        UITween.Fade(ring, 0f, 0.5f).SetEase(Ease.InQuad).OnComplete(ring.RemoveFromHierarchy);

        // Particles
        for (int i = 0; i < count; i++)
        {
            float size = Random.Range(12f, 26f);
            var p = new VisualElement { pickingMode = PickingMode.Ignore };
            p.style.position = Position.Absolute;
            p.style.width = size;
            p.style.height = size;
            p.style.left = c.x - size * 0.5f;
            p.style.top = c.y - size * 0.5f;
            p.style.backgroundImage = new StyleBackground(Dot);
            p.style.unityBackgroundImageTintColor = colors[i % colors.Length];
            layer.Add(p);

            float angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            float dist = distance * Random.Range(0.6f, 1.15f);
            Vector2 to = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;
            float dur = Random.Range(0.5f, 0.75f);

            Vector2 pos = Vector2.zero;
            DOTween.To(() => pos, v => { pos = v; p.style.translate = new Translate(v.x, v.y); }, to, dur)
                .SetEase(Ease.OutCubic);
            UITween.SetScale(p, 1f);
            UITween.ScaleTo(p, 0.3f, dur).SetEase(Ease.InQuad);
            UITween.Fade(p, 0f, dur * 0.6f).SetDelay(dur * 0.4f).OnComplete(p.RemoveFromHierarchy);
        }
    }

    static void SetRadius(VisualElement e, float r)
    {
        e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
        e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
    }

    static void SetBorder(VisualElement e, float w, Color c)
    {
        e.style.borderTopWidth = w; e.style.borderBottomWidth = w;
        e.style.borderLeftWidth = w; e.style.borderRightWidth = w;
        e.style.borderTopColor = c; e.style.borderBottomColor = c;
        e.style.borderLeftColor = c; e.style.borderRightColor = c;
    }

    // ---------- Stagger in ----------

    /// <summary>Items slide up a little and fade in, one after another.</summary>
    public static void StaggerIn(IList<VisualElement> items, float step = 0.06f, float startDelay = 0f,
        float offsetY = 60f, int maxAnimated = 10)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var e = items[i];
            if (e == null) continue;
            if (i >= maxAnimated)
            {
                // The rest (off screen anyway) just appear
                UITween.Kill(e, "opacity");
                UITween.Kill(e, "translateY");
                UITween.SetOpacity(e, 1f);
                UITween.SetTranslateY(e, 0f);
                continue;
            }
            float delay = startDelay + i * step;
            UITween.SetOpacity(e, 0f);
            UITween.SetTranslateY(e, offsetY);
            UITween.Fade(e, 1f, 0.35f).SetDelay(delay).SetEase(Ease.OutQuad);
            UITween.TranslateYTo(e, 0f, 0.5f).SetDelay(delay).SetEase(Ease.OutCubic);
        }
    }

    // ---------- Press feel ----------

    public const string NoPressClass = "no-press";
    const float PressedScale = 0.96f;

    /// <summary>
    /// One handler on the root gives every Button (including ones created later) the same feel:
    /// shrink while held, spring back on release. Buttons with the "no-press" class are skipped.
    /// </summary>
    public static void InstallPressFeel(VisualElement root)
    {
        VisualElement pressed = null;
        Vector2 start = Vector2.zero;

        void Release()
        {
            if (pressed == null) return;
            var e = pressed;
            pressed = null;
            UITween.ScaleTo(e, 1f, 0.35f).SetEase(Ease.OutBack);
        }

        // A Button captures the pointer while held, so its release events may only reach the
        // button itself: listen there too (registered once per button).
        var hooked = new HashSet<VisualElement>();
        void Hook(VisualElement b)
        {
            if (!hooked.Add(b)) return;
            b.RegisterCallback<PointerUpEvent>(_ => { if (pressed == b) Release(); });
            b.RegisterCallback<PointerCaptureOutEvent>(_ => { if (pressed == b) Release(); });
            b.RegisterCallback<PointerCancelEvent>(_ => { if (pressed == b) Release(); });
            b.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (pressed == b && ((Vector2)e.position - start).sqrMagnitude > 30f * 30f) Release();
            });
            b.RegisterCallback<DetachFromPanelEvent>(_ => { hooked.Remove(b); if (pressed == b) pressed = null; });
        }

        root.RegisterCallback<PointerDownEvent>(evt =>
        {
            var b = FindPressable(evt.target as VisualElement, root);
            if (b == null) return;
            Release();
            Hook(b);
            pressed = b;
            start = evt.position;
            UITween.ScaleTo(b, PressedScale, 0.12f).SetEase(Ease.OutQuad);
        }, TrickleDown.TrickleDown);

        // Finger moved (scrolling): let go of the button
        root.RegisterCallback<PointerMoveEvent>(evt =>
        {
            if (pressed != null && ((Vector2)evt.position - start).sqrMagnitude > 30f * 30f) Release();
        }, TrickleDown.TrickleDown);
        root.RegisterCallback<PointerUpEvent>(_ => Release(), TrickleDown.TrickleDown);
        root.RegisterCallback<PointerCancelEvent>(_ => Release(), TrickleDown.TrickleDown);
    }

    static VisualElement FindPressable(VisualElement e, VisualElement stop)
    {
        for (; e != null && e != stop; e = e.parent)
        {
            if (e is Button)
            {
                if (!e.enabledInHierarchy || e.ClassListContains(NoPressClass)) return null;
                return e;
            }
        }
        return null;
    }
}
