using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared helpers for PlanetMod: materials, textures, noise, procedural thunder audio.
/// Nothing here needs an asset. Everything returned is a NEW object; PlanetModContext.Own() cleans it up.
/// </summary>
public static class PlanetModKit
{
    // ------------------------------------------------------------------ small maths

    /// <summary>Smoothstep between two edges (Mathf.SmoothStep is NOT this).</summary>
    public static float Smooth(float edge0, float edge1, float x)
    {
        if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    public static float Range(System.Random rng, float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
    public static float Range(System.Random rng, Vector2 r) { return Range(rng, r.x, r.y); }

    public static Color32 ToColor32(Color c, float alpha)
    {
        float a = Mathf.Clamp01(alpha);
        return new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), (byte)(a * 255f));
    }

    /// <summary>Colour scaled by a brightness, with the same value as alpha (for additive vertex colours).</summary>
    public static Color32 Glow32(Color c, float intensity)
    {
        float k = Mathf.Clamp01(intensity);
        return new Color32((byte)(Mathf.Clamp01(c.r * k) * 255f), (byte)(Mathf.Clamp01(c.g * k) * 255f), (byte)(Mathf.Clamp01(c.b * k) * 255f), (byte)(k * 255f));
    }

    // ------------------------------------------------------------------ materials

