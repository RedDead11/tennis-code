using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// "Controls" card: every rebindable action with its keyboard and controller binding.
/// Select a binding, press the new key/button, done. Escape cancels. A key that is already
/// used by another action is swapped, so two actions never share one key.
/// Shared by the main menu and the pause menu; styles live in Menu.uss.
/// </summary>
public class RebindPanel
{
    public VisualElement Root { get; }
    public Button BackButton { get; }

    readonly UINav nav;
    readonly List<Action> refreshers = new List<Action>();
    readonly List<(InputAction action, int index)> rebindable = new List<(InputAction, int)>();
    readonly Label hint;
    InputActionRebindingExtensions.RebindingOperation operation;

    public RebindPanel(UINav nav, Action onBack)
    {
        this.nav = nav;
        GameInput.EnsureBuilt();

        Root = new VisualElement();
        Root.AddToClassList("card");
        Root.AddToClassList("card--rebind");

        // Header
        var header = Add(Root, "card__header");
        var titles = new VisualElement();
        titles.Add(MakeLabel("SETTINGS", "card__eyebrow"));
        titles.Add(MakeLabel("Controls", "card__title"));
        header.Add(titles);
        BackButton = new Button();
        BackButton.AddToClassList("close-btn");
        BackButton.Add(MakeLabel("ESC", "key", "key--small"));
        BackButton.Add(MakeLabel("Back", "close-btn__text"));
        header.Add(BackButton);
        nav.Bind(BackButton, onBack);

        // Column titles
        var cols = Add(Root, "bind-row", "bind-row--head");
        cols.Add(MakeLabel("ACTION", "bind-row__name", "bind-head"));
        cols.Add(MakeLabel("KEYBOARD", "bind-head", "bind-col"));
        cols.Add(MakeLabel("CONTROLLER", "bind-head", "bind-col"));

        var list = Add(Root, "bind-list");

        // Movement (keyboard WASD rebindable; controller uses the left stick / D-pad)
        string[] moveNames = { "Move up", "Move down", "Move left", "Move right" };
        for (int i = 0; i < 4; i++)
        {
            var row = Add(list, "bind-row");
            row.Add(MakeLabel(moveNames[i], "bind-row__name"));
            row.Add(BindButton(GameInput.Move, GameInput.KeyboardGroup, GameInput.MoveParts[i]));
            row.Add(MakeLabel(i == 0 ? "L-STICK / D-PAD" : "", "bind-fixed"));
        }

        foreach (var (action, label) in GameInput.RebindableActions)
        {
            var row = Add(list, "bind-row");
            row.Add(MakeLabel(label, "bind-row__name"));
            row.Add(BindButton(action, GameInput.KeyboardGroup, null));
            row.Add(BindButton(action, GameInput.GamepadGroup, null));
        }

        // Footer
        var footer = Add(Root, "bind-footer");
        hint = MakeLabel("Select a binding, then press the new key or button.  Esc cancels.", "bind-hint");
        footer.Add(hint);
        var reset = new Button();
        reset.AddToClassList("btn");
        reset.AddToClassList("btn--reset");
        reset.Add(MakeLabel("RESET TO DEFAULTS", "btn__label"));
        footer.Add(reset);
        nav.Bind(reset, () =>
        {
            GameInput.ResetBindings();
            Refresh();
            SetHint("Controls reset to defaults.");
        });

        Refresh();
    }

    public void Refresh()
    {
        foreach (var r in refreshers) r();
    }

    public void CancelRebind()
    {
        operation?.Cancel();
    }

    // ─────────────────────────────────────────
    // Rows
    // ─────────────────────────────────────────

    Button BindButton(InputAction action, string group, string part)
    {
        int index = GameInput.BindingIndex(action, group, part);
        var b = new Button();
        b.AddToClassList("bind");
        b.AddToClassList("bind-col");
        var text = MakeLabel("", "bind__text");
        b.Add(text);

        if (index < 0) { b.SetEnabled(false); return b; }

        rebindable.Add((action, index));
        refreshers.Add(() => text.text = GameInput.LabelForPath(action.bindings[index].effectivePath));
        nav.Bind(b, () => BeginRebind(action, index, group, b, text));
        return b;
    }

