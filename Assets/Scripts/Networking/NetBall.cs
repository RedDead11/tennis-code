using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Keeps the guest's ball on the host's ball, smoothly and without lag.
///
/// Streaming the ball's position would always show it late (and jerky). A tennis ball's flight is
/// predictable, though: gravity + spin, and a bounce. So the host only sends a "kick" — position,
/// velocity, spin — whenever the flight changes (a hit, a bounce, a reset), plus a light check every
/// half second. The guest flies the ball itself with the same physics, fast-forwarded by the network
/// delay, so it is where the host's ball is right now. While the ball is held (before a serve) its
/// position is streamed instead.
///
/// The guest's own hits are applied on its screen at once (prediction) and sent to the host
/// (PlayerHit.GuestHitRpc), which fast-forwards them the same way, so both agree.
/// </summary>
[RequireComponent(typeof(Ball))]
public class NetBall : NetworkBehaviour
{
    readonly NetworkVariable<Vector3> heldPosition = new NetworkVariable<Vector3>();

    Ball ball;
    Rigidbody rb;
    TrailRenderer trail;
    float floorY;

    // host-side change detection
    Vector3 lastVelocity, lastPosition;
    bool lastKinematic = true;
    float sinceKick;

    // guest side
    bool followHeld = true;
    float predictedUntil;

    /// <summary>Guest: we just hit the ball on our screen. Until the host's ball shows our hit, its
    /// messages still describe the ball coming at us — ignore those (they'd pull it back onto our racket).</summary>
    public void NotePredictedHit() => predictedUntil = Time.time + 0.9f;

    /// <summary>One-way network delay to the host, seconds (half the measured round trip).</summary>
    public static float OneWayDelay(NetworkManager nm, ulong clientId)
    {
        var transport = nm != null ? nm.NetworkConfig.NetworkTransport : null;
        if (transport == null) return 0f;
        return Mathf.Clamp(transport.GetCurrentRtt(clientId) / 2000f, 0f, 0.3f);
    }

    void Awake()
    {
        ball = GetComponent<Ball>();
        rb = GetComponent<Rigidbody>();
        trail = GetComponent<TrailRenderer>();
        var col = GetComponent<SphereCollider>();
        floorY = col != null ? col.radius * transform.lossyScale.y : 0.035f;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
        {
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    void FixedUpdate()
    {
        if (!IsSpawned) return;
        if (IsServer) WatchFlight();
    }

    void Update()
    {
        if (!IsSpawned || IsServer) return;
        // Held (before / during a serve): follow the host's stream, unless it is our own toss
        var me = GameManager.Instance != null ? GameManager.Instance.Player : null;
        bool ownToss = me != null && me.ServeInProgress;
        if (followHeld && rb.isKinematic && !ownToss)
        {
            Vector3 target = heldPosition.Value;
            Vector3 p = (transform.position - target).sqrMagnitude > 4f ? target : Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-25f * Time.deltaTime));
            ball.Teleport(p);
        }
    }

    // ─────────────────────────────────────────
    // Host
    // ─────────────────────────────────────────

    void WatchFlight()
    {
        float dt = Time.fixedDeltaTime;
        if (rb.isKinematic)
        {
            if (heldPosition.Value != rb.position) heldPosition.Value = rb.position;
            if (!lastKinematic) SendKick();
            lastKinematic = true;
            lastPosition = rb.position;
            return;
        }

        // Anything other than plain flight since the last step (hit, bounce, teleport) = new kick
        Vector3 v = rb.linearVelocity;
        Vector3 expectedV = lastVelocity + (Physics.gravity + ball.SpinAcceleration) * dt;
        Vector3 expectedP = lastPosition + v * dt;
        sinceKick += dt;
        bool changed = lastKinematic
                    || (v - expectedV).magnitude > 0.6f
                    || (rb.position - expectedP).magnitude > 0.4f
                    || sinceKick > 0.5f;
        if (changed) SendKick();
        lastVelocity = v;
        lastPosition = rb.position;
        lastKinematic = false;
    }

    void SendKick()
    {
        sinceKick = 0f;
        KickRpc(rb.position, rb.isKinematic ? Vector3.zero : rb.linearVelocity, rb.isKinematic,
                (byte)ball.Spin, ball.SpinStrength, (byte)ball.lastHitBy);
    }

    // ─────────────────────────────────────────
    // Guest
    // ─────────────────────────────────────────

    [Rpc(SendTo.NotServer)]
    void KickRpc(Vector3 position, Vector3 velocity, bool kinematic, byte spin, float strength, byte hitter)
    {
        var me = GameManager.Instance != null ? GameManager.Instance.Player : null;
        // (hitter is in the host's terms: AI = us, the guest)
        if (Time.time < predictedUntil)
        {
            if (hitter != (byte)HitBy.AI && !kinematic) return; // still the ball before our hit
            predictedUntil = 0f;
        }
        if (kinematic)
        {
            followHeld = true;
            if (me != null && me.ServeInProgress) return; // our own toss owns the ball on our screen
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
            ball.Teleport(position);
            return;
        }

        followHeld = false;
        var shot = (ShotType)spin;
        ball.SetSpin(shot, strength, velocity);
        // Where the host's ball is now: the message spent half a round trip getting here
        float lag = OneWayDelay(NetworkManager, NetworkManager.ServerClientId);
        Advance(ref position, ref velocity, shot, strength, lag, floorY);

        if (rb.isKinematic)
        {
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Place(position, velocity, clearTrail: true);
            return;
        }
        // Already on (nearly) the same path, e.g. our own predicted hit: leave it alone, no jitter
        float posError = (rb.position - position).magnitude;
        float velError = (rb.linearVelocity - velocity).magnitude;
        if (posError > 0.3f || velError > 1.2f) Place(position, velocity, clearTrail: posError > 1.5f);
    }

    void Place(Vector3 position, Vector3 velocity, bool clearTrail)
    {
        transform.position = position;
        rb.position = position;
        rb.linearVelocity = velocity;
        if (clearTrail && trail != null) trail.Clear();
    }

    /// <summary>
    /// Flies a ball forward by 'seconds' with the game's flight model (gravity, spin, bounce response),
    /// in physics-sized steps. Used to catch up with messages that spent time on the network.
    /// </summary>
    public static void Advance(ref Vector3 p, ref Vector3 v, ShotType spin, float strength, float seconds, float floorY = 0.035f)
    {
        float step = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;
        while (seconds > 0f)
        {
            float dt = Mathf.Min(step, seconds);
            seconds -= dt;
            v += (Physics.gravity + BallFlight.SpinAcceleration(spin, strength)) * dt;
            p += v * dt;
            if (p.y <= floorY && v.y < 0f)
            {
                p.y = floorY;
                v = BallFlight.BounceResponse(new Vector3(v.x * 0.75f, -v.y * 0.75f, v.z * 0.75f), spin, strength);
                strength *= BallFlight.SpinKeptAfterBounce;
            }
        }
    }
}
