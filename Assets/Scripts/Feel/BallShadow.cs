using UnityEngine;

/// <summary>
/// A soft shadow straight under the ball, on whatever surface is below it. The gap between ball
/// and shadow is how players judge the ball's height and where it will come down; the floodlight's
/// real shadow falls off at an angle and is too faint at night to do that job.
/// Bigger and darker near the ground, smaller and fainter as the ball rises. Added by Ball.
/// </summary>
public class BallShadow : MonoBehaviour
{
    public float sizeOnGround = 0.42f;
    public float sizeHigh = 0.2f;
    public float fadeHeight = 6f;
    [Range(0f, 1f)] public float maxOpacity = 0.75f;

    Transform shadow;
    Material mat;
    Rigidbody rb;
    static Texture2D blob;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        var go = Prims.Create(PrimitiveType.Quad);
        go.name = "Ball Shadow";
        shadow = go.transform;
        shadow.rotation = Quaternion.Euler(90f, 0f, 0f);

        mat = new Material(Shader.Find("Sprites/Default")) { name = "BallShadow", mainTexture = Blob() };
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void OnDestroy()
    {
        if (shadow != null) Destroy(shadow.gameObject);
    }

    void LateUpdate()
    {
        Vector3 p = transform.position;
        float groundY = 0f;
        // Find the surface under the ball (court, grass), ignoring the ball itself
        var hits = Physics.RaycastAll(p + Vector3.up * 0.1f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.rigidbody == rb || h.collider.attachedRigidbody != null) continue;
            if (h.distance < best) { best = h.distance; groundY = h.point.y; }
        }

        float height = Mathf.Max(0f, p.y - groundY);
        float k = Mathf.Clamp01(height / fadeHeight);
        float size = Mathf.Lerp(sizeOnGround, sizeHigh, k);

        shadow.position = new Vector3(p.x, groundY + 0.015f, p.z);
        shadow.localScale = new Vector3(size, size, 1f);
        mat.color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, maxOpacity * (1f - 0.65f * k));
        shadow.gameObject.SetActive(gameObject.activeInHierarchy);
    }

    static Texture2D Blob()
    {
        if (blob != null) return blob;
        const int s = 64;
        blob = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ShadowBlob" };
        float r = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r)) / r;
                blob.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 1f, d))));
            }
        blob.Apply();
        return blob;
    }
}
