using System;
using UnityEngine;

/// <summary>
/// Smoke plumes: a few thin columns of dark smoke rising from points on the surface (old factories, craters).
/// Plain ParticleSystems that simulate in LOCAL space, so they ride along with the planet's spin and orbit
/// instead of smearing behind it.
/// </summary>
public class PlanetModSmoke : PlanetModEffect
{
    private readonly PlanetModSmokeSettings s;
    private PlanetModContext c;

    public PlanetModSmoke(PlanetModSmokeSettings settings) { s = settings; }

    public override string Label { get { return "Smoke plumes"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        int n = Mathf.Clamp(s.plumeCount, 0, 16);
        if (n == 0) { failed = true; return; }
        float R = c.radius;

        Texture2D puff = c.Own(PlanetModKit.MakeSoftDot(64, 1.4f));
        Material mat = c.FxMaterial(false, Color.white, puff, true, 3005);
        if (mat == null) { failed = true; return; }
        GameObject root = c.NewChild(c.surfaceRoot, "SmokePlumes");

        for (int i = 0; i < n; i++)
        {
            Vector3 dir = c.RandomDirectionLatitude(70f);
            Vector3 basePoint = c.SurfacePoint(dir, -R * 0.002f);
            MakePlume(root.transform, mat, "Plume" + i, basePoint, dir, R);
        }
    }

    private void MakePlume(Transform parent, Material mat, string name, Vector3 pos, Vector3 up, float R)
    {
        GameObject go = new GameObject(name);
        go.SetActive(false); // configure first, then start (no duration-while-playing errors)
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        Vector3 t1, t2;
        PlanetModContext.Tangents(up, out t1, out t2);
        go.transform.localRotation = Quaternion.LookRotation(up, t1);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();

        float life = Mathf.Max(2f, s.lifetime) * c.Rand(0.9f, 1.1f);
        float height = R * Mathf.Max(0.01f, s.height);
        float thick = R * Mathf.Max(0.001f, s.thickness);

        var main = ps.main;
        main.duration = 10f;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = life;
        main.startSpeed = height / life;
        main.startSize = new ParticleSystem.MinMaxCurve(thick * 0.35f, thick * 0.55f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0f;
        main.maxParticles = Mathf.Max(20, Mathf.CeilToInt(s.rate * life * 1.3f));

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = Mathf.Max(0.5f, s.rate);

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 2.5f;
        shape.radius = thick * 0.15f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        float wind = R * s.wind;
        float ang = c.Rand(0f, 6.28f);
        vel.x = new ParticleSystem.MinMaxCurve(Mathf.Cos(ang) * wind);
        vel.y = new ParticleSystem.MinMaxCurve(Mathf.Sin(ang) * wind);
        vel.z = new ParticleSystem.MinMaxCurve(0f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = thick * 0.25f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.2f;
        noise.quality = ParticleSystemNoiseQuality.Low;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.6f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] { new GradientColorKey(s.baseColor, 0f), new GradientColorKey(s.topColor, 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(Mathf.Clamp01(s.opacity), 0.12f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;

        go.SetActive(true);
    }

    public override void Tick(float dt, float time) { }
}
