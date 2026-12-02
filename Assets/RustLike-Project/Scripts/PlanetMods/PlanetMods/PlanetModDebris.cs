using System;
using UnityEngine;

/// <summary>
/// Orbiting debris: wrecked satellites, station modules, junk piles and hull plates, all built from boxes and
/// cylinders in code. They orbit the planet centre on tilted planes (they do not spin with the surface), tumble
/// slowly, and some carry a blinking light. Lit by the scene's lights. At most ~40 tiny objects.
/// </summary>
public class PlanetModDebris : PlanetModEffect
{
    private class Piece
    {
        public Transform tf;
        public Vector3 axis;        // orbit axis
        public Vector3 start;       // unit vector, perpendicular to axis
        public float orbitRadius;   // world units
        public float angle;         // degrees
        public float speed;         // degrees per second
        public Vector3 tumbleAxis;
        public float tumbleSpeed;
        public Quaternion spin = Quaternion.identity;
        public PlanetModGlow blink;
        public Vector3 blinkOffset; // in the shape's unit space
        public float blinkPeriod;
        public float blinkPhase;
        public float size;
    }

    private readonly PlanetModDebrisSettings s;
    private PlanetModContext c;
    private Piece[] pieces = new Piece[0];

    public PlanetModDebris(PlanetModDebrisSettings settings) { s = settings; }

    public override string Label { get { return "Orbiting debris"; } }

    public override void Build(PlanetModContext ctx)
    {
        c = ctx;
        int n = Mathf.Clamp(s.count, 0, 40);
        if (n == 0) { failed = true; return; }

        Material[] metals = new Material[3];
        metals[0] = c.Own(PlanetModKit.MakeLitMaterial(s.metalA, 0.35f, 0.7f));
        metals[1] = c.Own(PlanetModKit.MakeLitMaterial(s.metalB, 0.2f, 0.4f));
        metals[2] = c.Own(PlanetModKit.MakeLitMaterial(s.metalC, 0.45f, 0.8f));
        if (metals[0] == null) { failed = true; return; }

        // build one mesh per shape (4 shapes), reused with random scale and rotation
        Mesh[] shapes = new Mesh[4];
        Vector3[] blinkAt = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            PlanetModMesh mb = new PlanetModMesh();
            blinkAt[i] = BuildShape(mb, i);
            shapes[i] = c.Own(mb.ToMesh("PlanetModDebris" + i));
        }

        float w0 = Mathf.Max(0f, s.shapeWeights.x), w1 = Mathf.Max(0f, s.shapeWeights.y);
        float w2 = Mathf.Max(0f, s.shapeWeights.z), w3 = Mathf.Max(0f, s.shapeWeights.w);
        float wTotal = w0 + w1 + w2 + w3;
        if (wTotal <= 0.0001f) { w0 = 1f; wTotal = 1f; }

        GameObject root = c.NewChild(c.spaceRoot, "Debris");
        pieces = new Piece[n];
        for (int i = 0; i < n; i++)
        {
            float pick = c.Rand() * wTotal;
            int shape = pick < w0 ? 0 : (pick < w0 + w1 ? 1 : (pick < w0 + w1 + w2 ? 2 : 3));

            Piece p = new Piece();
            p.size = c.radius * c.Rand(s.size);
            p.orbitRadius = c.radius * c.Rand(s.orbitRadii);
            p.axis = c.RandomDirection();
            Vector3 t1, t2;
            PlanetModContext.Tangents(p.axis, out t1, out t2);
            float a = c.Rand(0f, 6.28f);
            p.start = (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)).normalized;
            p.angle = c.Rand(0f, 360f);
            p.speed = c.Rand(s.orbitSpeed) * (c.Rand() < 0.5f ? 1f : -1f);
            p.tumbleAxis = c.RandomDirection();
            p.tumbleSpeed = c.Rand(s.tumbleSpeed);
            p.spin = Quaternion.Euler(c.Rand(0f, 360f), c.Rand(0f, 360f), c.Rand(0f, 360f));

