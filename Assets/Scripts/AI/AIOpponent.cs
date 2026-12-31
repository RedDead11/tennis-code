using UnityEngine;

public enum AIDifficulty { Easy, Normal, Hard }

/// <summary>
/// The opponent. Reads the ball's flight (same physics model as the ball), runs to a good contact
/// point in both width and depth, and picks a shot for the situation:
///   Easy   - safe through the middle, mostly flat/topspin, slower, misses more
///   Normal - mixes topspin, slice and depth, lobs you when you come in
///   Hard   - fast, aims for the open court and the corners, drop shots, attacks the net and volleys
/// Shots are aimed (BallFlightSolve), so they land where it means them to, give or take its accuracy.
/// It also serves its own games (ServeController rules). Difficulty comes from the match setup.
/// </summary>
public class AIOpponent : MonoBehaviour
{
    [Header("Difficulty (set from the match setup screen)")]
    public AIDifficulty difficulty = AIDifficulty.Normal;

    [Header("Movement")]
    public float moveSpeed = 4f;
    public float stopThreshold = 0.1f;

    [Header("Hit Settings")]
    public float hitForce = 15f;        // kept for older references; shot pace now comes from the personality
    public float hitDistance = 2f;

    [Header("Targets - Player Side (used as a fallback)")]
    public Transform leftSideTarget;
    public Transform middleTarget;
    public Transform rightSideTarget;

    Animator animator;
    Rigidbody ballRb;
    Ball ball;
    Vector3 idlePosition;
    Transform player;

    bool hasHit = false;           // already hit (or whiffed) the current incoming shot
    HitBy lastSeenHitter = HitBy.None;
    float timeSincePlayerHit = 0f;
    bool atNet;                    // Hard: came in behind an attacking shot
    Vector3 contactPoint;
    bool hasContact;

    // ─────────────────────────────────────────
    // Personality per difficulty
    // ─────────────────────────────────────────

    float ReactionDelay => difficulty switch { AIDifficulty.Easy => 0.35f, AIDifficulty.Hard => 0.08f, _ => 0.2f };
    float SpeedMultiplier => difficulty switch { AIDifficulty.Easy => 0.8f, AIDifficulty.Hard => 1.25f, _ => 1.05f };
    float MissChance => difficulty switch { AIDifficulty.Easy => 0.22f, AIDifficulty.Hard => 0.03f, _ => 0.09f };
    float AimError => difficulty switch { AIDifficulty.Easy => 1.1f, AIDifficulty.Hard => 0.35f, _ => 0.7f };
    Vector2 Pace => difficulty switch { AIDifficulty.Easy => new Vector2(14f, 17f), AIDifficulty.Hard => new Vector2(21f, 26f), _ => new Vector2(17f, 21.5f) };
    float MaxWidth => difficulty switch { AIDifficulty.Easy => 2.2f, AIDifficulty.Hard => 3.9f, _ => 3.2f };
    float NetRushChance => difficulty switch { AIDifficulty.Hard => 0.25f, AIDifficulty.Normal => 0.08f, _ => 0f };
    // Serving: drift (bigger = more faults), pace, and the pause before the toss
    float ServeError => difficulty switch { AIDifficulty.Easy => 0.95f, AIDifficulty.Hard => 0.45f, _ => 0.7f };
    float ServeSpeed => difficulty switch { AIDifficulty.Easy => 25f, AIDifficulty.Hard => 33f, _ => 29f };
    float ServeDelay => difficulty switch { AIDifficulty.Easy => 1.6f, AIDifficulty.Hard => 1.0f, _ => 1.3f };

    const float BaselineDepth = 10.6f;  // where it rallies from (z)
    const float NetDepth = 3.2f;        // where it volleys from (z)

    bool placed;
    float serveTimer = -1f;

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    void Awake()
    {
        animator = GetComponent<Animator>();
        difficulty = MatchSettings.Difficulty;
    }

    void Start()
    {
        if (!placed) idlePosition = transform.position;
    }

    void Update()
    {
        if (!FindBall()) return;
        if (player == null && GameManager.Instance != null && GameManager.Instance.Player != null)
            player = GameManager.Instance.Player.transform;

        TrackIncomingShot();
        UpdateServe();
        HandleMovementAndAnimation();
        TryHit();
    }

