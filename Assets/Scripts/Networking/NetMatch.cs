using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Runs an online match (lives in the Multiplayer scene).
///
/// Host: spawns both players (host at the south end, guest at the north end), runs the full
/// singleplayer rules with the guest in the opponent's slot, and shares the match with the guest:
/// the score / serve / ball state as one synced value, and every match event (hits, points, umpire
/// calls, faults) as a message.
/// Guest: mirrors that state into its own ScoreManager / ServeController / Ball, flipped so "you"
/// is the guest — the HUD, sounds, crowd and effects then work exactly as in singleplayer.
/// </summary>
public class NetMatch : NetworkBehaviour
{
    public static NetMatch Instance { get; private set; }

    public Player HostPlayer { get; private set; }
    public Player GuestPlayer { get; private set; }

    /// <summary>Both players are on court and the match is running.</summary>
    public bool Ready => state.Value.ready;
    /// <summary>Host: the guest left (until a new one joins).</summary>
    public bool RivalLeft { get; private set; }

    readonly NetworkVariable<MatchState> state = new NetworkVariable<MatchState>();

    float graceSeconds = 0.2f;
    /// <summary>Host: how long a point the guest could still save is held back (their network delay).</summary>
    public static float GuestGrace => Instance != null ? Instance.graceSeconds : 0.2f;

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        Instance = this;
        // Players that spawned before this object did
        foreach (var p in FindObjectsByType<Player>(FindObjectsInactive.Exclude))
            if (p.IsSpawned) Register(p);
        if (IsServer)
        {
            NetworkManager.OnClientDisconnectCallback += OnClientLeft;
            NetworkManager.SceneManager.OnSynchronizeComplete += OnGuestSynchronized;
            MatchEvents.Hit += RelayHit;
            MatchEvents.PointWon += RelayPoint;
            MatchEvents.Call += RelayCall;
            MatchEvents.ServeCall += RelayServeCall;
            SpawnPlayer(NetworkManager.ServerClientId);
            // A guest that finished loading before we spawned
            foreach (var id in NetworkManager.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SpawnPlayer(id);
        }
        else
        {
            state.OnValueChanged += ApplyState;
            ApplyState(default, state.Value);
            NetworkManager.OnClientDisconnectCallback += OnDisconnectedFromHost;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -= OnClientLeft;
            NetworkManager.OnClientDisconnectCallback -= OnDisconnectedFromHost;
            if (NetworkManager.SceneManager != null) NetworkManager.SceneManager.OnSynchronizeComplete -= OnGuestSynchronized;
        }
        MatchEvents.Hit -= RelayHit;
        MatchEvents.PointWon -= RelayPoint;
        MatchEvents.Call -= RelayCall;
        MatchEvents.ServeCall -= RelayServeCall;
        state.OnValueChanged -= ApplyState;
        if (Instance == this) Instance = null;
    }

    // ─────────────────────────────────────────
    // Players
    // ─────────────────────────────────────────

    void OnGuestSynchronized(ulong clientId)
    {
        if (clientId != NetworkManager.ServerClientId) SpawnPlayer(clientId);
    }

    void SpawnPlayer(ulong clientId)
    {
        if (NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null) return;
        var prefab = GameManager.Instance != null ? GameManager.Instance.NetworkPlayerPrefab : null;
        if (prefab == null) { Debug.LogError("[NetMatch] No network player prefab"); return; }
        if (clientId != NetworkManager.ServerClientId && GuestPlayer != null) return; // two players only

        bool south = clientId == NetworkManager.ServerClientId;
        var pos = new Vector3(south ? 1.3f : -1.3f, 0f, south ? -12f : 12f);
        var go = Instantiate(prefab, pos, Quaternion.Euler(0f, south ? 0f : 180f, 0f));
        go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
    }

    /// <summary>Players announce themselves when they spawn (on every machine).</summary>
    public void Register(Player p)
    {
        if (p.OwnerClientId == NetworkManager.ServerClientId) HostPlayer = p;
        else GuestPlayer = p;
        if (IsServer && !ready && HostPlayer != null && GuestPlayer != null) StartMatch();
    }

    void StartMatch()
    {
        RivalLeft = false;
        var sm = ScoreManager.Instance;
        if (sm != null) { sm.setsToWin = MatchSettings.SetsToWin; sm.ResetScore(); }
        var ball = GameManager.Instance.Ball;
        if (ball != null) ball.ResetBall();
        ready = true;
    }

    bool ready;

