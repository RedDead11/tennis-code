using NaughtyAttributes;
using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// Smash is appended (not inserted) so serialized values of the others stay the same
public enum ShotType { Slice, Flat, Topspin, Lob, Serve, Smash }

public class PlayerHit : NetworkBehaviour
{
    // Shot buttons come from GameInput (keyboard + gamepad, rebindable in Controls)

    [HorizontalLine(color: EColor.Green)]
    [Header("Hit Force")]
    [Range(0f, 50f)] public float minHitForce = 10f;
    [Range(0f, 50f)] public float maxHitForce = 40f;
    [Range(0f, 2f)] public float maxHoldTime = 1f;

    [HorizontalLine(color: EColor.Blue)]
    [Header("Shot Settings")]
    [Range(0f, 2f)] public float error = 1f;

    [Header("Arc Per Shot")]
    public float sliceArc = 1f;
    public float flatArc = 4f;
    public float topspinArc = 6f;
    public float lobArc = 12f;

    [Header("Force Multiplier Per Shot")]
    public float sliceForceMultiplier = 1.1f;
    public float flatForceMultiplier = 1f;
    public float topspinForceMultiplier = 0.85f;
    public float lobForceMultiplier = 0.6f;

    [Header("Court")]
    public Transform opponentCourtCenter;

    [Header("UI")]
    [SerializeField] TextMeshProUGUI shotTypeText;
    public float shotTextDuration = 1.5f;

    [HideInInspector] public bool isHitting = false;
    public float PowerPercent => Mathf.Clamp01(holdTime / maxHoldTime);
    public bool IsHolding => isHolding;
    public ShotType CurrentShot => currentShot;

    const float MAX_SAFE_WIDTH = 3.9f;
    const float MAX_SAFE_DEPTH = 5.8f;

    Rigidbody ballRb;
    Animator playerAnimator;
    Ball ball;

    public Vector3 targetPosition;
    bool ballInRange = false;
    bool isHolding = false;
    bool isServing = false;
    float holdTime = 0f;
    ShotType currentShot;

    BallLandingPredictor predictor;
    NetworkObject ownerNetObject;

    [Tooltip("Resize the hit trigger so it covers forehand, backhand and the ball coming at your body.")]
    public bool widenReach = true;
    public Vector3 reachCenter = new Vector3(0f, 1.3f, 0.55f);  // local to the player, metres
    public Vector3 reachSize = new Vector3(3.0f, 2.6f, 2.4f);   // wide, tall enough for topspin kicks

    void Awake()
    {
        playerAnimator = GetComponentInParent<Animator>();
        ownerNetObject = GetComponentInParent<NetworkObject>();

        // The scene trigger only covered the forehand side up to ~2 m high: balls at the body or the
        // backhand were unreachable and hit the player instead (measured with a playtest bot)
        var box = GetComponent<BoxCollider>();
        if (widenReach && box != null)
        {
            Transform root = transform.root;
            Vector3 worldCenter = root.TransformPoint(reachCenter);
            box.center = transform.InverseTransformPoint(worldCenter);
            Vector3 ls = transform.lossyScale;
            box.size = new Vector3(reachSize.x / Mathf.Max(0.0001f, Mathf.Abs(ls.x)),
                                   reachSize.y / Mathf.Max(0.0001f, Mathf.Abs(ls.y)),
                                   reachSize.z / Mathf.Max(0.0001f, Mathf.Abs(ls.z)));
        }

        if (shotTypeText != null)
            shotTypeText.gameObject.SetActive(false);
    }

    IEnumerator Start()
    {
        while (GameManager.Instance == null || GameManager.Instance.Ball == null)
            yield return null;

        ball = GameManager.Instance.Ball;
        ballRb = ball.GetComponent<Rigidbody>();
        predictor = ball.GetComponent<BallLandingPredictor>();
        opponentCourtCenter = GameManager.Instance.player2CourtCenter;
    }

    void Update()
    {
        if (ballRb == null) return; // still waiting for the ball to spawn
        bool isMultiplayer = GameManager.Instance.currentMode == GameMode.Multuplayer;
        if (isMultiplayer && (ownerNetObject == null || !ownerNetObject.IsOwner)) return;

        SmashComing = PredictSmash();
        TrackHoldTime();
        SwingAssist();
        if (!isHitting) CalculateTarget();
        UpdateTrajectoryPreview();
    }

