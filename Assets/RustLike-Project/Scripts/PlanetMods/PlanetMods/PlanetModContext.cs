using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Everything the effects share: where the planet is, its radius, the camera, the sun, a seeded
/// random generator and a clean-up list. Effects never touch the planet object itself.
///
/// Two follower roots are created next to the planet (not under it, on purpose: PlanetOrbit measures the
/// planet's radius from its child renderers, so child effects would make the planet look bigger and
/// change the ship's parking and landing distances):
///   surfaceRoot : copies the planet's position AND rotation every frame (rotates with the surface)
///   spaceRoot   : copies only the position (things that orbit, e.g. debris)
/// Both have scale 1, so sizes are plain world units (no parent-scale problems).
/// </summary>
public class PlanetModContext
{
    public Transform planet;
    public Transform surfaceRoot;
    public Transform spaceRoot;
    public Transform sun;
    public System.Random rng;
    public Camera cam;

    /// <summary>Average surface radius in world units (measured with rays when possible).</summary>
    public float radius = 1f;
    /// <summary>Radius from the planet's renderer bounds (the biggest bump), world units.</summary>
    public float boundsRadius = 1f;
    /// <summary>Distance from the planet centre to the camera, world units. 0 when there is no camera.</summary>
    public float cameraDistance;
    /// <summary>0..1: how audible planet sounds are right now (distance to the camera / ship).</summary>
    public float audioGain;
    public bool useGroundRays = true;

    /// <summary>World position of the planet's centre (the follower roots sit here).</summary>
    public Vector3 Center { get { return surfaceRoot != null ? surfaceRoot.position : planet.position; } }

    private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    private readonly RaycastHit[] hitBuffer = new RaycastHit[24];
    private Texture2D softDot;
    private int sunFrame = -1;
    private Vector3 sunLocalCache;

    // ------------------------------------------------------------------ ownership

    /// <summary>Register something created in code so it is destroyed with the planet effects.</summary>
    public T Own<T>(T obj) where T : UnityEngine.Object
    {
        if (obj != null) owned.Add(obj);
        return obj;
    }

    public void DestroyOwned()
    {
        for (int i = 0; i < owned.Count; i++)
            if (owned[i] != null) UnityEngine.Object.Destroy(owned[i]);
        owned.Clear();
        softDot = null;
        unitQuad = null;
    }

    private Mesh unitQuad;