    void OnClientLeft(ulong clientId)
    {
        if (clientId == NetworkManager.ServerClientId) return;
        GuestPlayer = null;
        ready = false;
        RivalLeft = true;
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball != null) ball.ResetBall();
    }

    void OnDisconnectedFromHost(ulong clientId)
    {
        if (clientId != NetworkManager.LocalClientId && clientId != NetworkManager.ServerClientId) return;
        GameManager.PendingMenuMessage = "The host left the match";
        GameManager.Instance.LeaveOnlineToMenu();
    }

    // ─────────────────────────────────────────
    // Host: share the match state
    // ─────────────────────────────────────────

    bool wasWaiting;
    double resetAt;

    void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) PublishState();
        else GuestInput();
    }

    void PublishState()
    {
        var sm = ScoreManager.Instance;
        var sc = ServeController.Instance;
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (sm == null || sc == null || ball == null) return;

        if (ball.WaitingForReset && !wasWaiting) resetAt = NetworkManager.ServerTime.Time + ball.AutoResetRemaining;
        wasWaiting = ball.WaitingForReset;

        var s = new MatchState
        {
            pP = sm.playerPoints, aP = sm.aiPoints, pG = sm.playerGames, aG = sm.aiGames, pS = sm.playerSets, aS = sm.aiSets,
            tbP = sm.tiebreakPlayer, tbA = sm.tiebreakAi, tiebreak = sm.InTiebreak, matchOver = sm.MatchOver,
            playerWon = sm.PlayerWonMatch, setsToWin = sm.setsToWin, setScores = string.Join(",", sm.SetScores),
            gameServer = (byte)sc.GameServer, faults = (byte)sc.Faults, serveInFlight = sc.ServeInFlight,
            replaying = sc.Replaying, replayLabel = sc.ReplayLabel ?? "",
            ballInPlay = ball.ballInPlay, waiting = ball.WaitingForReset, resetAt = (float)resetAt,
            lastHitBy = (byte)ball.lastHitBy, bounces = (byte)Mathf.Min(ball.bounceCount, 255), ready = ready,
        };
        if (!s.Equals(state.Value)) state.Value = s;

        // A point the guest could still reach is held back for their network delay (Ball.AwardPoint)
        if (GuestPlayer != null && NetworkManager.NetworkConfig.NetworkTransport != null)
        {
            float rtt = NetworkManager.NetworkConfig.NetworkTransport.GetCurrentRtt(GuestPlayer.OwnerClientId) / 1000f;
            graceSeconds = Mathf.Clamp(rtt + 0.12f, 0.15f, 0.45f);
        }
    }

    // Match events → the guest (their own hits they've already shown themselves)
    void RelayHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        if (who == HitBy.Player) HitRpc((byte)shot, power, pos, speed);
    }
    void RelayPoint(bool playerScored, PointReason reason) => PointRpc(playerScored, (byte)reason, MatchEvents.LastPointDetail ?? "");
    void RelayCall(string text, CallKind kind, bool forPlayer) => CallRpc(text, (byte)kind, forPlayer);
    void RelayServeCall(string headline, string detail, HitBy server) => ServeCallRpc(headline, detail, (byte)server);

    // ─────────────────────────────────────────
    // Guest: mirror it, as seen from the other end
    // ─────────────────────────────────────────

    [Rpc(SendTo.NotServer)]
    void HitRpc(byte shot, float power, Vector3 pos, float speed) =>
        MatchEvents.RaiseHit(HitBy.AI, (ShotType)shot, power, pos, speed);

    [Rpc(SendTo.NotServer)]
    void PointRpc(bool hostScored, byte reason, string detail)
    {
        MatchEvents.LastPointDetail = detail;
        MatchEvents.RaisePointWon(!hostScored, (PointReason)reason);
    }

    [Rpc(SendTo.NotServer)]
    void CallRpc(string text, byte kind, bool forHost) => MatchEvents.RaiseCall(FlipCall(text), (CallKind)kind, !forHost);

    [Rpc(SendTo.NotServer)]
    void ServeCallRpc(string headline, string detail, byte server) =>
        MatchEvents.RaiseServeCall(headline, detail, MatchSides.Flip((HitBy)server));

    /// <summary>The umpire's call from the guest's side ("GAME, YOU" for the host is "GAME, RIVAL" for the guest).</summary>
    static string FlipCall(string t)
    {
        string opp = MatchSides.Opponent;
        if (t == "GAME, SET & MATCH") return "MATCH, " + opp;
        if (t == "MATCH, " + opp) return "GAME, SET & MATCH";
        if (t.StartsWith("TIEBREAK  "))
        {
            var parts = t.Substring(10).Split('–');
            return parts.Length == 2 ? $"TIEBREAK  {parts[1]}–{parts[0]}" : t;
        }
        const string mark = "\u0001";
        t = t.Replace("YOU", mark).Replace(opp, "YOU").Replace(mark, opp);
        // set scores read winner first, so they stay as they are
        return t;
    }

    int lastScoreHash;

    void ApplyState(MatchState previous, MatchState s)
    {
        var sm = ScoreManager.Instance;
        var sc = ServeController.Instance;
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;

        if (sm != null)
        {
            sm.ApplyMirror(s.aP, s.pP, s.aG, s.pG, s.aS, s.pS, s.tbA, s.tbP, s.tiebreak, s.matchOver, !s.playerWon,
                           s.setsToWin, FlipSets(s.setScores.ToString()));
            int hash = HashCode.Combine(HashCode.Combine(s.pP, s.aP, s.pG, s.aG, s.pS, s.aS), s.tbP, s.tbA, s.tiebreak, s.matchOver);
            if (hash != lastScoreHash) { lastScoreHash = hash; MatchEvents.RaiseScoreChanged(); }
        }
        if (sc != null)
            sc.ApplyMirror(MatchSides.Flip((HitBy)s.gameServer), s.faults, s.serveInFlight, s.replaying, s.replayLabel.ToString());
        if (ball != null)
        {
            float remaining = Mathf.Max(0f, (float)(s.resetAt - NetworkManager.ServerTime.Time));
            ball.MirrorState(s.ballInPlay, s.waiting, remaining, MatchSides.Flip((HitBy)s.lastHitBy), s.bounces);
        }
    }

    static string[] FlipSets(string sets)
    {
        if (string.IsNullOrEmpty(sets)) return new string[0];
        var list = sets.Split(',');
        for (int i = 0; i < list.Length; i++)
        {
            // "6-4" -> "4-6", "6-7(5)" -> "7-6(5)"
            string s = list[i], tb = "";
            int paren = s.IndexOf('(');
            if (paren >= 0) { tb = s.Substring(paren); s = s.Substring(0, paren); }
            var g = s.Split('-');
            list[i] = g.Length == 2 ? $"{g[1]}-{g[0]}{tb}" : list[i];
        }
        return list;
    }

    void GuestInput()
    {
        // "Next point" skips the wait on the host too
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball != null && ball.WaitingForReset && GameInput.NextPoint.enabled && GameInput.NextPoint.WasPressedThisFrame())
            SkipWaitRpc();
    }

    [Rpc(SendTo.Server)]
    void SkipWaitRpc()
    {
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball != null) ball.SkipWait();
    }

    // ─────────────────────────────────────────
    // State
    // ─────────────────────────────────────────

    public struct MatchState : INetworkSerializable, IEquatable<MatchState>
    {
        public int pP, aP, pG, aG, pS, aS, tbP, tbA, setsToWin;
        public bool tiebreak, matchOver, playerWon;
        public FixedString128Bytes setScores;
        public byte gameServer, faults;
        public bool serveInFlight, replaying;
        public FixedString32Bytes replayLabel;
        public bool ballInPlay, waiting, ready;
        public float resetAt;
        public byte lastHitBy, bounces;

        public void NetworkSerialize<T>(BufferSerializer<T> sz) where T : IReaderWriter
        {
            sz.SerializeValue(ref pP); sz.SerializeValue(ref aP); sz.SerializeValue(ref pG); sz.SerializeValue(ref aG);
            sz.SerializeValue(ref pS); sz.SerializeValue(ref aS); sz.SerializeValue(ref tbP); sz.SerializeValue(ref tbA);
            sz.SerializeValue(ref setsToWin); sz.SerializeValue(ref tiebreak); sz.SerializeValue(ref matchOver);
            sz.SerializeValue(ref playerWon); sz.SerializeValue(ref setScores); sz.SerializeValue(ref gameServer);
            sz.SerializeValue(ref faults); sz.SerializeValue(ref serveInFlight); sz.SerializeValue(ref replaying);
            sz.SerializeValue(ref replayLabel); sz.SerializeValue(ref ballInPlay); sz.SerializeValue(ref waiting);
            sz.SerializeValue(ref ready); sz.SerializeValue(ref resetAt); sz.SerializeValue(ref lastHitBy); sz.SerializeValue(ref bounces);
        }

        public bool Equals(MatchState o) =>
            pP == o.pP && aP == o.aP && pG == o.pG && aG == o.aG && pS == o.pS && aS == o.aS && tbP == o.tbP && tbA == o.tbA
            && setsToWin == o.setsToWin && tiebreak == o.tiebreak && matchOver == o.matchOver && playerWon == o.playerWon
            && setScores.Equals(o.setScores) && gameServer == o.gameServer && faults == o.faults && serveInFlight == o.serveInFlight
            && replaying == o.replaying && replayLabel.Equals(o.replayLabel) && ballInPlay == o.ballInPlay && waiting == o.waiting
            && ready == o.ready && Mathf.Approximately(resetAt, o.resetAt) && lastHitBy == o.lastHitBy && bounces == o.bounces;
    }
}
