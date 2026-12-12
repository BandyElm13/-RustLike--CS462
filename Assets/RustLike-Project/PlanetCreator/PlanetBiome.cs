// This file was written or refactored with the assistance of AI coding tools
using System;
using UnityEngine;

public enum PlanetPropShape
{
    Rock,
    Tree,
    Bush
}

/// <summary>One mixable ground type. Elevation 0 is sea level, 1 is the tallest hill. Latitude 0 is the equator, 1 is a pole.</summary>
[Serializable]
public class PlanetBiomeSettings
{
    public string biomeName = "Land";
    public Color color = new Color(0.30f, 0.55f, 0.25f, 1f);

    [Range(0f, 1f)] public float elevationMin;
    [Range(0f, 1f)] public float elevationMax = 1f;
    [Tooltip("Degrees off flat ground. 0 is a plain, 90 is a cliff.")]
    public float slopeMin;
    public float slopeMax = 40f;
    [Range(0f, 1f)] public float latitudeMin;
    [Range(0f, 1f)] public float latitudeMax = 1f;
    public float weight = 1f;

    [Tooltip("Prefabs scattered where this biome wins. Empty prefab uses the simple shape.")]
    public PlanetPropRule[] props;
}

[Serializable]
public class PlanetPropRule
{
    [Tooltip("Empty uses Shape (a small generated rock, tree, or bush).")]
    public GameObject prefab;
    public PlanetPropShape shape = PlanetPropShape.Rock;
    [Min(0)] public int count = 24;
    public float minScale = 0.8f;
    public float maxScale = 1.5f;
    [Tooltip("On: this prop may stand below sea level.")]
    public bool aquatic;
}

/// <summary>One biome you can drop into a planet preset.</summary>
[CreateAssetMenu(fileName = "Biome", menuName = "RustLike/Planet Biome")]
public class PlanetBiome : ScriptableObject
{
    public PlanetBiomeSettings settings = new PlanetBiomeSettings();
}

/// <summary>Shared biome test. The mesh colors and the prop scatter use this, so they agree.</summary>
public static class PlanetBiomeMath
{
    public static float Mask(float value, float min, float max, float fade)
    {
        float enter = Mathf.SmoothStep(min - fade, min + fade, value);
        float exit = 1f - Mathf.SmoothStep(max - fade, max + fade, value);
        return Mathf.Clamp01(enter * exit);
    }

    public static float Weight(PlanetBiomeSettings biome, float elevation, float slopeDegrees, float latitude)
    {
        if (biome == null) return 0f;
        float fadeElev = 0.05f;
        float fadeSlope = 5f;
        float fadeLat = 0.06f;
        return Mask(elevation, biome.elevationMin, biome.elevationMax, fadeElev)
            * Mask(slopeDegrees, biome.slopeMin, biome.slopeMax, fadeSlope)
            * Mask(latitude, biome.latitudeMin, biome.latitudeMax, fadeLat)
            * Mathf.Max(0f, biome.weight);
    }

    public static Color Blend(PlanetBiomeSettings[] biomes, float elevation, float slopeDegrees, float latitude)
    {
        Color sum = Color.black;
        float total = 0f;
        if (biomes == null) return new Color(0.4f, 0.4f, 0.4f);
        for (int i = 0; i < biomes.Length; i++)
        {
            float w = Weight(biomes[i], elevation, slopeDegrees, latitude);
            if (w <= 0f) continue;
            sum += biomes[i].color * w;
            total += w;
        }
        if (total < 0.001f) return biomes.Length > 0 && biomes[0] != null ? biomes[0].color : Color.gray;
        return sum / total;
    }

    public static int Best(PlanetBiomeSettings[] biomes, float elevation, float slopeDegrees, float latitude)
    {
        int best = -1;
        float score = 0f;
        if (biomes == null) return -1;
        for (int i = 0; i < biomes.Length; i++)
        {
            float w = Weight(biomes[i], elevation, slopeDegrees, latitude);
            if (w > score)
            {
                score = w;
                best = i;
            }
        }
        return score > 0.2f ? best : -1;
    }
}
