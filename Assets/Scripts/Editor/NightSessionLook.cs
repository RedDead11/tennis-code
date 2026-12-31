using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tennis ▸ Apply Night Session Look — builds the stadium look for the open gameplay scene from Palette:
///   · floodlit key light + gradient ambient + night sky + navy fog
///   · stadium enclosure: low wall, seating tiers on all sides, four floodlight towers with glowing heads
///   · the default-grey ground gets the concourse material
///   · a "Night Session" post-processing profile on the Global Volume
/// Safe to re-run: generated objects live under "Stadium (generated)" and are rebuilt each time.
/// Developer-made materials (court, grass, net, benches, characters) are not touched.
/// </summary>
public static class NightSessionLook
{
    const string ArtDir = "Assets/Art";
    const string MatDir = "Assets/Art/Materials";
    const string RootName = "Stadium (generated)";
    public static float FloodlightIntensity = 220f;

    // Court layout (metres): grass ends at x ±9, z ±18
    const float GrassHalfX = 9f, GrassHalfZ = 18f;

    [MenuItem("Tennis/Apply Night Session Look")]
    public static void Apply()
    {
        EnsureFolder(ArtDir);
        EnsureFolder(MatDir);

        var concourse = LitMaterial("Concourse", Palette.Concourse, 0.15f);
        var stands = LitMaterial("Stands", Palette.Stands, 0.1f);
        var standsLight = LitMaterial("Stands Light", Color.Lerp(Palette.Stands, Palette.Concourse, 0.6f), 0.1f);
        var steel = LitMaterial("Steel", Palette.Steel, 0.45f);
        var lampHead = LitMaterial("Floodlight Head", Palette.Floodlight, 0.2f, emission: Palette.Floodlight * 5f);
        var trim = LitMaterial("Wall Trim", Palette.CourtBlue, 0.3f, emission: Palette.CourtBlue * 0.6f);
        var tierEdge = LitMaterial("Tier Edge", Color.Lerp(Palette.Steel, Palette.Muted, 0.5f), 0.3f);

        ReplaceDefaultGround(concourse);
        BuildStadium(stands, standsLight, steel, lampHead, trim, tierEdge);
        FrameCamera();
        SetupLighting();
        SetupVolume();

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[NightSessionLook] Applied to " + scene.name);
    }

    // ─────────────────────────────────────────
    // Materials
    // ─────────────────────────────────────────

    static Material LitMaterial(string name, Color color, float smoothness, Color? emission = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void ReplaceDefaultGround(Material concourse)
    {
        foreach (var r in Object.FindObjectsByType<MeshRenderer>())
        {
            var shared = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                // Only engine defaults are replaced, never a developer's material
                string path = AssetDatabase.GetAssetPath(shared[i]);
                bool isDefault = shared[i].name == "Default-Material" || path.StartsWith("Packages/com.unity.render-pipelines.universal/Runtime/Materials/");
                if (isDefault) { shared[i] = concourse; changed = true; }
            }
            if (changed) { r.sharedMaterials = shared; EditorUtility.SetDirty(r); }
        }
    }

    // ─────────────────────────────────────────
    // Stadium geometry (no colliders: purely visual)
    // ─────────────────────────────────────────

