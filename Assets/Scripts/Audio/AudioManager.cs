using UnityEngine;

/// <summary>
/// Match audio. Listens to MatchEvents for hits, points and umpire calls, plus a stadium
/// crowd bed. Clips left empty in the Inspector fall back to SynthAudio placeholders,
/// so nothing is ever silent; assign real recordings to replace them.
/// </summary>
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance;

    [Header("Ball Hit")]
    public AudioClip[] ballHitSounds;
    [Range(0f, 0.3f)] public float hitPitchVariance = 0.08f;

    [Header("Ball Bounce")]
    public AudioClip firstBounceSound;
    public AudioClip secondBounceSound;

    [Header("Game (empty = generated placeholder)")]
    public AudioClip pointSound;
    public AudioClip foulSound;

    [Header("Player")]
    public AudioClip racketSwish;

    [Header("Crowd (empty = generated placeholder)")]
    public AudioClip crowdBed;
    public AudioClip applause;
    public AudioClip bigApplause;
    public AudioClip crowdOoh;
    [Range(0f, 1f)] public float crowdBedVolume = 0.22f;
    [Range(0f, 1f)] public float crowdVolume = 0.7f;

    AudioSource audioSource;     // 2D one-shots (stings, crowd reactions)
    AudioSource bedSource;       // looping crowd murmur
    AudioSource[] hitPool;       // 3D sources so each hit can have its own pitch/volume
    int hitIndex;

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0f;

        hitPool = new AudioSource[6];
        for (int i = 0; i < hitPool.Length; i++)
        {
            var go = new GameObject("Hit Voice " + i);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0.7f;   // mostly 3D, never silent off to one side
            s.minDistance = 4f;
            s.maxDistance = 40f;
            hitPool[i] = s;
        }

        bedSource = gameObject.AddComponent<AudioSource>();
        bedSource.clip = crowdBed != null ? crowdBed : SynthAudio.CrowdBed;
        bedSource.loop = true;
        bedSource.spatialBlend = 0f;
        bedSource.volume = crowdBedVolume;
        bedSource.Play();
    }

    void OnEnable()
    {
        MatchEvents.Hit += OnHit;
        MatchEvents.PointWon += OnPointWon;
        MatchEvents.Call += OnCall;
        MatchEvents.ServeCall += OnServeCall;
        MatchEvents.Verdict += OnVerdict;
    }

    void OnVerdict(bool good, string headline, string detail)
    {
        if (good) PlayPoint(); else Play(foulSound != null ? foulSound : SynthAudio.Buzz, 0.5f);
    }

    void OnDisable()
    {
        MatchEvents.Hit -= OnHit;
        MatchEvents.PointWon -= OnPointWon;
        MatchEvents.Call -= OnCall;
        MatchEvents.ServeCall -= OnServeCall;
        MatchEvents.Verdict -= OnVerdict;
    }

    // ─────────────────────────────────────────
    // Event reactions
    // ─────────────────────────────────────────

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        PlayHitSound(pos, who == HitBy.Player ? power : 0.5f);
        if (who == HitBy.Player) PlayRacketSwish();
        if (shot == ShotType.Serve) rallyHits = 0; else rallyHits++;
        if (shot == ShotType.Smash)
        {
            PlayAt(SynthAudio.SmashCrack, pos, 1.6f);
            PlayCrowd(crowdOoh != null ? crowdOoh : SynthAudio.Ooh, crowdVolume * 0.6f, 1.2f); // a rising "whoa"
        }
    }

    void OnPointWon(bool playerScored, PointReason reason)
    {
        // A long rally gets its own ovation, whoever won it
        if (rallyHits >= 8) PlayCrowd(bigApplause != null ? bigApplause : SynthAudio.ApplauseBig, crowdVolume * 0.9f);
        rallyHits = 0;
        if (playerScored) PlayPoint();
        else PlayFoul();

        // The crowd backs the home player: applause for your points, an "ooh" for your errors
        if (playerScored && reason == PointReason.Ace) PlayCrowd(bigApplause != null ? bigApplause : SynthAudio.ApplauseBig, crowdVolume);
        else if (playerScored) PlayCrowd(applause != null ? applause : SynthAudio.Applause, crowdVolume);
        else if (reason != PointReason.DoubleBounce && reason != PointReason.Winner) PlayCrowd(crowdOoh != null ? crowdOoh : SynthAudio.Ooh, crowdVolume * 0.8f);
    }

    void OnCall(string text, CallKind kind, bool forPlayer)
    {
        if (kind >= CallKind.Game && forPlayer)
            PlayCrowd(bigApplause != null ? bigApplause : SynthAudio.ApplauseBig, crowdVolume);
    }

    void OnServeCall(string headline, string detail, HitBy server)
    {
        if (headline == "FAULT") Play(foulSound != null ? foulSound : SynthAudio.Buzz, 0.6f);
        if (headline == "FAULT" && server == HitBy.Player) PlayCrowd(crowdOoh != null ? crowdOoh : SynthAudio.Ooh, crowdVolume * 0.5f);
    }

    // ─────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────

    /// <summary>Racket hit. power01 makes it louder and a touch lower; every hit varies in pitch.</summary>
    public void PlayHitSound(Vector3 position, float power01 = 0.5f)
    {
        if (ballHitSounds == null || ballHitSounds.Length == 0) return;
        var s = hitPool[hitIndex++ % hitPool.Length];
        s.transform.position = position;
        s.spatialBlend = 0.7f;
        s.clip = ballHitSounds[Random.Range(0, ballHitSounds.Length)];
        s.pitch = Mathf.Lerp(1.08f, 0.94f, power01) * (1f + Random.Range(-hitPitchVariance, hitPitchVariance));
        s.volume = Mathf.Lerp(0.7f, 1f, power01) * MatchSettings.EffectsVolume;
        s.Play();
    }

    public void PlayBounceSound(int bounceCount, Vector3 position)
    {
        if (bounceCount == 1) PlayAt(firstBounceSound, position, 1.5f);
        else if (bounceCount == 2) PlayAt(secondBounceSound, position, 1.5f);
    }

    public void PlayPoint() => Play(pointSound != null ? pointSound : SynthAudio.Sting);

    public void PlayFoul() => Play(foulSound != null ? foulSound : SynthAudio.Buzz);

    public void PlayRacketSwish() => Play(racketSwish);

    float lastNet;
    /// <summary>Ball clipped the net tape.</summary>
    public void PlayNetCord(Vector3 position)
    {
        if (Time.time - lastNet < 0.25f) return;
        lastNet = Time.time;
        PlayAt(SynthAudio.NetThud, position, 1.2f);
    }

    /// <summary>Ball hit the back or side wall.</summary>
    public void PlayWallHit(Vector3 position) => PlayAt(SynthAudio.WallThump, position, 1.3f);

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    // Effects (hits, bounces, stings) follow the Effects volume; crowd sounds the Crowd volume.
    // Master volume is AudioListener.volume (MatchSettings.ApplyAudio).
    void Play(AudioClip clip, float volume = 1f)
    {
        if (clip == null) return;
        audioSource.PlayOneShot(clip, volume * MatchSettings.EffectsVolume);
    }

    void PlayCrowd(AudioClip clip, float volume, float pitch = 1f)
    {
        if (clip == null) return;
        if (Mathf.Approximately(pitch, 1f)) { audioSource.PlayOneShot(clip, volume * MatchSettings.CrowdVolume); return; }
        // A pitched one-shot needs its own voice (PlayOneShot shares the source's pitch)
        var s = hitPool[hitIndex++ % hitPool.Length];
        s.transform.position = transform.position;
        s.spatialBlend = 0f;
        s.clip = clip; s.pitch = pitch; s.volume = volume * MatchSettings.CrowdVolume;
        s.Play();
    }

    void PlayAt(AudioClip clip, Vector3 position, float volume = 1f)
    {
        if (clip == null) return;
        AudioSource.PlayClipAtPoint(clip, position, volume * MatchSettings.EffectsVolume);
    }

    int rallyHits;
    float bedLevel = 1f;

    void Update()
    {
        // The crowd hushes for the serve and the rally, and murmurs again between points
        var ball = GameManager.Instance != null ? GameManager.Instance.Ball : null;
        bool quiet = ball != null && !ball.WaitingForReset;
        bedLevel = Mathf.MoveTowards(bedLevel, quiet ? 0.35f : 1f, Time.deltaTime * (quiet ? 0.8f : 1.5f));
        if (bedSource != null) bedSource.volume = crowdBedVolume * bedLevel * MatchSettings.CrowdVolume;

    }
}

/// <summary>Menu click sound, usable from any scene (menus have no AudioManager).</summary>
public static class UISound
{
    static AudioSource source;

    public static void Click()
    {
        if (source == null)
        {
            var go = new GameObject("UI Sound");
            Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true; // still clicks in the pause menu
        }
        source.pitch = 1f + Random.Range(-0.05f, 0.05f);
        source.PlayOneShot(SynthAudio.Click, 0.6f * MatchSettings.EffectsVolume);
    }
}