    /// <summary>Moves the AI to its serve / return spot for the next point.</summary>
    public void PlaceAt(Vector3 position)
    {
        placed = true;
        atNet = false;
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(position);
        else transform.position = position;
        idlePosition = new Vector3(0f, position.y, position.z); // recover to the middle of its baseline
        serveTimer = -1f;
        hasServeSpot = false;
    }

    // ── Before the serve: the server picks a spot on the baseline, the receiver lines up ──
    Vector3 serveSpot;
    bool hasServeSpot;
    float servePause;
    float moveScale = 1f;

    bool HoldingServe => ServeController.Active && !ServeController.Instance.PlayerServing && !ball.ballInPlay && !ball.WaitingForReset;

    void PickServeSpot()
    {
        var sc = ServeController.Instance;
        // Mostly near the centre mark (to serve down the T), sometimes out wide for the angle
        float x = Random.value < 0.65f ? Random.Range(0.4f, 1.4f) : Random.Range(1.6f, sc.SinglesHalfWidth * 0.8f);
        serveSpot = sc.ClampServer(new Vector3(sc.ServerSideSign * x, transform.position.y, transform.position.z));
        servePause = Random.Range(0.35f, 0.9f); // settle, bounce the ball, then toss
        hasServeSpot = true;
    }

    /// <summary>Where to stand to receive: across from the box, shifted to cover the angle the server has.</summary>
    Vector3 ReturnSpot(Vector3 here)
    {
        var sc = ServeController.Instance;
        float usualServerX = sc.ServerStandPosition(0f).x;
        float serverX = player != null ? player.position.x : usualServerX;
        float x = sc.TargetBoxCenter.x * 1.1f - (serverX - usualServerX) * 0.45f
                + Mathf.Sin(Time.time * 1.6f) * 0.12f; // a little split-step shuffle
        return new Vector3(x, here.y, here.z);
    }

    // ─────────────────────────────────────────
    // Serving (its own service games)
    // ─────────────────────────────────────────

    void UpdateServe()
    {
        var serve = ServeController.Instance;
        bool myServe = ServeController.Active && !serve.PlayerServing && !ball.ballInPlay && !ball.WaitingForReset;
        if (!myServe || PauseMenu.IsPaused) { serveTimer = -1f; if (!myServe) hasServeSpot = false; return; }

        // Walk to the chosen spot with the ball in hand, settle, then start the toss
        if (!hasServeSpot) PickServeSpot();
        Vector3 flat = serveSpot - transform.position; flat.y = 0f;
        if (serveTimer < 0f && (flat.magnitude > 0.15f || servePause > 0f))
        {
            if (flat.magnitude <= 0.15f) servePause -= Time.deltaTime;
            ball.Teleport(transform.position + new Vector3(-0.5f, 1.1f, -0.4f));
            ball.IgnoreBody(GetComponent<Collider>(), 0.5f);
            return;
        }

        if (serveTimer < 0f) serveTimer = ServeDelay;
        serveTimer -= Time.deltaTime;

        // Toss: the ball rises above the AI before the hit
        float toss = Mathf.Clamp01(1f - serveTimer / 0.45f);
        ball.Teleport(transform.position + new Vector3(0f, 1.1f + 1.6f * Mathf.Sin(toss * Mathf.PI * 0.5f), -0.4f));
        ball.IgnoreBody(GetComponent<Collider>(), 0.5f);

        if (serveTimer <= 0f)
        {
            serveTimer = -1f;
            HitServe(serve);
        }
    }

    void HitServe(ServeController serve)
    {
        if (animator != null) { animator.SetTrigger("Swing"); Invoke(nameof(ResetSwingTrigger), 0.5f); }

        // Aim somewhere in the box (wide, body or T), then add difficulty-based drift
        Vector3 aim = serve.TargetBoxCenter;
        Vector2 half = serve.TargetBoxHalfSize;
        aim.x += Random.Range(-0.7f, 0.7f) * half.x;
        aim.z += Random.Range(-0.4f, 0.55f) * half.y;
        aim.x += Random.Range(-ServeError, ServeError);
        aim.z += Random.Range(-ServeError, ServeError);

        ball.lastHitBy = HitBy.AI;
        ball.SetBallInPlay();
        // Second serve (Normal / Hard): a safe kick serve instead of the flat one
        bool kick = serve.Faults >= 1 && difficulty != AIDifficulty.Easy;
        Vector3 v = serve.ServeVelocity(ballRb.position, aim, ServeSpeed * (kick ? ServeController.KickSpeedFactor : 1f), true, kick);
        ball.SetSpin(kick ? ShotType.Topspin : ShotType.Serve, 1f, v);
        ballRb.linearVelocity = v;
        ballRb.angularVelocity = Vector3.zero;
        serve.OnServeHit();

        hasHit = true; // the AI doesn't chase its own serve
        MatchEvents.RaiseHit(HitBy.AI, ShotType.Serve, 0.8f, ballRb.position, v.magnitude);
    }

