using System;
using UnityEngine;

/// <summary>
/// Electrical storms: random lightning in a few drifting storm cells. Each strike is a multi-pulse flash
/// of one real light, a jagged bolt (LineRenderer, local space so it follows the planet), a big soft flash in
/// the clouds, and a short procedural thunder crackle a moment later (2D, scaled by GameAudioSettings.Sfx and by
/// how close the camera / ship is to this planet).
/// </summary>
public class PlanetModStorms : PlanetModEffect
{
    private struct Cell
    {
        public Vector3 dir;
        public Vector3 driftAxis;
        public float driftSpeed; // radians per second
    }

    private readonly PlanetModStormSettings s;
    private PlanetModContext c;
    private Cell[] cells;
    private LineRenderer bolt;
    private LineRenderer branch;
    private PlanetModGlow cloudGlow;
    private Light flashLight;
    private AudioSource[] sources;
    private AudioClip[] thunderClips;
    private int nextSource;

    private float nextFlash;
    private bool flashing;
    private float flashStart;
    private float flashLength;
    private Vector3 strikeDir;
    private float p1, p2, a1, a2;
    private float nextJitter;
    private float strikeGround;
    private float thunderAt = -1f;
    private float thunderVol;
    private const int BoltPoints = 14;

    public PlanetModStorms(PlanetModStormSettings settings) { s = settings; }

    public override string Label { get { return "Electrical storms"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        float R = c.radius;

        int n = Mathf.Clamp(s.stormCells, 1, 8);
        cells = new Cell[n];
        for (int i = 0; i < n; i++)
        {
            cells[i].dir = c.RandomDirectionLatitude(65f);
            cells[i].driftAxis = c.RandomDirection();
            cells[i].driftSpeed = c.Rand(0.002f, 0.008f);
        }

        GameObject root = c.NewChild(c.surfaceRoot, "Storms");

        if (s.bolts)
        {
            Color bc = s.flashColor;
            Material bm = c.FxMaterial(true, bc, null, true, 3040);
            bolt = MakeLine(root.transform, "Bolt", bm, R * Mathf.Max(0.0005f, s.boltWidth), BoltPoints);
            branch = MakeLine(root.transform, "BoltBranch", bm, R * Mathf.Max(0.0005f, s.boltWidth) * 0.6f, 6);
        }
        if (s.cloudFlash)
            cloudGlow = new PlanetModGlow(c, root.transform, "CloudFlash", s.flashColor, true, 3035);

        if (s.realLight)
        {
            flashLight = c.MakeLight(root.transform, "LightningLight", LightType.Point, Color.Lerp(s.flashColor, Color.white, 0.4f), R * 0.9f);
        }

        if (s.thunder)
        {
            GameObject ag = c.NewChild(c.spaceRoot, "ThunderAudio");
            sources = new AudioSource[2];
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = ag.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f; // 2D: gated by distance in code instead
                src.dopplerLevel = 0f;
                sources[i] = src;
            }
            thunderClips = new AudioClip[3];
            for (int i = 0; i < thunderClips.Length; i++)
                thunderClips[i] = c.Own(PlanetModKit.MakeThunder(c.rng, 1.6f + i * 0.5f));
        }

        nextFlash = Time.time + c.Rand(s.flashInterval) * 0.5f;
        failed = bolt == null && cloudGlow == null && flashLight == null && sources == null;
    }