    // ─────────────────────────────────────────
    // Swing timing assist
    // ─────────────────────────────────────────

    [Header("Swing Assist")]
    [Tooltip("A release this many seconds before the ball arrives still swings when it gets there.")]
    public float earlyReleaseWindow = 0.55f;
    [Tooltip("Still holding when the ball is about to pass you: swing automatically with the power charged so far.")]
    public bool autoSwingWhenHolding = true;

    bool pendingSwing;
    float pendingSince, pendingHold;
    ShotType pendingShot;

    void SwingAssist()
    {
        if (isHitting) { pendingSwing = false; return; }

        // Early release: swing as soon as the ball is in reach
        if (pendingSwing)
        {
            if (Time.time - pendingSince > earlyReleaseWindow) pendingSwing = false;
            else if (CanStrike())
            {
                pendingSwing = false;
                holdTime = pendingHold;
                currentShot = pendingShot;
                PerformHit();
                return;
            }
        }

        // Late: still charging as the ball reaches its closest point -> swing now rather than miss
        if (autoSwingWhenHolding && isHolding && CanStrike() && BallPassing())
        {
            isHolding = false;
            PerformHit();
        }
    }

    // The ball is level with (or behind) us and still travelling back past us
    bool BallPassing()
    {
        Transform me = transform.root;
        Vector3 fwd = me.forward;
        Vector3 rel = ballRb.position - me.position;
        return Vector3.Dot(rel, fwd) < 0.35f && Vector3.Dot(ballRb.linearVelocity, fwd) < 0f;
    }

    // ─────────────────────────────────────────
    // Input
    // ─────────────────────────────────────────

    void TrackHoldTime()
    {
        ShotButton(GameInput.Flat, ShotType.Flat);
        ShotButton(GameInput.Slice, ShotType.Slice);
        ShotButton(GameInput.Topspin, ShotType.Topspin);
        ShotButton(GameInput.Lob, ShotType.Lob);
    }

    // Press = start charging this shot, hold = build power, release = swing (if the ball is in reach)
    void ShotButton(InputAction action, ShotType type)
    {
        if (action == null || !action.enabled) return;

        // Before the serve, the shot buttons don't charge (Flat starts your serve instead, in Player)
        if (ServeController.Active && ball != null && !ball.ballInPlay) { isHolding = false; return; }

        if (action.WasPressedThisFrame()) { holdTime = 0f; isHolding = true; currentShot = type; }
        if (action.IsPressed() && isHolding && currentShot == type) holdTime += Time.deltaTime;
        if (action.WasReleasedThisFrame() && isHolding && currentShot == type)
        {
            isHolding = false;
            if (CanStrike() && !isHitting) PerformHit();
            else if (ball != null && ball.ballInPlay && !ball.WaitingForReset)
            {
                // Released a little early: remember it and swing when the ball arrives
                pendingSwing = true;
                pendingSince = Time.time;
                pendingHold = holdTime;
                pendingShot = type;
            }
        }
    }

    // In reach, the rally is live, and (when returning serve) the serve has already bounced
    bool CanStrike()
    {
        if (!ballInRange && !InSmashReach()) return false;
        if (!ServeController.Active) return true;
        return ball.ballInPlay && !ball.WaitingForReset && !ServeController.Instance.MustLetBounce(HitBy.Player);
    }

    // ─────────────────────────────────────────
    // Smash: a high ball coming down near you is put away overhead
    // ─────────────────────────────────────────

    [Header("Smash")]
    [Tooltip("A ball struck at or above this height (not with Lob) becomes a smash.")]
    public float smashMinHeight = 2.1f;
    public float smashMaxHeight = 3.6f;
    [Tooltip("How far from the hitting shoulder (horizontally) an overhead can still reach.")]
    public float smashReach = 1.5f;
    public Vector2 smashSpeed = new Vector2(25f, 34f); // m/s, by how long the button was held

    /// <summary>A high ball is dropping into your overhead reach soon (the HUD shows a SMASH cue).</summary>
    public bool SmashComing { get; private set; }