    /// <summary>A 1x1 quad mesh shared by all glow sprites.</summary>
    public Mesh UnitQuad
    {
        get
        {
            if (unitQuad == null)
            {
                PlanetModMesh mb = new PlanetModMesh();
                mb.Quad(Vector3.zero, new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0.5f, 0f), new Color32(255, 255, 255, 255));
                unitQuad = Own(mb.ToMesh("PlanetModQuad"));
            }
            return unitQuad;
        }
    }

    public Texture2D SoftDot
    {
        get
        {
            if (softDot == null) softDot = Own(PlanetModKit.MakeSoftDot(64, 2f));
            return softDot;
        }
    }

    /// <summary>Make a transparent FX material. Owned by this context. Null if no shader exists.</summary>
    public Material FxMaterial(bool additive, Color color, Texture tex, bool twoSided, int queue)
    {
        return Own(PlanetModKit.MakeFxMaterial(additive, color, tex, twoSided, queue));
    }

    public GameObject NewChild(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }

    // ------------------------------------------------------------------ random

    public float Rand() { return (float)rng.NextDouble(); }
    public float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
    public float Rand(Vector2 r) { return Rand(r.x, r.y); }
    public int RandInt(int minInclusive, int maxExclusive) { return rng.Next(minInclusive, maxExclusive); }

    /// <summary>Uniform random direction (planet-local frame).</summary>
    public Vector3 RandomDirection()
    {
        float z = Rand(-1f, 1f);
        float a = Rand(0f, Mathf.PI * 2f);
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    /// <summary>Random direction no closer than maxLatitude degrees to the poles (Y = planet axis).</summary>
    public Vector3 RandomDirectionLatitude(float maxLatitudeDegrees)
    {
        float s = Mathf.Sin(Mathf.Clamp(maxLatitudeDegrees, 1f, 89.9f) * Mathf.Deg2Rad);
        float y = Rand(-s, s);
        float a = Rand(0f, Mathf.PI * 2f);
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
        return new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
    }

    /// <summary>A direction near 'center' (within the angular radius, radians), planet-local.</summary>
    public Vector3 DirectionNear(Vector3 center, float angularRadius, float falloffPower)
    {
        Vector3 t1, t2;
        Tangents(center, out t1, out t2);
        float a = Rand(0f, Mathf.PI * 2f);
        float r = angularRadius * Mathf.Pow(Rand(), falloffPower);
        return (center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r).normalized;
    }

    public static void Tangents(Vector3 n, out Vector3 t1, out Vector3 t2)
    {
        Vector3 helper = Mathf.Abs(n.y) < 0.95f ? Vector3.up : Vector3.right;
        t1 = Vector3.Cross(n, helper).normalized;
        t2 = Vector3.Cross(n, t1).normalized;
    }

    // ------------------------------------------------------------------ camera, sun

    /// <summary>Direction from the planet to the camera in the surface frame. Zero if no camera.</summary>
    public Vector3 CameraDirLocal()
    {
        if (cam == null || surfaceRoot == null) return Vector3.zero;
        Vector3 w = cam.transform.position - Center;
        if (w.sqrMagnitude < 0.0001f) return Vector3.zero;
        return (Quaternion.Inverse(surfaceRoot.rotation) * w.normalized);
    }

    /// <summary>A random direction, usually on the half of the planet that faces the camera.</summary>
    public Vector3 VisibleDirection(float bias)
    {
        Vector3 camDir = CameraDirLocal();
        if (camDir == Vector3.zero || Rand() > bias) return RandomDirection();
        for (int i = 0; i < 16; i++)
        {
            Vector3 d = RandomDirection();
            if (Vector3.Dot(d, camDir) > 0.25f) return d;
        }
        return camDir;
    }

    /// <summary>Direction to the sun in the surface frame (zero if there is no sun).</summary>
    public Vector3 SunLocal
    {
        get
        {
            if (sunFrame != Time.frameCount)
            {
                sunFrame = Time.frameCount;
                Vector3 w = sun != null ? sun.position - Center : Vector3.zero;
                sunLocalCache = w.sqrMagnitude > 0.0001f ? Quaternion.Inverse(surfaceRoot.rotation) * w.normalized : Vector3.zero;
            }
            return sunLocalCache;
        }
    }

    /// <summary>1 on the dark side of the planet, 0 in full daylight, smooth in between. 1 everywhere if there is no sun.</summary>
    public float NightFactor(Vector3 localDir)
    {
        Vector3 s = SunLocal;
        if (s == Vector3.zero) return 1f;
        return 1f - PlanetModKit.Smooth(-0.18f, 0.22f, Vector3.Dot(localDir, s));
    }

    // ------------------------------------------------------------------ surface

    /// <summary>
    /// Surface radius (world units from the planet centre) in a direction. Uses a ray against the planet's
    /// colliders so lights and plumes sit on the real terrain; falls back to the average radius.
    /// </summary>
    public float SurfaceRadiusAt(Vector3 localDir)
    {
        float r;
        if (GroundRay(localDir, out r) && r >= radius * 0.5f) return r;
        return radius;
    }

    /// <summary>Raw ray test against the planet's colliders. False when nothing of the planet was hit.</summary>
    public bool GroundRay(Vector3 localDir, out float surfaceRadius)
    {
        surfaceRadius = radius;
        if (!useGroundRays || planet == null) return false;
        Vector3 wd = (surfaceRoot.rotation * localDir).normalized;
        float reach = boundsRadius * 1.5f;
        int n = Physics.RaycastNonAlloc(Center + wd * reach, -wd, hitBuffer, reach, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            Collider col = hitBuffer[i].collider;
            if (col == null) continue;
            if (col.transform != planet && !col.transform.IsChildOf(planet)) continue;
            if (hitBuffer[i].distance < best) best = hitBuffer[i].distance;
        }
        if (best == float.MaxValue) return false;
        float r = reach - best;
        if (r > boundsRadius * 1.2f || r < boundsRadius * 0.2f) return false;
        surfaceRadius = r;
        return true;
    }

    /// <summary>Point on the surface (surface-frame, world-scale units) in a direction, lifted up by 'lift'.</summary>
    public Vector3 SurfacePoint(Vector3 localDir, float lift)
    {
        return localDir * (SurfaceRadiusAt(localDir) + lift);
    }

    /// <summary>Real-light intensity that gives the same look on a small or a huge planet.</summary>
    public float LightIntensity(float strength)
    {
        return strength * 0.012f * radius * radius;
    }

    public Light MakeLight(Transform parent, string name, LightType type, Color color, float range)
    {
        GameObject go = NewChild(parent, name);
        Light l = go.AddComponent<Light>();
        l.type = type;
        l.color = color;
        l.range = range;
        l.intensity = 0f;
        l.shadows = LightShadows.None;
        l.enabled = false;
        return l;
    }
}