    /// <summary>
    /// Unlit transparent material that reads vertex colours. Additive or alpha-blended.
    /// Uses URP Particles/Unlit with the same fallbacks as ShipThrusterFX. Returns null if no shader exists.
    /// </summary>
    public static Material MakeFxMaterial(bool additive, Color color, Texture tex, bool twoSided, int queue)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null) return null;

        Material m = new Material(sh);
        m.hideFlags = HideFlags.HideAndDontSave;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        }
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", twoSided ? 0f : 2f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", additive
            ? (int)UnityEngine.Rendering.BlendMode.One
            : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = queue;
        m.SetOverrideTag("RenderType", "Transparent");
        return m;
    }

    /// <summary>Lit opaque metal for the debris. Falls back to Standard, then to an unlit grey.</summary>
    public static Material MakeLitMaterial(Color color, float smoothness, float metallic)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null) return null;

        Material m = new Material(sh);
        m.hideFlags = HideFlags.HideAndDontSave;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        return m;
    }

    /// <summary>Change the tint of a material made by MakeFxMaterial.</summary>
    public static void SetTint(Material m, Color c)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    // ------------------------------------------------------------------ textures

    /// <summary>Soft round dot (white, alpha falls off to the edge).</summary>
    public static Texture2D MakeSoftDot(int size, float power)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        Color[] px = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), power);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        t.SetPixels(px);
        t.Apply(false, true);
        return t;
    }

    /// <summary>Cloud / haze texture wrapped onto a sphere with no seam (noise is sampled in 3D). White with alpha.</summary>
    public static Texture2D MakeCloudTexture(int width, int height, int seed, float coverage)
    {
        Texture2D t = new Texture2D(width, height, TextureFormat.RGBA32, false);
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[width * height];
        float lo = Mathf.Lerp(0.78f, 0.28f, Mathf.Clamp01(coverage));
        float hi = lo + 0.3f;
        for (int y = 0; y < height; y++)
        {
            float lat = ((y + 0.5f) / height - 0.5f) * Mathf.PI;
            float cl = Mathf.Cos(lat);
            float sl = Mathf.Sin(lat);
            for (int x = 0; x < width; x++)
            {
                float lon = ((x + 0.5f) / width) * Mathf.PI * 2f;
                float px3 = cl * Mathf.Cos(lon) * 2.2f;
                float py3 = sl * 2.2f;
                float pz3 = cl * Mathf.Sin(lon) * 2.2f;
                // domain warp for a swirly, stretched look
                float wx = Fbm(px3 + 11.3f, py3 + 4.1f, pz3 + 7.7f, 3, seed + 7);
                float wy = Fbm(px3 + 2.9f, py3 + 19.4f, pz3 + 5.2f, 3, seed + 13);
                float wz = Fbm(px3 + 8.8f, py3 + 1.6f, pz3 + 23.1f, 3, seed + 29);
                float f = Fbm(px3 + wx * 1.1f, py3 + wy * 1.1f, pz3 + wz * 1.1f, 5, seed);
                float a = Smooth(lo, hi, f);
                byte b = (byte)(Mathf.Clamp01(a) * 255f);
                px[y * width + x] = new Color32(255, 255, 255, b);
            }
        }
        t.SetPixels32(px);
        t.Apply(false, true);
        return t;
    }

    // ------------------------------------------------------------------ noise

    private static float Hash01(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u ^ (uint)seed * 2654435761u;
            h ^= h >> 13;
            h *= 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFFu) / 16777215f;
        }
    }

    /// <summary>Smooth 3D value noise, 0..1.</summary>
    public static float Noise3(float x, float y, float z, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
        float xf = x - xi, yf = y - yi, zf = z - zi;
        float u = xf * xf * (3f - 2f * xf);
        float v = yf * yf * (3f - 2f * yf);
        float w = zf * zf * (3f - 2f * zf);
        float c000 = Hash01(xi, yi, zi, seed), c100 = Hash01(xi + 1, yi, zi, seed);
        float c010 = Hash01(xi, yi + 1, zi, seed), c110 = Hash01(xi + 1, yi + 1, zi, seed);
        float c001 = Hash01(xi, yi, zi + 1, seed), c101 = Hash01(xi + 1, yi, zi + 1, seed);
        float c011 = Hash01(xi, yi + 1, zi + 1, seed), c111 = Hash01(xi + 1, yi + 1, zi + 1, seed);
        float x00 = Mathf.Lerp(c000, c100, u), x10 = Mathf.Lerp(c010, c110, u);
        float x01 = Mathf.Lerp(c001, c101, u), x11 = Mathf.Lerp(c011, c111, u);
        float y0 = Mathf.Lerp(x00, x10, v), y1 = Mathf.Lerp(x01, x11, v);
        return Mathf.Lerp(y0, y1, w);
    }

    /// <summary>Fractal noise, roughly 0..1.</summary>
    public static float Fbm(float x, float y, float z, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Noise3(x, y, z, seed + i * 31) * amp;
            norm += amp;
            x *= 2.03f; y *= 2.03f; z *= 2.03f;
            amp *= 0.5f;
        }
        return sum / Mathf.Max(0.0001f, norm);
    }

    // ------------------------------------------------------------------ thunder

    /// <summary>
    /// A short procedural thunder clap: a sharp crack, a spatter of crackle, then a rolling rumble.
    /// </summary>
    public static AudioClip MakeThunder(System.Random rng, float seconds)
    {
        const int rate = 22050;
        float[] d = ThunderSamples(rng, seconds, rate);
        AudioClip clip = AudioClip.Create("PlanetModThunder", d.Length, 1, rate, false);
        clip.hideFlags = HideFlags.HideAndDontSave;
        clip.SetData(d, 0);
        return clip;
    }

    /// <summary>The raw thunder samples (mono, -1..1).</summary>
    public static float[] ThunderSamples(System.Random rng, float seconds, int rate)
    {
        int n = Mathf.Max(rate / 2, Mathf.RoundToInt(seconds * rate));
        float[] d = new float[n];

        // rumble: low-passed noise with a slow rolling envelope
        float lp1 = 0f, lp2 = 0f;
        float rollPhase1 = Range(rng, 0f, 6.28f), rollPhase2 = Range(rng, 0f, 6.28f);
        float rollRate1 = Range(rng, 2.2f, 4.2f), rollRate2 = Range(rng, 5f, 8f);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            lp1 += 0.035f * (white - lp1);
            lp2 += 0.05f * (lp1 - lp2);
            float attack = Mathf.Clamp01(t / 0.06f);
            float decay = Mathf.Exp(-t * (seconds > 1.5f ? 1.5f : 2.2f));
            float roll = 0.65f + 0.35f * Mathf.Sin(t * rollRate1 + rollPhase1) * (0.6f + 0.4f * Mathf.Sin(t * rollRate2 + rollPhase2));
            d[i] = lp2 * 9f * attack * decay * roll;
        }

        // crack: very short band-passed noise burst
        int crackLen = Mathf.Min(n, Mathf.RoundToInt(rate * 0.09f));
        float hpState = 0f;
        for (int i = 0; i < crackLen; i++)
        {
            float t = i / (float)crackLen;
            float white = (float)rng.NextDouble() * 2f - 1f;
            hpState += 0.35f * (white - hpState);
            float hp = white - hpState;
            d[i] += hp * 0.9f * Mathf.Pow(1f - t, 2f);
        }

        // crackle: sparse little clicks that thin out
        int clicks = rng.Next(14, 30);
        for (int c = 0; c < clicks; c++)
        {
            float tc = Mathf.Pow((float)rng.NextDouble(), 1.6f) * Mathf.Min(seconds * 0.7f, 1.3f);
            int start = Mathf.Clamp(Mathf.RoundToInt(tc * rate), 0, n - 1);
            int len = Mathf.Min(n - start, rng.Next(90, 420));
            float amp = Range(rng, 0.15f, 0.5f) * Mathf.Exp(-tc * 1.6f);
            float state = 0f;
            for (int i = 0; i < len; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                state += 0.5f * (white - state);
                d[start + i] += (white - state) * amp * (1f - i / (float)len);
            }
        }

        // normalise + fade out the tail so it never clicks
        float peak = 0.0001f;
        for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
        float norm = 0.9f / peak;
        int fade = Mathf.Min(n, rate / 6);
        for (int i = 0; i < n; i++)
        {
            float g = norm;
            int left = n - i;
            if (left < fade) g *= left / (float)fade;
            d[i] = Mathf.Clamp(d[i] * g, -1f, 1f);
        }

        return d;
    }
}