    Transform Me => transform.root;
    Vector3 SmashCenter => Me.position + Me.forward * 0.4f + Me.right * 0.3f;
    bool OnMySide(Vector3 p) => ball != null && Mathf.Sign(p.z - ball.courtCenterZ) == Mathf.Sign(Me.position.z - ball.courtCenterZ);
    bool BallLive => ball != null && ball.ballInPlay && !ball.WaitingForReset && !(ServeController.Active && ServeController.Instance.ServeInFlight && ball.lastHitBy == HitBy.Player);

    bool InSmashReach()
    {
        if (ballRb == null || !BallLive || isServing) return false;
        Vector3 p = ballRb.position;
        if (p.y < smashMinHeight || p.y > smashMaxHeight || !OnMySide(p) || Mathf.Abs(p.z - ball.courtCenterZ) >= 11f) return false;
        Vector3 c = SmashCenter;
        return new Vector2(p.x - c.x, p.z - c.z).magnitude < smashReach;
    }

    // Steps the flight ahead: will it pass through overhead height within a step or two of us?
    bool PredictSmash()
    {
        if (ballRb == null || !BallLive || ball.lastHitBy == HitBy.Player && OnMySide(ballRb.position)) return false;
        Vector3 p = ballRb.position, v = ballRb.linearVelocity;
        ShotType spin = ball.Spin; float strength = ball.SpinStrength;
        Vector3 c = SmashCenter;
        const float dt = 0.03f;
        for (int i = 0; i < 50; i++) // 1.5 s ahead
        {
            v += (Physics.gravity + BallFlight.SpinAcceleration(spin, strength)) * dt;
            p += v * dt;
            if (p.y <= 0f) return false;
            if (p.y >= smashMinHeight && p.y <= smashMaxHeight && v.y < 2f && OnMySide(p) && Mathf.Abs(p.z - ball.courtCenterZ) < 11f
                && new Vector2(p.x - c.x, p.z - c.z).magnitude < smashReach + 1.2f) return true;
        }
        return false;
    }

    AnimationClip serveClip; float serveHitTime = -1f;

    // The serve swing is an overhead too: start it just before its contact frame, sped up
    void PlaySmashAnimation()
    {
        if (playerAnimator == null) return;
        if (serveHitTime < 0f && playerAnimator.runtimeAnimatorController != null)
        {
            foreach (var clip in playerAnimator.runtimeAnimatorController.animationClips)
                foreach (var e in clip.events)
                    if (e.functionName == "ServeHit") { serveClip = clip; serveHitTime = e.time; }
            if (serveHitTime < 0f) serveHitTime = 0f;
        }
        if (serveClip == null) { playerAnimator.SetTrigger("Swing"); return; }
        playerAnimator.Play("Serve", 0, Mathf.Clamp01((serveHitTime - 0.45f) / serveClip.length));
        playerAnimator.speed = 2.2f;
        CancelInvoke(nameof(RestoreAnimSpeed));
        Invoke(nameof(RestoreAnimSpeed), 0.55f);
    }

    void RestoreAnimSpeed()
    {
        var pl = GetComponentInParent<Player>();
        if (playerAnimator != null && (pl == null || !pl.ServeInProgress)) playerAnimator.speed = 1f;
    }

    bool AimingServe => ServeController.Active && ServeController.Instance.PlayerServing && ball != null && !ball.ballInPlay;

    // ─────────────────────────────────────────
    // Shot Logic
    // ─────────────────────────────────────────

