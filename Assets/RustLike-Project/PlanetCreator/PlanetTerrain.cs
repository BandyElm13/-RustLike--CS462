// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>Numbers shared by the land mesh and the prop scatter so both hit the same height.</summary>
public struct PlanetTerrainSettings
{
    public float Radius;
    public float SeaLevel;
    public int Seed;
    public float ContinentStrength;
    public float RidgeStrength;
    public float DetailStrength;
    public float BeachWidth;
    public Vector3 Axis;

    public float SeaRadius => Radius * SeaLevel;
    public float Amplitude => Mathf.Max(0.001f, ContinentStrength + RidgeStrength + DetailStrength);

    public static PlanetTerrainSettings FromCreator(MainPlanetCreator creator)
    {
        return new PlanetTerrainSettings
        {
            Radius = creator.radius,
            SeaLevel = creator.seaLevel,
            Seed = creator.seed,
            ContinentStrength = creator.continentStrength,
            RidgeStrength = creator.ridgeStrength,
            DetailStrength = creator.detailStrength,
            BeachWidth = creator.beachWidth,
            Axis = Vector3.up
        };
    }
}

/// <summary>Height of the ground along a direction. Direction does not need to be normalized.</summary>
public static class PlanetTerrain
{
    public static float RadiusAt(Vector3 direction, PlanetTerrainSettings settings)
    {
        Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
        Vector3 seed = new Vector3(settings.Seed * 0.17f, settings.Seed * 0.31f, settings.Seed * 0.13f);
        Vector3 p = dir * 1.7f + seed;

        float continent = PlanetNoise.Fbm(p, 5) * 2f - 1f;
        float ridge = PlanetNoise.Ridged(p * 2.2f, 4);
        float detail = PlanetNoise.Fbm(p * 5.5f, 3) * 2f - 1f;
        float displacement = continent * settings.ContinentStrength
            + ridge * settings.RidgeStrength
            + detail * settings.DetailStrength;

        float radius = settings.Radius * (1f + displacement);
        float sea = settings.SeaRadius;
        float above = radius - sea;
        float beach = Mathf.Max(0.0001f, settings.BeachWidth * settings.Radius);
        if (above > 0f && above < beach)
        {
            float t = above / beach;
            t = t * t * (3f - 2f * t);
            radius = Mathf.Lerp(sea + beach * 0.08f, radius, t);
        }
        return Mathf.Max(settings.Radius * 0.25f, radius);
    }

    public static float SlopeDegrees(Vector3 direction, PlanetTerrainSettings settings)
    {
        Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
        Vector3 tangent = Vector3.Cross(dir, settings.Axis.sqrMagnitude > 0.01f ? settings.Axis : Vector3.up);
        if (tangent.sqrMagnitude < 0.0001f) tangent = Vector3.Cross(dir, Vector3.right);
        tangent.Normalize();
        float step = 0.02f;
        float here = RadiusAt(dir, settings);
        float over = RadiusAt((dir + tangent * step).normalized, settings);
        float rise = over - here;
        float run = here * step;
        return Mathf.Atan2(Mathf.Abs(rise), Mathf.Max(0.0001f, run)) * Mathf.Rad2Deg;
    }

    public static float Elevation(float radiusAt, PlanetTerrainSettings settings)
    {
        float span = settings.Radius * settings.Amplitude;
        return Mathf.Clamp01((radiusAt - settings.SeaRadius) / span);
    }

    public static float Latitude(Vector3 direction, PlanetTerrainSettings settings)
    {
        Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
        Vector3 axis = settings.Axis.sqrMagnitude > 0.01f ? settings.Axis.normalized : Vector3.up;
        return Mathf.Abs(Vector3.Dot(dir, axis));
    }
}
