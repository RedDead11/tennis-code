using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Keyboard / gamepad navigation for UI Toolkit menus.
/// Buttons registered with Bind() can be reached with the arrow keys, WASD, the D-pad or the
/// left stick (spatial: it picks the nearest button in the pressed direction), activated with
/// Enter / Space / A, and Cancel (Esc / B) calls onCancel. Mouse clicks keep working as usual.
/// The owner calls Tick() from Update.
/// </summary>
public class UINav
{
    public const string FocusClass = "nav-focus";

    readonly Dictionary<VisualElement, Action> actions = new Dictionary<VisualElement, Action>();

    /// <summary>The element whose registered buttons are currently reachable (the open page).</summary>
    public Func<VisualElement> Scope;
    /// <summary>Button to focus first when a page opens (optional).</summary>
    public Func<VisualElement> DefaultFocus;
    public Action OnCancel;

    VisualElement current;
    VisualElement lastScope;
    Vector2 heldDir;
    float nextRepeat;
    int ignoreUntilFrame;

    /// <summary>Set while something else owns the input (e.g. waiting for a key to rebind).</summary>
    public bool Suspended { get; set; }
    public bool Busy => Suspended || Time.frameCount <= ignoreUntilFrame;

    public void Bind(Button b, Action action)
    {
        if (b == null) return;
        actions[b] = action;
        b.clicked += action;
        b.clicked += UISound.Click;
        b.RegisterCallback<PointerEnterEvent>(_ => SetCurrent(b));
    }

    /// <summary>Ignore input for the next few frames (e.g. the key that just closed a page).</summary>
    public void IgnoreInputFor(int frames = 2) => ignoreUntilFrame = Time.frameCount + frames;

    public void Tick()
    {
        if (Busy) return;
        var scope = Scope?.Invoke();
        if (scope == null) return;

        if (scope != lastScope)
        {
            lastScope = scope;
            SetCurrent(null);
        }

        if (GameInput.Cancel.WasPressedThisFrame())
        {
            OnCancel?.Invoke();
            return;
        }

        // Typing in a text box (the join code): letters like W/A/S/D and Space are text, not navigation
        var focused = scope.panel?.focusController?.focusedElement as VisualElement;
        if (focused != null && (focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null)) return;

        Vector2 v = GameInput.Navigate.ReadValue<Vector2>();
        Vector2 dir = v.magnitude > 0.5f ? Quantize(v) : Vector2.zero;
        if (dir != Vector2.zero)
        {
            float now = Time.unscaledTime;
            if (dir != heldDir) { Step(scope, dir); nextRepeat = now + 0.38f; }
            else if (now >= nextRepeat) { Step(scope, dir); nextRepeat = now + 0.11f; }
        }
        heldDir = dir;

        if (GameInput.Submit.WasPressedThisFrame())
        {
            EnsureCurrent(scope);
            if (current != null && actions.TryGetValue(current, out var a))
            {
                UIFx_Press(current);
                UISound.Click();
                a?.Invoke();
            }
        }
    }

    // ─────────────────────────────────────────
    // Focus
    // ─────────────────────────────────────────

    void SetCurrent(VisualElement e)
    {
        current?.RemoveFromClassList(FocusClass);
        current = e;
        current?.AddToClassList(FocusClass);
    }

    void EnsureCurrent(VisualElement scope)
    {
        var list = Candidates(scope);
        if (current != null && list.Contains(current)) return;
        var preferred = DefaultFocus?.Invoke();
        SetCurrent(preferred != null && list.Contains(preferred) ? preferred : (list.Count > 0 ? list[0] : null));
    }

    void Step(VisualElement scope, Vector2 dir)
    {
        var list = Candidates(scope);
        if (current == null || !list.Contains(current)) { EnsureCurrent(scope); return; }

        Vector2 from = current.worldBound.center;
        Vector2 screenDir = new Vector2(dir.x, -dir.y); // UI y grows downward
        VisualElement best = null;
        float bestScore = float.MaxValue;

        foreach (var c in list)
        {
            if (c == current) continue;
            Vector2 d = c.worldBound.center - from;
            float along = Vector2.Dot(d, screenDir);
            if (along <= 1f) continue;
            float across = Mathf.Abs(screenDir.x * d.y - screenDir.y * d.x);
            float score = along + across * 2.5f;
            if (score < bestScore) { bestScore = score; best = c; }
        }

        if (best != null) SetCurrent(best);
    }

    List<VisualElement> Candidates(VisualElement scope)
    {
        var list = new List<VisualElement>();
        foreach (var kv in actions)
            if (IsReachable(kv.Key, scope)) list.Add(kv.Key);
        return list;
    }

    static bool IsReachable(VisualElement e, VisualElement scope)
    {
        if (e.panel == null || !e.enabledInHierarchy) return false;
        Rect r = e.worldBound;
        if (r.width < 2f || r.height < 2f) return false;

        bool inside = false;
        for (var p = e; p != null; p = p.parent)
        {
            if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return false;
            if (p == scope) { inside = true; break; }
        }
        return inside;
    }

    static Vector2 Quantize(Vector2 v) =>
        Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2(Mathf.Sign(v.x), 0) : new Vector2(0, Mathf.Sign(v.y));

    // Small press bounce so keyboard/gamepad presses feel like clicks
    static void UIFx_Press(VisualElement e)
    {
        UITween.Punch(e, -0.06f, 0.25f);
    }
}