    void CalculateTarget()
    {
        if (opponentCourtCenter == null) return;

        Vector2 aim = GameInput.Move.enabled ? GameInput.Move.ReadValue<Vector2>() : Vector2.zero;

        // Before the toss the stick walks you along the baseline; it aims once the serve has started
        if (AimingServe)
        {
            var me = GetComponentInParent<Player>();
            if (me != null && !me.ServeInProgress) aim = Vector2.zero;
        }
        // From the far end (online guest) the stick points the other way in the world
        Vector3 aimWorld = MatchSides.StickToWorld(aim);

        if (AimingServe)
        {
            // Serve: aim inside the service box (left/right = wide or T, up/down = deep or short)
            var serve = ServeController.Instance;
            Vector2 half = serve.TargetBoxHalfSize;
            // Most of the box is reachable; the aim ring shows how far the serve may drift from here
            targetPosition = serve.TargetBoxCenter + new Vector3(aimWorld.x * half.x * 0.88f, 0f, aimWorld.z * half.y * 0.85f);
            // A serve can't drop in right behind the net at pace: keep short aims 1.6 m past it
            float fromNet = Mathf.Abs(targetPosition.z - serve.NetZ);
            if (fromNet < 1.6f) targetPosition.z = serve.NetZ + Mathf.Sign(targetPosition.z - serve.NetZ) * 1.6f;
            return;
        }

        // The other half of the court (online, the guest's opponent is at the south end)
        var gm = GameManager.Instance;
        Transform far = MatchSides.LocalIsSouth ? gm.player2CourtCenter : gm.player1CourtCenter;
        targetPosition = (far != null ? far : opponentCourtCenter).position;
        targetPosition.x += aimWorld.x * MAX_SAFE_WIDTH;
        targetPosition.z += aimWorld.z * MAX_SAFE_DEPTH;
        // Shot error is rolled once at the moment of the hit (see PerformHit),
        // not every frame, so the aim and trajectory preview stay steady.
    }

    Collider BodyCollider => GetComponentInParent<Player>() != null ? GetComponentInParent<Player>().GetComponent<Collider>() : null;

    public bool LastSwingWasBackhand { get; private set; }

    bool HasTrigger(string name)
    {
        foreach (var p in playerAnimator.parameters) if (p.name == name) return true;
        return false;
    }

    void PerformHit()
    {
        ball.IgnoreBody(BodyCollider, 0.35f); // don't let our own body knock the shot off line
        isHitting = true;

        bool serving = isServing && ServeController.Active;
        // Overhead: any shot but the lob, struck above head height, is a smash
        // (inside the court: a high-kicking ball taken behind the baseline is just a high ball)
        bool smash = !serving && currentShot != ShotType.Lob && ballRb.position.y >= smashMinHeight
                     && Mathf.Abs(ballRb.position.z - ball.courtCenterZ) < 11f;
        if (smash) currentShot = ShotType.Smash;

        // Roll the shot error once for this hit (serves use the serve's own, smaller drift)
        float err = serving ? ServeController.Instance.ServeSpreadFor(serveCharge) : smash ? error * 0.6f : error;
        // Overhit serve: flies deeper than aimed (it was hit too hard)
        if (serving && ServeController.Overhit(serveCharge))
            targetPosition.z += Mathf.Sign(targetPosition.z) * (2.5f + (serveCharge - 1f) * 6f); // 2.5-4.3 m long
        targetPosition.x += Random.Range(-err, err);
        targetPosition.z += Random.Range(-err, err);

        ball.SetBallInPlay();
        predictor?.HideTrajectory();
        ball.lastHitBy = HitBy.Player;

        float t = Mathf.Clamp01(holdTime / maxHoldTime);
        float currentForce = Mathf.Lerp(minHitForce, maxHitForce, t);
        holdTime = 0f;

        float arc = GetArc();
        float forceMultiplier = GetForceMultiplier();
        currentForce *= forceMultiplier;

        if (smash) PlaySmashAnimation();
        else if (playerAnimator != null && !isServing)
        {
            // Ball on your left: backhand (mirrored swing), otherwise forehand
            float side = transform.root.InverseTransformPoint(ballRb.position).x;
            bool backhand = side < -0.15f && HasTrigger("SwingBackhand");
            playerAnimator.SetTrigger(backhand ? "SwingBackhand" : "Swing");
            LastSwingWasBackhand = backhand;
        }

        ballRb.linearVelocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;

        Vector3 direction = (targetPosition - ballRb.position).normalized;
        Vector3 finalVelocity = direction * currentForce;
        finalVelocity.y = arc;

        if (smash)
        {
            // Hammered down into the court: as fast as the held power says, slowed only if it must to clear the net
            float netTop = ServeController.Instance != null ? ServeController.Instance.NetTop : 0.92f;
            finalVelocity = BallFlightSolve.Solve(ballRb.position, targetPosition, Mathf.Lerp(smashSpeed.x, smashSpeed.y, t),
                                                  ShotType.Flat, 0f, netTop, ball.courtCenterZ, 0.12f);
        }
        else if (serving)
        {
            // A serve flies to the aimed spot over the net (rules then judge where it lands)
            var sc = ServeController.Instance;
            float speed = sc.ServeSpeedFor(serveCharge) * (kickServe ? ServeController.KickSpeedFactor : 1f);
            finalVelocity = sc.ServeVelocity(ballRb.position, targetPosition, speed, clearNet: !ServeController.Overhit(serveCharge), kick: kickServe);
            ServeController.Instance.OnServeHit();
        }

        // Spin: decides how the ball dips / floats in the air and how it bounces (BallFlight)
        // (a kick serve carries heavy topspin: it loops over the net and jumps up off the bounce)
        ball.SetSpin(serving ? (kickServe ? ShotType.Topspin : ShotType.Serve) : currentShot, serving ? 1f : SpinFor(currentShot, t), finalVelocity);

        // Singleplayer and the online host: the ball is ours. The online guest shows the shot at once
        // (prediction) and sends it to the host, whose ball is the real one.
        ballRb.AddForce(finalVelocity, ForceMode.VelocityChange);
        if (MatchSides.IsGuest)
        {
            ShotType sent = serving ? ShotType.Serve : currentShot;
            float spinAmt = serving ? 1f : SpinFor(currentShot, t);
            ball.GetComponent<NetBall>()?.NotePredictedHit();
            GuestHitRpc(ballRb.position, finalVelocity, (byte)sent, spinAmt, serving ? 0.8f : t, serving, kickServe);
        }

        // Sound, effects and HUD all react to this one announcement
        MatchEvents.RaiseHit(HitBy.Player, serving ? ShotType.Serve : currentShot, serving ? 0.8f : smash ? Mathf.Max(0.85f, t) : t, ballRb.position, finalVelocity.magnitude);

        ShowShotType();

        Invoke(nameof(UnlockMovement), 0.5f);
    }

