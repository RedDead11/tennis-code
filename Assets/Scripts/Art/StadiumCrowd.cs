using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fills the generated stadium tiers ("Stadium (generated)/Tier i E|W|N|S") with a crowd.
/// One mesh, one quad per spectator, drawn by Tennis/Crowd (the figures are procedural).
/// The crowd reacts to the match: on their feet for your points, wild for aces, games and sets.
/// Added by MatchFX.
/// </summary>
public class StadiumCrowd : MonoBehaviour
{
    [Range(0f, 1f)] public float attendance = 0.88f;
    public float seatSpacing = 0.62f;
    public Vector2 spectatorSize = new Vector2(0.62f, 0.95f);

    [Header("Reactions")]
    public float pointCheer = 0.85f;
    public float bigCheer = 1.4f;
    public float politeClap = 0.25f;
    public float calmDownPerSecond = 0.45f;

    float cheer;
    Material material;
    GameObject crowdObject;

    static readonly int CheerId = Shader.PropertyToID("_CrowdCheer");
    static readonly int TimeId = Shader.PropertyToID("_TennisTime");

    void Start()
    {
        var shader = Resources.Load<Shader>("Shaders/TennisCrowd");
        var stadium = GameObject.Find("Stadium (generated)");
        if (shader == null || stadium == null) { enabled = false; return; }

        material = new Material(shader) { name = "Crowd" };
        var mesh = BuildCrowd(stadium.transform);
        if (mesh == null) { enabled = false; return; }

        crowdObject = new GameObject("Crowd");
        crowdObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = crowdObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void OnEnable()
    {
        MatchEvents.PointWon += OnPoint;
        MatchEvents.Call += OnCall;
    }

    void OnDisable()
    {
        MatchEvents.PointWon -= OnPoint;
        MatchEvents.Call -= OnCall;
        Shader.SetGlobalFloat(CheerId, 0f);
    }

    void OnDestroy()
    {
        if (crowdObject != null) Destroy(crowdObject);
    }

    void Update()
    {
        cheer = Mathf.MoveTowards(cheer, 0f, calmDownPerSecond * Time.deltaTime);
        Shader.SetGlobalFloat(CheerId, cheer);
        Shader.SetGlobalFloat(TimeId, Time.time);
    }

    void OnPoint(bool playerScored, PointReason reason)
    {
        float c = playerScored ? (reason == PointReason.Ace ? bigCheer : pointCheer) : politeClap;
        cheer = Mathf.Max(cheer, c);
    }

    void OnCall(string text, CallKind kind, bool forPlayer)
    {
        if (kind >= CallKind.Game && forPlayer) cheer = Mathf.Max(cheer, bigCheer);
    }

    /// <summary>Test hook: make the crowd react as if to a big point.</summary>
    public void Cheer(float amount) => cheer = Mathf.Max(cheer, amount);

    // ─────────────────────────────────────────
    // Mesh
    // ─────────────────────────────────────────

    Mesh BuildCrowd(Transform stadium)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv0 = new List<Vector2>();
        var uv1 = new List<Vector4>();
        var tris = new List<int>();
        var rng = new System.Random(1234);

        foreach (Transform t in stadium)
        {
            if (!t.name.StartsWith("Tier ")) continue;
            var rend = t.GetComponent<Renderer>();
            if (rend == null) continue;
            Bounds b = rend.bounds;
            char side = t.name[t.name.Length - 1];

            // Spectators stand on the tier's top face, along its long axis, facing the court
            bool alongZ = side == 'E' || side == 'W';
            Vector3 facing = side switch { 'E' => Vector3.left, 'W' => Vector3.right, 'N' => Vector3.back, _ => Vector3.forward };
            float length = alongZ ? b.size.z : b.size.x;
            int count = Mathf.FloorToInt(length / seatSpacing);
            Vector3 right = Vector3.Cross(Vector3.up, facing); // across the face of the quad

            for (int i = 0; i < count; i++)
            {
                if (rng.NextDouble() > attendance) continue;
                float along = -length * 0.5f + (i + 0.5f) * seatSpacing + (float)(rng.NextDouble() - 0.5) * 0.14f;
                Vector3 seat = new Vector3(
                    alongZ ? b.center.x : b.center.x + along,
                    b.max.y - 0.18f,                     // legs hidden behind the step in front
                    alongZ ? b.center.z + along : b.center.z);
                seat -= facing * (float)(rng.NextDouble() * 0.2); // a little depth variation

                float w = spectatorSize.x * (0.9f + (float)rng.NextDouble() * 0.2f);
                float h = spectatorSize.y * (0.9f + (float)rng.NextDouble() * 0.2f);
                var data = new Vector4((float)rng.NextDouble(), rng.Next(8) / 8f + 0.01f, rng.Next(4) / 4f + 0.01f, 0f);

                int v = verts.Count;
                verts.Add(seat - right * w * 0.5f);
                verts.Add(seat + right * w * 0.5f);
                verts.Add(seat + right * w * 0.5f + Vector3.up * h);
                verts.Add(seat - right * w * 0.5f + Vector3.up * h);
                uv0.Add(new Vector2(0, 0)); uv0.Add(new Vector2(1, 0)); uv0.Add(new Vector2(1, 1)); uv0.Add(new Vector2(0, 1));
                for (int k = 0; k < 4; k++) { normals.Add(facing); uv1.Add(data); }
                tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                tris.Add(v); tris.Add(v + 3); tris.Add(v + 2);
            }
        }

        if (verts.Count == 0) return null;
        var mesh = new Mesh { name = "Crowd", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        // Room for the jumps
        var bounds = mesh.bounds; bounds.Expand(new Vector3(0f, 1f, 0f)); mesh.bounds = bounds;
        return mesh;
    }
}
