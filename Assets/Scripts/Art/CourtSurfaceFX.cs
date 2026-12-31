using UnityEngine;

/// <summary>
/// Puts the court on Tennis/Court (grain, floodlight sheen, ball marks), keeping the court's own
/// blue and line colours, and records a mark wherever the ball bounces on it. Marks fade over
/// markLifetime seconds (a few points). Runtime material copies only. Added by MatchFX.
/// </summary>
public class CourtSurfaceFX : MonoBehaviour
{
    public float markLifetime = 25f;
    [Range(0f, 1f)] public float courtSmoothness = 0.5f;
    [Range(0f, 1f)] public float lineSmoothness = 0.35f;

    const int MaxMarks = 16;
    readonly Vector4[] marks = new Vector4[MaxMarks];
    int next;
    Vector3 lastPos;
    bool hasLast;

    static readonly int MarksId = Shader.PropertyToID("_BallMarks");
    static readonly int LifeId = Shader.PropertyToID("_BallMarkLife");
    static readonly int TimeId = Shader.PropertyToID("_TennisTime");

    void Start()
    {
        var shader = Resources.Load<Shader>("Shaders/TennisCourt");
        var court = GameObject.FindGameObjectWithTag("Court");
        var r = court != null ? court.GetComponent<MeshRenderer>() : null;
        if (shader == null || r == null) { enabled = false; return; }

        var src = r.sharedMaterials;
        var mats = new Material[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            Color c = src[i] != null && src[i].HasProperty("_BaseColor") ? src[i].GetColor("_BaseColor") : Palette.CourtBlue;
            bool isLine = c.grayscale > 0.6f; // the white lines
            var m = new Material(shader) { name = isLine ? "Court Lines" : "Court Surface" };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", isLine ? lineSmoothness : courtSmoothness);
            m.SetFloat("_Grain", isLine ? 0.03f : 0.05f);
            mats[i] = m;
        }
        r.sharedMaterials = mats;

        Shader.SetGlobalVectorArray(MarksId, marks);
        Shader.SetGlobalFloat(LifeId, markLifetime);
    }

    void OnEnable() => MatchEvents.Bounce += OnBounce;
    void OnDisable() => MatchEvents.Bounce -= OnBounce;

    void Update()
    {
        Shader.SetGlobalFloat(TimeId, Time.time);
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        if (ball != null) { lastPos = ball.transform.position; hasLast = true; }
    }

    void OnBounce(Vector3 pos, bool inCourt)
    {
        if (!inCourt) return;
        // Skid direction: from where the ball came in
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        Vector3 v = ball != null ? ball.GetComponent<Rigidbody>().linearVelocity : Vector3.forward;
        if (new Vector2(v.x, v.z).sqrMagnitude < 0.01f && hasLast) v = pos - lastPos;
        float angle = Mathf.Atan2(v.z, v.x);

        marks[next] = new Vector4(pos.x, pos.z, angle, Time.time);
        next = (next + 1) % MaxMarks;
        Shader.SetGlobalVectorArray(MarksId, marks);
    }

    /// <summary>Test hook: put a mark on the court.</summary>
    public void AddMark(Vector3 pos, Vector3 direction) => OnBounce(pos, true);
}