    /// <summary>
    /// Host: the guest hit the ball on their screen. Their screen shows the ball where the host's is
    /// (NetBall), so take the shot from where they struck it, moved on by the time the message took.
    /// On the host the guest is the opponent ("AI" side).
    /// </summary>
    /// <summary>Log the host's handling of the guest's hits (latency testing).</summary>
    public static bool NetDebug = false;

    [Rpc(SendTo.Server)]
    void GuestHitRpc(Vector3 position, Vector3 velocity, byte shot, float spin, float power, bool serve, bool kick)
    {
        // The guest swung half a round trip ago
        float lagIn = NetBall.OneWayDelay(NetworkManager, OwnerClientId);
        string Reject()
        {
            if (ballRb == null || ball == null) return "no ball";
            if (ball.WaitingForReset) return "point already over";
            var rules = ServeController.Active ? ServeController.Instance : null;
            if (serve) return ball.ballInPlay || rules == null || rules.Server != HitBy.AI ? "not their serve" : null;
            if (!ball.ballInPlay) return "ball not in play";
            if ((ballRb.position - position).magnitude > 6f) return "too far from the real ball";
            if (ball.lastHitBy == HitBy.AI) return "already played it";
            if (rules != null && rules.MustLetBounce(HitBy.AI)) return "serve not bounced yet";
            return null;
        }
        string why = Reject();
        if (NetDebug) Debug.Log($"[NET] guest {(ShotType)shot} lag {lagIn * 1000f:F0} ms, ball off by {(ballRb.position - position).magnitude:F2} m -> {(why ?? "OK")}");
        if (why != null) return;
        var serveRules = ServeController.Active ? ServeController.Instance : null;

        ball.CancelPendingAward();
        GetComponentInParent<Player>()?.EndRemoteServe();
        ball.IgnoreBody(BodyCollider, 0.35f);
        ball.SetBallInPlay();
        ball.lastHitBy = HitBy.AI;
        ball.bounceCount = 0;

        var type = (ShotType)shot;
        ShotType flight = serve ? (kick ? ShotType.Topspin : ShotType.Serve) : type;
        ball.SetSpin(flight, spin, velocity);
        Vector3 p = position, v = velocity;
        NetBall.Advance(ref p, ref v, flight, spin, lagIn);
        ball.Teleport(p);
        ballRb.linearVelocity = v;
        ballRb.angularVelocity = Vector3.zero;

        if (serve) serveRules.OnServeHit();
        MatchEvents.RaiseHit(HitBy.AI, type, power, position, velocity.magnitude);
    }