    static void BuildStadium(Material stands, Material standsLight, Material steel, Material lampHead, Material trim, Material tierEdge)
    {
        var old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject(RootName);

        // Low perimeter wall at the grass edge, with a thin court-blue trim on top
        float wx = GrassHalfX + 0.3f, wz = GrassHalfZ + 0.3f, wh = 1.1f, wt = 0.35f;
        // The wall is solid (a backstop, like a real court): balls stop and drop onto the grass
        // instead of flying off the end of the ground plane
        foreach (var w in new[] {
            Box(root, "Wall N", new Vector3(0, wh / 2, wz), new Vector3(wx * 2 + wt, wh, wt), stands),
            Box(root, "Wall S", new Vector3(0, wh / 2, -wz), new Vector3(wx * 2 + wt, wh, wt), stands),
            Box(root, "Wall E", new Vector3(wx, wh / 2, 0), new Vector3(wt, wh, wz * 2), stands),
            Box(root, "Wall W", new Vector3(-wx, wh / 2, 0), new Vector3(wt, wh, wz * 2), stands) })
        {
            // Taller invisible part so lobs and fast balls can't sail over it
            var c = w.AddComponent<BoxCollider>();
            c.center = new Vector3(0f, 2.5f, 0f);
            c.size = new Vector3(1f, 6f, 1f);
        }
        Box(root, "Trim N", new Vector3(0, wh + 0.04f, wz), new Vector3(wx * 2 + wt, 0.08f, wt + 0.02f), trim);
        Box(root, "Trim S", new Vector3(0, wh + 0.04f, -wz), new Vector3(wx * 2 + wt, 0.08f, wt + 0.02f), trim);
        Box(root, "Trim E", new Vector3(wx, wh + 0.04f, 0), new Vector3(wt + 0.02f, 0.08f, wz * 2), trim);
        Box(root, "Trim W", new Vector3(-wx, wh + 0.04f, 0), new Vector3(wt + 0.02f, 0.08f, wz * 2), trim);

        // Seating tiers, stepping up and away on all four sides
        const int tiers = 5;
        const float step = 1.6f, rise = 1.1f, gap = 1.6f;
        for (int i = 0; i < tiers; i++)
        {
            var mat = i % 2 == 0 ? stands : standsLight;
            float h = rise * (i + 1) + 0.4f;
            float offX = wx + gap + step * (i + 0.5f);
            float offZ = wz + gap + step * (i + 0.5f);
            float spanX = (offX + step * 0.5f) * 2f;
            float spanZ = (offZ + step * 0.5f) * 2f;
            Box(root, $"Tier {i} E", new Vector3(offX, h / 2, 0), new Vector3(step, h, spanZ), mat);
            Box(root, $"Tier {i} W", new Vector3(-offX, h / 2, 0), new Vector3(step, h, spanZ), mat);
            Box(root, $"Tier {i} N", new Vector3(0, h / 2, offZ), new Vector3(spanX, h, step), mat);
            Box(root, $"Tier {i} S", new Vector3(0, h / 2, -offZ), new Vector3(spanX, h, step), mat);

            // A lighter lip on each tier's front edge so the steps read at night
            float lip = 0.12f, ex = offX - step * 0.5f, ez = offZ - step * 0.5f;
            Box(root, $"Edge {i} E", new Vector3(ex, h + lip / 2, 0), new Vector3(0.2f, lip, spanZ), tierEdge);
            Box(root, $"Edge {i} W", new Vector3(-ex, h + lip / 2, 0), new Vector3(0.2f, lip, spanZ), tierEdge);
            Box(root, $"Edge {i} N", new Vector3(0, h + lip / 2, ez), new Vector3(spanX, lip, 0.2f), tierEdge);
            Box(root, $"Edge {i} S", new Vector3(0, h + lip / 2, -ez), new Vector3(spanX, lip, 0.2f), tierEdge);
        }

        // Floodlight towers at the four corners; lamp heads face the centre of the court
        float tx = wx + gap + step * tiers + 1.5f, tz = wz + gap + step * tiers + 1.5f;
        foreach (var (sx, sz) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
        {
            var tower = new GameObject($"Floodlight {(sz > 0 ? "N" : "S")}{(sx > 0 ? "E" : "W")}");
            tower.transform.SetParent(root.transform, false);
            tower.transform.position = new Vector3(sx * tx, 0, sz * tz);

            const float height = 8.2f; // low enough that the far lamp heads glow at the top of the gameplay view
            var pole = Prim(PrimitiveType.Cylinder, tower, "Pole", new Vector3(0, height / 2, 0), new Vector3(0.5f, height / 2, 0.5f), steel);

            var head = new GameObject("Head");
            head.transform.SetParent(tower.transform, false);
            head.transform.localPosition = new Vector3(0, height + 0.8f, 0);
            Vector3 toCentre = new Vector3(-sx * tx, -height, -sz * tz).normalized;
            head.transform.rotation = Quaternion.LookRotation(toCentre, Vector3.up);
            Prim(PrimitiveType.Cube, head, "Frame", Vector3.zero, new Vector3(4.2f, 2.4f, 0.5f), steel);
            for (int r = 0; r < 2; r++)
                for (int c = 0; c < 4; c++)
                    Prim(PrimitiveType.Cube, head, $"Lamp {r}{c}",
                         new Vector3(-1.5f + c, -0.5f + r, 0.28f), new Vector3(0.8f, 0.8f, 0.1f), lampHead);

            // Each tower throws a pool of light onto its quarter of the court (no shadows: the key light has them)
            var beam = new GameObject("Beam");
            beam.transform.SetParent(tower.transform, false);
            beam.transform.position = head.transform.position;
            Vector3 quarter = new Vector3(sx * 2.5f, 0f, sz * 6f);
            beam.transform.rotation = Quaternion.LookRotation(quarter - beam.transform.position, Vector3.up);
            var spot = beam.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = Palette.Floodlight;
            spot.intensity = FloodlightIntensity;
            spot.range = 70f;
            spot.spotAngle = 62f;
            spot.innerSpotAngle = 28f;
            spot.shadows = LightShadows.None;
        }

        Undo.RegisterCreatedObjectUndo(root, "Night Session stadium");
    }

    static GameObject Box(GameObject parent, string name, Vector3 pos, Vector3 size, Material mat) =>
        Prim(PrimitiveType.Cube, parent, name, pos, size, mat);

    static GameObject Prim(PrimitiveType type, GameObject parent, string name, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>()); // visual only, never touches gameplay
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = type == PrimitiveType.Cylinder ? ShadowCastingMode.On : ShadowCastingMode.Off;
        go.isStatic = true;
        return go;
    }