/// <summary>Collects vertices/triangles for procedural meshes (quads, boxes, cylinders, spheres, cones).</summary>
public class PlanetModMesh
{
    public readonly List<Vector3> verts = new List<Vector3>();
    public readonly List<Vector3> normals = new List<Vector3>();
    public readonly List<Vector2> uvs = new List<Vector2>();
    public readonly List<Color32> colors = new List<Color32>();
    public readonly List<int> tris = new List<int>();

    public int VertexCount { get { return verts.Count; } }

    private int Add(Vector3 p, Vector3 n, Vector2 uv, Color32 c)
    {
        verts.Add(p); normals.Add(n); uvs.Add(uv); colors.Add(c);
        return verts.Count - 1;
    }

    private void Tri(int a, int b, int c) { tris.Add(a); tris.Add(b); tris.Add(c); }

    /// <summary>
    /// A flat quad. right/up are HALF extents. The visible (front) side faces cross(right, up);
    /// effects use two-sided materials, so the winding only matters for lit meshes.
    /// </summary>
    public void Quad(Vector3 center, Vector3 right, Vector3 up, Color32 col)
    {
        Vector3 n = Vector3.Cross(right, up).normalized;
        int a = Add(center - right - up, n, new Vector2(0f, 0f), col);
        int b = Add(center - right + up, n, new Vector2(0f, 1f), col);
        int c = Add(center + right + up, n, new Vector2(1f, 1f), col);
        int d = Add(center + right - up, n, new Vector2(1f, 0f), col);
        Tri(a, c, b);
        Tri(a, d, c);
    }

    /// <summary>A box, rotated, with flat normals (outside faces).</summary>
    public void Box(Vector3 center, Quaternion rot, Vector3 size, Color32 col)
    {
        Vector3[] axes = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        for (int f = 0; f < 6; f++)
        {
            Vector3 n = axes[f];
            Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(n, u);
            Vector3 c = n * 0.5f;
            Vector3 p0 = c - u * 0.5f - w * 0.5f;
            Vector3 p1 = c - u * 0.5f + w * 0.5f;
            Vector3 p2 = c + u * 0.5f + w * 0.5f;
            Vector3 p3 = c + u * 0.5f - w * 0.5f;
            Vector3 wn = rot * n;
            int a = Add(center + rot * Vector3.Scale(p0, size), wn, new Vector2(0f, 0f), col);
            int b = Add(center + rot * Vector3.Scale(p1, size), wn, new Vector2(0f, 1f), col);
            int cc = Add(center + rot * Vector3.Scale(p2, size), wn, new Vector2(1f, 1f), col);
            int d = Add(center + rot * Vector3.Scale(p3, size), wn, new Vector2(1f, 0f), col);
            Tri(a, cc, b);
            Tri(a, d, cc);
        }
    }