            GameObject go = c.NewChild(root.transform, "Debris" + i);
            p.tf = go.transform;
            p.tf.localScale = Vector3.one * p.size;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = shapes[shape];
            mr.sharedMaterial = metals[c.RandInt(0, 3)];
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            if (c.Rand() < s.blinkFraction)
            {
                float k = c.Rand();
                Color bc = k < 0.4f ? s.blinkColorA : (k < 0.75f ? s.blinkColorB : s.blinkColorC);
                p.blink = new PlanetModGlow(c, root.transform, "DebrisBlink" + i, bc, true, 3032);
                p.blinkOffset = blinkAt[shape];
                p.blinkPeriod = c.Rand(1.2f, 3.2f);
                p.blinkPhase = c.Rand(0f, 1f);
            }
            pieces[i] = p;
        }
        Tick(0f, Time.time);
    }

    /// <summary>Builds one debris shape (about 1 unit across) and returns where its blink light sits.</summary>
    private Vector3 BuildShape(PlanetModMesh mb, int kind)
    {
        Color32 white = new Color32(255, 255, 255, 255);
        if (kind == 0)
        {
            // satellite: body, two solar panels (one snapped off), dish, antenna
            mb.Box(Vector3.zero, Quaternion.identity, new Vector3(0.38f, 0.34f, 0.55f), white);
            mb.Box(new Vector3(0.78f, 0f, 0f), Quaternion.identity, new Vector3(1.05f, 0.03f, 0.42f), white);
            mb.Box(new Vector3(-0.55f, 0.02f, 0.05f), Quaternion.Euler(0f, 20f, 25f), new Vector3(0.5f, 0.03f, 0.42f), white);
            mb.Cylinder(new Vector3(0f, 0.28f, 0.18f), Quaternion.Euler(-60f, 0f, 0f), 0.2f, 0.07f, 12, white);
            mb.Cylinder(new Vector3(0f, 0.05f, -0.55f), Quaternion.identity, 0.015f, 0.55f, 5, white);
            return new Vector3(0f, 0.25f, -0.82f);
        }
        if (kind == 1)
        {
            // station module: long tube, a ring, a truss
            mb.Cylinder(Vector3.zero, Quaternion.identity, 0.22f, 1.5f, 12, white);
            mb.Cylinder(new Vector3(0f, 0f, 0.2f), Quaternion.identity, 0.5f, 0.06f, 16, white);
            mb.Box(new Vector3(0f, 0f, -0.35f), Quaternion.identity, new Vector3(1.3f, 0.05f, 0.05f), white);
            mb.Box(new Vector3(0.55f, 0f, -0.35f), Quaternion.Euler(0f, 0f, 40f), new Vector3(0.05f, 0.5f, 0.05f), white);
            mb.Cylinder(new Vector3(0f, 0f, 0.8f), Quaternion.identity, 0.12f, 0.2f, 8, white);
            return new Vector3(0f, 0.28f, 0.82f);
        }
        if (kind == 2)
        {
            // junk pile: tilted chunks and a snapped strut
            mb.Box(new Vector3(0f, 0f, 0f), Quaternion.Euler(20f, 35f, 10f), new Vector3(0.5f, 0.35f, 0.45f), white);
            mb.Box(new Vector3(0.3f, 0.12f, 0.1f), Quaternion.Euler(50f, 10f, 70f), new Vector3(0.3f, 0.22f, 0.35f), white);
            mb.Box(new Vector3(-0.28f, -0.1f, 0.18f), Quaternion.Euler(10f, 80f, 35f), new Vector3(0.35f, 0.2f, 0.28f), white);
            mb.Box(new Vector3(0.05f, 0.2f, -0.3f), Quaternion.Euler(75f, 20f, 15f), new Vector3(0.08f, 0.08f, 0.9f), white);
            mb.Cylinder(new Vector3(-0.1f, -0.25f, -0.15f), Quaternion.Euler(30f, 50f, 0f), 0.1f, 0.5f, 7, white);
            return new Vector3(0.3f, 0.3f, 0.1f);
        }
        // hull plate: thin curved-looking plate with ribs
        mb.Box(Vector3.zero, Quaternion.Euler(0f, 0f, 6f), new Vector3(1.3f, 0.07f, 0.85f), white);
        mb.Box(new Vector3(0f, 0.09f, 0f), Quaternion.identity, new Vector3(0.07f, 0.12f, 0.8f), white);
        mb.Box(new Vector3(0.35f, 0.08f, 0f), Quaternion.identity, new Vector3(0.07f, 0.1f, 0.8f), white);
        mb.Box(new Vector3(-0.35f, 0.08f, 0f), Quaternion.identity, new Vector3(0.07f, 0.1f, 0.8f), white);
        mb.Box(new Vector3(0.65f, 0.04f, 0.3f), Quaternion.Euler(0f, 30f, 15f), new Vector3(0.25f, 0.05f, 0.2f), white);
        return new Vector3(-0.6f, 0.15f, 0.35f);
    }

    public override void Tick(float dt, float time)
    {
        for (int i = 0; i < pieces.Length; i++)
        {
            Piece p = pieces[i];
            p.angle = Mathf.Repeat(p.angle + p.speed * dt, 360f);
            Vector3 pos = Quaternion.AngleAxis(p.angle, p.axis) * (p.start * p.orbitRadius);
            p.spin = Quaternion.AngleAxis(p.tumbleSpeed * dt, p.tumbleAxis) * p.spin;
            p.tf.localPosition = pos;
            p.tf.localRotation = p.spin;

            if (p.blink != null)
            {
                float ph = Mathf.Repeat(time / p.blinkPeriod + p.blinkPhase, 1f);
                float a = ph < 0.12f ? 1f : 0f;
                if (a > 0f)
                    p.blink.PlaceBillboardWorld(p.tf.TransformPoint(p.blinkOffset), c.radius * s.blinkSize, a);
                else
                    p.blink.Hide();
            }
        }
    }
}