    // ─────────────────────────────────────────
    // Shot Type UI
    // ─────────────────────────────────────────

    void ShowShotType()
    {
        // The match HUD shows each shot (name + speed); this older label would double it up
        if (FindAnyObjectByType<MatchHUD>() != null) { HideShotType(); return; }
        if (shotTypeText == null) return;

        CancelInvoke(nameof(HideShotType));

        shotTypeText.gameObject.SetActive(true);
        shotTypeText.text = currentShot switch
        {
            ShotType.Slice => "Slice",
            ShotType.Flat => "Flat",
            ShotType.Topspin => "Topspin",
            ShotType.Lob => "Lob",
            ShotType.Smash => "Smash",
            _ => ""
        };

        Invoke(nameof(HideShotType), shotTextDuration);
    }

    void HideShotType()
    {
        if (shotTypeText != null)
            shotTypeText.gameObject.SetActive(false);
    }

    void UpdateTrajectoryPreview()
    {
        bool smashNext = currentShot != ShotType.Lob && ballRb.position.y >= smashMinHeight; // a smash isn't the previewed arc
        if (!isHolding || !ballInRange || smashNext)
        {
            predictor?.HideTrajectory();
            return;
        }

        float t = Mathf.Clamp01(holdTime / maxHoldTime);
        float previewForce = Mathf.Lerp(minHitForce, maxHitForce, t) * GetForceMultiplier();
        float arc = GetArc();

        Vector3 direction = (targetPosition - ballRb.position).normalized;
        Vector3 previewVel = direction * previewForce;
        previewVel.y = arc;

        predictor?.SetTrajectoryColor(MatchEvents.ShotColor(currentShot));
        predictor?.ShowTrajectory(ballRb.position, previewVel, currentShot, SpinFor(currentShot, t));
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    /// <summary>How much spin a shot carries: a bigger swing brushes more topspin / slice onto the ball.</summary>
    static float SpinFor(ShotType shot, float power01) => shot switch
    {
        ShotType.Topspin => 0.6f + 0.4f * power01,
        ShotType.Slice => 0.6f + 0.4f * power01,
        ShotType.Lob => 0.8f,
        ShotType.Flat => 0.5f, // visual roll only; flat has no flight effect
        _ => 0f,
    };

    float GetArc()
    {
        return currentShot switch
        {
            ShotType.Slice => sliceArc,
            ShotType.Flat => flatArc,
            ShotType.Topspin => topspinArc,
            ShotType.Lob => lobArc,
            _ => flatArc
        };
    }

    float GetForceMultiplier()
    {
        return currentShot switch
        {
            ShotType.Slice => sliceForceMultiplier,
            ShotType.Flat => flatForceMultiplier,
            ShotType.Topspin => topspinForceMultiplier,
            ShotType.Lob => lobForceMultiplier,
            _ => 1f
        };
    }

    // ─────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────

    float serveCharge = 0.9f;
    bool kickServe;

    /// <summary>Serve with the power meter value (0 = soft, sweet zone 0.78-1, above 1 = overhit).
    /// kick: topspin second-serve style, slower, loops high over the net and kicks up off the bounce.</summary>
    public void ExecuteServeHit(float charge = 0.9f, bool kick = false)
    {
        if (ballRb == null) return;
        if (ball.ballInPlay) return; // already served
        ball.Teleport(ballRb.transform.position); // make sure the physics pose is where the hand left it
        serveCharge = charge;
        kickServe = kick;
        isServing = true;
        PerformHit();
    }

    public void UnlockMovement()
    {
        isHitting = false;
        isServing = false;
    }

    // ─────────────────────────────────────────
    // Triggers
    // ─────────────────────────────────────────

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Ball")) ballInRange = true;
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Ball")) ballInRange = false;
    }
}