    bool FindBall()
    {
        if (ballRb != null) return true;

        Ball b = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (b == null)
        {
            GameObject ballObj = GameObject.FindGameObjectWithTag("Ball");
            if (ballObj != null) b = ballObj.GetComponent<Ball>();
        }
        if (b == null) return false;

        ball = b;
        ballRb = b.GetComponent<Rigidbody>();
        return ballRb != null;
    }

    // A new player shot means a fresh chance to hit it
    void TrackIncomingShot()
    {
        if (ball.lastHitBy != lastSeenHitter)
        {
            lastSeenHitter = ball.lastHitBy;
            if (lastSeenHitter == HitBy.Player)
            {
                hasHit = false;
                hasContact = false;
                timeSincePlayerHit = 0f;
            }
        }
        timeSincePlayerHit += Time.deltaTime;
    }

    // How far back the AI may go for a deep, high-kicking ball (the wall is at ~18.3)
    const float MaxRetreatZ = 16.5f;
    // Highest point the AI takes the ball at on its way down (shoulder height, like a real player)
    const float MaxContactHeight = 2.2f;

    /// <summary>
    /// Where to meet the incoming ball: after it bounces on our side, the first point where it is
    /// coming down through 0.4-2.2 m. High topspin kicks and lobs are taken at shoulder height
    /// instead of waiting for them to drop to the waist far behind the baseline (they used to sail
    /// over the AI, which only planned for 0.4-1.3 m and could not go back past z 13.5).
    /// </summary>
    bool PredictHittingPoint(out Vector3 contact)
    {
        Vector3 p = ballRb.position, v = ballRb.linearVelocity;
        ShotType spin = ball.Spin; float strength = ball.SpinStrength;
        bool bounced = ball.bounceCount >= 1 && p.z > ball.courtCenterZ;
        Vector3 highest = p, early = p; bool any = false, rising = false;
        contact = p;
        const float dt = 0.02f;
        for (int i = 0; i < 300; i++)
        {
            v += (Physics.gravity + BallFlight.SpinAcceleration(spin, strength)) * dt;
            p += v * dt;
            if (p.y <= 0f && v.y < 0f)
            {
                if (bounced) break; // second bounce: too late
                p.y = 0f;
                v = BallFlight.BounceResponse(new Vector3(v.x * 0.75f, -v.y * 0.75f, v.z * 0.75f), spin, strength);
                strength *= BallFlight.SpinKeptAfterBounce;
                bounced = p.z > ball.courtCenterZ;
                continue;
            }
            if (!bounced || p.z <= ball.courtCenterZ) continue;
            if (p.z > MaxRetreatZ + 0.5f) break; // past where we can go
            if (!any || p.y > highest.y) { highest = p; any = true; }
            // Rising through waist-shoulder height: the "take it early" option for kicks that would
            // only come down again behind where we can go
            if (v.y > 0f && !rising && p.y >= 0.9f && p.y <= 1.6f) { early = p; rising = true; }
            if (v.y < 0f && p.y <= MaxContactHeight && p.y >= 0.4f) { contact = p; return true; }
        }
        if (rising) { contact = early; return true; }
        if (any) { contact = highest; return true; }
        return BallFlightSolve.PredictContact(ballRb.position, ballRb.linearVelocity, ball.Spin, ball.SpinStrength,
                                              1f, out contact, out _, ball.courtCenterZ);
    }

    bool BallIsComingToMe =>
        ball.ballInPlay && !ball.WaitingForReset && ball.lastHitBy == HitBy.Player;

