// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Procedural robot audio for the gun and sword enemies. No imported clips:
/// metal footsteps while they walk, a mechanical gun shot, and the sword slam
/// when the blade comes down. Played in 3D from the body, scaled by the SFX slider.
/// EnemyProceduralAnimator calls this on the footfall, the shot, and the strike,
/// which is also what remote players see, so everyone hears the same moment.
/// </summary>
public class EnemyRobotAudio : MonoBehaviour
{
    private const int Rate = 44100;

    private static AudioClip[] gunFeet;
    private static AudioClip[] swordFeet;
    private static AudioClip[] shots;
    private static AudioClip[] slams;

    private AudioSource src;

    private void Awake()
    {
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = 2.5f;
        src.maxDistance = 40f;
        src.dopplerLevel = 0.12f;
        src.spread = 18f;
        src.priority = 52;
        EnsureClips();
    }

    /// <summary>One foot down. Sword robots are heavier and lower.</summary>
    public void PlayFoot(bool sword, float weight)
    {
        if (src == null) return;
        EnsureClips();
        AudioClip[] bank = sword ? swordFeet : gunFeet;
        float loud = sword ? 0.82f : 0.4f;
        loud *= 0.55f + 0.45f * Mathf.Clamp01(weight);
        Play(bank, loud);
    }

    /// <summary>Gun enemy fired.</summary>
    public void PlayShot()
    {
        if (src == null) return;
        EnsureClips();
        Play(shots, 0.95f);
    }

    /// <summary>Sword strike reached the ground.</summary>
    public void PlaySlam()
    {
        if (src == null) return;
        EnsureClips();
        Play(slams, 1f);
    }

    private void Play(AudioClip[] bank, float volume)
    {
        if (bank == null || bank.Length == 0) return;
        // Pitch stays at 1. Changing it would retune every sound already coming out of this body.
        src.pitch = 1f;
        src.PlayOneShot(bank[Random.Range(0, bank.Length)], volume * Mathf.Clamp01(GameAudioSettings.Sfx));
    }

    private static void EnsureClips()
    {
        if (gunFeet != null) return;
        gunFeet = new AudioClip[4];
        swordFeet = new AudioClip[4];
        shots = new AudioClip[2];
        slams = new AudioClip[2];
        for (int i = 0; i < 4; i++)
        {
            gunFeet[i] = Clip("EnemyFootGun" + i, Foot(false, 210 + i * 37, 700 + i * 19));
            swordFeet[i] = Clip("EnemyFootSword" + i, Foot(true, 62 + i * 11, 800 + i * 23));
        }
        shots[0] = Clip("EnemyShot0", Shot(900));
        shots[1] = Clip("EnemyShot1", Shot(940));
        slams[0] = Clip("EnemySlam0", Slam(1100));
        slams[1] = Clip("EnemySlam1", Slam(1160));
    }

    private static AudioClip Clip(string name, float[] data)
    {
        AudioClip c = AudioClip.Create(name, data.Length, 1, Rate, false);
        c.hideFlags = HideFlags.HideAndDontSave;
        c.SetData(data, 0);
        return c;
    }

    // ------------------------------------------------------------------ synthesis

    /// <summary>A metal foot: contact crack, inharmonic plate ring, and a body thud. Sword is slower and lower.</summary>
    private static float[] Foot(bool sword, float f0, int seed)
    {
        float seconds = sword ? 0.42f : 0.16f;
        float[] o = new float[Mathf.CeilToInt(seconds * Rate)];
        var rng = new System.Random(seed);

        float[] ratios = { 1f, 2.01f, 2.76f, 5.40f, 8.93f };
        float[] decays = sword
            ? new[] { 5.5f, 7.5f, 10f, 14f, 18f }
            : new[] { 16f, 22f, 30f, 40f, 52f };
        float[] amps = { 1f, 0.62f, 0.48f, 0.3f, 0.16f };
        AddPartial(o, 0, f0, ratios, decays, amps, sword ? 0.85f : 0.7f);

        // second plate, slightly late, so it isn't a single beep
        AddPartial(o, (int)(Rate * (sword ? 0.028f : 0.012f)), f0 * (sword ? 1.47f : 1.9f),
            ratios, decays, amps, sword ? 0.45f : 0.38f);

        AddNoise(o, 0, (int)(Rate * (sword ? 0.03f : 0.012f)), sword ? 70f : 140f, sword ? 0.7f : 0.85f, rng, true);

        // weight of the body coming down
        float thudF = sword ? 48f : 95f;
        float thudDecay = sword ? 7f : 16f;
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            float swept = thudF * (1f + 0.35f * Mathf.Exp(-t * 30f));
            o[i] += Mathf.Sin(2f * Mathf.PI * swept * t) * Mathf.Exp(-t * thudDecay) * (sword ? 0.9f : 0.35f);
        }

        if (sword)
        {
            // armor dragging as the foot settles
            AddNoise(o, (int)(Rate * 0.04f), (int)(Rate * 0.16f), 14f, 0.22f, rng, false);
        }