/// <summary>One effect of PlanetMod. Built once, ticked every frame (cheap effects) or at their own rate.</summary>
public abstract class PlanetModEffect
{
    public bool failed;
    public abstract string Label { get; }
    public abstract void Build(PlanetModContext c);
    public abstract void Tick(float dt, float time);
}

/// <summary>
/// A soft glowing sprite (one quad, one material). Either faces the camera or lies flat on the surface.
/// Used for beacons, blink lights, flashes, impact glows and crater glows.
/// </summary>
public class PlanetModGlow
{
    public readonly Transform tf;
    private readonly MeshRenderer mr;
    private readonly Material mat;
    private readonly Color baseColor;
    private readonly PlanetModContext ctx;
    private bool shown = true;

    public PlanetModGlow(PlanetModContext c, Transform parent, string name, Color color, bool additive, int queue)
    {
        ctx = c;
        baseColor = color;
        GameObject go = c.NewChild(parent, name);
        tf = go.transform;
        mat = c.FxMaterial(additive, color, c.SoftDot, true, queue);
        MeshFilter mf = go.AddComponent<MeshFilter>();
        mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = c.UnitQuad;
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        Hide();
    }

    public bool Visible { get { return shown; } }

    public void Hide()
    {
        shown = false;
        if (mr != null) mr.enabled = false;
    }

    private void Show()
    {
        shown = true;
        if (mr != null && !mr.enabled) mr.enabled = true;
    }

    private void SetAlpha(float alpha, float tint)
    {
        Color col = baseColor;
        col.r = Mathf.Clamp01(col.r * tint);
        col.g = Mathf.Clamp01(col.g * tint);
        col.b = Mathf.Clamp01(col.b * tint);
        col.a = Mathf.Clamp01(alpha);
        PlanetModKit.SetTint(mat, col);
    }

    /// <summary>Place a camera-facing glow. localPos is in the parent's frame (parents have scale 1).</summary>
    public void PlaceBillboard(Vector3 localPos, float size, float alpha)
    {
        if (alpha <= 0.003f || size <= 0f) { Hide(); return; }
        Show();
        tf.localPosition = localPos;
        tf.localScale = new Vector3(size, size, 1f);
        if (ctx.cam != null) tf.rotation = ctx.cam.transform.rotation;
        SetAlpha(alpha, 1f);
    }

    /// <summary>Place a billboard at a WORLD position (used for debris lights).</summary>
    public void PlaceBillboardWorld(Vector3 worldPos, float size, float alpha)
    {
        if (alpha <= 0.003f || size <= 0f) { Hide(); return; }
        Show();
        tf.position = worldPos;
        tf.localScale = new Vector3(size, size, 1f);
        if (ctx.cam != null) tf.rotation = ctx.cam.transform.rotation;
        SetAlpha(alpha, 1f);
    }

    /// <summary>Place a glow lying flat on the surface (faces outward along 'normal').</summary>
    public void PlaceFlat(Vector3 localPos, Vector3 normal, float size, float alpha)
    {
        if (alpha <= 0.003f || size <= 0f) { Hide(); return; }
        Show();
        tf.localPosition = localPos;
        tf.localScale = new Vector3(size, size, 1f);
        Vector3 t1, t2;
        PlanetModContext.Tangents(normal, out t1, out t2);
        tf.localRotation = Quaternion.LookRotation(-normal, t1);
        SetAlpha(alpha, 1f);
    }
}