    /// <summary>A closed cylinder along the local Z axis (from -length/2 to +length/2).</summary>
    public void Cylinder(Vector3 center, Quaternion rot, float radius, float length, int sides, Color32 col)
    {
        sides = Mathf.Max(3, sides);
        float h = length * 0.5f;
        int first = verts.Count;
        for (int i = 0; i <= sides; i++)
        {
            float ang = i / (float)sides * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang), cy = Mathf.Sin(ang);
            Vector3 n = rot * new Vector3(cx, cy, 0f);
            Add(center + rot * new Vector3(cx * radius, cy * radius, -h), n, new Vector2(i / (float)sides, 0f), col);
            Add(center + rot * new Vector3(cx * radius, cy * radius, h), n, new Vector2(i / (float)sides, 1f), col);
        }
        for (int i = 0; i < sides; i++)
        {
            int a = first + i * 2, b = a + 1, c = a + 2, d = a + 3;
            // outward-facing: cross(b - a, c - a) must point along the radial normal
            Tri(a, c, b);
            Tri(b, c, d);
        }
        for (int cap = 0; cap < 2; cap++)
        {
            float z = cap == 0 ? -h : h;
            Vector3 n = rot * new Vector3(0f, 0f, cap == 0 ? -1f : 1f);
            int centerIdx = Add(center + rot * new Vector3(0f, 0f, z), n, new Vector2(0.5f, 0.5f), col);
            int ringStart = verts.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i / (float)sides * Mathf.PI * 2f;
                Add(center + rot * new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius, z), n, new Vector2(0.5f, 0.5f), col);
            }
            for (int i = 0; i < sides; i++)
            {
                if (cap == 0) Tri(centerIdx, ringStart + i + 1, ringStart + i);
                else Tri(centerIdx, ringStart + i, ringStart + i + 1);
            }
        }
    }

    /// <summary>A UV sphere (outside faces, equirectangular UVs, +Y is the pole axis).</summary>
    public void Sphere(float radius, int lonSegments, int latSegments, Color32 col)
    {
        int first = verts.Count;
        for (int y = 0; y <= latSegments; y++)
        {
            float v = y / (float)latSegments;
            float lat = (v - 0.5f) * Mathf.PI;
            float cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
            for (int x = 0; x <= lonSegments; x++)
            {
                float u = x / (float)lonSegments;
                float lon = u * Mathf.PI * 2f;
                Vector3 dir = new Vector3(cl * Mathf.Cos(lon), sl, cl * Mathf.Sin(lon));
                Add(dir * radius, dir, new Vector2(u, v), col);
            }
        }
        int stride = lonSegments + 1;
        for (int y = 0; y < latSegments; y++)
        {
            for (int x = 0; x < lonSegments; x++)
            {
                int a = first + y * stride + x;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;
                Tri(a, c, b);
                Tri(b, c, d);
            }
        }
    }

    /// <summary>An open cone along +Z: radius r0 at z=0 and r1 at z=1. Meant for two-sided additive beams.</summary>
    public void Cone(float r0, float r1, int sides, Color32 nearColor, Color32 farColor)
    {
        sides = Mathf.Max(3, sides);
        int first = verts.Count;
        for (int i = 0; i <= sides; i++)
        {
            float ang = i / (float)sides * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang), cy = Mathf.Sin(ang);
            Vector3 n = new Vector3(cx, cy, 0f);
            Add(new Vector3(cx * r0, cy * r0, 0f), n, new Vector2(i / (float)sides, 0f), nearColor);
            Add(new Vector3(cx * r1, cy * r1, 1f), n, new Vector2(i / (float)sides, 1f), farColor);
        }
        for (int i = 0; i < sides; i++)
        {
            int a = first + i * 2, b = a + 1, c = a + 2, d = a + 3;
            Tri(a, c, b);
            Tri(b, c, d);
        }
    }

    public Mesh ToMesh(string name)
    {
        Mesh m = new Mesh();
        m.name = name;
        m.hideFlags = HideFlags.HideAndDontSave;
        if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetNormals(normals);
        m.SetUVs(0, uvs);
        m.SetColors(colors);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }
}
