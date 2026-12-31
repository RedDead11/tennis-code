using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Game feel for a rally, driven by MatchEvents:
///   hit      -> hit-stop (hard shots), camera shake, controller rumble, spark burst, trail in shot colour
///   bounce   -> dust puff (chalk on the court, green on the grass), tiny shake
///   point    -> rumble pulse
/// One manager so effects never fight over Time.timeScale or the camera. Tunables are public.
/// Particles are two pooled systems fed with Emit(), never Instantiate per event.
/// </summary>
public class MatchFX : MonoBehaviour
{
    public static MatchFX Instance { get; private set; }

    /// <summary>Camera shake offset; CamController adds it on top of its own follow.</summary>
    public static Vector3 ShakeOffset { get; private set; }

    [Header("Hit-stop (hard shots only)")]
    [Range(0f, 1f)] public float hitStopMinPower = 0.7f;
    [Range(0f, 0.15f)] public float hitStopDuration = 0.07f;
    [Range(0.01f, 0.5f)] public float hitStopTimeScale = 0.05f;

    [Header("Camera shake")]
    public float hitShake = 0.06f;
    public float hardHitShake = 0.16f;
    public float bounceShake = 0.02f;
    public float shakeDuration = 0.22f;
    public float shakeFrequency = 28f;

    [Header("Rumble (controller)")]
    public bool rumble = true;
    public float hitRumble = 0.35f;
    public float hardHitRumble = 0.8f;

    [Header("Particles")]
    public int hitSparks = 14;
    public int bounceDust = 8;

    ParticleSystem sparks, dust;
    TrailRenderer trail;
    float shakeTime, shakeAmp;
    Coroutine hitStopRoutine, rumbleRoutine;

    static readonly Color Chalk = new Color32(225, 233, 244, 255);
    static readonly Color Grass = new Color32(92, 130, 60, 255);
    static readonly Color BallYellow = new Color32(214, 240, 60, 255);

    void Awake()
    {
        Instance = this;
        // Shader-driven looks (crowd, player rim light, court surface); each is a no-op if its part is missing
        if (GetComponent<StadiumCrowd>() == null) gameObject.AddComponent<StadiumCrowd>();
        if (GetComponent<CharacterRim>() == null) gameObject.AddComponent<CharacterRim>();
        if (GetComponent<CourtSurfaceFX>() == null) gameObject.AddComponent<CourtSurfaceFX>();
        if (GetComponent<CourtDressing>() == null) gameObject.AddComponent<CourtDressing>();
        // Sizes tuned against the gameplay camera (~17 m away): smaller reads as noise
        sparks = MakeSystem("FX Sparks", gravity: 0.6f, lifetime: 0.4f, speed: 4.5f, size: 0.16f);
        dust = MakeSystem("FX Dust", gravity: -0.05f, lifetime: 0.55f, speed: 0.9f, size: 0.3f);
    }

    void OnEnable()
    {
        MatchEvents.Hit += OnHit;
        MatchEvents.Bounce += OnBounce;
        MatchEvents.PointWon += OnPoint;
    }

    void OnDisable()
    {
        MatchEvents.Hit -= OnHit;
        MatchEvents.Bounce -= OnBounce;
        MatchEvents.PointWon -= OnPoint;
        ShakeOffset = Vector3.zero;
        StopRumble();
        if (!PauseMenu.IsPaused) Time.timeScale = 1f;
    }

