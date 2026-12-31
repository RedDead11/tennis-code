using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Who is who, on every machine.
///
/// The whole game is written from YOUR point of view: HitBy.Player is always you, HitBy.AI is
/// always the other side (the AI in singleplayer, the other human online). Online, the host runs
/// the real match (rules, score, ball physics) with itself as "Player" at the south end (z &lt; 0)
/// and the guest as "AI" at the north end. The guest's game mirrors it in its own terms: there,
/// "Player" is the guest, standing at the NORTH end — so geometry asks this class which end a
/// side plays from instead of assuming z &lt; 0.
/// </summary>
public static class MatchSides
{
    /// <summary>An online match (host or guest).</summary>
    public static bool Online => GameManager.Instance != null && GameManager.Instance.currentMode == GameMode.Multuplayer;

    /// <summary>This machine runs the rules (singleplayer, or the online host).</summary>
    public static bool IsAuthority => !Online || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsServer;

    /// <summary>This machine is the online guest: it mirrors the host's match.</summary>
    public static bool IsGuest => Online && !IsAuthority;

    /// <summary>The local player plays from the south end (z &lt; 0). False for the online guest.</summary>
    public static bool LocalIsSouth => !IsGuest;

    /// <summary>Name shown for the other side.</summary>
    public static string Opponent => Online ? "RIVAL" : "AI";

    /// <summary>-1 if that side plays from the south end (z &lt; 0), +1 for the north end.</summary>
    public static float EndSign(HitBy who) => (who == HitBy.Player) == LocalIsSouth ? -1f : 1f;

    /// <summary>Host terms ⇄ guest terms.</summary>
    public static HitBy Flip(HitBy h) => h == HitBy.Player ? HitBy.AI : h == HitBy.AI ? HitBy.Player : HitBy.None;

    /// <summary>The local player's forward direction (towards the net).</summary>
    public static Vector3 LocalForward => LocalIsSouth ? Vector3.forward : Vector3.back;

    /// <summary>Turns stick input (x right, y up = away from you) into a world direction for the local player.</summary>
    public static Vector3 StickToWorld(Vector2 stick) => LocalIsSouth ? new Vector3(stick.x, 0f, stick.y) : new Vector3(-stick.x, 0f, -stick.y);
}
