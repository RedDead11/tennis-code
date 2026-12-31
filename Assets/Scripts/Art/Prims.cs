using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Visual-only primitives (cube, sphere, capsule, cylinder, quad, plane) without colliders.
/// GameObject.CreatePrimitive always adds a collider; web builds strip collider types no scene uses,
/// so that call logs errors there. These are built from Unity's own primitive meshes instead.
/// </summary>
public static class Prims
{
    static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();
    static Material fallback;

    public static GameObject Create(PrimitiveType type, string name = null)
    {
        var go = new GameObject(name ?? type.ToString());
        go.AddComponent<MeshFilter>().sharedMesh = MeshFor(type);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = fallback != null ? fallback : (fallback = new Material(Shader.Find("Universal Render Pipeline/Lit")));
        return go;
    }

    public static Mesh MeshFor(PrimitiveType type)
    {
        if (meshes.TryGetValue(type, out var m) && m != null) return m;
        string file = type switch
        {
            PrimitiveType.Sphere => "New-Sphere.fbx",
            PrimitiveType.Capsule => "New-Capsule.fbx",
            PrimitiveType.Cylinder => "New-Cylinder.fbx",
            PrimitiveType.Plane => "New-Plane.fbx",
            PrimitiveType.Quad => "Quad.fbx",
            _ => "Cube.fbx",
        };
        m = Resources.GetBuiltinResource<Mesh>(file);
        meshes[type] = m;
        return m;
    }
}
