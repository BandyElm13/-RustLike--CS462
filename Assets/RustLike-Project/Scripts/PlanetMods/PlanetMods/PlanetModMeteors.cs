using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Meteor strikes: a glowing streak falls in from space, hits the surface, and leaves a brief impact flash
/// (sprite + one real light), a spray of sparks, and a glowing crater that slowly fades. Everything is built in
/// the planet's surface frame (the streak is a stretched quad, not a world-space trail), so it stays on target
/// while the planet spins and orbits.
/// </summary>
public class PlanetModMeteors : PlanetModEffect
{
    private class Meteor
    {
        public Transform tf;
        public MeshRenderer mr;
        public PlanetModGlow head;
        public bool active;
        public Vector3 from, to, normal;
        public float start, duration;
    }

    private class Impact
    {
        public PlanetModGlow flash;
        public Vector3 pos, normal;
        public float start;
        public bool active;
    }

    private class Crater
    {
        public PlanetModGlow glow;
        public Vector3 pos, normal;
        public float start, size, seed;
        public bool active;
    }

    private readonly PlanetModMeteorSettings s;
    private PlanetModContext c;
    private Meteor[] meteors;
    private Impact[] impacts;
    private Crater[] craters;
    private ParticleSystem sparks;
    private Light impactLight;
    private float nextMeteor;
    private float lightStart = -10f;

    public PlanetModMeteors(PlanetModMeteorSettings settings) { s = settings; }

