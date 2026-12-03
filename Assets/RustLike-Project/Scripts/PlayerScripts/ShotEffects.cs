// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Small shared visual effects for shooting, built in code (no extra assets):
///   BeamMaterial - additive, fog-ignoring glow for line renderers (tracers, the mega laser).
///   Sparks       - a quick burst of tiny glowing streaks (bullet impacts).
///   Flash        - a single soft glow that pops and fades (muzzle flash, impact flash).
///   LightPop     - a brief point light (used sparingly: the mega laser).
/// All use Resources/StarGlow.mat (shader "RustLike/Additive Glow No Fog") with generated textures.
/// </summary>
public static class ShotEffects
{
    private static Material beamMaterial, glowMaterial;
    private static Texture2D beamTexture, dotTexture;

    /// <summary>Line renderer material: soft across the width, tinted by the line's colors.</summary>
    public static Material BeamMaterial
    {
        get
        {
            if (beamMaterial != null) return beamMaterial;
            beamMaterial = NewGlowMaterial(BeamTexture());
            return beamMaterial;
        }
    }

    private static Material GlowMaterial
    {
        get
        {
            if (glowMaterial != null) return glowMaterial;
            glowMaterial = NewGlowMaterial(DotTexture());
            return glowMaterial;
        }
    }

    private static Material NewGlowMaterial(Texture2D tex)
    {
        Material source = Resources.Load<Material>("StarGlow");
        if (source == null) return null;
        Material m = new Material(source) { name = "ShotEffectGlow" };
        m.SetTexture("_MainTex", tex);
        m.SetColor("_Color", Color.white); // the real color comes from the particle / line colors
        return m;
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Burst of small glowing streaks flying off a surface.</summary>
    public static ParticleSystem Sparks(Vector3 position, Vector3 normal, Color color, int count = 8, float speed = 6f, float size = 0.05f, float lifetime = 0.25f)
    {
        if (GlowMaterial == null) return null;
        ParticleSystem ps = NewSystem("Sparks", position, Quaternion.LookRotation(normal.sqrMagnitude > 0.0001f ? normal : Vector3.up));

        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startColor = color;
        main.gravityModifier = 0.6f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = 0.02f;

        var emission = ps.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        FadeOut(ps);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; // streaks instead of dots
        r.velocityScale = 0.04f;
        r.lengthScale = 2f;

        ps.Play();
        return ps;
    }

    /// <summary>One soft glow that pops at full size and fades (muzzle / impact flash).</summary>
    public static ParticleSystem Flash(Vector3 position, Color color, float size, float lifetime = 0.06f)
    {
        if (GlowMaterial == null) return null;
        ParticleSystem ps = NewSystem("Flash", position, Quaternion.identity);

        var main = ps.main;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = size;
        main.startColor = color;

        var emission = ps.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.4f));

        FadeOut(ps);
        ps.Play();
        return ps;
    }

    /// <summary>Brief point light that fades out (keep for big moments; lights are costly).</summary>
    public static void LightPop(Vector3 position, Color color, float intensity, float range, float duration)
    {
        GameObject go = new GameObject("LightPop");
        go.transform.position = position;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        go.AddComponent<FadeLight>().Begin(intensity, duration);
    }

    // ------------------------------------------------------------------ internals

    private static ParticleSystem NewSystem(string name, Vector3 position, Quaternion rotation)
    {
        GameObject go = new GameObject(name);
        go.transform.SetPositionAndRotation(position, rotation);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy; // cleans itself up
        main.maxParticles = 64;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.enabled = false;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = GlowMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    private static void FadeOut(ParticleSystem ps)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    // Soft across the width (v), solid along the length (u): for line renderers.
    private static Texture2D BeamTexture()
    {
        if (beamTexture != null) return beamTexture;
        beamTexture = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 32; y++)
        {
            float v = Mathf.Abs((y + 0.5f) / 32f * 2f - 1f); // 0 middle, 1 edge
            float a = Mathf.Pow(1f - v, 2f);
            for (int x = 0; x < 4; x++) beamTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        beamTexture.Apply();
        return beamTexture;
    }

    /// <summary>Round soft glow (bright center fading smoothly to nothing). Shared by particles, the star
    /// halo (DayNightCycle) and the powerup glow (PowerupAesthetic).</summary>
    public static Texture2D SoftGlowTexture() => DotTexture();

    private static Texture2D DotTexture()
    {
        if (dotTexture != null) return dotTexture;
        const int size = 128;
        dotTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float half = size / 2f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
            float a = Mathf.Clamp01(1f - d);
            dotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
        }
        dotTexture.Apply();
        return dotTexture;
    }

    private class FadeLight : MonoBehaviour
    {
        private Light lightRef;
        private float start, duration, age;

        public void Begin(float intensity, float seconds)
        {
            lightRef = GetComponent<Light>();
            start = intensity;
            duration = Mathf.Max(0.01f, seconds);
        }

        private void Update()
        {
            age += Time.deltaTime;
            lightRef.intensity = start * (1f - age / duration);
            if (age >= duration) Destroy(gameObject);
        }
    }
}
