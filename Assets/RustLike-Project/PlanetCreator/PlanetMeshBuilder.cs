// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds a round mesh in code. Land gets hills from noise. Water is a smooth shell.
/// The mesh sits at the object's origin, so the radius is in local units.
/// </summary>
public static class PlanetMeshBuilder
{
    public const string LandName = "PlanetCreator Land";
    public const string WaterName = "PlanetCreator Water";

    public static Mesh Land(float radius, int latitude, int longitude, float terrainHeight, float seaLevel, bool paintWaterline, int seed, PlanetPalette palette)
    {
        Sphere sphere = BuildSphere(radius, latitude, longitude, terrainHeight, seed);
        Color[] colors = new Color[sphere.Vertices.Length];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = Paint(sphere.Vertices[i].magnitude, sphere.Lowest, sphere.Highest, radius, seaLevel, paintWaterline, palette);
        return Finish(sphere, colors, LandName);
    }

    public static Mesh Water(float radius, int latitude, int longitude)
    {
        Sphere sphere = BuildSphere(radius, latitude, longitude, 0f, 0);
        return Finish(sphere, null, WaterName);
    }

    private struct Sphere
    {
        public Vector3[] Vertices;
        public Vector2[] Uvs;
        public int[] Triangles;
        public float Lowest;
        public float Highest;
    }

    private static Sphere BuildSphere(float radius, int latitude, int longitude, float terrainHeight, int seed)
    {
        latitude = Mathf.Max(3, latitude);
        longitude = Mathf.Max(3, longitude);

        int row = longitude + 1;
        int vertCount = (latitude + 1) * row;
        Vector3[] vertices = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        Vector3 seedOffset = new Vector3(seed * 0.17f, seed * 0.31f, seed * 0.13f);

        float lowest = radius;
        float highest = radius;
        int index = 0;
        for (int y = 0; y <= latitude; y++)
        {
            float v = y / (float)latitude;
            float polar = Mathf.PI * v;
            for (int x = 0; x <= longitude; x++)
            {
                float u = x / (float)longitude;
                float azimuth = Mathf.PI * 2f * u;
                Vector3 direction = new Vector3(
                    Mathf.Sin(polar) * Mathf.Cos(azimuth),
                    Mathf.Cos(polar),
                    Mathf.Sin(polar) * Mathf.Sin(azimuth));

                float noise = Fbm(direction * 2.2f + seedOffset);
                float height = radius * (1f + terrainHeight * (noise * 2f - 1f));
                if (height < lowest) lowest = height;
                if (height > highest) highest = height;

                vertices[index] = direction * height;
                uvs[index] = new Vector2(u, 1f - v);
                index++;
            }
        }

        int[] triangles = new int[latitude * longitude * 6];
        int tri = 0;
        for (int y = 0; y < latitude; y++)
        {
            for (int x = 0; x < longitude; x++)
            {
                int a = y * row + x;
                int b = a + 1;
                int c = a + row;
                int d = c + 1;
                // a -- b
                // |    |
                // c -- d
                triangles[tri++] = a;
                triangles[tri++] = b;
                triangles[tri++] = d;
                triangles[tri++] = a;
                triangles[tri++] = d;
                triangles[tri++] = c;
            }
        }

        FaceOutward(vertices, triangles);

        return new Sphere
        {
            Vertices = vertices,
            Uvs = uvs,
            Triangles = triangles,
            Lowest = lowest,
            Highest = highest
        };
    }

    private static Color Paint(float height, float lowest, float highest, float radius, float seaLevel, bool waterline, PlanetPalette palette)
    {
        if (!waterline)
        {
            float band = Mathf.InverseLerp(lowest, highest, height);
            if (band < 0.55f) return palette.Land;
            return Color.Lerp(palette.Land, palette.Mountain, (band - 0.55f) / 0.45f);
        }

        float sea = radius * seaLevel;
        float above = (height - sea) / Mathf.Max(0.001f, highest - sea);
        if (above <= 0f) return palette.Shore;
        if (above < 0.25f) return Color.Lerp(palette.Shore, palette.Land, above / 0.25f);
        if (above < 0.7f) return palette.Land;
        return Color.Lerp(palette.Land, palette.Mountain, (above - 0.7f) / 0.3f);
    }

    private static Mesh Finish(Sphere sphere, Color[] colors, string meshName)
    {
        Mesh mesh = new Mesh();
        mesh.name = meshName;
        if (sphere.Vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = sphere.Vertices;
        mesh.uv = sphere.Uvs;
        mesh.triangles = sphere.Triangles;
        if (colors != null) mesh.colors = colors;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Perlin on three planes, so the noise wraps around a sphere instead of a flat sheet.</summary>
    private static float Noise3(Vector3 p)
    {
        float xy = Mathf.PerlinNoise(p.x, p.y);
        float yz = Mathf.PerlinNoise(p.y + 19.2f, p.z);
        float zx = Mathf.PerlinNoise(p.z + 47.6f, p.x + 8.4f);
        return (xy + yz + zx) / 3f;
    }

    private static float Fbm(Vector3 p)
    {
        float sum = 0f;
        float amplitude = 1f;
        float frequency = 1f;
        float total = 0f;
        for (int i = 0; i < 4; i++)
        {
            sum += amplitude * Noise3(p * frequency);
            total += amplitude;
            amplitude *= 0.5f;
            frequency *= 2f;
        }
        return total > 0f ? sum / total : 0f;
    }

    /// <summary>
    /// Most triangles should point away from the center. One skinny triangle near a pole
    /// can point the other way, so this votes across the mesh before flipping.
    /// </summary>
    private static void FaceOutward(Vector3[] vertices, int[] triangles)
    {
        float score = 0f;
        int step = Mathf.Max(1, (triangles.Length / 3) / 24);
        for (int n = 0; n < triangles.Length / 3; n += step)
        {
            int i = n * 3;
            Vector3 a = vertices[triangles[i]];
            Vector3 b = vertices[triangles[i + 1]];
            Vector3 c = vertices[triangles[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 0.000001f) continue;
            score += Vector3.Dot(normal, a);
        }

        if (score >= 0f) return;
        for (int t = 0; t < triangles.Length; t += 3)
        {
            int swap = triangles[t + 1];
            triangles[t + 1] = triangles[t + 2];
            triangles[t + 2] = swap;
        }
    }
}
