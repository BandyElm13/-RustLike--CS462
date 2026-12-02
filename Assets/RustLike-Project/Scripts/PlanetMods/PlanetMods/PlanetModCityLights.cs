using System;
using UnityEngine;

/// <summary>
/// City lights: hundreds of small emissive dots in clusters (cities) drawn as ONE mesh. A broken power grid:
/// some dots glitch and die, and every so often a whole city blacks out in a cascade and slowly comes back.
/// The dots are brighter on the night side. The mesh colours are refreshed ~15 times a second.
/// </summary>
public class PlanetModCityLights : PlanetModEffect
{
    private struct Dot
    {
        public Vector3 dir;
        public float baseIntensity;
        public float twinkleSpeed;
        public float twinklePhase;
        public float blackoutThreshold; // random 0..1: when this dot drops/returns during a blackout
        public int city;                // -1 = lone outpost
        public bool glitchy;
        public int state;               // 0 normal, 1 glitching, 2 dead
        public bool dying;              // a glitch ends in death
        public float until;
        public float next;
        public float flipTime;
        public bool flipOn;
        public Color baseColor;
    }

    private struct City
    {
        public Vector3 center;
        public int state;               // 0 on, 1 going dark (cascade), 2 dark, 3 coming back
        public float start, darkAt, backAt, doneAt;
    }

    private readonly PlanetModCitySettings s;
    private PlanetModContext c;
    private Dot[] dots;
    private City[] cities;
    private Mesh mesh;
    private Color32[] colors;
    private float nextBlackout;
    private float nextUpdate;
    private const float Cascade = 1.6f;

    public PlanetModCityLights(PlanetModCitySettings settings) { s = settings; }

    public override string Label { get { return "City lights"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        int count = Mathf.Clamp(s.lightCount, 0, 1500);
        if (count == 0) { failed = true; return; }
        int cityCount = Mathf.Clamp(s.cityCount, 1, 24);

        cities = new City[cityCount];
        for (int i = 0; i < cityCount; i++)
            cities[i].center = c.RandomDirectionLatitude(s.maxLatitude);

        float R = c.radius;
        float cityAngle = Mathf.Max(0.005f, s.cityRadius);
        PlanetModMesh mb = new PlanetModMesh();
        dots = new Dot[count];
        float lift = R * 0.0025f;
        for (int i = 0; i < count; i++)
        {
            Dot d = new Dot();
            bool outpost = c.Rand() < s.outpostFraction;
            d.city = outpost ? -1 : Mathf.Min(cityCount - 1, (int)(Mathf.Pow(c.Rand(), 1.3f) * cityCount));
            d.dir = outpost ? c.RandomDirectionLatitude(s.maxLatitude + 10f) : c.DirectionNear(cities[d.city].center, cityAngle, 0.7f);
            d.baseIntensity = c.Rand(0.45f, 1f);
            d.twinkleSpeed = c.Rand(0.4f, 1.6f);
            d.twinklePhase = c.Rand(0f, 6.28f);
            d.blackoutThreshold = c.Rand();
            d.glitchy = c.Rand() < s.flickerAmount;
            d.next = c.Rand(0f, 1f) * Mathf.Max(0.1f, s.failureInterval.y) + Time.time;
            d.baseColor = c.Rand() < s.coolFraction ? s.coolColor : s.warmColor;
            dots[i] = d;

            Vector3 p = c.SurfacePoint(d.dir, lift);
            Vector3 t1, t2;
            PlanetModContext.Tangents(d.dir, out t1, out t2);
            float size = R * s.lightSize * c.Rand(0.6f, 1.5f);
            mb.Quad(p, t1 * size, t2 * size, new Color32(0, 0, 0, 0));
        }

        mesh = c.Own(mb.ToMesh("PlanetModCityLights"));
        mesh.MarkDynamic();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * R * 2.6f);
        colors = new Color32[count * 4];

        GameObject go = c.NewChild(c.surfaceRoot, "CityLights");
        MeshFilter mf = go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = mesh;
        Material mat = c.FxMaterial(true, Color.white, c.SoftDot, true, 3010);
        if (mat == null) { failed = true; return; }
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        nextBlackout = Time.time + c.Rand(s.blackoutInterval.x * 0.4f, s.blackoutInterval.y * 0.7f);
        Refresh(Time.time);
    }