        Finish(o, sword ? 0.92f : 0.8f);
        return o;
    }

    /// <summary>Hostile machine gun: crack, chamber clack, low punch, and a falling coil whine.</summary>
    private static float[] Shot(int seed)
    {
        float[] o = new float[(int)(Rate * 0.48f)];
        var rng = new System.Random(seed);

        AddNoise(o, 0, (int)(Rate * 0.018f), 40f, 1.35f, rng, true);

        float[] ratios = { 1f, 2.3f, 3.9f, 6.8f, 11.1f };
        float[] decays = { 22f, 28f, 36f, 48f, 60f };
        float[] amps = { 1f, 0.55f, 0.4f, 0.22f, 0.12f };
        AddPartial(o, (int)(Rate * 0.004f), 240f, ratios, decays, amps, 0.55f);
        AddPartial(o, (int)(Rate * 0.02f), 680f, ratios, decays, amps, 0.28f);

        // the punch under the crack
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            float body = Mathf.Sin(2f * Mathf.PI * 62f * t) * 0.9f;
            body += Mathf.Sin(2f * Mathf.PI * 38f * t) * 0.45f;
            o[i] += body * Mathf.Exp(-t * 9f) * Mathf.Clamp01(t / 0.002f);
        }

        // coil whine dropping as the shot leaves
        float phase = 0f;
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            float hz = Mathf.Lerp(1600f, 180f, Mathf.Clamp01(t / 0.32f));
            phase += 2f * Mathf.PI * hz / Rate;
            float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 8f);
            o[i] += Mathf.Sin(phase) * env * 0.22f;
        }

        // a late shell-like tick
        AddPartial(o, (int)(Rate * 0.07f), 1100f, new[] { 1f, 2.4f, 5.1f }, new[] { 40f, 55f, 70f }, new[] { 1f, 0.4f, 0.2f }, 0.18f);

        Finish(o, 0.95f);
        return o;
    }

    /// <summary>Blade arrives, then hits the ground: sub shock, metal crash, grit, and a long ring.</summary>
    private static float[] Slam(int seed)
    {
        float[] o = new float[(int)(Rate * 0.78f)];
        var rng = new System.Random(seed);

        // the blade cutting air, then the hit at ~30ms
        int hit = (int)(Rate * 0.03f);
        AddNoise(o, 0, hit, 8f, 0.35f, rng, true);
        for (int i = 0; i < hit; i++)
        {
            float u = i / (float)hit;
            o[i] *= u * u;
        }

        AddNoise(o, hit, (int)(Rate * 0.05f), 28f, 1.2f, rng, true);

        float[] ratios = { 1f, 2.37f, 4.1f, 6.9f, 11.4f };
        float[] decays = { 3.2f, 4.4f, 6.2f, 8.5f, 12f };
        float[] amps = { 1f, 0.7f, 0.45f, 0.28f, 0.14f };
        AddPartial(o, hit, 96f, ratios, decays, amps, 0.8f);
        AddPartial(o, hit + (int)(Rate * 0.07f), 140f, ratios, decays, amps, 0.28f);

        for (int i = hit; i < o.Length; i++)
        {
            float t = (i - hit) / (float)Rate;
            float f = 46f * (1f + 0.8f * Mathf.Exp(-t * 18f));
            float boom = Mathf.Sin(2f * Mathf.PI * f * t);
            boom += Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.65f;
            o[i] += boom * Mathf.Exp(-t * 3.4f) * 1.15f;
        }

        // grit as the edge bites
        AddNoise(o, hit + (int)(Rate * 0.02f), (int)(Rate * 0.22f), 9f, 0.28f, rng, false);

        Finish(o, 0.96f);
        return o;
    }

    private static void AddPartial(float[] o, int start, float f0, float[] ratios, float[] decays, float[] amps, float gain)
    {
        if (start < 0) start = 0;
        if (start >= o.Length) return;
        for (int i = start; i < o.Length; i++)
        {
            float t = (i - start) / (float)Rate;
            float v = 0f;
            for (int p = 0; p < ratios.Length; p++)
                v += amps[p] * Mathf.Sin(2f * Mathf.PI * f0 * ratios[p] * t) * Mathf.Exp(-t * decays[p]);
            o[i] += v * Mathf.Clamp01(t / 0.0012f) * gain;
        }
    }

    private static void AddNoise(float[] o, int start, int len, float decay, float gain, System.Random rng, bool bright)
    {
        if (start < 0) start = 0;
        float low = 0f;
        int end = Mathf.Min(o.Length, start + len);
        for (int i = start; i < end; i++)
        {
            float t = (i - start) / (float)Rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            low += (bright ? 0.22f : 0.08f) * (white - low);
            float n = bright ? white - low : low;
            o[i] += n * Mathf.Exp(-t * decay) * gain;
        }
    }

    private static void Finish(float[] o, float peak)
    {
        for (int i = 0; i < o.Length; i++)
            o[i] = (float)System.Math.Tanh(o[i]);
        float max = 0.0001f;
        for (int i = 0; i < o.Length; i++)
        {
            float a = Mathf.Abs(o[i]);
            if (a > max) max = a;
        }
        float g = peak / max;
        for (int i = 0; i < o.Length; i++) o[i] *= g;
    }
}
