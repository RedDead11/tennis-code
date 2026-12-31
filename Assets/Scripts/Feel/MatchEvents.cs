using System;
using UnityEngine;

public enum PointReason { DoubleBounce, Out, IntoOwnHalf, HitBody, DeadBall, Ace, DoubleFault, Winner }
public enum CallKind { Point, Deuce, Advantage, Game, Set, Match }

/// <summary>
/// Gameplay announces what happened here once; feel, audio and HUD listen.
/// (Gameplay never calls effects directly, so effects never fight or double up.)
/// </summary>
public static class MatchEvents
{
    /// <summary>Someone hit the ball. power01 = how charged the shot was; speed in m/s.</summary>
    public static event Action<HitBy, ShotType, float, Vector3, float> Hit;
    /// <summary>The ball bounced. inCourt = on the court surface (not the grass outside).</summary>
    public static event Action<Vector3, bool> Bounce;
    /// <summary>A point ended.</summary>
    public static event Action<bool, PointReason> PointWon;
    /// <summary>The umpire's call after the score changed ("THIRTY–FIFTEEN", "DEUCE", "GAME, YOU").</summary>
    public static event Action<string, CallKind, bool> Call;
    /// <summary>Score numbers changed (points, games or sets).</summary>
    public static event Action ScoreChanged;
    /// <summary>A serve that does not end the point: "FAULT" / "LET", with detail ("Long", "Wide"...).</summary>
    public static event Action<string, string, HitBy> ServeCall;
    /// <summary>Practice: how the last ball went (good, headline, detail).</summary>
    public static event Action<bool, string, string> Verdict;

    /// <summary>Extra detail for the last point (e.g. why a double fault missed). Read by the HUD.</summary>
    public static string LastPointDetail { get; set; } = "";

    public static void RaiseHit(HitBy who, ShotType shot, float power01, Vector3 pos, float speed) => Hit?.Invoke(who, shot, power01, pos, speed);
    public static void RaiseBounce(Vector3 pos, bool inCourt) => Bounce?.Invoke(pos, inCourt);
    public static void RaisePointWon(bool playerScored, PointReason reason) => PointWon?.Invoke(playerScored, reason);
    public static void RaiseCall(string text, CallKind kind, bool forPlayer) => Call?.Invoke(text, kind, forPlayer);
    public static void RaiseScoreChanged() => ScoreChanged?.Invoke();
    public static void RaiseServeCall(string headline, string detail, HitBy server) => ServeCall?.Invoke(headline, detail, server);
    public static void RaiseVerdict(bool good, string headline, string detail) => Verdict?.Invoke(good, headline, detail);

    public static string ReasonText(PointReason r) => r switch
    {
        PointReason.DoubleBounce => "Double bounce",
        PointReason.Out => "Out",
        PointReason.IntoOwnHalf => "Into the net",
        PointReason.HitBody => "Hit the player",
        PointReason.DeadBall => "Dead ball",
        PointReason.Ace => "Ace",
        PointReason.DoubleFault => "Double fault",
        PointReason.Winner => "Winner",
        _ => ""
    };

    /// <summary>Palette colour per shot type (same as the How to Play page).</summary>
    public static Color ShotColor(ShotType s) => s switch
    {
        ShotType.Flat => new Color32(80, 195, 247, 255),
        ShotType.Slice => new Color32(180, 136, 255, 255),
        ShotType.Topspin => new Color32(105, 240, 174, 255),
        ShotType.Lob => new Color32(255, 183, 77, 255),
        ShotType.Smash => new Color32(255, 82, 82, 255),
        _ => new Color32(214, 240, 60, 255),
    };
}