    // ─────────────────────────────────────────
    // Movement: width AND depth
    // ─────────────────────────────────────────

    void HandleMovementAndAnimation()
    {
        Vector3 here = transform.position;
        Vector3 target = new Vector3(idlePosition.x, here.y, atNet ? NetDepth : Mathf.Max(idlePosition.z, BaselineDepth - 0.4f));

        if (BallIsComingToMe && timeSincePlayerHit >= ReactionDelay)
        {
            // Read the flight once (and refresh it after the bounce, when spin has changed it)
            if (!hasContact || (ball.bounceCount == 1 && timeSincePlayerHit % 0.25f < Time.deltaTime))
                hasContact = PredictHittingPoint(out contactPoint);

            if (atNet && ball.bounceCount == 0)
            {
                // Volley: cut the ball off at the net
                float t = Mathf.Abs(ballRb.linearVelocity.z) > 0.5f ? (NetDepth - ballRb.position.z) / ballRb.linearVelocity.z : 0f;
                float x = ballRb.position.x + ballRb.linearVelocity.x * Mathf.Max(0f, t);
                target = new Vector3(x - 0.4f, here.y, NetDepth);
            }
            else if (hasContact)
            {
                // Stand behind and beside the contact point (forehand side), a racket's length away:
                // at 0.5 m a whiffed ball ran into the AI's own body (0.35 m half-width)
                target = new Vector3(contactPoint.x - 0.9f, here.y, Mathf.Clamp(contactPoint.z + 0.4f, 1.8f, MaxRetreatZ));
            }
        }
        else if (!ball.ballInPlay || ball.WaitingForReset)
        {
            target = here; // between points: stay put
            if (!ball.WaitingForReset && ServeController.Active)
            {
                if (HoldingServe && hasServeSpot) { target = new Vector3(serveSpot.x, here.y, serveSpot.z); moveScale = 0.45f; }
                else if (ServeController.Instance.PlayerServing) { target = ReturnSpot(here); moveScale = 0.5f; }
            }
        }

        Vector3 flat = target - here; flat.y = 0f;
        float moveX = 0f, moveY = 0f;
        // (pre-serve walking sets moveScale above; everything else is full speed)
        if (ball.ballInPlay) moveScale = 1f;
        if (flat.magnitude > stopThreshold)
        {
            transform.position = Vector3.MoveTowards(here, new Vector3(target.x, here.y, target.z), moveSpeed * SpeedMultiplier * moveScale * Time.deltaTime);
            moveX = Mathf.Clamp(flat.x, -1f, 1f);
            moveY = Mathf.Clamp(-flat.z, -1f, 1f); // facing -z: towards the net is "forward"
        }

        if (animator != null)
        {
            animator.SetFloat("MoveX", Mathf.Lerp(animator.GetFloat("MoveX"), moveX, Time.deltaTime * 10f));
            animator.SetFloat("MoveY", Mathf.Lerp(animator.GetFloat("MoveY"), moveY, Time.deltaTime * 10f));
        }
    }

    // ─────────────────────────────────────────
    // Hit
    // ─────────────────────────────────────────

    void TryHit()
    {
        if (hasHit || !BallIsComingToMe) return;
        if (ServeController.Active && ServeController.Instance.MustLetBounce(HitBy.AI)) return;
        if (ballRb.position.z <= ball.courtCenterZ) return; // still on the player's side
        if (ballRb.linearVelocity.magnitude <= 0.2f) return;
        if (Vector3.Distance(transform.position + Vector3.up * 1f, ballRb.position) > hitDistance) return;

        hasHit = true; // one attempt per incoming shot

        if (Random.value < MissChance)
        {
            // Whiff: swing and miss, the ball carries on
            if (animator != null) animator.SetTrigger("Swing");
            Invoke(nameof(ResetSwingTrigger), 0.5f);
            return;
        }

        HitBall();
    }