    void Update()
    {
        // Shake decays on unscaled time so it also plays through hit-stop
        if (shakeTime > 0f)
        {
            shakeTime -= Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(shakeTime / shakeDuration);
            float t = Time.unscaledTime * shakeFrequency;
            ShakeOffset = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * shakeAmp * k * k);
        }
        else ShakeOffset = Vector3.zero;
    }

    // ─────────────────────────────────────────
    // Event handlers
    // ─────────────────────────────────────────

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        bool hard = who == HitBy.Player && power >= hitStopMinPower;

        Emit(sparks, pos, hitSparks + (hard ? 8 : 0), who == HitBy.Player ? MatchEvents.ShotColor(shot) : BallYellow, Color.white);
        Shake(hard ? hardHitShake : hitShake);
        if (hard) HitStop();
        if (who == HitBy.Player) Rumble(hard ? hardHitRumble : hitRumble, hard ? 0.16f : 0.08f);

        TintTrail(who == HitBy.Player ? MatchEvents.ShotColor(shot) : BallYellow);
    }

    void OnBounce(Vector3 pos, bool inCourt)
    {
        Emit(dust, pos + Vector3.up * 0.03f, bounceDust, inCourt ? Chalk : Grass, inCourt ? (Color)new Color32(150, 180, 215, 255) : Grass);
        Shake(bounceShake);
    }

    void OnPoint(bool playerScored, PointReason reason)
    {
        if (playerScored) Rumble(0.5f, 0.12f);
        else Rumble(0.25f, 0.25f);
    }

    // ─────────────────────────────────────────
    // Effects
    // ─────────────────────────────────────────

    public void Shake(float amplitude)
    {
        if (amplitude <= 0f || !MatchSettings.CameraShake) return; // can be switched off in Settings
        shakeAmp = Mathf.Max(amplitude, shakeTime > 0f ? shakeAmp : 0f);
        shakeTime = shakeDuration;
    }

    public void HitStop()
    {
        if (PauseMenu.IsPaused) return;
        if (GameManager.Instance != null && GameManager.Instance.currentMode != GameMode.Singleplayer) return; // never freeze a shared match
        if (hitStopRoutine != null) StopCoroutine(hitStopRoutine);
        hitStopRoutine = StartCoroutine(HitStopRoutine());
    }

    IEnumerator HitStopRoutine()
    {
        Time.timeScale = hitStopTimeScale;
        yield return new WaitForSecondsRealtime(hitStopDuration);
        if (!PauseMenu.IsPaused) Time.timeScale = 1f;
        hitStopRoutine = null;
    }

    public void Rumble(float strength, float seconds)
    {
        if (!rumble || !GameInput.UsingGamepad || Gamepad.current == null) return;
        if (rumbleRoutine != null) StopCoroutine(rumbleRoutine);
        rumbleRoutine = StartCoroutine(RumbleRoutine(strength, seconds));
    }

    IEnumerator RumbleRoutine(float strength, float seconds)
    {
        Gamepad.current?.SetMotorSpeeds(strength * 0.6f, strength);
        yield return new WaitForSecondsRealtime(seconds);
        StopRumble();
    }

    void StopRumble()
    {
        Gamepad.current?.SetMotorSpeeds(0f, 0f);
        rumbleRoutine = null;
    }

    void TintTrail(Color c)
    {
        if (trail == null && GameManager.Instance != null && GameManager.Instance.Ball != null)
            trail = GameManager.Instance.Ball.GetComponent<TrailRenderer>();
        if (trail == null) return;

        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;
    }

    static void Emit(ParticleSystem ps, Vector3 pos, int count, Color a, Color b)
    {
        var p = new ParticleSystem.EmitParams { position = pos, applyShapeToPosition = true };
        for (int i = 0; i < count; i++)
        {
            p.startColor = Color.Lerp(a, b, Random.value * 0.5f);
            ps.Emit(p, 1);
        }
    }

    // ─────────────────────────────────────────
    // Particle system built in code (palette-tinted, soft dot, shrinks to zero)
    // ─────────────────────────────────────────

    static Material particleMat;

    ParticleSystem MakeSystem(string name, float gravity, float lifetime, float speed, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.gravityModifier = gravity;
        main.maxParticles = 200;

        var emission = ps.emission;
        emission.enabled = false; // only Emit() calls

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.05f;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = ParticleMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        ps.Play();
        return ps;
    }

    static Material ParticleMaterial()
    {
        if (particleMat != null) return particleMat;
        const int s = 32;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FxDot" };
        float r = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r)) / r;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.SmoothStep(0.45f, 1f, d))));
            }
        tex.Apply();
        // Sprites/Default is transparent and respects vertex colour (URP particle-unlit ignores alpha when Opaque)
        particleMat = new Material(Shader.Find("Sprites/Default")) { name = "FxParticles", mainTexture = tex };
        return particleMat;
    }
}
