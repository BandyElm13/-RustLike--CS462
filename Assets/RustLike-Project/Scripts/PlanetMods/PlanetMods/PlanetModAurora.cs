using System;
using UnityEngine;

/// <summary>
/// Aurora shimmer: glowing curtains in a ring around each pole. Each curtain is a strip mesh whose vertices wave
/// in and out and whose brightness ripples around the ring in travelling bands, green at the bottom and
/// purple at the top. One mesh, refreshed ~20 times a second. Brighter on the night side.
/// </summary>
public class PlanetModAurora : PlanetModEffect
{
    private class Sheet
    {
        public float pole;        // +1 north, -1 south
        public float colatOffset; // degrees
        public float phase;
        public int k1, k2;
        public float speedMul;
        public int firstVertex;
    }

    private readonly PlanetModAuroraSettings s;
    private PlanetModContext c;
    private Mesh mesh;
    private Sheet[] sheets;
    private Vector3[] verts;
    private Color32[] colors;
    private float[] cosA, sinA;
    private const int Columns = 96;
    private const int Rows = 6;
    private float nextUpdate;

    public PlanetModAurora(PlanetModAuroraSettings settings) { s = settings; }

    public override string Label { get { return "Aurora shimmer"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        int count = (s.northPole ? 2 : 0) + (s.southPole ? 2 : 0);
        if (count == 0) { failed = true; return; }

        cosA = new float[Columns + 1];
        sinA = new float[Columns + 1];
        for (int i = 0; i <= Columns; i++)
        {
            float a = i / (float)Columns * Mathf.PI * 2f;
            cosA[i] = Mathf.Cos(a);
            sinA[i] = Mathf.Sin(a);
        }

        sheets = new Sheet[count];
        int idx = 0;
        for (int pole = 0; pole < 2; pole++)
        {
            if (pole == 0 && !s.northPole) continue;
            if (pole == 1 && !s.southPole) continue;
            for (int k = 0; k < 2; k++)
            {
                Sheet sh = new Sheet();
                sh.pole = pole == 0 ? 1f : -1f;
                sh.colatOffset = k == 0 ? -1.5f : 2.2f;
                sh.phase = c.Rand(0f, 6.28f);
                sh.k1 = c.RandInt(5, 9);
                sh.k2 = c.RandInt(2, 5);
                sh.speedMul = k == 0 ? 1f : -0.7f;
                sh.firstVertex = idx * Columns1Rows;
                sheets[idx++] = sh;
            }
        }

        int total = count * Columns1Rows;
        verts = new Vector3[total];
        colors = new Color32[total];
        PlanetModMesh mb = new PlanetModMesh();
        for (int v = 0; v < total; v++)
        {
            mb.verts.Add(Vector3.zero);
            mb.normals.Add(Vector3.up);
            mb.uvs.Add(Vector2.zero);
            mb.colors.Add(new Color32(0, 0, 0, 0));
        }
        for (int sI = 0; sI < count; sI++)
        {
            int baseV = sI * Columns1Rows;
            for (int col = 0; col < Columns; col++)
            {
                for (int row = 0; row < Rows - 1; row++)
                {
                    int a = baseV + col * Rows + row;
                    int b = a + 1;
                    int cc = a + Rows;
                    int d = cc + 1;
                    mb.tris.Add(a); mb.tris.Add(cc); mb.tris.Add(b);
                    mb.tris.Add(b); mb.tris.Add(cc); mb.tris.Add(d);
                }
            }
        }
        mesh = c.Own(mb.ToMesh("PlanetModAurora"));
        mesh.MarkDynamic();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * c.radius * 2.6f);

        GameObject go = c.NewChild(c.surfaceRoot, "Aurora");
        MeshFilter mf = go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = mesh;
        Material mat = c.FxMaterial(true, Color.white, null, true, 3015);
        if (mat == null) { failed = true; return; }
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Refresh(Time.time);
    }

    // vertices per sheet (the seam column is duplicated so waves never wrap oddly)
    private const int Columns1Rows = (Columns + 1) * Rows;

    public override void Tick(float dt, float time)
    {
        if (time < nextUpdate) return;
        nextUpdate = time + 1f / Mathf.Max(8f, s.updatesPerSecond);
        Refresh(time);
    }

    private void Refresh(float t)
    {
        float R = c.radius;
        float day = Mathf.Clamp01(s.daySideVisibility);
        float colat0 = (90f - s.latitude) * Mathf.Deg2Rad;
        float lean = 2.5f * Mathf.Deg2Rad;
        float wob = s.wobble * Mathf.Deg2Rad;
        float h0 = s.heights.x, h1 = Mathf.Max(s.heights.x + 0.005f, s.heights.y);

        for (int si = 0; si < sheets.Length; si++)
        {
            Sheet sh = sheets[si];
            float colatBase = colat0 + sh.colatOffset * Mathf.Deg2Rad;
            for (int col = 0; col <= Columns; col++)
            {
                float ca = cosA[col], sa = sinA[col];
                float ang = col / (float)Columns * Mathf.PI * 2f;
                float tt = t * s.rippleSpeed * sh.speedMul;
                float bandA = 0.5f + 0.5f * Mathf.Sin(ang * sh.k1 + tt * 2.1f + sh.phase);
                float bandB = 0.5f + 0.5f * Mathf.Sin(ang * sh.k2 - tt * 1.4f + sh.phase * 1.7f);
                float ripple = Mathf.Clamp01(0.25f + 0.75f * bandA * (0.35f + 0.65f * bandB));
                float wave = Mathf.Sin(ang * 3f + tt * 0.9f + sh.phase) * 0.6f + Mathf.Sin(ang * 7f - tt * 1.3f) * 0.4f;
                float heightVar = 0.55f + 0.45f * ripple;

                // base direction (ring around the pole) for the night factor
                float colatRing = colatBase + wave * wob;
                Vector3 ringDir = new Vector3(Mathf.Sin(colatRing) * ca, sh.pole * Mathf.Cos(colatRing), Mathf.Sin(colatRing) * sa);
                float vis = day + (1f - day) * c.NightFactor(ringDir);

                for (int row = 0; row < Rows; row++)
                {
                    float rt = row / (float)(Rows - 1);
                    float colat = colatRing + lean * rt;
                    float h = h0 + (h1 - h0) * rt * heightVar;
                    Vector3 dir = new Vector3(Mathf.Sin(colat) * ca, sh.pole * Mathf.Cos(colat), Mathf.Sin(colat) * sa);
                    int vi = sh.firstVertex + col * Rows + row;
                    verts[vi] = dir * (R * (1f + h));

                    float fade = Mathf.Pow(1f - rt, 1.25f) * Mathf.Clamp01(rt / 0.1f + 0.35f);
                    float a = fade * ripple * s.brightness * vis;
                    Color cc = Color.Lerp(s.lowColor, s.highColor, Mathf.Pow(rt, 0.8f));
                    colors[vi] = PlanetModKit.Glow32(cc, a);
                }
            }
        }
        mesh.vertices = verts;
        mesh.colors32 = colors;
    }
}
