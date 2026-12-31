using UnityEngine;

/// <summary>
/// Placeholder sounds generated in code (no asset files): crowd bed, applause, crowd "ooh",
/// point sting, fault buzz, UI click, net-cord thud, wall thump, sneaker squeak and the smash crack. Every clip gets a 5 ms fade in/out so edges don't click.
/// Swap any of them for real recordings by assigning clips on AudioManager.
/// </summary>
public static class SynthAudio
{
    const int Rate = 44100;
    static AudioClip crowdBed, applause, applauseBig, ooh, sting, buzz, click, netThud, wallThump, squeak, smashCrack;

    public static AudioClip CrowdBed => crowdBed ??= MakeCrowdBed();
    public static AudioClip Applause => applause ??= MakeApplause(1.6f, 90, 0.55f, 11);
    public static AudioClip ApplauseBig => applauseBig ??= MakeApplause(3.2f, 220, 0.8f, 23);
    public static AudioClip Ooh => ooh ??= MakeOoh();
    public static AudioClip Sting => sting ??= MakeSting();
    public static AudioClip Buzz => buzz ??= MakeBuzz();
    public static AudioClip Click => click ??= MakeClick();
    public static AudioClip NetThud => netThud ??= MakeThud("NetThud", 0.16f, 95f, 0.35f, 0.5f);
    public static AudioClip WallThump => wallThump ??= MakeThud("WallThump", 0.22f, 70f, 0.15f, 0.7f);
    public static AudioClip Squeak => squeak ??= MakeSqueak();
    public static AudioClip SmashCrack => smashCrack ??= MakeSmashCrack();

