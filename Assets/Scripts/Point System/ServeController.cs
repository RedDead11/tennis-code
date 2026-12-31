using UnityEngine;

/// <summary>
/// Real serve rules (singleplayer):
///   · Server alternates every game (you serve the first game).
///   · Even points of a game are served from the deuce court (server's right), odd from the ad court.
///   · The serve must land in the diagonally opposite service box. Miss = FAULT, two in a row = DOUBLE FAULT.
///   · Clips the net and still lands in the box = LET (serve again, no fault).
///   · The receiver must let the serve bounce first.
///   · A good serve the receiver never touches = ACE.
/// Service boxes are measured from the "Court" collider using real court proportions.
/// Added automatically by ScoreManager; no scene setup needed.
/// </summary>
public class ServeController : MonoBehaviour
{
    public static ServeController Instance { get; private set; }

    /// <summary>Serve rules run in matches (singleplayer and online; on the online guest this is a
    /// mirror of the host's, see ApplyMirror). Practice has no serve rules.</summary>
    public static bool Active => Instance != null && !MatchSettings.Practice;

    [Header("Serve flight")]
    [Tooltip("Horizontal speed of your serve, m/s (24 ≈ 90 km/h).")]
    public float playerServeSpeed = 31f;
    [Tooltip("How far from your aim point a serve can drift, metres.")]
    public float playerServeError = 0.55f;
    [Tooltip("Seconds before the next serve after a fault or let.")]
    public float replayDelay = 1.4f;

    HitBy gameServer = HitBy.Player;   // who serves this game (or served first in a tiebreak)

    /// <summary>
    /// Who serves this point. In a tiebreak the first point is served by the player whose turn it
    /// was, then the serve changes after the first point and every two points after that.
    /// </summary>
    public HitBy Server
    {
        get
        {
            var sm = ScoreManager.Instance;
            if (sm == null || !sm.InTiebreak) return gameServer;
            int n = sm.PointsPlayedThisGame;
            bool firstServes = n == 0 || ((n - 1) / 2) % 2 == 1;
            return firstServes ? gameServer : (gameServer == HitBy.Player ? HitBy.AI : HitBy.Player);
        }
    }
    public int Faults { get; private set; }
    /// <summary>Who serves this game (before tiebreak rotation).</summary>
    public HitBy GameServer => gameServer;
    public bool PlayerServing => Server == HitBy.Player;
    public bool DeuceCourt => ScoreManager.Instance == null || ScoreManager.Instance.PointsPlayedThisGame % 2 == 0;

    /// <summary>The ball has been served and has not bounced yet.</summary>
    public bool ServeInFlight { get; private set; }
    /// <summary>Waiting for the next serve after a fault or let (no point was played).</summary>
    public bool Replaying { get; private set; }
    public string ReplayLabel { get; private set; } = "";

    // Court measurements (world units = metres)
    public float NetZ { get; private set; }
    public float BaselineZ { get; private set; } = 11.69f;
    public float ServiceLineZ { get; private set; } = 6.3f;
    public float SinglesHalfWidth { get; private set; } = 4.0f;
    public float CourtY { get; private set; }
    public float NetTop { get; private set; } = 0.72f;
    float centerX;
    const float LineMargin = 0.06f; // ball touching the line is in

    bool netTouched, landedIn, pointOver;
    int hitsSinceServe;

    void Awake()
    {
        Instance = this;
        MeasureCourt();
        if (GetComponent<ServeAimMarker>() == null) gameObject.AddComponent<ServeAimMarker>();
    }

    void OnEnable()
    {
        MatchEvents.PointWon += OnPointWon;
        MatchEvents.Hit += OnHit;
    }

    void OnDisable()
    {
        MatchEvents.PointWon -= OnPointWon;
        MatchEvents.Hit -= OnHit;
        if (Instance == this) Instance = null;
    }

    void MeasureCourt()
    {
        var court = GameObject.FindGameObjectWithTag("Court");
        var col = court != null ? court.GetComponent<Collider>() : null;
        if (col != null)
        {
            Bounds b = col.bounds;
            centerX = b.center.x;
            NetZ = b.center.z;
            BaselineZ = b.extents.z;
            ServiceLineZ = b.extents.z * (6.40f / 11.885f);
            SinglesHalfWidth = b.extents.x * (4.115f / 5.485f);
            CourtY = b.max.y;
        }
        var net = FindAnyObjectByType<Net>();
        var netCol = net != null ? net.GetComponent<Collider>() : null;
        if (netCol != null) NetTop = netCol.bounds.max.y;
    }

    // ─────────────────────────────────────────
    // Positions
    // ─────────────────────────────────────────

    /// <summary>-1 for the end at z &lt; 0, +1 for the other (online, the guest plays from +z: MatchSides).</summary>
    static float EndSign(HitBy who) => MatchSides.EndSign(who);