    private LineRenderer MakeLine(Transform parent, string name, Material mat, float width, int points)
    {
        GameObject go = c.NewChild(parent, name);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.positionCount = points;
        lr.widthMultiplier = width;
        lr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.45f));
        lr.numCapVertices = 2;
        lr.numCornerVertices = 2;
        lr.alignment = LineAlignment.View;
        lr.sharedMaterial = mat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.enabled = false;
        return lr;
    }

    public override void Tick(float dt, float time)
    {
        // storm cells drift slowly around the planet
        for (int i = 0; i < cells.Length; i++)
            cells[i].dir = (Quaternion.AngleAxis(cells[i].driftSpeed * Mathf.Rad2Deg * dt, cells[i].driftAxis) * cells[i].dir).normalized;

        if (!flashing && time >= nextFlash) StartFlash(time);
        if (flashing) UpdateFlash(time);
        UpdateThunder(time);
    }

    private void StartFlash(float time)
    {
        flashing = true;
        flashStart = time;
        Cell cell = cells[c.RandInt(0, cells.Length)];
        Vector3 d = cell.dir;
        // prefer strikes on the camera side
        for (int tries = 0; tries < 6; tries++)
        {
            d = c.DirectionNear(cell.dir, Mathf.Max(0.02f, s.cellRadius), 0.8f);
            if (c.Rand() > s.visibleSideBias) break;
            Vector3 cam = c.CameraDirLocal();
            if (cam == Vector3.zero || Vector3.Dot(d, cam) > 0.2f) break;
        }
        strikeDir = d;
        p1 = c.Rand(0.06f, 0.12f);
        p2 = p1 + c.Rand(0.05f, 0.11f);
        a1 = c.Rand(0.45f, 0.9f);
        a2 = c.Rand(0.25f, 0.65f);
        if (c.Rand() > 0.6f) { a2 = 0f; }
        flashLength = p2 + 0.35f;
        nextJitter = 0f;

        float R = c.radius;
        float top = R * (1f + Mathf.Max(0.02f, s.cloudHeight));
        strikeGround = c.SurfaceRadiusAt(strikeDir);
        if (bolt != null) BuildBolt(strikeDir, top, strikeGround);

        if (sources != null && s.thunder && c.audioGain > 0.02f)
        {
            thunderAt = time + c.Rand(s.thunderDelay);
            thunderVol = c.Rand(0.65f, 1f);
        }
        nextFlash = time + flashLength + c.Rand(s.flashInterval);
    }

    private static float Pulse(float t, float at, float amp)
    {
        if (t < at) return 0f;
        float k = t - at;
        return amp * Mathf.Clamp01(k / 0.012f) * Mathf.Exp(-k * 16f);
    }

    private void UpdateFlash(float time)
    {
        float t = time - flashStart;
        if (t > flashLength)
        {
            flashing = false;
            if (bolt != null) bolt.enabled = false;
            if (branch != null) branch.enabled = false;
            if (cloudGlow != null) cloudGlow.Hide();
            if (flashLight != null) flashLight.enabled = false;
            return;
        }

        float env = Mathf.Clamp01(Pulse(t, 0f, 1f) + Pulse(t, p1, a1) + Pulse(t, p2, a2));
        float R = c.radius;
        float top = R * (1f + Mathf.Max(0.02f, s.cloudHeight));

        if (bolt != null)
        {
            bool on = env > 0.2f;
            bolt.enabled = on;
            if (branch != null) branch.enabled = on;
            if (on)
            {
                Color col = s.flashColor;
                col.a = Mathf.Clamp01(env * 1.2f);
                bolt.startColor = col;
                bolt.endColor = col;
                if (branch != null) { branch.startColor = col; branch.endColor = col; }
                if (time >= nextJitter)
                {
                    nextJitter = time + 0.035f;
                    BuildBolt(strikeDir, top, strikeGround);
                }
            }
        }

        if (cloudGlow != null)
            cloudGlow.PlaceBillboard(strikeDir * (R * (1f + s.cloudHeight * 0.8f)), R * Mathf.Max(0.01f, s.cloudFlashSize) * (0.8f + 0.5f * env), env * 0.85f);

        if (flashLight != null)
        {
            flashLight.enabled = env > 0.02f;
            flashLight.transform.localPosition = strikeDir * (R * (1f + s.cloudHeight * 0.9f));
            flashLight.intensity = c.LightIntensity(s.lightStrength) * env;
        }
    }

    private void BuildBolt(Vector3 dir, float topRadius, float groundRadius)
    {
        float R = c.radius;
        Vector3 t1, t2;
        PlanetModContext.Tangents(dir, out t1, out t2);
        float jitter = R * 0.018f;
        int mid = Mathf.Clamp(Mathf.RoundToInt(BoltPoints * 0.55f), 2, BoltPoints - 2);
        Vector3 midPoint = Vector3.zero;
        for (int i = 0; i < BoltPoints; i++)
        {
            float k = i / (float)(BoltPoints - 1);
            float rad = Mathf.Lerp(topRadius, groundRadius, k);
            float amp = jitter * Mathf.Sin(k * Mathf.PI) * c.Rand(0.3f, 1f);
            float ang = c.Rand(0f, 6.28f);
            Vector3 off = (t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang)) * amp;
            Vector3 p = dir * rad + off;
            bolt.SetPosition(i, p);
            if (i == mid) midPoint = p;
        }
        if (branch != null)
        {
            Vector3 side = (t1 * c.Rand(-1f, 1f) + t2 * c.Rand(-1f, 1f)).normalized;
            float len = R * 0.09f;
            for (int i = 0; i < 6; i++)
            {
                float k = i / 5f;
                Vector3 p = midPoint + side * (len * k) - dir * (len * 0.55f * k) + (t1 * c.Rand(-1f, 1f) + t2 * c.Rand(-1f, 1f)) * (jitter * 0.3f * k);
                branch.SetPosition(i, p);
            }
        }
    }

    private void UpdateThunder(float time)
    {
        if (thunderAt < 0f || time < thunderAt) return;
        thunderAt = -1f;
        if (sources == null || thunderClips == null) return;
        float gain = c.audioGain;
        float vol = s.thunderVolume * thunderVol * gain * Mathf.Clamp01(GameAudioSettings.Sfx);
        if (vol <= 0.002f) return;
        AudioSource src = sources[nextSource];
        nextSource = (nextSource + 1) % sources.Length;
        src.pitch = c.Rand(0.82f, 1.15f);
        src.PlayOneShot(thunderClips[c.RandInt(0, thunderClips.Length)], Mathf.Clamp01(vol));
    }
}
