using System.Collections;
using Unity.Netcode;
using UnityEngine;

public class Player : NetworkBehaviour
{
    public float moveSpeed = 4f;
    [Tooltip("Movement speed multiplier while a shot is charging (0 = locked in place).")]
    [Range(0f, 1f)] public float chargingMoveFactor = 0.45f;
    private PlayerHit playerHit;
    private Animator playerAnimator;

    [Header("Serve Settings")]
    public Transform ballHolder;
    public Vector3 ballPositionInHand = new Vector3(0.122f, -0.007f, 0.044f);

    Rigidbody ballRb;

    void Awake()
    {
        playerAnimator = GetComponent<Animator>();
        playerHit = GetComponentInChildren<PlayerHit>();
        // Online, only the player this machine controls is "the" player (see OnNetworkSpawn)
        if (!MatchSides.Online) GameManager.EnsureInstance().RegisterPlayer(this);
    }

    public override void OnNetworkSpawn()
    {
        if (IsOwner) GameManager.EnsureInstance().RegisterPlayer(this);
        if (NetMatch.Instance != null) NetMatch.Instance.Register(this);
    }

    /// <summary>Moves this player to a spot (online, the machine that controls them does it).</summary>
    public void PlaceAt(Vector3 position)
    {
        if (MatchSides.Online && IsSpawned && !IsOwner) { PlaceAtRpc(position); return; }
        transform.position = position;
    }

    [Rpc(SendTo.Owner)]
    void PlaceAtRpc(Vector3 position) => transform.position = position;

    IEnumerator Start()
    {
        while (GameManager.Instance == null || GameManager.Instance.Ball == null)
            yield return null;

        ballRb = GameManager.Instance.Ball.GetComponent<Rigidbody>();
    }

    void Update()
    {
        if(!IsOwner && GameManager.Instance.currentMode == GameMode.Multuplayer) return;
        if (playerHit == null || playerAnimator == null) return;

        // Your serve: you stand on your mark behind the baseline; the move input aims the serve instead
        bool awaitingMyServe = ServeController.Active && ServeController.Instance.PlayerServing && CanServeState();

        if (!playerHit.isHitting && !awaitingMyServe && !serveInProgress)
        {
            Vector2 move = GameInput.Move.enabled ? GameInput.Move.ReadValue<Vector2>() : Vector2.zero;
            // While charging a shot you can still shuffle into position, just slower
            if (playerHit.IsHolding) move *= chargingMoveFactor;

            // Positioning assist: while charging, run to where the ball will be at a good height
            Vector2 assist = playerHit.IsHolding ? PositioningAssist() : Vector2.zero;
            Vector2 total = Vector2.ClampMagnitude(move + assist, 1f);
            float h = total.x;
            float v = total.y;

            // (from the far end online, "up" on the stick is towards -z)
            Vector3 movement = MatchSides.StickToWorld(new Vector2(h, v)) * moveSpeed * Time.deltaTime;
            transform.Translate(movement, Space.World);

            playerAnimator.SetFloat("MoveX", h);
            playerAnimator.SetFloat("MoveY", v);
        }
        else if (awaitingMyServe && !serveInProgress && !playerHit.isHitting)
        {
            // Before your serve: slide along your half of the baseline to pick your spot (wide or
            // close to the centre mark), like a real server. Once the toss starts, the stick aims.
            float h = GameInput.Move.enabled ? GameInput.Move.ReadValue<Vector2>().x : 0f;
            Vector3 step = MatchSides.StickToWorld(new Vector2(h, 0f)) * moveSpeed * 0.6f * Time.deltaTime;
            transform.position = ServeController.Instance.ClampServer(transform.position + step);
            playerAnimator.SetFloat("MoveX", h * 0.6f);
            playerAnimator.SetFloat("MoveY", 0f);
        }
        else
        {
            // Lock animation to idle when hitting or holding
            playerAnimator.SetFloat("MoveX", 0f);
            playerAnimator.SetFloat("MoveY", 0f);
        }

        // Serve button, or the Flat shot button (A / Space) for convenience: flat serve.
        // Topspin button (Y / K): kick serve, slower and safer, high over the net, jumps off the bounce.
        bool kickPressed = ServeController.Active && GameInput.Topspin.enabled && GameInput.Topspin.WasPressedThisFrame();
        bool servePressed = (GameInput.Serve.enabled && GameInput.Serve.WasPressedThisFrame())
                         || (ServeController.Active && GameInput.Flat.enabled && GameInput.Flat.WasPressedThisFrame())
                         || kickPressed;
        if (servePressed && CanServe())
        {
            kickServe = kickPressed && !GameInput.Serve.WasPressedThisFrame();
            serveButton = kickServe ? GameInput.Topspin : GameInput.Serve.WasPressedThisFrame() ? GameInput.Serve : GameInput.Flat;
            StartServeAnimation();
        }
        UpdateServeMeter();
    }

