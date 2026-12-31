using UnityEngine;

/// <summary>
/// Puts the ball's meshes on Tennis/Ball (keeping each part's own colour) and drives it:
/// a faint constant glow, a bright flash on hard hits and serves, and a stretch along the flight at
/// speed. Runtime material copies only; the ball prefab is untouched. Added by Ball.
/// </summary>
public class BallVisuals : MonoBehaviour
{
    [Tooltip("Flash strength on a hard hit (HDR, so the bloom picks it up).")]
    public float hitFlash = 1.0f;
    public float flashFade = 2.6f;
    [Range(0f, 1f)] public float hardHitPower = 0.65f;

    Renderer[] parts;
    Rigidbody rb;
    MaterialPropertyBlock block;
    float glow;

    static readonly int CenterId = Shader.PropertyToID("_BallCenter");
    static readonly int VelocityId = Shader.PropertyToID("_BallVelocity");
    static readonly int GlowId = Shader.PropertyToID("_Glow");

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        var shader = Resources.Load<Shader>("Shaders/TennisBall");
        parts = GetComponentsInChildren<MeshRenderer>();
        if (shader == null || parts.Length == 0) { enabled = false; return; }

        foreach (var r in parts)
        {
            var src = r.sharedMaterial;
            var m = new Material(shader) { name = "Ball (" + (src != null ? src.name : "part") + ")" };
            if (src != null && src.HasProperty("_BaseColor")) m.SetColor("_BaseColor", src.GetColor("_BaseColor"));
            r.sharedMaterial = m;
        }
        block = new MaterialPropertyBlock();
    }

    void OnEnable() => MatchEvents.Hit += OnHit;
    void OnDisable() => MatchEvents.Hit -= OnHit;

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        if (shot == ShotType.Serve || power >= hardHitPower || speed > 28f) glow = hitFlash;
    }

    void LateUpdate()
    {
        if (block == null) return;
        glow = Mathf.MoveTowards(glow, 0f, flashFade * Time.unscaledDeltaTime);
        Vector3 v = rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero;

        foreach (var r in parts)
        {
            r.GetPropertyBlock(block);
            block.SetVector(CenterId, transform.position);
            block.SetVector(VelocityId, v);
            block.SetFloat(GlowId, glow);
            r.SetPropertyBlock(block);
        }
    }
}
