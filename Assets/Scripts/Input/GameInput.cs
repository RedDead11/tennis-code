using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// All game input in one place (new Input System), keyboard + gamepad.
/// Actions are built in code so there is no .inputactions asset to keep in sync.
/// Player rebinds are saved to PlayerPrefs and loaded on start.
///
/// Gameplay map (rebindable): Move, Flat, Slice, Topspin, Lob, Serve, NextPoint, Pause
/// UI map (fixed):           Navigate, Submit, Cancel
/// </summary>
public static class GameInput
{
    public const string KeyboardGroup = "Keyboard";
    public const string GamepadGroup = "Gamepad";
    // v2: saved by action name + binding index. v1 used Unity's binding ids, which are regenerated
    // every launch for actions built in code, so saved rebinds never loaded again after a restart.
    const string PrefsKey = "tennis.bindings.v2";

    public static InputActionAsset Asset { get; private set; }
    public static InputActionMap Gameplay { get; private set; }
    public static InputActionMap UI { get; private set; }

    public static InputAction Move, Flat, Slice, Topspin, Lob, Serve, NextPoint, Pause;
    public static InputAction Navigate, Submit, Cancel;

    /// <summary>True when the last input came from a gamepad (used to swap button prompts).</summary>
    public static bool UsingGamepad { get; private set; }
    public static event Action DeviceChanged;
    public static event Action BindingsChanged;

    /// <summary>Gameplay actions that appear in the Controls (rebind) screen, in display order.</summary>
    public static (InputAction action, string label)[] RebindableActions => new[]
    {
        (Flat, "Flat shot"), (Slice, "Slice"), (Topspin, "Topspin"), (Lob, "Lob"),
        (Serve, "Serve"), (NextPoint, "Next point"), (Pause, "Pause"),
    };

    public static readonly string[] MoveParts = { "up", "down", "left", "right" };

    static bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init() => EnsureBuilt();

    public static void EnsureBuilt()
    {
        if (built) return;
        built = true;

        Asset = ScriptableObject.CreateInstance<InputActionAsset>();
        Asset.name = "TennisInput";
        Asset.AddControlScheme(KeyboardGroup).WithRequiredDevice("<Keyboard>");
        Asset.AddControlScheme(GamepadGroup).WithRequiredDevice("<Gamepad>");

        // ───── Gameplay ─────
        Gameplay = new InputActionMap("Gameplay");

        Move = Gameplay.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
        Move.AddCompositeBinding("2DVector")              // index 0: WASD (rebindable)
            .With("Up", "<Keyboard>/w", KeyboardGroup)
            .With("Down", "<Keyboard>/s", KeyboardGroup)
            .With("Left", "<Keyboard>/a", KeyboardGroup)
            .With("Right", "<Keyboard>/d", KeyboardGroup);
        Move.AddCompositeBinding("2DVector")              // arrows always work too
            .With("Up", "<Keyboard>/upArrow", KeyboardGroup)
            .With("Down", "<Keyboard>/downArrow", KeyboardGroup)
            .With("Left", "<Keyboard>/leftArrow", KeyboardGroup)
            .With("Right", "<Keyboard>/rightArrow", KeyboardGroup);
        Move.AddBinding("<Gamepad>/leftStick", groups: GamepadGroup);
        Move.AddBinding("<Gamepad>/dpad", groups: GamepadGroup);

        Flat = Button(Gameplay, "Flat", "<Keyboard>/space", "<Gamepad>/buttonSouth");
        Slice = Button(Gameplay, "Slice", "<Keyboard>/j", "<Gamepad>/buttonWest");
        Topspin = Button(Gameplay, "Topspin", "<Keyboard>/k", "<Gamepad>/buttonNorth");
        Lob = Button(Gameplay, "Lob", "<Keyboard>/l", "<Gamepad>/buttonEast");
        Serve = Button(Gameplay, "Serve", "<Keyboard>/t", "<Gamepad>/rightShoulder");
        NextPoint = Button(Gameplay, "NextPoint", "<Keyboard>/r", "<Gamepad>/leftShoulder");
        Pause = Button(Gameplay, "Pause", "<Keyboard>/escape", "<Gamepad>/start");

        // ───── UI (menus) ─────
        UI = new InputActionMap("UI");
        Navigate = UI.AddAction("Navigate", InputActionType.Value, expectedControlLayout: "Vector2");
        Navigate.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        Navigate.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        Navigate.AddBinding("<Gamepad>/leftStick");
        Navigate.AddBinding("<Gamepad>/dpad");

        Submit = UI.AddAction("Submit", InputActionType.Button);
        Submit.AddBinding("<Keyboard>/enter");
        Submit.AddBinding("<Keyboard>/numpadEnter");
        Submit.AddBinding("<Keyboard>/space");
        Submit.AddBinding("<Gamepad>/buttonSouth");

        Cancel = UI.AddAction("Cancel", InputActionType.Button);
        Cancel.AddBinding("<Keyboard>/escape");
        Cancel.AddBinding("<Gamepad>/buttonEast");

        Asset.AddActionMap(Gameplay);
        Asset.AddActionMap(UI);

        LoadBindings();

        // Track which device family was used last, for on-screen prompts
        InputSystem.onActionChange += (obj, change) =>
        {
            if (change != InputActionChange.ActionPerformed || obj is not InputAction a || a.activeControl == null) return;
            bool pad = a.activeControl.device is Gamepad;
            if (pad != UsingGamepad)
            {
                UsingGamepad = pad;
                DeviceChanged?.Invoke();
            }
        };

        Asset.Enable();
    }

