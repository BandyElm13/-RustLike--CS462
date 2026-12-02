using System;
using UnityEngine;

/// <summary>
/// Warning beacons (slow red blinks on old towers) and one rotating searchlight tower whose beam
/// sweeps across the surface, with a light pool where it lands and an optional real spot light.
/// </summary>
public class PlanetModBeacons : PlanetModEffect
{
    private struct Beacon
    {
        public Vector3 pos;
        public float period;
        public float phase;
        public PlanetModGlow core;
        public PlanetModGlow halo;
    }

    private readonly PlanetModBeaconSettings s;
    private PlanetModContext c;
    private Beacon[] beacons = new Beacon[0];

    // searchlight
    private bool hasSearchlight;
    private Vector3 towerTop;
    private Vector3 towerUp;
    private Vector3 tangent0;
    private float yaw;
    private Transform pivot;
    private PlanetModGlow pool;
    private PlanetModGlow towerGlow;
    private Light spot;

    public PlanetModBeacons(PlanetModBeaconSettings settings) { s = settings; }

    public override string Label { get { return "Beacons + searchlight"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        float R = c.radius;

        int n = Mathf.Clamp(s.beaconCount, 0, 16);
        beacons = new Beacon[n];
        GameObject root = c.NewChild(c.surfaceRoot, "Beacons");
        for (int i = 0; i < n; i++)
        {
            Beacon b = new Beacon();
            Vector3 dir = c.RandomDirectionLatitude(72f);
            b.pos = c.SurfacePoint(dir, R * 0.012f);
            b.period = c.Rand(s.blinkPeriod);
            b.phase = c.Rand(0f, 1f);
            b.core = new PlanetModGlow(c, root.transform, "BeaconCore" + i, s.beaconColor, true, 3030);
            b.halo = new PlanetModGlow(c, root.transform, "BeaconHalo" + i, s.beaconColor, true, 3029);
            beacons[i] = b;
        }

        if (s.searchlight) BuildSearchlight(root.transform);
        failed = n == 0 && !hasSearchlight;
    }

    private void BuildSearchlight(Transform parent)
    {
        float R = c.radius;
        Vector3 dir = c.RandomDirectionLatitude(50f);
        towerUp = dir;
        towerTop = c.SurfacePoint(dir, R * Mathf.Max(0.005f, s.towerHeight));
        Vector3 t1, t2;
        PlanetModContext.Tangents(dir, out t1, out t2);
        tangent0 = t1;
        yaw = c.Rand(0f, 360f);

        GameObject pv = c.NewChild(parent, "SearchlightPivot");
        pivot = pv.transform;
        pivot.localPosition = towerTop;

        // beam: an open cone along the pivot's +Z, scaled to the beam length
        PlanetModMesh mb = new PlanetModMesh();
        Color32 near = PlanetModKit.ToColor32(Color.white, 1f);
        Color32 far = PlanetModKit.ToColor32(Color.white, 0f);
        mb.Cone(0.01f, Mathf.Max(0.01f, s.beamSpread), 10, near, far);
        Mesh beamMesh = c.Own(mb.ToMesh("PlanetModBeam"));
        GameObject beam = c.NewChild(pivot, "Beam");
        MeshFilter mf = beam.AddComponent<MeshFilter>();
        MeshRenderer mr = beam.AddComponent<MeshRenderer>();
        mf.sharedMesh = beamMesh;
        Color bc = s.beamColor;
        bc.a = Mathf.Clamp01(s.beamOpacity);
        mr.sharedMaterial = c.FxMaterial(true, bc, null, true, 3020);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        beamTf = beam.transform;

        pool = new PlanetModGlow(c, parent, "SearchlightPool", s.beamColor, true, 3021);
        towerGlow = new PlanetModGlow(c, parent, "SearchlightLamp", s.beamColor, true, 3031);

        if (s.realLight)
        {
            spot = c.MakeLight(pivot, "SearchlightSpot", LightType.Spot, s.beamColor, R * 0.6f);
            spot.spotAngle = 24f;
            spot.intensity = c.LightIntensity(s.lightStrength);
            spot.enabled = true;
        }
        hasSearchlight = true;
    }

    private Transform beamTf;

    public override void Tick(float dt, float time)
    {
        float R = c.radius;
        for (int i = 0; i < beacons.Length; i++)
        {
            Beacon b = beacons[i];
            float p = Mathf.Repeat(time / Mathf.Max(0.3f, b.period) + b.phase, 1f);
            // a quick swell then a slow fade, like an old strobe
            float pulse = p < 0.18f ? Mathf.Sin(p / 0.18f * Mathf.PI * 0.5f) : Mathf.Exp(-(p - 0.18f) * 5f);
            float a = Mathf.Clamp01(s.idleGlow + pulse);
            float size = R * s.beaconSize;
            b.core.PlaceBillboard(b.pos, size * 0.45f * (0.6f + 0.4f * a), a);
            b.halo.PlaceBillboard(b.pos, size * (0.6f + 1.2f * a), a * 0.45f);
        }

        if (!hasSearchlight) return;
        yaw = Mathf.Repeat(yaw + s.sweepDegreesPerSecond * dt, 360f);
        Vector3 fwd = Quaternion.AngleAxis(yaw, towerUp) * tangent0;
        float el = s.beamElevation * Mathf.Deg2Rad;
        Vector3 beamDir = (fwd * Mathf.Cos(el) + towerUp * Mathf.Sin(el)).normalized;
        pivot.localRotation = Quaternion.LookRotation(beamDir, towerUp);

        float maxLen = Mathf.Max(0.01f, s.beamMaxLength) * R;
        float len = maxLen;
        bool hit = false;
        Vector3 hitPoint = Vector3.zero;
        // ray vs the average-radius sphere
        float b2 = Vector3.Dot(towerTop, beamDir);
        float cc = Vector3.Dot(towerTop, towerTop) - R * R;
        float disc = b2 * b2 - cc;
        if (disc >= 0f)
        {
            float t = -b2 - Mathf.Sqrt(disc);
            if (t > 0f && t < maxLen) { len = t; hit = true; hitPoint = towerTop + beamDir * t; }
        }
        beamTf.localScale = new Vector3(len, len, len);

        towerGlow.PlaceBillboard(towerTop, R * 0.012f, 0.9f);
        if (hit)
        {
            Vector3 n = hitPoint.normalized;
            pool.PlaceFlat(hitPoint + n * (R * 0.002f), n, R * Mathf.Max(0.005f, s.poolSize), Mathf.Clamp01(s.beamOpacity * 3f));
        }
        else pool.Hide();
    }
}