    // Serve rules put the server behind the baseline (z ≈ -12.1), so the follow camera sits a
    // little further back and higher to keep the player's feet and the HUD prompt apart.
    static void FrameCamera()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var t = cam.transform;
        // Higher and steeper (35°) so the incoming ball, its shadow and the landing marker separate
        // clearly on your half of the court (picked from three captured options)
        t.position = new Vector3(t.position.x, 9.5f, -19.5f);
        t.rotation = Quaternion.Euler(35f, 0f, 0f);
        EditorUtility.SetDirty(t);
    }

    // ─────────────────────────────────────────
    // Light, sky, fog
    // ─────────────────────────────────────────

    static void SetupLighting()
    {
        // Key: the floodlights, warm-white, high and across the play axis
        Light key = RenderSettings.sun;
        if (key == null) foreach (var l in Object.FindObjectsByType<Light>()) if (l.type == LightType.Directional) { key = l; break; }
        if (key != null)
        {
            key.color = Palette.Floodlight;
            key.intensity = 1.3f;
            key.transform.rotation = Quaternion.Euler(52f, 330f, 0f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.8f;
            EditorUtility.SetDirty(key);
            EditorUtility.SetDirty(key.transform);
        }

        // Ambient answer: cool from above, warm-dark from below, so shadow sides stay alive
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Palette.AmbientSky;
        RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
        RenderSettings.ambientGroundColor = Palette.AmbientGround;

        // Night sky from the palette
        string skyPath = $"{MatDir}/Night Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, skyPath);
        }
        sky.SetFloat("_SunDisk", 0f);
        sky.SetColor("_SkyTint", Color.Lerp(Palette.NightSky, Palette.AmbientSky, 0.5f));
        sky.SetColor("_GroundColor", Palette.NightSky);
        sky.SetFloat("_AtmosphereThickness", 0.45f);
        sky.SetFloat("_Exposure", 0.32f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.sun = key;

        // Navy fog: the stadium falls away into the night
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Palette.NightSky;
        RenderSettings.fogStartDistance = 32f;
        RenderSettings.fogEndDistance = 105f;

        RenderSettings.reflectionIntensity = 0.6f;
        DynamicGI.UpdateEnvironment();
    }

    // ─────────────────────────────────────────
    // Post-processing (values from the lighting floor)
    // ─────────────────────────────────────────

    static void SetupVolume()
    {
        string path = $"{ArtDir}/Night Session Profile.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }

        var tone = Get<Tonemapping>(profile);
        tone.mode.Override(TonemappingMode.ACES);

        var bloom = Get<Bloom>(profile);
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.4f);
        bloom.scatter.Override(0.65f);
        bloom.tint.Override(Palette.Floodlight);

        var vignette = Get<Vignette>(profile);
        vignette.intensity.Override(0.24f);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(Palette.Shadow);

        var color = Get<ColorAdjustments>(profile);
        color.saturation.Override(10f);
        color.contrast.Override(8f);
        color.postExposure.Override(0.15f);

        EditorUtility.SetDirty(profile);

        // 4x MSAA keeps the thin court lines and the ball edge clean
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.msaaSampleCount < 4)
        {
            urp.msaaSampleCount = 4;
            EditorUtility.SetDirty(urp);
        }

        var volume = Object.FindAnyObjectByType<Volume>();
        if (volume == null)
        {
            var go = new GameObject("Global Volume");
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
        }
        volume.sharedProfile = profile; // the previous profile asset is left untouched
        EditorUtility.SetDirty(volume);

        var cam = Camera.main;
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            cam.allowHDR = true;
            // SMAA, not TAA: TAA blends past frames, so the small fast ball smeared and ghosted
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(data);
        }
    }

    static T Get<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T c))
        {
            c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, profile);
        }
        c.active = true;
        return c;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
