// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>3D value noise. It follows the point in space, so a sphere has no UV seam and no pinched pole.</summary>
public static class PlanetNoise
{
    public static float Value(Vector3 p)
    {
        int x = Mathf.FloorToInt(p.x);
        int y = Mathf.FloorToInt(p.y);
        int z = Mathf.FloorToInt(p.z);
        float tx = Fade(p.x - x);
        float ty = Fade(p.y - y);
        float tz = Fade(p.z - z);

        float x0 = Mathf.Lerp(Hash(x, y, z), Hash(x + 1, y, z), tx);
        float x1 = Mathf.Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), tx);
        float x2 = Mathf.Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), tx);
        float x3 = Mathf.Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), tx);
        return Mathf.Lerp(Mathf.Lerp(x0, x1, ty), Mathf.Lerp(x2, x3, ty), tz);
    }

    public static float Fbm(Vector3 p, int octaves)
    {
        float sum = 0f;
        float amplitude = 1f;
        float total = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amplitude * Value(p);
            total += amplitude;
            amplitude *= 0.5f;
            p = p * 2f + new Vector3(19.1f, 7.7f, 3.3f);
        }
        return total > 0f ? sum / total : 0f;
    }

    /// <summary>0 on flat noise, 1 on the sharp ridges. Useful for mountain chains.</summary>
    public static float Ridged(Vector3 p, int octaves)
    {
        float sum = 0f;
        float amplitude = 1f;
        float total = 0f;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - Mathf.Abs(Value(p) * 2f - 1f);
            sum += amplitude * n * n;
            total += amplitude;
            amplitude *= 0.5f;
            p = p * 2.1f + new Vector3(4.2f, 11.6f, 8.9f);
        }
        return total > 0f ? sum / total : 0f;
    }

    private static float Fade(float t) => t * t * (3f - 2f * t);

    private static float Hash(int x, int y, int z)
    {
        int n = x * 374761393 + y * 668265263 + z * 2147001325;
        n = (n ^ (n >> 13)) * 1274126177;
        n ^= n >> 16;
        return (n & 0xFFFFFF) / (float)0xFFFFFF;
    }
}
