using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "Settings" card shared by the main menu and the pause menu: master / effects / crowd volume,
/// camera shake, fullscreen and resolution. Every control is a Button so UINav reaches it with
/// a controller. Values live in MatchSettings (saved) and apply immediately.
/// </summary>
public class SettingsPanel
{
    public VisualElement Root { get; }
    public Button BackButton { get; }

    readonly UINav nav;
    readonly List<Action> refreshers = new List<Action>();
    Resolution[] resolutions;

    public SettingsPanel(UINav nav, Action onBack)
    {
        this.nav = nav;
        Root = new VisualElement();
        Root.AddToClassList("card");
        Root.AddToClassList("card--settings");

        var header = Add(Root, "card__header");
        var titles = new VisualElement();
        titles.Add(L("OPTIONS", "card__eyebrow"));
        titles.Add(L("Settings", "card__title"));
        header.Add(titles);
        BackButton = new Button();
        BackButton.AddToClassList("close-btn");
        BackButton.Add(L("ESC", "key", "key--small"));
        BackButton.Add(L("Back", "close-btn__text"));
        header.Add(BackButton);
        nav.Bind(BackButton, () => { MatchSettings.Save(); onBack(); });

        Root.Add(L("SOUND", "section__title"));
        var sound = Add(Root, "panel", "panel--settings");
        VolumeRow(sound, "Master", () => MatchSettings.MasterVolume, v => MatchSettings.MasterVolume = v);
        VolumeRow(sound, "Effects", () => MatchSettings.EffectsVolume, v => MatchSettings.EffectsVolume = v);
        VolumeRow(sound, "Crowd", () => MatchSettings.CrowdVolume, v => MatchSettings.CrowdVolume = v, last: true);

        Root.Add(L("GAME & DISPLAY", "section__title"));
        var game = Add(Root, "panel", "panel--settings");
        ToggleRow(game, "Camera shake", () => MatchSettings.CameraShake, v => MatchSettings.CameraShake = v);
        ToggleRow(game, "Fullscreen", () => Screen.fullScreen, v => Screen.fullScreen = v);
        ResolutionRow(game);

        Refresh();
    }

    public void Refresh()
    {
        foreach (var r in refreshers) r();
    }

    // ─────────────────────────────────────────
    // Rows
    // ─────────────────────────────────────────

    void VolumeRow(VisualElement parent, string label, Func<float> get, Action<float> set, bool last = false)
    {
        var row = Add(parent, "set-row");
        if (last) row.AddToClassList("set-row--last");
        row.Add(L(label, "set-row__name"));

        var minus = StepButton("–");
        var bar = Add(row, "set-bar");
        var fill = Add(bar, "set-bar__fill");
        var plus = StepButton("+");
        var value = L("", "set-row__value");
        row.Insert(1, minus);
        row.Add(plus);
        row.Add(value);

        nav.Bind(minus, () => { set(Mathf.Round((get() - 0.1f) * 10f) / 10f); Refresh(); });
        nav.Bind(plus, () => { set(Mathf.Round((get() + 0.1f) * 10f) / 10f); Refresh(); });
        refreshers.Add(() =>
        {
            float v = Mathf.Clamp01(get());
            fill.style.width = Length.Percent(v * 100f);
            value.text = Mathf.RoundToInt(v * 100f) + "%";
        });
    }

    void ToggleRow(VisualElement parent, string label, Func<bool> get, Action<bool> set)
    {
        var row = Add(parent, "set-row");
        row.Add(L(label, "set-row__name"));
        var b = new Button();
        b.AddToClassList("set-toggle");
        var text = L("", "set-toggle__text");
        b.Add(text);
        row.Add(b);
        nav.Bind(b, () => { set(!get()); Refresh(); });
        refreshers.Add(() =>
        {
            bool on = get();
            text.text = on ? "ON" : "OFF";
            b.EnableInClassList("set-toggle--on", on);
        });
    }

    void ResolutionRow(VisualElement parent)
    {
        var row = Add(parent, "set-row", "set-row--last");
        row.Add(L("Resolution", "set-row__name"));

        // Distinct sizes, largest last
        var list = new List<Resolution>();
        foreach (var r in Screen.resolutions)
            if (!list.Exists(x => x.width == r.width && x.height == r.height)) list.Add(r);
        resolutions = list.ToArray();

        var prev = StepButton("<");
        var value = L("", "set-row__res");
        var next = StepButton(">");
        row.Add(prev);
        row.Add(value);
        row.Add(next);

        nav.Bind(prev, () => StepResolution(-1));
        nav.Bind(next, () => StepResolution(1));
        refreshers.Add(() => value.text = $"{Screen.width} × {Screen.height}");
    }

    void StepResolution(int dir)
    {
        if (resolutions == null || resolutions.Length == 0) return;
        int current = Array.FindIndex(resolutions, r => r.width == Screen.width && r.height == Screen.height);
        if (current < 0) current = resolutions.Length - 1;
        int i = Mathf.Clamp(current + dir, 0, resolutions.Length - 1);
        Screen.SetResolution(resolutions[i].width, resolutions[i].height, Screen.fullScreenMode);
        // Screen size updates next frame
        Root.schedule.Execute(Refresh).ExecuteLater(100);
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    static Button StepButton(string text)
    {
        var b = new Button();
        b.AddToClassList("set-step");
        b.Add(L(text, "set-step__text"));
        return b;
    }

    static VisualElement Add(VisualElement parent, params string[] classes)
    {
        var e = new VisualElement();
        foreach (var c in classes) e.AddToClassList(c);
        parent.Add(e);
        return e;
    }

    static Label L(string text, params string[] classes)
    {
        var l = new Label(text);
        foreach (var c in classes) l.AddToClassList(c);
        return l;
    }
}