    // ─────────────────────────────────────────
    // Rebinding
    // ─────────────────────────────────────────

    void BeginRebind(InputAction action, int index, string group, Button button, Label text)
    {
        if (operation != null) return;

        nav.Suspended = true;
        button.AddToClassList("bind--listening");
        bool pad = group == GameInput.GamepadGroup;
        text.text = pad ? "PRESS BUTTON" : "PRESS KEY";
        SetHint(pad ? "Press a controller button.  Esc to cancel." : "Press a key.  Esc to cancel.");

        // Wait until the key/button/mouse that opened this is released, or it would be captured
        IVisualElementScheduledItem wait = null;
        wait = button.schedule.Execute(() =>
        {
            bool held = GameInput.Submit.IsPressed() || (Mouse.current != null && Mouse.current.leftButton.isPressed);
            if (held) return;
            wait.Pause();
            StartOperation(action, index, group, button);
        }).Every(16);
    }

    void StartOperation(InputAction action, int index, string group, Button button)
    {
        string oldPath = action.bindings[index].effectivePath;
        bool wasEnabled = action.enabled;
        action.Disable();

        bool pad = group == GameInput.GamepadGroup;
        operation = action.PerformInteractiveRebinding(index)
            .WithControlsHavingToMatchPath(pad ? "<Gamepad>" : "<Keyboard>")
            .WithControlsExcluding("<Mouse>")
            .WithControlsExcluding("<Keyboard>/anyKey")
            .WithControlsExcluding("<Gamepad>/leftStick")
            .WithControlsExcluding("<Gamepad>/leftStick/*")
            .WithControlsExcluding("<Gamepad>/rightStick")
            .WithControlsExcluding("<Gamepad>/rightStick/*")
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.05f)
            .OnCancel(op => Finish(action, index, oldPath, wasEnabled, button, false))
            .OnComplete(op => Finish(action, index, oldPath, wasEnabled, button, true));
        operation.Start();
    }

    void Finish(InputAction action, int index, string oldPath, bool wasEnabled, Button button, bool applied)
    {
        operation?.Dispose();
        operation = null;

        if (applied)
        {
            string newPath = action.bindings[index].effectivePath;
            string swappedWith = SwapDuplicate(action, index, newPath, oldPath);
            GameInput.SaveBindings();
            SetHint(swappedWith == null
                ? "Saved."
                : $"Saved. {GameInput.LabelForPath(newPath)} was used by {swappedWith}, so they swapped.");
        }
        else
        {
            SetHint("Cancelled.");
        }

        if (wasEnabled) action.Enable();
        button.RemoveFromClassList("bind--listening");
        Refresh();

        nav.Suspended = false;
        nav.IgnoreInputFor(3); // the Escape / button that ended this shouldn't also close the page
    }

    // If another visible binding already uses newPath, give it our old one
    string SwapDuplicate(InputAction action, int index, string newPath, string oldPath)
    {
        foreach (var (other, j) in rebindable)
        {
            if (other == action && j == index) continue;
            if (!string.Equals(other.bindings[j].effectivePath, newPath, StringComparison.OrdinalIgnoreCase)) continue;
            if (other.bindings[j].groups != action.bindings[index].groups) continue;

            bool wasEnabled = other.enabled;
            other.Disable();
            other.ApplyBindingOverride(j, oldPath);
            if (wasEnabled) other.Enable();

            var part = other.bindings[j];
            return part.isPartOfComposite ? $"Move {part.name.ToLowerInvariant()}" : other.name;
        }
        return null;
    }

    void SetHint(string message)
    {
        hint.text = message;
        UITween.Kill(hint, "opacity");
        UITween.SetOpacity(hint, 0.3f);
        UITween.Fade(hint, 1f, 0.25f);
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    static VisualElement Add(VisualElement parent, params string[] classes)
    {
        var e = new VisualElement();
        foreach (var c in classes) e.AddToClassList(c);
        parent.Add(e);
        return e;
    }

    static Label MakeLabel(string text, params string[] classes)
    {
        var l = new Label(text);
        foreach (var c in classes) l.AddToClassList(c);
        return l;
    }
}