    /// <summary>Which side of the centre mark the server stands on (+x or -x).</summary>
    public float ServerSideSign
    {
        get
        {
            // Deuce court = server's right. From the south end you face +z (right = +x); from the north, -x.
            float right = EndSign(Server) < 0f ? 1f : -1f;
            return DeuceCourt ? right : -right;
        }
    }

    /// <summary>Centre of the box the serve must land in.</summary>
    public Vector3 TargetBoxCenter
    {
        get
        {
            float xSign = -ServerSideSign;                       // diagonally opposite
            float zSign = -EndSign(Server);                      // receiver's half
            return new Vector3(centerX + xSign * SinglesHalfWidth * 0.5f, CourtY, NetZ + zSign * ServiceLineZ * 0.5f);
        }
    }

    public Vector2 TargetBoxHalfSize => new Vector2(SinglesHalfWidth * 0.5f, ServiceLineZ * 0.5f);

    public Vector3 ServerStandPosition(float y) =>
        new Vector3(centerX + ServerSideSign * 1.3f, y, NetZ + EndSign(Server) * (BaselineZ + 0.4f));

    public Vector3 ReceiverStandPosition(HitBy receiver, float y, float depth) =>
        new Vector3(TargetBoxCenter.x * 1.1f, y, NetZ + EndSign(receiver) * depth);

    /// <summary>Keeps the server behind the baseline, on the correct half, before the serve.</summary>
    public Vector3 ClampServer(Vector3 p)
    {
        float s = ServerSideSign;
        float x = Mathf.Clamp(Mathf.Abs(p.x - centerX), 0.3f, SinglesHalfWidth) * s + centerX;
        return new Vector3(x, p.y, NetZ + EndSign(Server) * (BaselineZ + 0.4f));
    }

    // ─────────────────────────────────────────
    // Point setup (called by Ball.ResetBall)
    // ─────────────────────────────────────────

    public void PreparePoint(Transform player, AIOpponent ai, Player remote = null)
    {
        if (pointOver) { Faults = 0; pointOver = false; }
        Replaying = false;
        ServeInFlight = false;
        netTouched = false;
        landedIn = false;
        hitsSinceServe = 0;

        HitBy receiver = PlayerServing ? HitBy.AI : HitBy.Player;
        if (player != null)
            player.position = PlayerServing ? ServerStandPosition(player.position.y) : ReceiverStandPosition(HitBy.Player, player.position.y, BaselineZ + 0.2f);
        if (ai != null)
            ai.PlaceAt(PlayerServing ? ReceiverStandPosition(receiver, ai.transform.position.y, BaselineZ + 0.2f) : ServerStandPosition(ai.transform.position.y));
        if (remote != null) // online: the guest (on their own machine)
            remote.PlaceAt(PlayerServing ? ReceiverStandPosition(receiver, remote.transform.position.y, BaselineZ + 0.2f) : ServerStandPosition(remote.transform.position.y));
    }

    /// <summary>Online guest: copy the host's serve state (already flipped to the guest's terms).</summary>
    public void ApplyMirror(HitBy gameServerLocal, int faults, bool inFlight, bool replaying, string replayLabel)
    {
        gameServer = gameServerLocal;
        Faults = faults;
        ServeInFlight = inFlight;
        Replaying = replaying;
        ReplayLabel = replayLabel;
    }

    // ─────────────────────────────────────────
    // Serve flight
    // ─────────────────────────────────────────

    /// <summary>Velocity that lands the ball on target (ballistic, no drag), slowed if needed to clear the net.</summary>
    // ── Serve power meter (filled by holding the serve button during the toss) ──
    /// <summary>Start of the sweet zone; 1 is the top of the meter; above 1 is overhit (red).</summary>
    public const float SweetMin = 0.78f;
    public const float MaxCharge = 1.3f;
    public static bool InSweetZone(float charge) => charge >= SweetMin && charge <= 1f;
    public static bool Overhit(float charge) => charge > 1f;

    /// <summary>Horizontal serve speed for a meter value: soft and safe at the bottom, full in the sweet zone, too hot above it.</summary>
    public float ServeSpeedFor(float charge) =>
        Overhit(charge) ? playerServeSpeed + (charge - 1f) * 35f
                        : Mathf.Lerp(20f, playerServeSpeed, Mathf.Clamp01(charge / SweetMin));

    /// <summary>How far the serve can drift from the aim point for a meter value.</summary>
    public float ServeSpreadFor(float charge) =>
        Overhit(charge) ? playerServeError * 2.4f
        : InSweetZone(charge) ? playerServeError * 0.6f
        : playerServeError * (0.5f + 0.5f * Mathf.Clamp01(charge));

    public Vector3 ServeVelocity(Vector3 from, Vector3 target, float horizontalSpeed) =>
        ServeVelocity(from, target, horizontalSpeed, true);

    /// <param name="clearNet">false for an overhit: no slowing down to make sure it clears the tape.</param>
    /// <summary>A kick serve is hit this much slower than a flat one at the same meter charge.</summary>
    public const float KickSpeedFactor = 0.85f;

