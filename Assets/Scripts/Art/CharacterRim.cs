using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives both players a cool back-light rim (Tennis/RimLight) so they stand out against the court
/// at night. It adds one extra material slot to each of their renderers at runtime; their own
/// materials and textures are untouched, and nothing is saved to the scene. Added by MatchFX.
/// </summary>
public class CharacterRim : MonoBehaviour
{
    [ColorUsage(false, true)] public Color rimColor = new Color(0.4f, 0.62f, 1.15f);
    [Range(0f, 4f)] public float intensity = 0.65f;

    Material rim;
    readonly List<(Renderer r, Material[] original)> touched = new List<(Renderer, Material[])>();

    void Start()
    {
        var shader = Resources.Load<Shader>("Shaders/TennisRimLight");
        if (shader == null) { enabled = false; return; }
        rim = new Material(shader) { name = "Player Rim" };
        rim.SetColor("_RimColor", rimColor);
        rim.SetFloat("_Power", 4.5f);
        rim.SetFloat("_Intensity", intensity);

        var player = GameManager.Instance != null && GameManager.Instance.Player != null ? GameManager.Instance.Player.gameObject : null;
        var ai = FindAnyObjectByType<AIOpponent>();
        if (player != null) Apply(player);
        if (ai != null) Apply(ai.gameObject);
    }

    void Apply(GameObject character)
    {
        foreach (var r in character.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
            var mats = r.sharedMaterials;
            var withRim = new Material[mats.Length + 1];
            mats.CopyTo(withRim, 0);
            withRim[mats.Length] = rim; // an extra slot redraws the mesh with the rim shader on top
            touched.Add((r, mats));
            r.sharedMaterials = withRim;
        }
    }

    void OnDestroy()
    {
        foreach (var (r, original) in touched) if (r != null) r.sharedMaterials = original;
    }
}