    public override void Tick(float dt, float time)
    {
        if (time < nextUpdate) return;
        nextUpdate = time + 1f / Mathf.Max(4f, s.updatesPerSecond);
        UpdateCities(time);
        Refresh(time);
    }

    private void UpdateCities(float t)
    {
        for (int i = 0; i < cities.Length; i++)
        {
            City ct = cities[i];
            if (ct.state == 1 && t >= ct.darkAt) { ct.state = 2; }
            else if (ct.state == 2 && t >= ct.backAt) { ct.state = 3; }
            else if (ct.state == 3 && t >= ct.doneAt) { ct.state = 0; }
            cities[i] = ct;
        }

        if (t >= nextBlackout)
        {
            nextBlackout = t + c.Rand(s.blackoutInterval);
            int tries = 0;
            while (tries++ < 8)
            {
                int k = c.RandInt(0, cities.Length);
                if (cities[k].state != 0) continue;
                City ct = cities[k];
                ct.state = 1;
                ct.start = t;
                ct.darkAt = t + Cascade;
                ct.backAt = ct.darkAt + c.Rand(s.blackoutDuration);
                ct.doneAt = ct.backAt + Mathf.Max(0.5f, s.blackoutRecoverSeconds) + 0.3f;
                cities[k] = ct;
                break;
            }
        }
    }

    private float RegionFactor(int cityIndex, float thr, float t)
    {
        if (cityIndex < 0) return 1f;
        City ct = cities[cityIndex];
        switch (ct.state)
        {
            case 0: return 1f;
            case 1: return ((t - ct.start) / Cascade) < thr ? 1f : 0f;
            case 2: return 0f;
            default:
                {
                    float recover = Mathf.Max(0.5f, s.blackoutRecoverSeconds);
                    float r = (t - ct.backAt) / recover;
                    return Mathf.Clamp01((r - thr * 0.88f) / 0.12f);
                }
        }
    }

    private void Refresh(float t)
    {
        float day = Mathf.Clamp01(s.daySideVisibility);
        for (int i = 0; i < dots.Length; i++)
        {
            Dot d = dots[i];
            float I = 1f;

            if (d.glitchy)
            {
                if (d.state == 0)
                {
                    if (t >= d.next)
                    {
                        d.state = 1;
                        d.dying = c.Rand() < 0.5f;
                        d.until = t + c.Rand(0.3f, 1.1f);
                        d.flipTime = t;
                        d.flipOn = false;
                    }
                }
                if (d.state == 1)
                {
                    if (t >= d.flipTime) { d.flipOn = !d.flipOn; d.flipTime = t + c.Rand(0.04f, 0.16f); }
                    I = d.flipOn ? 1f : 0.08f;
                    if (t >= d.until)
                    {
                        if (d.dying) { d.state = 2; d.until = t + c.Rand(s.deadTime); }
                        else { d.state = 0; d.next = t + c.Rand(s.failureInterval); }
                    }
                }
                else if (d.state == 2)
                {
                    I = 0f;
                    if (t >= d.until)
                    {
                        // power returns with a stutter
                        d.state = 1;
                        d.dying = false;
                        d.until = t + c.Rand(0.3f, 0.8f);
                        d.flipTime = t;
                        d.flipOn = true;
                    }
                }
            }

            float twinkle = 0.88f + 0.12f * Mathf.Sin(t * d.twinkleSpeed + d.twinklePhase);
            float region = RegionFactor(d.city, d.blackoutThreshold, t);
            float night = c.NightFactor(d.dir);
            float vis = day + (1f - day) * night;
            float a = I * twinkle * region * vis * d.baseIntensity * s.brightness;

            Color32 col = PlanetModKit.Glow32(d.baseColor, a);
            int v = i * 4;
            colors[v] = col; colors[v + 1] = col; colors[v + 2] = col; colors[v + 3] = col;
            dots[i] = d;
        }
        mesh.colors32 = colors;
    }
}
