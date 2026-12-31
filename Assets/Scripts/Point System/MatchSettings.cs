using UnityEngine;

/// <summary>
/// Choices made in the menus, remembered between sessions (PlayerPrefs):
/// match setup (difficulty, length), game settings (volumes, camera shake) and the practice flag.
/// </summary>
public static class MatchSettings
{
    const string Prefix = "tennis.settings.";

    // ── Match setup ──
    public static AIDifficulty Difficulty
    {
        get => (AIDifficulty)PlayerPrefs.GetInt(Prefix + "difficulty", (int)AIDifficulty.Normal);
        set => PlayerPrefs.SetInt(Prefix + "difficulty", (int)value);
    }

    /// <summary>Sets needed to win: 1 = one set, 2 = best of 3, 3 = best of 5.</summary>
    public static int SetsToWin
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "setsToWin", 1), 1, 3);
        set => PlayerPrefs.SetInt(Prefix + "setsToWin", Mathf.Clamp(value, 1, 3));
    }

    /// <summary>Next match is a practice session with the ball machine (not saved).</summary>
    public static bool Practice { get; set; }

    // ── Game settings ──
    public static float MasterVolume
    {
        get => PlayerPrefs.GetFloat(Prefix + "master", 1f);
        set { PlayerPrefs.SetFloat(Prefix + "master", Mathf.Clamp01(value)); ApplyAudio(); }
    }

    public static float EffectsVolume
    {
        get => PlayerPrefs.GetFloat(Prefix + "effects", 1f);
        set => PlayerPrefs.SetFloat(Prefix + "effects", Mathf.Clamp01(value));
    }

    public static float CrowdVolume
    {
        get => PlayerPrefs.GetFloat(Prefix + "crowd", 1f);
        set => PlayerPrefs.SetFloat(Prefix + "crowd", Mathf.Clamp01(value));
    }

    public static bool CameraShake
    {
        get => PlayerPrefs.GetInt(Prefix + "shake", 1) == 1;
        set => PlayerPrefs.SetInt(Prefix + "shake", value ? 1 : 0);
    }

    public static void Save() => PlayerPrefs.Save();

    public static void ApplyAudio() => AudioListener.volume = MasterVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init() => ApplyAudio();

    public static string DifficultyLabel(AIDifficulty d) => d switch
    {
        AIDifficulty.Easy => "Easy",
        AIDifficulty.Hard => "Hard",
        _ => "Normal",
    };

    public static string LengthLabel(int setsToWin) => setsToWin switch
    {
        1 => "One set",
        2 => "Best of 3",
        _ => "Best of 5",
    };
}