    /// <param name="kick">Kick serve: topspin instead of the flat serve's dip; it has to clear the
    /// tape by much more (a safe, high second serve) and jumps up off the bounce.</param>
    public Vector3 ServeVelocity(Vector3 from, Vector3 target, float horizontalSpeed, bool clearNet, bool kick = false)
    {
        // serves fly with full serve dip; a kick serve with full topspin (BallFlight)
        float g = -Physics.gravity.y + (kick ? BallFlight.TopspinDip : BallFlight.ServeDip);
        float clearance = kick ? 0.35f : 0.15f;
        Vector3 d = target - from;
        float dist = new Vector2(d.x, d.z).magnitude;
        Vector3 best = Vector3.zero;

        for (float s = horizontalSpeed; s >= 8f; s -= 1f)
        {
            float t = dist / s;
            float vy = (d.y + 0.5f * g * t * t) / t;
            // Physics integrates in fixed steps (v += a·dt, then p += v·dt), which drops the ball an
            // extra ½·a·t·dt compared with the exact curve: ~10 cm by the net with the serve dip.
            // Starting ½·a·dt faster upward makes the stepped flight match the curve exactly.
            vy += 0.5f * g * Time.fixedDeltaTime;
            var v = new Vector3(d.x / t, vy, d.z / t);
            best = v;

            float f = Mathf.Abs(d.z) > 0.01f ? (NetZ - from.z) / d.z : -1f;
            if (!clearNet || f <= 0f || f >= 1f) return v;
            float tn = f * t;
            float yAtNet = from.y + (vy - 0.5f * g * Time.fixedDeltaTime) * tn - 0.5f * g * tn * tn; // the real (stepped) height
            if (yAtNet > NetTop + clearance) return v; // clears the tape (ball radius + margin)
        }
        return best;
    }

    public void OnServeHit()
    {
        ServeInFlight = true;
        netTouched = false;
        landedIn = false;
        hitsSinceServe = 0;
    }

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        if (shot != ShotType.Serve) hitsSinceServe++;
    }

    public void OnNetTouch()
    {
        if (ServeInFlight) netTouched = true;
    }

    /// <summary>The receiver may not play the serve before it bounces.</summary>
    public bool MustLetBounce(HitBy who) => Active && ServeInFlight && who != Server;

    /// <summary>First bounce of a serve. Returns true if the serve was good (rally continues).</summary>
    public bool OnServeBounce(Ball ball, Vector3 pos, bool isGrass)
    {
        ServeInFlight = false;

        Vector3 c = TargetBoxCenter;
        Vector2 half = TargetBoxHalfSize;
        float dx = Mathf.Abs(pos.x - c.x), dz = Mathf.Abs(pos.z - c.z);
        bool onReceiverSide = Mathf.Sign(pos.z - NetZ) == -EndSign(Server);
        bool inBox = !isGrass && onReceiverSide && dx <= half.x + LineMargin && dz <= half.y + LineMargin;

        if (inBox && netTouched)
        {
            Replay(ball, "LET", "Clipped the net  ·  serve again", countFault: false);
            return false;
        }
        if (inBox)
        {
            landedIn = true;
            return true;
        }

        string detail = !onReceiverSide ? "Into the net"
                      : Mathf.Abs(pos.z - NetZ) > ServiceLineZ + LineMargin ? "Long"
                      : "Wide";
        Fault(ball, detail);
        return false;
    }

    /// <summary>The serve never reached a good bounce (stuck on the net, etc.).</summary>
    public void Fault(Ball ball, string detail)
    {
        ServeInFlight = false;
        if (Faults >= 1)
        {
            // Second fault: point to the receiver
            Faults = 2;
            ball.AwardPoint(playerScored: !PlayerServing, PointReason.DoubleFault, detail);
            return;
        }
        Replay(ball, "FAULT", detail + "  ·  second serve", countFault: true);
    }

    void Replay(Ball ball, string headline, string detail, bool countFault)
    {
        if (countFault) Faults++;
        Replaying = true;
        ReplayLabel = Faults >= 1 ? "Second serve" : "First serve";
        MatchEvents.RaiseServeCall(headline, detail, Server);
        ball.ReplayServeAfter(replayDelay);
    }

    /// <summary>Was this point won by an untouched good serve?</summary>
    public bool IsAce(HitBy lastHitter) => Active && landedIn && hitsSinceServe == 0 && lastHitter == Server;

    void OnPointWon(bool playerScored, PointReason reason)
    {
        pointOver = true;
        ServeInFlight = false;
    }

    // ─────────────────────────────────────────
    // Games
    // ─────────────────────────────────────────

    public void OnGameEnded()
    {
        gameServer = gameServer == HitBy.Player ? HitBy.AI : HitBy.Player;
        Faults = 0;
    }

    /// <summary>The player due to serve the next game serves the first tiebreak point;
    /// the other one serves the first game of the next set (OnGameEnded flips it after).</summary>
    public void OnTiebreakStarted() => Faults = 0;

    public void ResetMatch()
    {
        gameServer = HitBy.Player;
        Faults = 0;
    }
}
