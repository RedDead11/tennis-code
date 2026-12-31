using UnityEngine;

public enum HitBy { None, Player, AI }

public class Ball : MonoBehaviour
{
    Rigidbody rb;
    Transform playerTransform;
    BallRules ballRules;

    [Header("Court")]
    public float courtCenterZ = 0f;

    [Header("Debug")]
    public int bounceCount = 0;
    public string lastBounceSide = "none";
    public bool ballInPlay = false;
    public HitBy lastHitBy = HitBy.None;

    bool lastSideWasPlayer = true;
    bool waitingForReset = false;
    float bodyHitGraceTimer = 0.3f;
    public bool WaitingForReset => waitingForReset;

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    // ─────────────────────────────────────────
    // Spin (see BallFlight for what each spin does)
    // ─────────────────────────────────────────

    public ShotType Spin { get; private set; } = ShotType.Flat;
    public float SpinStrength { get; private set; }
    Vector3 spinAxis;

    /// <summary>Called by whoever hits the ball.</summary>
    public void SetSpin(ShotType spin, float strength, Vector3 travelDirection)
    {
        Spin = spin;
        SpinStrength = Mathf.Clamp01(strength);
        Vector3 flat = new Vector3(travelDirection.x, 0f, travelDirection.z);
        spinAxis = flat.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, flat.normalized) : Vector3.right;
    }

    /// <summary>Extra in-flight acceleration from the current spin.</summary>
    public Vector3 SpinAcceleration => BallFlight.SpinAcceleration(Spin, SpinStrength);

    void FixedUpdate()
    {
        if (rb.isKinematic || !ballInPlay || waitingForReset || SpinStrength <= 0f) return;
        rb.AddForce(SpinAcceleration, ForceMode.Acceleration);
    }

    // The ball's mesh visibly rolls with its spin (purely visual, so the physics stays predictable)
    void LateUpdate()
    {
        // A fresh ball pops in at the server (grows from nothing) instead of just appearing there
        if (popTimer < PopTime)
        {
            popTimer += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(popTimer / PopTime);
            float s = 1f + 2.70158f * Mathf.Pow(k - 1f, 3) + 1.70158f * Mathf.Pow(k - 1f, 2); // OutBack
            for (int i = 0; i < visuals.Length; i++) visuals[i].localScale = visualScales[i] * s;
        }

        if (rb.isKinematic || SpinStrength <= 0.01f) return;
        float deg = BallFlight.VisualSpinRate(Spin) * SpinStrength * Time.deltaTime;
        foreach (Transform child in transform) child.RotateAround(transform.position, spinAxis, deg);
    }

    const float PopTime = 0.25f;
    float popTimer = PopTime;
    Transform[] visuals = new Transform[0];
    Vector3[] visualScales = new Vector3[0];

    TrailRenderer trail;
    RigidbodyInterpolation flightInterpolation = RigidbodyInterpolation.Interpolate;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        trail = GetComponent<TrailRenderer>();
        if (GetComponent<BallShadow>() == null) gameObject.AddComponent<BallShadow>();
        if (GetComponent<BallVisuals>() == null) gameObject.AddComponent<BallVisuals>();
        visuals = new Transform[transform.childCount];
        visualScales = new Vector3[transform.childCount];
        for (int i = 0; i < transform.childCount; i++) { visuals[i] = transform.GetChild(i); visualScales[i] = visuals[i].localScale; }
        flightInterpolation = rb.interpolation == RigidbodyInterpolation.None ? RigidbodyInterpolation.Interpolate : rb.interpolation;
        ballRules = GetComponent<BallRules>();
        GameManager.EnsureInstance().RegisterBall(this);
    }

    void Start()
    {
        // The online guest's ball is flown by NetBall from the host's; the rules run on the host
        if (MatchSides.IsGuest) { rb.isKinematic = true; return; }
        ResetBall();
    }

    Transform PlayerTransform
    {
        get
        {
            if (playerTransform == null && GameManager.Instance != null && GameManager.Instance.Player != null)
                playerTransform = GameManager.Instance.Player.transform;
            return playerTransform;
        }
    }

    // ─────────────────────────────────────────
    // The hitter's own body
    // ─────────────────────────────────────────

    // At contact the ball sits next to (often inside) the hitter's body collider; physics then shoves
    // it out sideways and the shot flies somewhere else. So the ball ignores the hitter's body from the
    // toss until a moment after contact.
    readonly System.Collections.Generic.Dictionary<Collider, float> ignoredBodies = new System.Collections.Generic.Dictionary<Collider, float>();
    Collider ballCollider;

    public void IgnoreBody(Collider body, float seconds)
    {
        if (body == null) return;
        if (ballCollider == null) ballCollider = GetComponent<Collider>();
        Physics.IgnoreCollision(ballCollider, body, true);
        ignoredBodies[body] = Time.time + seconds;
    }

    void RestoreBodies()
    {
        if (ignoredBodies.Count == 0) return;
        System.Collections.Generic.List<Collider> done = null;
        foreach (var kv in ignoredBodies)
            if (Time.time >= kv.Value) (done ??= new System.Collections.Generic.List<Collider>()).Add(kv.Key);
        if (done == null) return;
        foreach (var c in done)
        {
            if (c != null) Physics.IgnoreCollision(ballCollider, c, false);
            ignoredBodies.Remove(c);
        }
    }

    void Update()
    {
        RestoreBodies();
        if (MatchSides.IsGuest) return; // mirrored from the host (MirrorState)
        UpdatePendingAward();

        if (waitingForReset)
        {
            // Next point starts by itself after a short beat; the Next point button skips the wait
            autoResetRemaining -= Time.deltaTime;
            bool skip = GameInput.NextPoint.enabled && GameInput.NextPoint.WasPressedThisFrame();
            if (ScoreManager.Instance != null && ScoreManager.Instance.MatchOver) return; // end screen takes over
            if (skip || (autoAdvance && autoResetRemaining <= 0f)) SkipWait();
            return;
        }

        FollowServerBeforeServe();

        bool onPlayerSide = transform.position.z < courtCenterZ;

        if (onPlayerSide != lastSideWasPlayer)
        {
            bounceCount = 0;
            lastSideWasPlayer = onPlayerSide;
        }

        if (bodyHitGraceTimer > 0f)
            bodyHitGraceTimer -= Time.deltaTime;

        CheckDeadBall();
        CheckLeftArena();
    }

    // Safety net: a ball in play that leaves the arena (or drops through the ground) still
    // finishes the point by the rules instead of falling forever with the point never ending.
    void CheckLeftArena()
    {
        if (!ballInPlay || waitingForReset || rb.isKinematic) return;
        Vector3 p = rb.position;
        bool gone = p.y < -1.5f || Mathf.Abs(p.x) > 22f || Mathf.Abs(p.z - courtCenterZ) > 30f;
        if (!gone) return;

        if (ServeController.Active && ServeController.Instance.ServeInFlight)
        {
            ServeController.Instance.Fault(this, "Long");
            return;
        }
        // Already bounced in on the far side: the receiver never got it. Never bounced: it was out.
        bool hitterWins = bounceCount >= 1;
        bool playerHit = lastHitBy == HitBy.Player;
        bool playerScored = hitterWins ? playerHit : !playerHit;
        bool ace = hitterWins && ServeController.Active && ServeController.Instance.IsAce(lastHitBy);
        AwardPoint(playerScored, ace ? PointReason.Ace : hitterWins ? PointReason.DoubleBounce : PointReason.Out);
    }

    // A ball that stops moving mid-rally (e.g. resting on the net) is a lost
    // point for whoever hit it last.
    float deadBallTimer = 0f;
    const float DEAD_BALL_TIME = 1.5f;

    void CheckDeadBall()
    {
        bool stalled = ballInPlay && !rb.isKinematic && lastHitBy != HitBy.None
                       && rb.linearVelocity.sqrMagnitude < 0.04f;

        deadBallTimer = stalled ? deadBallTimer + Time.deltaTime : 0f;

        if (deadBallTimer >= DEAD_BALL_TIME)
        {
            deadBallTimer = 0f;
            if (ServeController.Active && ServeController.Instance.ServeInFlight)
                ServeController.Instance.Fault(this, "Into the net");
            else
                AwardPoint(playerScored: lastHitBy == HitBy.AI, PointReason.DeadBall);
        }
    }

    public void OnNetTouch()
    {
        // Rally: rules are decided on the bounce. Serve: remember it for a possible let.
        if (ServeController.Active) ServeController.Instance.OnNetTouch();
        if (AudioManager.Instance != null) AudioManager.Instance.PlayNetCord(transform.position);
    }

    // ─────────────────────────────────────────
    // Collision
    // ─────────────────────────────────────────

    void OnCollisionEnter(Collision collision)
    {
        bool wall = collision.transform.name.StartsWith("Wall ");
        // The thump plays even after the point is over (a dead ball still hits the wall)
        if (wall && AudioManager.Instance != null && collision.relativeVelocity.magnitude > 2f)
            AudioManager.Instance.PlayWallHit(transform.position);
        if (waitingForReset) return;
        if (!ballInPlay) return;

        bool isCourt = collision.gameObject.CompareTag("Court");
        if (MatchSides.IsGuest)
        {
            // Guest: only the look and sound of a bounce (the host's game decides what it means)
            if (!isCourt && !collision.gameObject.CompareTag("Grass")) return;
            AudioManager.Instance?.PlayBounceSound(Mathf.Min(bounceCount + 1, 2), transform.position);
            MatchEvents.RaiseBounce(transform.position, isCourt);
            rb.linearVelocity = BallFlight.BounceResponse(rb.linearVelocity, Spin, SpinStrength);
            SpinStrength *= BallFlight.SpinKeptAfterBounce;
            return;
        }
        bool isGrass = collision.gameObject.CompareTag("Grass");
        bool isPlayer = collision.gameObject.CompareTag("Player");
        bool isAI = collision.gameObject.CompareTag("AI");

        // The stadium wall (backstop) ends the point on contact, as on a real court
        if (wall)
        {
            ballRules.OnHitWall();
            return;
        }

        // Ball hit a player body
        if (isPlayer || isAI)
        {
            if (bodyHitGraceTimer > 0f) return; // just hit, ignore body collision
            // Whose body: by which end they play from (online both players share the Player tag)
            bool opponentBody = collision.transform.position.z > courtCenterZ;
            ballRules.OnHitPlayer(opponentBody);
            return;
        }

        if (!isCourt && !isGrass) return;

        bool onPlayerSide = transform.position.z < courtCenterZ;

        bounceCount++;
        lastBounceSide = onPlayerSide ? "Player" : "AI";

        AudioManager.Instance.PlayBounceSound(bounceCount, transform.position);
        MatchEvents.RaiseBounce(transform.position, isCourt);

        // Spin shapes the bounce (topspin kicks, slice stays low), then partly wears off
        rb.linearVelocity = BallFlight.BounceResponse(rb.linearVelocity, Spin, SpinStrength);
        SpinStrength *= BallFlight.SpinKeptAfterBounce;

        ballRules.OnBounce(bounceCount, onPlayerSide, isCourt, isGrass);
    }

    // ─────────────────────────────────────────
    // Net
    // ─────────────────────────────────────────

    public void NetFoul(bool cameFromPlayerSide)
    {
        if (waitingForReset) return;
        ballRules.OnNetFoul(cameFromPlayerSide);
    }

    // ─────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────

    [Header("Between points")]
    [Tooltip("Start the next point automatically after a short pause.")]
    public bool autoAdvance = true;
    public float autoAdvanceDelay = 2.4f;
    float autoResetRemaining;
    /// <summary>Seconds until the next point starts by itself (while waiting).</summary>
    public float AutoResetRemaining => Mathf.Max(0f, autoResetRemaining);

    public void AwardPoint(bool playerScored, PointReason reason = PointReason.DoubleBounce, string detail = "")
    {
        if (waitingForReset || pendingAward) return;
        if (MatchSides.IsGuest) return;

        // Online: a ball on the guest's side that they may have hit on their screen (their swing is
        // still on its way over the network) — wait that long before calling it
        if (MatchSides.Online && playerScored && lastHitBy == HitBy.Player && transform.position.z > courtCenterZ - 0.3f)
        {
            pendingAward = true;
            pendingScored = playerScored; pendingReason = reason; pendingDetail = detail;
            pendingUntil = Time.time + NetMatch.GuestGrace;
            if (PlayerHit.NetDebug) Debug.Log($"[NET] holding {reason} for {NetMatch.GuestGrace * 1000f:F0} ms (guest may have hit it)");
            return;
        }
        AwardPointNow(playerScored, reason, detail);
    }

    bool pendingAward, pendingScored;
    PointReason pendingReason;
    string pendingDetail;
    float pendingUntil;

    /// <summary>The guest's hit arrived in time: the point goes on.</summary>
    public void CancelPendingAward() => pendingAward = false;

    void UpdatePendingAward()
    {
        if (!pendingAward || Time.time < pendingUntil) return;
        pendingAward = false;
        if (PlayerHit.NetDebug) Debug.Log($"[NET] no guest hit in time: {pendingReason}");
        AwardPointNow(pendingScored, pendingReason, pendingDetail);
    }

    void AwardPointNow(bool playerScored, PointReason reason, string detail)
    {
        if (waitingForReset) return;
        if (MatchSettings.Practice && PracticeMode.Instance != null)
        {
            // Practice: no score, just a verdict, and the machine feeds again shortly
            PracticeMode.Instance.OnBallDead(playerScored, reason);
            ReplayServeAfter(0.9f);
            return;
        }
        waitingForReset = true;
        autoResetRemaining = autoAdvanceDelay;
        MatchEvents.LastPointDetail = detail;
        MatchEvents.RaisePointWon(playerScored, reason); // reason first, then the umpire's call
        ScoreManager.Instance.AddScore(playerScored);
        ResetBallPhysics();
        ScoreManager.Instance.ShowResetPrompt();
    }

    /// <summary>A fault or let: no point is played, the same server serves again after a beat.</summary>
    public void ReplayServeAfter(float delay)
    {
        waitingForReset = true;
        autoResetRemaining = delay;
        ResetBallPhysics();
    }

    // Before the serve the ball stays in the server's hand while they pick their spot on the baseline
    // (the AI holds its own; a server's toss takes over once it starts)
    void FollowServerBeforeServe()
    {
        if (ballInPlay || waitingForReset || !rb.isKinematic || !ServeController.Active || MatchSettings.Practice) return;
        Transform t = null;
        if (ServeController.Instance.PlayerServing)
        {
            var p = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (p != null && !p.ServeInProgress) t = p.transform;
        }
        else
        {
            var remote = NetMatch.Instance != null ? NetMatch.Instance.GuestPlayer : null;
            if (remote != null && !remote.ServeInProgress) t = remote.transform;
        }
        if (t == null) return;
        Vector3 rest = t.position + t.right * 0.75f + Vector3.up * 2f + t.forward * 0.5f;
        if ((rest - transform.position).sqrMagnitude > 0.0001f) Teleport(rest);
    }

    /// <summary>Ends the wait between points and sets up the next one.</summary>
    public void SkipWait()
    {
        if (!waitingForReset || MatchSides.IsGuest) return;
        if (ScoreManager.Instance != null && ScoreManager.Instance.MatchOver) return;
        ScoreManager.Instance?.HideResetPrompt();
        ResetBall();
    }

    /// <summary>Online guest: the host's ball state (in the guest's terms).</summary>
    public void MirrorState(bool inPlay, bool waiting, float resetRemaining, HitBy last, int bounces)
    {
        ballInPlay = inPlay;
        waitingForReset = waiting;
        autoResetRemaining = resetRemaining;
        lastHitBy = last;
        bounceCount = bounces;
    }

    public void ResetBall()
    {
        pendingAward = false;
        bounceCount = 0;
        lastBounceSide = "none";
        lastSideWasPlayer = true;
        waitingForReset = false;
        ballInPlay = false;
        lastHitBy = HitBy.None;
        deadBallTimer = 0f;
        SetSpin(ShotType.Flat, 0f, Vector3.forward);
        popTimer = 0f; // grow in at the server

        ResetBallPhysics();
        rb.isKinematic = true;

        if (MatchSettings.Practice && PracticeMode.Instance != null)
        {
            Teleport(PracticeMode.Instance.Mouth); // back into the ball machine
            return;
        }

        if (ServeController.Active)
        {
            // Put both players in their serve / return positions, then give the ball to the server
            var ai = FindAnyObjectByType<AIOpponent>();
            var remote = NetMatch.Instance != null ? NetMatch.Instance.GuestPlayer : null;
            ServeController.Instance.PreparePoint(PlayerTransform, ai, remote);
            if (!ServeController.Instance.PlayerServing && ai != null)
            {
                Teleport(ai.transform.position + new Vector3(0f, 1.1f, -0.4f));
                return;
            }
            if (!ServeController.Instance.PlayerServing && remote != null)
            {
                // The guest serves: the ball waits at their hand (they face -z, so mirrored)
                Teleport(ServeController.Instance.ServerStandPosition(0f) + new Vector3(-0.75f, 2f, -0.5f));
                return;
            }
        }
        if (PlayerTransform == null) { Teleport(new Vector3(0f, 2f, courtCenterZ)); return; }
        Teleport(PlayerTransform.position + new Vector3(0.75f, 2, 0.5f));
    }

    /// <summary>
    /// Moves the ball instantly. Sets the physics pose too: an interpolated kinematic body moved by
    /// its transform alone can keep its old physics position, and would launch from there.
    /// </summary>
    public void Teleport(Vector3 position)
    {
        // While held / waiting the ball is kinematic, and it must NOT be interpolated: an interpolated
        // body moved instantly is drawn gliding from its old spot, so the ball streaked across the
        // court for a few frames on every reset. Interpolation comes back when the ball is hit.
        if (rb.isKinematic) rb.interpolation = RigidbodyInterpolation.None;

        bool far = (transform.position - position).sqrMagnitude > 1f;
        transform.position = position;
        rb.position = position;
        if (far && trail != null) trail.Clear(); // no trail line drawn across the jump
    }

    public void SetBallInPlay()
    {
        ballInPlay = true;
        rb.isKinematic = false;
        rb.interpolation = flightInterpolation; // smooth again while it flies
        bodyHitGraceTimer = 0.3f; // ignore body hits for 0.3s after being hit
    }

    void ResetBallPhysics()
    {
        if (rb.isKinematic) return; // a kinematic body has no velocity (and Unity warns if you set it)
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }
}