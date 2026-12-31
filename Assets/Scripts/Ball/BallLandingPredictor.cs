using UnityEngine;

public class BallLandingPredictor : MonoBehaviour
{
    [Header("Settings")]
    public float courtY = 0f;
    public float timeStep = 0.02f;
    public bool showOnlyWhenMoving = true;
    [Range(0f, 1f)] public float bounceDamping = 0.75f; // energy lost on bounce

    [Header("Trajectory")]
    private LineRenderer trajectoryLine;
    public int trajectoryPoints = 30;
    public float trajectoryTimeStep = 0.05f;

    [Header("References")]
    public GameObject landingIndicatorPrefab;
    public GameObject secondBounceIndicatorPrefab;

    const int MAX_STEPS = 300;
    Ball ball;
    Rigidbody rb;
    GameObject firstIndicator;
    GameObject secondIndicator;

    /// <summary>Where the ball is predicted to bounce first (valid when HasPrediction).</summary>
    public Vector3 PredictedFirstBounce { get; private set; }
    public bool HasPrediction { get; private set; }

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ball = GetComponent<Ball>();
        trajectoryLine = GetComponent<LineRenderer>();

        firstIndicator = Instantiate(landingIndicatorPrefab);
        secondIndicator = Instantiate(secondBounceIndicatorPrefab);

        firstIndicator.SetActive(false);
        secondIndicator.SetActive(false);

        // Palette: first bounce in ball yellow, second bounce in muted blue
        Tint(firstIndicator, Palette.BallYellow);
        Tint(secondIndicator, Palette.Muted);
    }

    void Update()
    {
        bool isMoving = rb.linearVelocity.magnitude > 1f;

        if (showOnlyWhenMoving && !isMoving)
        {
            HasPrediction = false;
            SetVisible(firstIndicator, false);
            SetVisible(secondIndicator, false);
            return;
        }

        PredictBounces(out Vector3 firstBounce, out Vector3 secondBounce);
        HasPrediction = firstBounce != Vector3.zero;
        PredictedFirstBounce = firstBounce;

        if (firstBounce != Vector3.zero)
        {
            SetVisible(firstIndicator, true);
            firstIndicator.transform.position = firstBounce + Vector3.up * 0.02f;
        }
        else
        {
            SetVisible(firstIndicator, false);
        }

        if (secondBounce != Vector3.zero)
        {
            SetVisible(secondIndicator, true);
            secondIndicator.transform.position = secondBounce + Vector3.up * 0.02f;
        }
        else
        {
            SetVisible(secondIndicator, false);
        }
    }

    // ─────────────────────────────────────────
    // Prediction
    // ─────────────────────────────────────────

    void PredictBounces(out Vector3 firstBounce, out Vector3 secondBounce)
    {
        firstBounce = Vector3.zero;
        secondBounce = Vector3.zero;

        Vector3 pos = rb.position;
        Vector3 vel = rb.linearVelocity;
        // Gravity plus the ball's current spin (topspin dips, slice floats): same model as the real ball
        ShotType spin = ball != null ? ball.Spin : ShotType.Flat;
        float strength = ball != null ? ball.SpinStrength : 0f;
        Vector3 gravity = Physics.gravity + BallFlight.SpinAcceleration(spin, strength);

        bool foundFirst = false;

        for (int i = 0; i < MAX_STEPS; i++)
        {
            Vector3 prevPos = pos;
            vel += gravity * timeStep;
            pos += vel * timeStep;

            if (pos.y <= courtY && prevPos.y > courtY)
            {
                pos.y = courtY;

                if (!foundFirst)
                {
                    firstBounce = new Vector3(pos.x, courtY, pos.z);
                    foundFirst = true;

                    // Reflect velocity off ground and apply damping
                    vel.y = -vel.y * bounceDamping;
                    vel.x *= bounceDamping;
                    vel.z *= bounceDamping;

                    // Spin shapes the bounce, then partly wears off (as in Ball.OnCollisionEnter)
                    vel = BallFlight.BounceResponse(vel, spin, strength);
                    strength *= BallFlight.SpinKeptAfterBounce;
                    gravity = Physics.gravity + BallFlight.SpinAcceleration(spin, strength);
                }
                else
                {
                    secondBounce = new Vector3(pos.x, courtY, pos.z);
                    return; // found both, done
                }
            }
        }
    }

    public void ShowTrajectory(Vector3 startPos, Vector3 velocity) => ShowTrajectory(startPos, velocity, ShotType.Flat, 0f);

    /// <summary>Aim preview for a shot about to be hit with this spin.</summary>
    public void ShowTrajectory(Vector3 startPos, Vector3 velocity, ShotType spin, float strength)
    {
        if (trajectoryLine == null) return;

        trajectoryLine.positionCount = trajectoryPoints;

        Vector3 pos = startPos;
        Vector3 vel = velocity;
        Vector3 gravity = Physics.gravity + BallFlight.SpinAcceleration(spin, strength);

        for (int i = 0; i < trajectoryPoints; i++)
        {
            trajectoryLine.SetPosition(i, pos);
            vel += gravity * trajectoryTimeStep;
            pos += vel * trajectoryTimeStep;

            // Stop drawing at court level
            if (pos.y <= courtY)
            {
                trajectoryLine.positionCount = i + 1;
                break;
            }
        }

        trajectoryLine.enabled = true;
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    static void Tint(GameObject obj, Color c)
    {
        foreach (var r in obj.GetComponentsInChildren<Renderer>())
        {
            var m = r.material; // instance for this marker only
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else if (m.HasProperty("_Color")) m.color = c;
        }
    }

    void SetVisible(GameObject obj, bool visible)
    {
        if (obj.activeSelf != visible)
            obj.SetActive(visible);
    }

    /// <summary>Tints the preview line (the URP Unlit material ignores the line's vertex colours).</summary>
    public void SetTrajectoryColor(Color c)
    {
        if (trajectoryLine == null) return;
        trajectoryLine.startColor = c;
        trajectoryLine.endColor = c;
        var m = trajectoryLine.material; // per-renderer instance, created once
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        else if (m.HasProperty("_Color")) m.color = c;
    }

    public void HideTrajectory()
    {
        if (trajectoryLine != null)
            trajectoryLine.enabled = false;
    }
}