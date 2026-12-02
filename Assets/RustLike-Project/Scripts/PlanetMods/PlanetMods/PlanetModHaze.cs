using System;
using UnityEngine;

/// <summary>
/// Toxic haze: one or two semi-transparent cloud shells around the planet. The cloud pattern is a procedural
/// texture. The shells drift around the planet axis a little faster than the surface and are dimmed on the
/// night side. They sit above the terrain but below the debris orbits.
/// </summary>
public class PlanetModHaze : PlanetModEffect
{
    private class Layer
    {
        public Transform tf;
        public Mesh mesh;
        public Vector3[] dirs;
        public Color32[] colors;
        public float angle;
        public float spin;
        public float opacity;
    }

    private readonly PlanetModHazeSettings s;
    private PlanetModContext c;
    private Layer[] layers;
    private float nextLight;

    public PlanetModHaze(PlanetModHazeSettings settings) { s = settings; }

    public override string Label { get { return "Toxic haze"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        int n = Mathf.Clamp(s.layers, 1, 2);
        layers = new Layer[n];
        GameObject root = c.NewChild(c.surfaceRoot, "Haze");

        for (int i = 0; i < n; i++)
        {
            Layer L = new Layer();
            float h = i == 0 ? s.heights.x : s.heights.y;
            float radius = c.radius * (1f + Mathf.Max(0.005f, h));

            PlanetModMesh mb = new PlanetModMesh();
            mb.Sphere(radius, 48, 28, new Color32(255, 255, 255, 255));
            L.mesh = c.Own(mb.ToMesh("PlanetModHaze" + i));
            L.mesh.MarkDynamic();
            L.dirs = new Vector3[mb.VertexCount];
            for (int v = 0; v < L.dirs.Length; v++) L.dirs[v] = mb.normals[v];
            L.colors = new Color32[mb.VertexCount];

            Texture2D tex = c.Own(PlanetModKit.MakeCloudTexture(320, 160, c.RandInt(1, 9999), Mathf.Clamp01(s.coverage) * (i == 0 ? 1f : 0.85f)));
            Color tint = s.color;
            if (i == 1) tint = Color.Lerp(s.color, new Color(0.75f, 0.55f, 0.25f, 1f), 0.25f);
            tint.a = 1f;
            Material mat = c.FxMaterial(false, tint, tex, false, 3000 + i);
            if (mat == null) { failed = true; return; }

            GameObject go = c.NewChild(root.transform, "HazeLayer" + i);
            L.tf = go.transform;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = L.mesh;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            L.angle = c.Rand(0f, 360f);
            L.spin = s.extraSpin * (i == 0 ? 1f : -0.55f);
            L.opacity = Mathf.Clamp01(s.opacity) * (i == 0 ? 1f : 0.75f);
            layers[i] = L;
        }
        RefreshColors();
    }

    public override void Tick(float dt, float time)
    {
        for (int i = 0; i < layers.Length; i++)
        {
            Layer L = layers[i];
            L.angle = Mathf.Repeat(L.angle + L.spin * dt, 360f);
            L.tf.localRotation = Quaternion.AngleAxis(L.angle, Vector3.up);
        }
        if (time >= nextLight)
        {
            nextLight = time + 0.25f;
            RefreshColors();
        }
    }

    private void RefreshColors()
    {
        float nightB = Mathf.Clamp01(s.nightBrightness);
        for (int i = 0; i < layers.Length; i++)
        {
            Layer L = layers[i];
            Vector3 sun = Quaternion.Inverse(L.tf.localRotation) * c.SunLocal;
            bool noSun = sun == Vector3.zero;
            for (int v = 0; v < L.dirs.Length; v++)
            {
                float lit = noSun ? 1f : PlanetModKit.Smooth(-0.25f, 0.4f, Vector3.Dot(L.dirs[v], sun));
                float b = Mathf.Lerp(nightB, 1f, lit);
                float a = L.opacity * Mathf.Lerp(0.55f, 1f, lit);
                L.colors[v] = new Color32((byte)(b * 255f), (byte)(b * 255f), (byte)(b * 255f), (byte)(Mathf.Clamp01(a) * 255f));
            }
            L.mesh.colors32 = L.colors;
        }
    }
}