    [Header("Positioning assist")]
    [Tooltip("While a shot is charging, run to the spot where the incoming ball is at a good hitting height (beside it, forehand or backhand). 0 = off.")]
    [Range(0f, 1f)] public float positioningAssist = 0f; // off by default: movement is all yours
    [Tooltip("How far beside the ball to stand (the racket's reach).")]
    public float hittingOffset = 0.8f;

    /// <summary>Stick-space direction (x = right, y = toward the net) to the ideal hitting spot.</summary>
    Vector2 PositioningAssist()
    {
        if (positioningAssist <= 0f) return Vector2.zero;
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball == null || !ball.ballInPlay || ball.WaitingForReset || ball.lastHitBy == HitBy.Player) return Vector2.zero;
        if (ballRb.linearVelocity.z > 0.5f) return Vector2.zero; // moving away from us

        if (!PredictHittingPoint(ball, out Vector3 contact)) return Vector2.zero;

        // Stand beside the ball: forehand if it's to our right, backhand if to our left
        Vector3 me = transform.position;
        float side = contact.x >= me.x ? -1f : 1f;
        Vector3 spot = new Vector3(contact.x + side * hittingOffset, me.y, contact.z - 0.55f);
        Vector3 d = spot - me; d.y = 0f;
        if (d.magnitude < 0.15f) return Vector2.zero;
        // Full speed even while charging (the shuffle slowdown only applies to your own stick input)
        Vector2 dir = new Vector2(d.x, d.z);
        float urgency = Mathf.Clamp01(d.magnitude / 0.6f);
        return dir.normalized * urgency * positioningAssist;
    }

    // Where the ball will be on its way down at 0.4-1.3 m after bouncing on our side (or now, if already there)
    bool PredictHittingPoint(Ball ball, out Vector3 contact)
    {
        if (ball.bounceCount == 0)
            return BallFlightSolve.PredictContact(ballRb.position, ballRb.linearVelocity, ball.Spin, ball.SpinStrength,
                                                  -1f, out contact, out _, ball.courtCenterZ);

        // Already bounced on our side: follow the flight until it drops into the hitting window
        Vector3 p = ballRb.position, v = ballRb.linearVelocity;
        Vector3 acc = Physics.gravity + ball.SpinAcceleration;
        Vector3 high = p;
        for (int i = 0; i < 120; i++)
        {
            v += acc * 0.02f; p += v * 0.02f;
            if (p.y > high.y) high = p;
            if (v.y < 0f && p.y < 1.3f && p.y > 0.4f) { contact = p; return true; }
            if (p.y <= 0f) break;
        }
        contact = high;
        return true;
    }

    bool CanServeState()
    {
        Ball ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        return ball != null && !ball.ballInPlay && !ball.WaitingForReset;
    }

    bool serveInProgress = false;
    float serveTimer;

    [Tooltip("Plays the serve animation faster: the clip is 6.3 s with the hit at 6.0 s, so 4 = hit after ~1.5 s.")]
    public float serveAnimSpeed = 4f;

    /// <summary>True from the serve button until the racket meets the ball.</summary>
    public bool ServeInProgress => serveInProgress;

    // Serving is only allowed when the ball is dead and waiting at the player,
    // not mid-rally or while the "Press R" prompt is up.
    bool CanServe()
    {
        if (ballRb == null || serveInProgress || MatchSettings.Practice) return false; // the machine feeds in practice
        if (ServeController.Active && !ServeController.Instance.PlayerServing) return false; // the AI serves this game
        if (MatchSides.Online && (NetMatch.Instance == null || !NetMatch.Instance.Ready)) return false; // waiting for a rival
        return CanServeState();
    }

    // ── Serve power meter ──
    [Header("Serve power meter")]
    [Tooltip("Seconds of holding to fill the meter to the top (the sweet zone is the top fifth).")]
    public float serveChargeTime = 0.9f;
    UnityEngine.InputSystem.InputAction serveButton;
    float serveCharge;
    bool serveLocked;
    bool kickServe;

    /// <summary>This serve is a kick serve (started with the Topspin button).</summary>
    public bool KickServe => kickServe;

    /// <summary>0..1.3 while serving: below 0.78 soft, 0.78-1 sweet zone, above 1 overhit.</summary>
    public float ServeCharge => serveCharge;
    /// <summary>True once the button is released (power chosen).</summary>
    public bool ServeLocked => serveLocked;

    void UpdateServeMeter()
    {
        if (!serveInProgress || serveLocked) return;
        if (serveButton != null && serveButton.IsPressed())
            serveCharge = Mathf.Min(ServeController.MaxCharge, serveCharge + Time.deltaTime / Mathf.Max(0.1f, serveChargeTime));
        else
            serveLocked = true; // released: power chosen
    }

    void StartServeAnimation()
    {
        serveInProgress = true;
        serveTimer = 0f;
        serveCharge = 0f;
        serveLocked = false;
        if (!ballRb.isKinematic)
        {
            ballRb.linearVelocity = Vector3.zero;
            ballRb.angularVelocity = Vector3.zero;
        }
        ballRb.isKinematic = true;
        // The ball is NOT parented to the hand: it has a NetworkObject, and Netcode refuses to
        // re-parent it outside a network session (the ball then jumped to the hand offset in world
        // space, i.e. the middle of the net). It follows the hand in LateUpdate instead.
        HoldBallInHand();
        playerAnimator.speed = serveAnimSpeed;
        playerAnimator.SetTrigger("Serve");
        GameManager.Instance.Ball.IgnoreBody(GetComponent<Collider>(), 10f); // the hit shortens this to 0.35 s
        if (MatchSides.IsGuest) ServeStartedRpc(); // the host tosses its ball along with ours
    }

    // ── Online: the guest's serve, as seen on the host ──
    // The guest's own screen runs the toss and the hit; the host follows the toss on its ball so the
    // host sees it too, and the guest's hit arrives as PlayerHit.GuestHitRpc.
    bool remoteServe;

    [Rpc(SendTo.Server)]
    void ServeStartedRpc()
    {
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball == null || ball.ballInPlay || ball.WaitingForReset || ballRb == null) return;
        remoteServe = true;
        serveInProgress = true;
        serveTimer = 0f;
        if (!ballRb.isKinematic) { ballRb.linearVelocity = Vector3.zero; ballRb.isKinematic = true; }
        playerAnimator.speed = serveAnimSpeed;
        ball.IgnoreBody(GetComponent<Collider>(), 10f);
    }

    /// <summary>Host: the guest's serve was struck (or abandoned).</summary>
    public void EndRemoteServe()
    {
        if (!remoteServe) return;
        remoteServe = false;
        serveInProgress = false;
        playerAnimator.speed = 1f;
    }

    // After the animation has posed the hand this frame
    void LateUpdate()
    {
        if (!serveInProgress) return;
        HoldBallInHand();

        // Safety net: if the animation event never arrives, hit anyway
        serveTimer += Time.deltaTime;
        float limit = 6.3f / Mathf.Max(0.1f, serveAnimSpeed) + 1f;
        if (remoteServe) { if (serveTimer > limit + 2f) EndRemoteServe(); return; } // the guest's hit never came
        if (serveTimer > limit) ServeHit();
    }

    void HoldBallInHand()
    {
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball == null) return;
        Vector3 hand = ballHolder != null ? ballHolder.TransformPoint(ballPositionInHand)
                                          : transform.position + transform.right * 0.75f + Vector3.up * 2f + transform.forward * 0.5f;
        float hitTime = 6.0f / Mathf.Max(0.1f, serveAnimSpeed); // the clip's ServeHit event
        float p = serveTimer / hitTime;

        if (p < TossRelease)
        {
            // In the hand (eased in over the first 0.15 s instead of snapping from its resting spot)
            float blend = Mathf.Clamp01(serveTimer / 0.15f);
            ball.Teleport(blend >= 1f ? hand : Vector3.Lerp(ball.transform.position, hand, Mathf.Max(blend, 0.35f)));
            tossFrom = hand;
            return;
        }

        // The toss: up out of the hand to a peak, struck on the way down at contact height
        float q = Mathf.Clamp01((p - TossRelease) / (1f - TossRelease));
        Vector3 contact = ServeContactPoint;
        Vector3 pos = Vector3.Lerp(tossFrom, contact, q);
        pos.y += 4f * TossPeakAboveContact * q * (1f - q) + (contact.y - tossFrom.y) * (q * q - q) * 0.6f;
        ball.Teleport(pos);
    }

    // Serve geometry: struck high (≈2.7 m) just in front of the hitting shoulder, like a real serve
    const float TossRelease = 0.3f;
    const float TossPeakAboveContact = 0.9f;
    Vector3 tossFrom;
    Vector3 ServeContactPoint => transform.position + transform.right * 0.35f + transform.forward * 0.4f + Vector3.up * 2.7f;

    public void ServeHit()
    {
        if (!serveInProgress || remoteServe) return; // animation event and safety net can't both serve
        serveInProgress = false;
        playerAnimator.speed = 1f;
        if (ballRb == null) return;
        ballRb.isKinematic = false;
        // Still holding at contact = held too long: overhit
        if (!serveLocked) serveCharge = Mathf.Max(serveCharge, 1.15f);
        serveLocked = true;
        playerHit.ExecuteServeHit(serveCharge, kickServe);
    }
}