    static InputAction Button(InputActionMap map, string name, string key, string pad)
    {
        var a = map.AddAction(name, InputActionType.Button);
        a.AddBinding(key, groups: KeyboardGroup);
        a.AddBinding(pad, groups: GamepadGroup);
        return a;
    }

    // ─────────────────────────────────────────
    // Pause support
    // ─────────────────────────────────────────

    /// <summary>Turns gameplay input off/on (Pause itself stays on so the game can be resumed).</summary>
    public static void SetGameplayEnabled(bool enabled)
    {
        EnsureBuilt();
        foreach (var a in Gameplay.actions)
        {
            if (a == Pause) continue;
            if (enabled) a.Enable(); else a.Disable();
        }
    }

    // ─────────────────────────────────────────
    // Bindings: lookup, display, save
    // ─────────────────────────────────────────

    /// <summary>Index of the action's binding for a device group (and composite part, e.g. "up").</summary>
    public static int BindingIndex(InputAction action, string group, string part = null)
    {
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            var b = bindings[i];
            if (b.isComposite) continue;
            if (part != null && !(b.isPartOfComposite && string.Equals(b.name, part, StringComparison.OrdinalIgnoreCase))) continue;
            if (part == null && b.isPartOfComposite) continue;
            if (b.groups != null && b.groups.Contains(group)) return i; // first match = primary
        }
        return -1;
    }

    /// <summary>Short label for a binding: "SPACE", "J", "A", "RB", "L-STICK"...</summary>
    public static string Label(InputAction action, string group, string part = null)
    {
        EnsureBuilt();
        int i = BindingIndex(action, group, part);
        if (i < 0) return group == GamepadGroup && action == Move ? "L-STICK" : "-";
        return LabelForPath(action.bindings[i].effectivePath);
    }

    /// <summary>Label for whichever device the player is using right now.</summary>
    public static string Prompt(InputAction action) =>
        Label(action, UsingGamepad ? GamepadGroup : KeyboardGroup);

    public static string LabelForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return "-";
        string p = path.ToLowerInvariant();
        if (p.StartsWith("<gamepad>/") || p.StartsWith("<xinputcontroller>/") || p.StartsWith("<dualshockgamepad>/"))
        {
            string c = p.Substring(p.IndexOf('/') + 1);
            switch (c)
            {
                case "buttonsouth": return "A";
                case "buttoneast": return "B";
                case "buttonwest": return "X";
                case "buttonnorth": return "Y";
                case "leftshoulder": return "LB";
                case "rightshoulder": return "RB";
                case "lefttrigger": return "LT";
                case "righttrigger": return "RT";
                case "start": return "MENU";
                case "select": return "VIEW";
                case "leftstickpress": return "L3";
                case "rightstickpress": return "R3";
                case "dpad/up": return "D-UP";
                case "dpad/down": return "D-DOWN";
                case "dpad/left": return "D-LEFT";
                case "dpad/right": return "D-RIGHT";
                case "leftstick": return "L-STICK";
                case "dpad": return "D-PAD";
            }
        }
        string s = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        s = s.Replace("Left ", "L-").Replace("Right ", "R-").Replace(" Arrow", "");
        return s.ToUpperInvariant();
    }

    [Serializable] class SavedOverride { public string action; public int index; public string path; }
    [Serializable] class SavedOverrides { public SavedOverride[] items; }

    public static void SaveBindings()
    {
        var list = new System.Collections.Generic.List<SavedOverride>();
        foreach (var map in Asset.actionMaps)
            foreach (var action in map.actions)
                for (int i = 0; i < action.bindings.Count; i++)
                    if (!string.IsNullOrEmpty(action.bindings[i].overridePath))
                        list.Add(new SavedOverride { action = map.name + "/" + action.name, index = i, path = action.bindings[i].overridePath });

        PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(new SavedOverrides { items = list.ToArray() }));
        PlayerPrefs.Save();
        BindingsChanged?.Invoke();
    }

    static void LoadBindings()
    {
        PlayerPrefs.DeleteKey("tennis.bindings.v1"); // old format, could never load (see PrefsKey)
        string json = PlayerPrefs.GetString(PrefsKey, "");
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            var saved = JsonUtility.FromJson<SavedOverrides>(json);
            if (saved?.items == null) return;
            foreach (var o in saved.items)
            {
                var action = Asset.FindAction(o.action);
                if (action == null || o.index < 0 || o.index >= action.bindings.Count) continue;
                action.ApplyBindingOverride(o.index, o.path);
            }
        }
        catch (Exception e) { Debug.LogWarning($"GameInput: ignoring saved bindings ({e.Message})"); }
    }

    public static void ResetBindings()
    {
        Asset.RemoveAllBindingOverrides();
        SaveBindings();
    }
}