    public override string Label { get { return "Meteor strikes"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        GameObject root = c.NewChild(c.surfaceRoot, "Meteors");

        // streak mesh: unit quad in the XZ plane, tail at z = -1, head at z = 0, alpha fades toward the tail
        PlanetModMesh mb = new PlanetModMesh();
        Color32 head = new Color32(255, 255, 255, 255);
        Color32 tail = new Color32(255, 255, 255, 0);
        int a = mb.VertexCount;
        mb.verts.Add(new Vector3(-0.5f, 0f, -1f)); mb.normals.Add(Vector3.up); mb.uvs.Add(new Vector2(0f, 0f)); mb.colors.Add(tail);
        mb.verts.Add(new Vector3(-0.5f, 0f, 0f)); mb.normals.Add(Vector3.up); mb.uvs.Add(new Vector2(0f, 1f)); mb.colors.Add(head);
        mb.verts.Add(new Vector3(0.5f, 0f, 0f)); mb.normals.Add(Vector3.up); mb.uvs.Add(new Vector2(1f, 1f)); mb.colors.Add(head);
        mb.verts.Add(new Vector3(0.5f, 0f, -1f)); mb.normals.Add(Vector3.up); mb.uvs.Add(new Vector2(1f, 0f)); mb.colors.Add(tail);
        mb.tris.AddRange(new int[] { a, a + 2, a + 1, a, a + 3, a + 2 });
        Mesh streak = c.Own(mb.ToMesh("PlanetModStreak"));
        Texture2D streakTex = c.Own(PlanetModKit.MakeSoftDot(64, 1f));
        Material streakMat = c.FxMaterial(true, s.streakColor, streakTex, true, 3045);
        if (streakMat == null) { failed = true; return; }

        meteors = new Meteor[3];
        for (int i = 0; i < meteors.Length; i++)
        {
            Meteor m = new Meteor();
            GameObject go = c.NewChild(root.transform, "Meteor" + i);
            m.tf = go.transform;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            m.mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = streak;
            m.mr.sharedMaterial = streakMat;
            m.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m.mr.receiveShadows = false;
            m.mr.enabled = false;
            m.head = new PlanetModGlow(c, root.transform, "MeteorHead" + i, Color.Lerp(s.streakColor, Color.white, 0.5f), true, 3046);
            meteors[i] = m;
        }

        impacts = new Impact[2];
        for (int i = 0; i < impacts.Length; i++)
        {
            Impact im = new Impact();
            im.flash = new PlanetModGlow(c, root.transform, "ImpactFlash" + i, new Color(1f, 0.85f, 0.6f, 1f), true, 3047);
            impacts[i] = im;
        }

        int craterCount = Mathf.Clamp(s.maxCraters, 1, 16);
        craters = new Crater[craterCount];
        for (int i = 0; i < craterCount; i++)
        {
            Crater cr = new Crater();
            cr.glow = new PlanetModGlow(c, root.transform, "Crater" + i, s.craterColor, true, 3012);
            craters[i] = cr;
        }

        if (s.sparks > 0) BuildSparks(root.transform);
        if (s.realLight) impactLight = c.MakeLight(root.transform, "ImpactLight", LightType.Point, new Color(1f, 0.6f, 0.3f, 1f), c.radius * 0.5f);

        nextMeteor = Time.time + c.Rand(s.interval) * 0.5f;
    }

    private void BuildSparks(Transform parent)
    {
        float R = c.radius;
        Texture2D dot = c.Own(PlanetModKit.MakeSoftDot(32, 1.5f));
        Material mat = c.FxMaterial(true, Color.white, dot, true, 3048);
        if (mat == null) return;

        GameObject go = new GameObject("ImpactSparks");
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        sparks = go.AddComponent<ParticleSystem>();
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();

        var main = sparks.main;
        main.duration = 5f;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(R * 0.003f, R * 0.006f);
        main.maxParticles = 400;
        main.gravityModifier = 0f;

        var em = sparks.emission;
        em.enabled = false;
        var shape = sparks.shape;
        shape.enabled = false;

        var col = sparks.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var sol = sparks.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));

        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.SetActive(true);
    }

    public override void Tick(float dt, float time)
    {
        if (time >= nextMeteor) SpawnMeteor(time);

        for (int i = 0; i < meteors.Length; i++)
            if (meteors[i].active) UpdateMeteor(meteors[i], time);
        for (int i = 0; i < impacts.Length; i++)
            if (impacts[i].active) UpdateImpact(impacts[i], time);
        for (int i = 0; i < craters.Length; i++)
            if (craters[i].active) UpdateCrater(craters[i], time);
        UpdateLight(time);
    }

    private void SpawnMeteor(float time)
    {
        nextMeteor = time + c.Rand(s.interval);
        Meteor m = null;
        for (int i = 0; i < meteors.Length; i++) if (!meteors[i].active) { m = meteors[i]; break; }
        if (m == null) return;

        float R = c.radius;
        Vector3 dir = c.VisibleDirection(s.visibleSideBias);
        Vector3 hit = c.SurfacePoint(dir, 0f);
        Vector3 t1, t2;
        PlanetModContext.Tangents(dir, out t1, out t2);
        float a = c.Rand(0f, 6.28f);
        Vector3 side = t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a);
        Vector3 incoming = (dir * c.Rand(0.45f, 0.75f) + side * c.Rand(0.7f, 1f)).normalized;

        m.from = hit + incoming * (R * c.Rand(0.55f, 0.8f));
        m.to = hit;
        m.normal = dir;
        m.start = time;
        m.duration = Mathf.Max(0.3f, c.Rand(s.fallTime));
        m.active = true;
        m.mr.enabled = true;
    }

    private void UpdateMeteor(Meteor m, float time)
    {
        float k = (time - m.start) / m.duration;
        if (k >= 1f)
        {
            m.active = false;
            m.mr.enabled = false;
            m.head.Hide();
            Strike(m.to, m.normal, time);
            return;
        }
        float e = k * k * 0.6f + k * 0.4f; // speeds up as it falls
        Vector3 pos = Vector3.Lerp(m.from, m.to, e);
        Vector3 vel = (m.to - m.from).normalized;
        float R = c.radius;

        // streak: quad lies in the plane that faces the camera
        Vector3 toCam = Vector3.up;
        if (c.cam != null) toCam = c.surfaceRoot.InverseTransformPoint(c.cam.transform.position) - pos;
        if (toCam.sqrMagnitude < 0.0001f) toCam = Vector3.up;
        m.tf.localPosition = pos;
        m.tf.localRotation = Quaternion.LookRotation(vel, toCam);
        float fade = Mathf.Clamp01(k * 6f);
        m.tf.localScale = new Vector3(R * s.streakWidth * 2f, 1f, R * s.streakLength * fade);
        m.head.PlaceBillboard(pos, R * s.streakWidth * 3.5f, fade);
    }

    private void Strike(Vector3 pos, Vector3 normal, float time)
    {
        // flash
        Impact im = impacts[0];
        for (int i = 0; i < impacts.Length; i++) if (!impacts[i].active) { im = impacts[i]; break; }
        im.active = true;
        im.start = time;
        im.pos = pos + normal * (c.radius * 0.004f);
        im.normal = normal;

        // crater (reuse the oldest if all are busy)
        Crater cr = null;
        float oldest = float.MaxValue;
        for (int i = 0; i < craters.Length; i++)
        {
            if (!craters[i].active) { cr = craters[i]; break; }
            if (craters[i].start < oldest) { oldest = craters[i].start; cr = craters[i]; }
        }
        cr.active = true;
        cr.start = time;
        cr.pos = pos + normal * (c.radius * 0.0015f);
        cr.normal = normal;
        cr.size = c.radius * c.Rand(s.craterSize);
        cr.seed = c.Rand(0f, 100f);

        if (sparks != null)
        {
            Vector3 t1, t2;
            PlanetModContext.Tangents(normal, out t1, out t2);
            ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < s.sparks; i++)
            {
                float a = c.Rand(0f, 6.28f);
                Vector3 side = t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a);
                Vector3 v = (normal * c.Rand(0.4f, 1.2f) + side * c.Rand(0.2f, 0.9f)) * (c.radius * c.Rand(0.05f, 0.14f));
                ep.position = pos + normal * (c.radius * 0.003f);
                ep.velocity = v;
                sparks.Emit(ep, 1);
            }
        }

        if (impactLight != null) { lightStart = time; impactLight.transform.localPosition = pos + normal * (c.radius * 0.05f); }
    }

    private void UpdateImpact(Impact im, float time)
    {
        float t = (time - im.start) / Mathf.Max(0.05f, s.flashSeconds);
        if (t >= 1f) { im.active = false; im.flash.Hide(); return; }
        float a = (1f - t) * (1f - t);
        im.flash.PlaceBillboard(im.pos, c.radius * s.flashSize * (0.5f + t * 1.4f), a);
    }

    private void UpdateCrater(Crater cr, float time)
    {
        float t = (time - cr.start) / Mathf.Max(1f, s.craterFadeSeconds);
        if (t >= 1f) { cr.active = false; cr.glow.Hide(); return; }
        float fade = 1f - t;
        fade *= fade;
        float flicker = 0.85f + 0.15f * Mathf.Sin(time * 3.1f + cr.seed) * Mathf.Sin(time * 7.3f + cr.seed * 2f);
        cr.glow.PlaceFlat(cr.pos, cr.normal, cr.size * (1f + 0.25f * (1f - fade)), fade * flicker);
    }

    private void UpdateLight(float time)
    {
        if (impactLight == null) return;
        float t = time - lightStart;
        if (t > 0.6f) { impactLight.enabled = false; return; }
        impactLight.enabled = true;
        impactLight.intensity = c.LightIntensity(s.lightStrength) * Mathf.Exp(-t * 6f);
    }
}
