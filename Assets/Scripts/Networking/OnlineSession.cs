using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// Online play through Unity's multiplayer sessions: the host creates a private 2-player session
/// (connections go through Unity's relay servers, so nobody has to open ports) and gets a short join
/// code; the guest types the code to join. Creating / joining also starts Netcode (host / client).
/// </summary>
public static class OnlineSession
{
    public static ISession Current { get; private set; }

    /// <summary>The code the guest types to join (empty when not hosting).</summary>
    public static string Code => Current?.Code ?? "";

    static async Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var options = new InitializationOptions();
            // Each running copy of the game signs in as its own anonymous player, so two copies on
            // one PC (or the Editor plus a Multiplayer Play Mode instance) can play each other.
            options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 16));
            await UnityServices.InitializeAsync(options);
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    // Everyone connects over secure WebSockets: a browser (WebGL) can only use WebSockets, and players
    // must all use the same kind of connection — so the browser and Windows builds can play each other.
    static NetworkOptions Network => new NetworkOptions { RelayProtocol = RelayProtocol.WSS };

    static void UseWebSockets()
    {
        var transport = NetworkManager.Singleton != null ? NetworkManager.Singleton.GetComponent<UnityTransport>() : null;
        if (transport != null) transport.UseWebSockets = true;
    }

    /// <summary>Creates the match and starts hosting. Returns the join code.</summary>
    public static async Task<string> HostAsync()
    {
        await EnsureSignedIn();
        UseWebSockets();
        var options = new SessionOptions { MaxPlayers = 2, IsPrivate = true }.WithRelayNetwork().WithNetworkOptions(Network);
        Current = await MultiplayerService.Instance.CreateSessionAsync(options);
        return Current.Code;
    }

    /// <summary>Joins the host's match by code (the host's game then moves us into the match).</summary>
    public static async Task JoinAsync(string code)
    {
        await EnsureSignedIn();
        UseWebSockets();
        Current = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant(),
                                                                           new JoinSessionOptions().WithNetworkOptions(Network));
    }

    /// <summary>Leaves the session and stops Netcode.</summary>
    public static async Task LeaveAsync()
    {
        var session = Current;
        Current = null;
        try { if (session != null) await session.LeaveAsync(); }
        catch (Exception e) { Debug.LogWarning("[Online] leaving: " + e.Message); }
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();
    }

    /// <summary>A short, player-facing reason for a failed host / join.</summary>
    public static string Explain(Exception e)
    {
        string m = (e.InnerException ?? e).Message ?? "";
        string lower = m.ToLowerInvariant();
        if (lower.Contains("not found") || lower.Contains("invalid") && lower.Contains("code")) return "No match with that code";
        if (lower.Contains("full")) return "That match is already full";
        if (lower.Contains("network") || lower.Contains("connect") || lower.Contains("timeout")) return "Couldn't reach the match servers";
        if (lower.Contains("project") || lower.Contains("cloud") || lower.Contains("unauthorized") || lower.Contains("forbidden"))
            return "Online play isn't set up for this build";
        return m.Length > 70 ? m.Substring(0, 70) + "…" : m;
    }
}