    // Dull impact: a low sine that drops in pitch, plus a short burst of filtered noise (the "slap")
    static AudioClip MakeThud(string name, float seconds, float hz, float noiseMix, float gain)
    {
        int n = (int)(Rate * seconds);
        var d = new float[n];
        var rng = new System.Random(name.Length * 7);
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            phase += 2f * Mathf.PI * hz * (1f - 0.45f * t / seconds) / Rate;
            float body = Mathf.Sin(phase) * Mathf.Exp(-t * 28f);
            lp += (((float)rng.NextDouble() * 2f - 1f) - lp) * 0.25f;
            float slap = lp * Mathf.Exp(-t * 90f);
            d[i] = body * (1f - noiseMix) + slap * noiseMix * 2f;
        }
        Normalize(d, gain);
        return Make(name, d);
    }

    // Sneaker squeak on the hard court: a bright chirp that wobbles up then down
    static AudioClip MakeSqueak()
    {
        float seconds = 0.13f;
        int n = (int)(Rate * seconds);
        var d = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, k = t / seconds;
            float hz = 1900f + 900f * Mathf.Sin(k * Mathf.PI) + 120f * Mathf.Sin(t * 2f * Mathf.PI * 70f);
            phase += 2f * Mathf.PI * hz / Rate;
            float env = Mathf.Sin(Mathf.PI * k) * (1f - 0.5f * k);
            // a little odd-harmonic grit makes it rubbery rather than a pure whistle
            d[i] = (Mathf.Sin(phase) + 0.35f * Mathf.Sin(3f * phase) + 0.15f * Mathf.Sin(5f * phase)) * env;
        }
        Normalize(d, 0.32f);
        return Make("Squeak", d);
    }

    // Smash: a sharp crack (bright noise burst) on top of a deep body thump
    static AudioClip MakeSmashCrack()
    {
        float seconds = 0.35f;
        int n = (int)(Rate * seconds);
        var d = new float[n];
        var rng = new System.Random(17);
        float hp = 0f, prev = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            hp = 0.9f * (hp + white - prev); prev = white;
            float crack = hp * Mathf.Exp(-t * 45f);
            phase += 2f * Mathf.PI * (120f - 60f * t / seconds) / Rate;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 14f);
            d[i] = crack * 0.9f + thump * 0.8f;
        }
        Normalize(d, 0.8f);
        return Make("SmashCrack", d);
    }

    // Stadium murmur: brown noise, low-passed, slow swell. Loops.
    static AudioClip MakeCrowdBed()
    {
        int n = Rate * 6;
        var d = new float[n];
        var rng = new System.Random(3);
        float brown = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            brown = Mathf.Clamp(brown + ((float)rng.NextDouble() * 2f - 1f) * 0.02f, -1f, 1f);
            lp += (brown - lp) * 0.08f;
            float t = i / (float)Rate;
            float swell = 0.75f + 0.25f * Mathf.Sin(t * Mathf.PI * 2f / 6f); // one full cycle = seamless loop
            d[i] = lp * 1.6f * swell;
        }
        // Crossfade the ends so the loop point is invisible
        int xf = Rate / 4;
        for (int i = 0; i < xf; i++)
        {
            float k = i / (float)xf;
            d[i] = d[i] * k + d[n - xf + i] * (1f - k);
        }
        System.Array.Resize(ref d, n - xf);
        return Make("CrowdBed", d, fade: false);
    }

    // Applause: many short noise "claps" whose density swells then decays
    static AudioClip MakeApplause(float seconds, int claps, float gain, int seed)
    {
        int n = (int)(Rate * seconds);
        var d = new float[n];
        var rng = new System.Random(seed);
        for (int c = 0; c < claps; c++)
        {
            // Claps cluster early (swell) and thin out (decay)
            float u = (float)rng.NextDouble();
            float t = Mathf.Pow(u, 1.6f) * seconds * 0.92f;
            int start = (int)(t * Rate);
            int len = (int)(Rate * (0.012f + (float)rng.NextDouble() * 0.02f));
            float amp = (0.25f + (float)rng.NextDouble() * 0.75f) * (1f - t / seconds * 0.6f);
            float hp = 0f, prev = 0f;
            for (int i = 0; i < len && start + i < n; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                hp = 0.85f * (hp + white - prev); // high-pass: claps are bright
                prev = white;
                float env = Mathf.Exp(-i / (len * 0.25f));
                d[start + i] += hp * env * amp;
            }
        }
        Normalize(d, gain);
        return Make("Applause", d);
    }

    // Crowd "ooh": a few detuned voices sliding down, with breathy noise
    static AudioClip MakeOoh()
    {
        float seconds = 1.1f;
        int n = (int)(Rate * seconds);
        var d = new float[n];
        var rng = new System.Random(5);
        float[] baseHz = { 196f, 233f, 262f, 311f, 175f };
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float k = t / seconds;
            float env = Mathf.Sin(Mathf.PI * Mathf.Min(1f, k * 1.3f)) * (1f - k * 0.4f);
            float v = 0f;
            for (int j = 0; j < baseHz.Length; j++)
            {
                float hz = baseHz[j] * (1.06f - 0.12f * k) * (1f + 0.004f * Mathf.Sin(t * (5f + j)));
                v += Mathf.Sin(2f * Mathf.PI * hz * t + j) * 0.2f;
            }
            lp += (((float)rng.NextDouble() * 2f - 1f) - lp) * 0.05f;
            d[i] = (v + lp * 0.6f) * env;
        }
        Normalize(d, 0.45f);
        return Make("Ooh", d);
    }

    // Point sting: three rising notes of a major triad (C5 E5 G5)
    static AudioClip MakeSting()
    {
        float[] hz = { 523.25f, 659.25f, 783.99f };
        float note = 0.12f, overlap = 0.03f;
        int n = (int)(Rate * (note * 3 + 0.25f));
        var d = new float[n];
        for (int k = 0; k < 3; k++)
        {
            int start = (int)(Rate * k * (note - overlap));
            int len = (int)(Rate * (k == 2 ? note + 0.25f : note));
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, i / (Rate * 0.005f)) * Mathf.Exp(-t * (k == 2 ? 5f : 9f));
                float tone = Mathf.Sin(2f * Mathf.PI * hz[k] * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * hz[k] * t);
                d[start + i] += tone * env * 0.35f;
            }
        }
        return Make("Sting", d);
    }

    // Fault buzz: two low descending tones
    static AudioClip MakeBuzz()
    {
        float seconds = 0.42f;
        int n = (int)(Rate * seconds);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float hz = t < 0.18f ? 220f : 165f;
            float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * hz * t)) * 0.6f + Mathf.Sin(2f * Mathf.PI * hz * t) * 0.4f;
            float env = (t < 0.18f ? 1f : Mathf.Exp(-(t - 0.18f) * 7f));
            d[i] = sq * env * 0.18f;
        }
        return Make("Buzz", d);
    }

    // UI click: 20 ms filtered noise burst
    static AudioClip MakeClick()
    {
        int n = (int)(Rate * 0.02f);
        var d = new float[n];
        var rng = new System.Random(9);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            lp += (((float)rng.NextDouble() * 2f - 1f) - lp) * 0.35f;
            d[i] = lp * Mathf.Exp(-i / (n * 0.3f)) * 0.5f;
        }
        return Make("Click", d);
    }

    // ─────────────────────────────────────────

    static void Normalize(float[] d, float peak)
    {
        float max = 0.0001f;
        foreach (var s in d) max = Mathf.Max(max, Mathf.Abs(s));
        float k = peak / max;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }

    static AudioClip Make(string name, float[] data, bool fade = true)
    {
        if (fade)
        {
            int f = Mathf.Min(data.Length / 2, (int)(Rate * 0.005f));
            for (int i = 0; i < f; i++)
            {
                float k = i / (float)f;
                data[i] *= k;
                data[data.Length - 1 - i] *= k;
            }
        }
        var clip = AudioClip.Create("Synth_" + name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
