// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// What the planet looks like. Build Planet paints the ground and the default water from this.
/// </summary>
public enum PlanetEnvironment
{
    Robot,
    Alien,
    Rock,
    Ice,
    Volcanic,
    Life
}

/// <summary>
/// How the planet behaves before you tweak the sliders.
/// Apply Reality Preset copies these numbers into the creator.
/// </summary>
public enum PlanetReality
{
    Earthlike,
    LowGravity,
    Heavy,
    Dry,
    Ocean,
    Still
}

/// <summary>Ground and water colors for one environment.</summary>
public struct PlanetPalette
{
    public Color Shore;
    public Color Land;
    public Color Mountain;
    public Color Water;

    public static PlanetPalette For(PlanetEnvironment environment)
    {
        switch (environment)
        {
            case PlanetEnvironment.Robot:
                return new PlanetPalette
                {
                    Shore = new Color(0.45f, 0.32f, 0.22f),
                    Land = new Color(0.55f, 0.28f, 0.16f),
                    Mountain = new Color(0.35f, 0.32f, 0.30f),
                    Water = new Color(0.28f, 0.42f, 0.22f, 0.82f)
                };
            case PlanetEnvironment.Alien:
                return new PlanetPalette
                {
                    Shore = new Color(0.55f, 0.32f, 0.62f),
                    Land = new Color(0.32f, 0.14f, 0.55f),
                    Mountain = new Color(0.75f, 0.86f, 0.45f),
                    Water = new Color(0.15f, 0.85f, 0.70f, 0.78f)
                };
            case PlanetEnvironment.Ice:
                return new PlanetPalette
                {
                    Shore = new Color(0.70f, 0.82f, 0.90f),
                    Land = new Color(0.86f, 0.93f, 0.97f),
                    Mountain = new Color(0.96f, 0.98f, 1f),
                    Water = new Color(0.15f, 0.40f, 0.70f, 0.78f)
                };
            case PlanetEnvironment.Volcanic:
                return new PlanetPalette
                {
                    Shore = new Color(0.28f, 0.10f, 0.08f),
                    Land = new Color(0.16f, 0.08f, 0.08f),
                    Mountain = new Color(0.95f, 0.28f, 0.05f),
                    Water = new Color(0.90f, 0.22f, 0.04f, 0.88f)
                };
            case PlanetEnvironment.Life:
                return new PlanetPalette
                {
                    Shore = new Color(0.76f, 0.70f, 0.42f),
                    Land = new Color(0.22f, 0.55f, 0.20f),
                    Mountain = new Color(0.42f, 0.40f, 0.36f),
                    Water = new Color(0.12f, 0.38f, 0.75f, 0.80f)
                };
            default:
                return new PlanetPalette
                {
                    Shore = new Color(0.55f, 0.48f, 0.38f),
                    Land = new Color(0.42f, 0.38f, 0.34f),
                    Mountain = new Color(0.62f, 0.60f, 0.58f),
                    Water = new Color(0.20f, 0.38f, 0.55f, 0.80f)
                };
        }
    }
}

/// <summary>Starting gravity, spin, terrain, and water for one reality.</summary>
public struct PlanetRealityProfile
{
    public float Gravity;
    public float SpinDegreesPerSecond;
    public float TerrainHeight;
    public float SeaLevel;
    public bool Water;

    public static PlanetRealityProfile For(PlanetReality reality)
    {
        switch (reality)
        {
            case PlanetReality.LowGravity:
                return new PlanetRealityProfile
                {
                    Gravity = 6f,
                    SpinDegreesPerSecond = 1f,
                    TerrainHeight = 0.08f,
                    SeaLevel = 0.98f,
                    Water = true
                };
            case PlanetReality.Heavy:
                return new PlanetRealityProfile
                {
                    Gravity = 40f,
                    SpinDegreesPerSecond = 4f,
                    TerrainHeight = 0.03f,
                    SeaLevel = 1.02f,
                    Water = true
                };
            case PlanetReality.Dry:
                return new PlanetRealityProfile
                {
                    Gravity = 18f,
                    SpinDegreesPerSecond = 1f,
                    TerrainHeight = 0.07f,
                    SeaLevel = 1f,
                    Water = false
                };
            case PlanetReality.Ocean:
                return new PlanetRealityProfile
                {
                    Gravity = 16f,
                    SpinDegreesPerSecond = 1.5f,
                    TerrainHeight = 0.05f,
                    SeaLevel = 1.03f,
                    Water = true
                };
            case PlanetReality.Still:
                return new PlanetRealityProfile
                {
                    Gravity = 20f,
                    SpinDegreesPerSecond = 0f,
                    TerrainHeight = 0.05f,
                    SeaLevel = 1f,
                    Water = true
                };
            default:
                return new PlanetRealityProfile
                {
                    Gravity = 20f,
                    SpinDegreesPerSecond = 2f,
                    TerrainHeight = 0.05f,
                    SeaLevel = 1f,
                    Water = true
                };
        }
    }
}