    void HitBall()
    {
        ball.IgnoreBody(GetComponent<Collider>(), 0.35f);
        if (animator != null) animator.SetTrigger("Swing");

        Vector3 from = ballRb.position;
        float playerX = player != null ? player.position.x : 0f;
        float playerZ = player != null ? player.position.z : -10.5f;
        bool playerAtNet = playerZ > -6.5f;
        bool playerDeep = playerZ < -11f;
        bool volley = ball.bounceCount == 0;

        // ── Pick the shot ──
        ShotType shot;
        float r = Random.value;
        if (playerAtNet && difficulty != AIDifficulty.Easy && r < (difficulty == AIDifficulty.Hard ? 0.7f : 0.5f)) shot = ShotType.Lob;
        else if (volley) shot = ShotType.Flat;
        else if (difficulty == AIDifficulty.Easy) shot = r < 0.6f ? ShotType.Flat : ShotType.Topspin;
        else if (difficulty == AIDifficulty.Normal) shot = r < 0.55f ? ShotType.Topspin : r < 0.8f ? ShotType.Slice : r < 0.95f ? ShotType.Flat : ShotType.Lob;
        else shot = r < 0.45f ? ShotType.Topspin : r < 0.7f ? ShotType.Flat : r < 0.9f ? ShotType.Slice : ShotType.Lob;

        bool dropShot = difficulty == AIDifficulty.Hard && playerDeep && !volley && Random.value < 0.18f;
        if (dropShot) shot = ShotType.Slice;
        // Above head height: put it away overhead
        bool smash = from.y >= 2.1f && Mathf.Abs(from.z) < 11f; // overhead from inside the court, not a high bounce behind the baseline
        if (smash) { shot = ShotType.Smash; dropShot = false; }

        // ── Pick the target ──
        float width = MaxWidth;
        float x;
        if (difficulty == AIDifficulty.Easy) x = Random.Range(-width, width) * 0.7f;
        else
        {
            // Away from the player into the open court (Hard most of the time, Normal sometimes)
            bool openCourt = Random.value < (difficulty == AIDifficulty.Hard ? 0.75f : 0.45f);
            float side = openCourt ? -Mathf.Sign(playerX + 0.001f) : (Random.value < 0.5f ? -1f : 1f);
            x = side * Random.Range(width * 0.45f, width);
        }
        float z = shot == ShotType.Lob ? Random.Range(-10.6f, -9.2f)
                : smash ? Random.Range(-9.5f, -5.5f)
                : dropShot ? Random.Range(-3.8f, -2.6f)
                : difficulty == AIDifficulty.Hard ? Random.Range(-10.8f, -8.4f)
                : Random.Range(-10.2f, -6.8f);

        Vector3 aim = new Vector3(x + Random.Range(-AimError, AimError), 0f, z + Random.Range(-AimError, AimError));

        // ── Pace and spin, then solve the flight so it lands on the aim point ──
        float pace = shot switch
        {
            ShotType.Lob => Random.Range(9f, 10.5f),
            ShotType.Smash => Random.Range(Pace.y, Pace.y * 1.35f),
            ShotType.Slice => dropShot ? 7.5f : Random.Range(Pace.x, Pace.y) * 0.9f,
            ShotType.Topspin => Random.Range(Pace.x, Pace.y),
            _ => Random.Range(Pace.x, Pace.y) * 1.05f,
        };
        float spin = shot switch { ShotType.Topspin => difficulty == AIDifficulty.Hard ? 0.8f : 0.6f, ShotType.Slice => 0.7f, ShotType.Lob => 0.8f, _ => 0f };

        ball.lastHitBy = HitBy.AI;
        ball.SetBallInPlay();
        float netTop = ServeController.Instance != null ? ServeController.Instance.NetTop : 0.72f;
        Vector3 v = BallFlightSolve.Solve(from, aim, pace, shot, spin, netTop, ball.courtCenterZ, dropShot ? 0.15f : 0.3f);
        ball.SetSpin(shot, spin, v);
        ballRb.linearVelocity = v;
        ballRb.angularVelocity = Vector3.zero;
        MatchEvents.RaiseHit(HitBy.AI, shot, smash ? 0.9f : 0.5f, from, v.magnitude);

        // Hard (sometimes Normal) follows a deep, fast shot to the net
        atNet = !atNet && shot != ShotType.Lob && !dropShot && Mathf.Abs(aim.z) > 8.5f && Random.value < NetRushChance
                || (atNet && Random.value < 0.6f);

        Invoke(nameof(ResetSwingTrigger), 0.5f);
    }

    void ResetSwingTrigger()
    {
        if (animator != null) animator.ResetTrigger("Swing");
    }
}
