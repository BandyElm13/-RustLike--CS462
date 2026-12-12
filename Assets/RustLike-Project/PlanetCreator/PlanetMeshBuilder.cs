// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Icosphere land. Subdivision instead of a latitude grid, so the poles are not pinched.
/// Height comes from PlanetTerrain, which the prop scatter uses too.
/// </summary>
public static class PlanetMeshBuilder
{
    public const string LandName = "PlanetCreator Land";
    public const string WaterName = "PlanetCreator Water";

    private static readonly int[] BaseTriangles =
    {
        0, 11, 5,  0, 5, 1,   0, 1, 7,   0, 7, 10,  0, 10, 11,
        1, 5, 9,   5, 11, 4,  11, 10, 2,  10, 7, 6,  7, 1, 8,
        3, 9, 4,   3, 4, 2,   3, 2, 6,    3, 6, 8,   3, 8, 9,
        4, 9, 5,   2, 4, 11,  6, 2, 10,   8, 6, 7,   9, 8, 1
    };

    public static Mesh Land(PlanetTerrainSettings settings, PlanetBiomeSettings[] biomes, int subdivision)
    {
        List<Vector3> verts = BaseVertices();
        List<int> tris = new List<int>(BaseTriangles);
        subdivision = Mathf.Clamp(subdivision, 0, 6);
        for (int i = 0; i < subdivision; i++)
            tris = Subdivide(verts, tris);

        Vector3[] positions = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
            positions[i] = verts[i].normalized * PlanetTerrain.RadiusAt(verts[i], settings);

        int[] triangles = tris.ToArray();
        FaceOutward(positions, triangles);

        Mesh mesh = new Mesh();
        mesh.name = LandName;
        if (positions.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = positions;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.colors = Colors(positions, settings, biomes);
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Mesh Shell(float radius, int subdivision)
    {
        List<Vector3> verts = BaseVertices();
        List<int> tris = new List<int>(BaseTriangles);
        subdivision = Mathf.Clamp(subdivision, 0, 5);
        for (int i = 0; i < subdivision; i++)
            tris = Subdivide(verts, tris);

        Vector3[] positions = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
            positions[i] = verts[i].normalized * radius;

        int[] triangles = tris.ToArray();
        FaceOutward(positions, triangles);

        Mesh mesh = new Mesh();
        mesh.name = WaterName;
        if (positions.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = positions;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Color[] Colors(Vector3[] positions, PlanetTerrainSettings settings, PlanetBiomeSettings[] biomes)
    {
        Color[] colors = new Color[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 dir = positions[i].normalized;
            float radius = positions[i].magnitude;
            float slope = PlanetTerrain.SlopeDegrees(dir, settings);
            float elevation = PlanetTerrain.Elevation(radius, settings);
            float latitude = PlanetTerrain.Latitude(dir, settings);
            colors[i] = PlanetBiomeMath.Blend(biomes, elevation, slope, latitude);
            colors[i].a = 1f;
        }
        return colors;
    }

    private static List<Vector3> BaseVertices()
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        return new List<Vector3>
        {
            new Vector3(-1f, t, 0f).normalized, new Vector3(1f, t, 0f).normalized,
            new Vector3(-1f, -t, 0f).normalized, new Vector3(1f, -t, 0f).normalized,
            new Vector3(0f, -1f, t).normalized, new Vector3(0f, 1f, t).normalized,
            new Vector3(0f, -1f, -t).normalized, new Vector3(0f, 1f, -t).normalized,
            new Vector3(t, 0f, -1f).normalized, new Vector3(t, 0f, 1f).normalized,
            new Vector3(-t, 0f, -1f).normalized, new Vector3(-t, 0f, 1f).normalized
        };
    }

    private static List<int> Subdivide(List<Vector3> verts, List<int> tris)
    {
        var mid = new Dictionary<long, int>();
        var next = new List<int>(tris.Count * 4);
        for (int i = 0; i < tris.Count; i += 3)
        {
            int a = tris[i];
            int b = tris[i + 1];
            int c = tris[i + 2];
            int ab = Midpoint(verts, mid, a, b);
            int bc = Midpoint(verts, mid, b, c);
            int ca = Midpoint(verts, mid, c, a);
            next.Add(a); next.Add(ab); next.Add(ca);
            next.Add(b); next.Add(bc); next.Add(ab);
            next.Add(c); next.Add(ca); next.Add(bc);
            next.Add(ab); next.Add(bc); next.Add(ca);
        }
        return next;
    }

    private static int Midpoint(List<Vector3> verts, Dictionary<long, int> mid, int a, int b)
    {
        int lo = a < b ? a : b;
        int hi = a < b ? b : a;
        long key = ((long)lo << 32) | (uint)hi;
        if (mid.TryGetValue(key, out int found)) return found;
        verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
        int index = verts.Count - 1;
        mid[key] = index;
        return index;
    }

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
