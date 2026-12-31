using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Small DOTween helpers for UI Toolkit elements. Each element has separate "channels"
/// (opacity, scale, left, translateY...) so starting a new fade kills the old fade only,
/// the same way DOKill worked per component in the uGUI version.
/// </summary>
public static class UITween
{
    static readonly Dictionary<(VisualElement, string), Tween> active = new Dictionary<(VisualElement, string), Tween>();

    public static Tween Run(VisualElement el, string channel, Tween tween)
    {
        Kill(el, channel);
        var key = (el, channel);
        active[key] = tween;
        tween.OnKill(() =>
        {
            if (active.TryGetValue(key, out var current) && current == tween)
                active.Remove(key);
        });
        return tween;
    }

    public static void Kill(VisualElement el, string channel)
    {
        if (active.TryGetValue((el, channel), out var old))
        {
            active.Remove((el, channel));
            if (old.IsActive()) old.Kill();
        }
    }

    public static void KillAll(VisualElement el)
    {
        Kill(el, "opacity");
        Kill(el, "scale");
        Kill(el, "left");
        Kill(el, "translateY");
        Kill(el, "translateX");
    }

    // ---------- Setters (inline styles are used only for animated values) ----------

    public static void SetOpacity(VisualElement el, float v) => el.style.opacity = v;
    public static void SetScale(VisualElement el, float v) => el.style.scale = new Scale(new Vector2(v, v));
    public static void SetTranslateY(VisualElement el, float y) => el.style.translate = new Translate(0, y);

    // Getters prefer the inline value we set ourselves: resolvedStyle only catches up
    // on the next layout pass, so it is stale right after a Set* call.
    static float GetOpacity(VisualElement el) =>
        el.style.opacity.keyword == StyleKeyword.Undefined ? el.style.opacity.value : el.resolvedStyle.opacity;

    static float GetScale(VisualElement el) =>
        el.style.scale.keyword == StyleKeyword.Undefined ? el.style.scale.value.value.x : el.resolvedStyle.scale.value.x;

    static float GetTranslateY(VisualElement el) =>
        el.style.translate.keyword == StyleKeyword.Undefined ? el.style.translate.value.y.value : el.resolvedStyle.translate.y;

    static float GetLeft(VisualElement el) =>
        el.style.left.keyword == StyleKeyword.Undefined ? el.style.left.value.value : el.resolvedStyle.left;

    // ---------- Tweens ----------

    public static Tween Fade(VisualElement el, float to, float duration) =>
        Run(el, "opacity", DOTween.To(() => GetOpacity(el), v => SetOpacity(el, v), to, duration));

    public static Tween ScaleTo(VisualElement el, float to, float duration) =>
        Run(el, "scale", DOTween.To(() => GetScale(el), v => SetScale(el, v), to, duration));

    public static Tween LeftTo(VisualElement el, float to, float duration) =>
        Run(el, "left", DOTween.To(() => GetLeft(el), v => el.style.left = v, to, duration));

    public static void SetTranslateX(VisualElement el, float x) => el.style.translate = new Translate(x, 0);

    static float GetTranslateX(VisualElement el) =>
        el.style.translate.keyword == StyleKeyword.Undefined ? el.style.translate.value.x.value : el.resolvedStyle.translate.x;

    public static Tween TranslateXTo(VisualElement el, float to, float duration) =>
        Run(el, "translateX", DOTween.To(() => GetTranslateX(el), v => SetTranslateX(el, v), to, duration));

    public static Tween TranslateYTo(VisualElement el, float to, float duration) =>
        Run(el, "translateY", DOTween.To(() => GetTranslateY(el), v => SetTranslateY(el, v), to, duration));

    /// <summary>Shrink a little, overshoot, settle back to 1 (NavBar selected-button pop).</summary>
    public static Tween Pop(VisualElement el, float multiplier, float duration, Ease settleEase)
    {
        SetScale(el, 0.92f);
        var s = DOTween.Sequence();
        s.Append(DOTween.To(() => GetScale(el), v => SetScale(el, v), multiplier, duration * 0.45f).SetEase(Ease.OutQuad));
        s.Append(DOTween.To(() => GetScale(el), v => SetScale(el, v), 1f, duration * 0.55f).SetEase(settleEase));
        return Run(el, "scale", s);
    }

    /// <summary>Same feel as RectTransform.DOPunchScale(Vector3.one * strength, 0.3f, 5, 0.6f).</summary>
    public static Tween Punch(VisualElement el, float strength, float duration = 0.3f)
    {
        SetScale(el, 1f);
        var proxy = Vector3.one;
        var t = DOTween.Punch(() => proxy, v => { proxy = v; SetScale(el, v.x); }, Vector3.one * strength, duration, 5, 0.6f);
        return Run(el, "scale", t);
    }
}
