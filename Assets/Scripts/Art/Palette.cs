using UnityEngine;

/// <summary>
/// ART BIBLE — the single source of colour for the game.
///   Style:   Clean stylized hard court under stadium floodlights: flat-shaded surfaces,
///            crisp white lines, ball-yellow accents. (Same look as the menu: "Center Court · Night Session".)
///   Palette: below, each named for its job.
///   Mood:    Night session. Warm-white floodlights from high towers make the court the brightest
///            thing in frame; the stadium falls away into deep navy; shadows stay blue, never black.
/// Materials, fog, lights, particles and UI read from here (UI mirrors these values in Menu.uss).
/// </summary>
public static class Palette
{
    // Court (existing court materials already match these)
    public static readonly Color CourtBlue = Hex("#1E5694");
    public static readonly Color Lines = Hex("#EEF3FA");

    // Stadium
    public static readonly Color NightSky = Hex("#0A1322");     // deepest background, fog
    public static readonly Color Stands = Hex("#182641");       // seating tiers, walls
    public static readonly Color Concourse = Hex("#1A2742");    // ground around the court
    public static readonly Color Steel = Hex("#2A3550");        // floodlight towers, trims

    // Light
    public static readonly Color Floodlight = Hex("#FFF2DC");   // key light, lamp heads
    public static readonly Color AmbientSky = Hex("#4A68A8");   // cool bounce from above
    public static readonly Color AmbientEquator = Hex("#26355A");
    public static readonly Color AmbientGround = Hex("#20190F"); // dark warm from below
    public static readonly Color Shadow = Hex("#0A1322");

    // Accent (the ball, scoring, HUD highlights)
    public static readonly Color BallYellow = Hex("#D6F03C");
    public static readonly Color Muted = Hex("#7D91AF");

    public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
}
