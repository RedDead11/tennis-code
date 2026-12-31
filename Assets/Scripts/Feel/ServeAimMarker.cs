using UnityEngine;

/// <summary>
/// While it's your serve (aiming and during the toss) this draws on the court:
///   · the outline of the service box the serve must land in
///   · a ring around your aim point, sized to the serve's drift, so you can see where it may land
///   · a dot at the aim point
/// The ring turns red when part of it hangs outside the box (risk of a fault).
/// Added by ServeController; no scene setup.
/// </summary>
public class ServeAimMarker : MonoBehaviour
{
    LineRenderer box, ring, dot;
    Transform fill;
    Material fillMat;
    PlayerHit playerHit;
    float shown;

    static readonly Color Safe = Palette.BallYellow;
    static readonly Color Risky = Palette.Hex("#F03C32");

    void Awake()
    {
        box = MakeLine("Serve Box", 0.14f, true);
        ring = MakeLine("Serve Spread", 0.12f, true);
        dot = MakeLine("Serve Aim", 0.2f, true);

        // Soft fill so the target box reads at a glance from the baseline
        var q = Prims.Create(PrimitiveType.Quad);
        q.name = "Serve Box Fill";
        q.transform.SetParent(transform, false);
        q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        fillMat = new Material(Shader.Find("Sprites/Default")) { name = "ServeBoxFill" };
        var qr = q.GetComponent<MeshRenderer>();
        qr.sharedMaterial = fillMat;
        qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fill = q.transform;
        SetVisible(0f);
    }

    LineRenderer MakeLine(string name, float width, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.widthMultiplier = width;
        lr.numCornerVertices = 2;
        lr.alignment = LineAlignment.TransformZ;            // lie flat on the court
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        lr.sharedMaterial = LineMaterial();
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    void LateUpdate()
    {
        var serve = ServeController.Instance;
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (playerHit == null && GameManager.Instance != null && GameManager.Instance.Player != null)
            playerHit = GameManager.Instance.Player.GetComponentInChildren<PlayerHit>();

        bool aiming = ServeController.Active && serve.PlayerServing && ball != null && playerHit != null
                      && !ball.ballInPlay && !ball.WaitingForReset && !PauseMenu.IsPaused;

        shown = Mathf.MoveTowards(shown, aiming ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        SetVisible(shown);
        if (shown <= 0f) return;

        float y = serve.CourtY + 0.025f;

        // Service box outline
        Vector3 c = serve.TargetBoxCenter;
        Vector2 h = serve.TargetBoxHalfSize;
        box.positionCount = 4;
        box.SetPosition(0, new Vector3(c.x - h.x, y, c.z - h.y));
        box.SetPosition(1, new Vector3(c.x + h.x, y, c.z - h.y));
        box.SetPosition(2, new Vector3(c.x + h.x, y, c.z + h.y));
        box.SetPosition(3, new Vector3(c.x - h.x, y, c.z + h.y));
        fill.position = new Vector3(c.x, y - 0.005f, c.z);
        fill.localScale = new Vector3(h.x * 2f, h.y * 2f, 1f);
        var fc = Palette.BallYellow; fc.a = 0.16f * shown;
        fillMat.color = fc;

        // Aim point and spread (gently pulsing)
        Vector3 aim = playerHit.targetPosition;
        aim.y = y;
        var me = GameManager.Instance.Player;
        float charge = me != null && me.ServeInProgress ? me.ServeCharge : 0.9f; // before the toss: a sweet-zone serve
        float spread = serve.ServeSpreadFor(charge);
        float pulse = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f);
        Circle(ring, aim, spread * pulse, 40);
        Circle(dot, aim, 0.07f, 12);

        // Red when the spread pokes outside the box: that serve could be a fault
        bool risky = Mathf.Abs(aim.x - c.x) + spread > h.x || Mathf.Abs(aim.z - c.z) + spread > h.y || ServeController.Overhit(charge);
        Color rc = risky ? Risky : Safe;
        SetColor(ring, rc, shown);
        SetColor(dot, Color.white, shown);
        SetColor(box, Safe, shown * 0.85f);
    }

    static void Circle(LineRenderer lr, Vector3 center, float radius, int segments)
    {
        lr.positionCount = segments;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
    }

    static void SetColor(LineRenderer lr, Color c, float alpha)
    {
        c.a = alpha;
        lr.startColor = c;
        lr.endColor = c;
    }

    void SetVisible(float a)
    {
        bool on = a > 0.001f;
        box.enabled = on;
        if (fill != null) fill.gameObject.SetActive(on);
        ring.enabled = on;
        dot.enabled = on;
    }

    static Material lineMat;
    static Material LineMaterial()
    {
        if (lineMat == null) lineMat = new Material(Shader.Find("Sprites/Default")) { name = "ServeAimLines" };
        return lineMat;
    }
}
