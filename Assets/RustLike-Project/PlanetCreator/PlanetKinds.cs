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

    /// <summary>Built-in mix of beaches, plains, forest, desert, rock, and peaks. A preset asset replaces this.</summary>
    public static PlanetBiomeSettings[] Biomes(PlanetEnvironment environment)
    {
        switch (environment)
        {
            case PlanetEnvironment.Robot: return Robot();
            case PlanetEnvironment.Alien: return Alien();
            case PlanetEnvironment.Ice: return Ice();
            case PlanetEnvironment.Volcanic: return Volcanic();
            case PlanetEnvironment.Rock: return Rock();
            default: return Life();
        }
    }

    private static PlanetPropRule Trees(int count) => new PlanetPropRule { shape = PlanetPropShape.Tree, count = count, minScale = 0.7f, maxScale = 1.4f };
    private static PlanetPropRule Rocks(int count) => new PlanetPropRule { shape = PlanetPropShape.Rock, count = count, minScale = 0.5f, maxScale = 1.8f };
    private static PlanetPropRule Bushes(int count) => new PlanetPropRule { shape = PlanetPropShape.Bush, count = count, minScale = 0.5f, maxScale = 1.2f };

    private static PlanetBiomeSettings[] Life()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Beach", color = new Color(0.76f, 0.70f, 0.45f), elevationMin = 0f, elevationMax = 0.12f, slopeMin = 0f, slopeMax = 22f, props = new[] { Bushes(20), Rocks(12) } },
            new PlanetBiomeSettings { biomeName = "Plains", color = new Color(0.36f, 0.62f, 0.28f), elevationMin = 0.06f, elevationMax = 0.38f, slopeMin = 0f, slopeMax = 18f },
            new PlanetBiomeSettings { biomeName = "Forest", color = new Color(0.12f, 0.38f, 0.16f), elevationMin = 0.10f, elevationMax = 0.55f, slopeMin = 0f, slopeMax = 26f, latitudeMin = 0.12f, latitudeMax = 0.8f, props = new[] { Trees(70), Bushes(30) } },
            new PlanetBiomeSettings { biomeName = "Desert", color = new Color(0.72f, 0.58f, 0.32f), elevationMin = 0.02f, elevationMax = 0.42f, slopeMin = 0f, slopeMax = 20f, latitudeMin = 0f, latitudeMax = 0.28f, props = new[] { Rocks(16) } },
            new PlanetBiomeSettings { biomeName = "Rock", color = new Color(0.42f, 0.40f, 0.36f), elevationMin = 0.08f, elevationMax = 1f, slopeMin = 28f, slopeMax = 90f, weight = 1.4f, props = new[] { Rocks(36) } },
            new PlanetBiomeSettings { biomeName = "Snow", color = new Color(0.92f, 0.95f, 0.98f), elevationMin = 0.72f, elevationMax = 1f, slopeMin = 0f, slopeMax = 42f, latitudeMin = 0.25f, latitudeMax = 1f }
        };
    }

    private static PlanetBiomeSettings[] Robot()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Sump", color = new Color(0.28f, 0.32f, 0.22f), elevationMin = 0f, elevationMax = 0.14f, slopeMax = 24f },
            new PlanetBiomeSettings { biomeName = "Rust flats", color = new Color(0.55f, 0.28f, 0.16f), elevationMin = 0.06f, elevationMax = 0.5f, slopeMax = 22f, props = new[] { Rocks(28) } },
            new PlanetBiomeSettings { biomeName = "Ash", color = new Color(0.40f, 0.38f, 0.36f), elevationMin = 0.4f, elevationMax = 1f, slopeMax = 40f },
            new PlanetBiomeSettings { biomeName = "Scrap cliffs", color = new Color(0.22f, 0.20f, 0.18f), elevationMin = 0.1f, elevationMax = 1f, slopeMin = 30f, slopeMax = 90f, weight = 1.4f, props = new[] { Rocks(30) } }
        };
    }

    private static PlanetBiomeSettings[] Alien()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Shoal", color = new Color(0.55f, 0.32f, 0.62f), elevationMin = 0f, elevationMax = 0.14f, slopeMax = 24f, props = new[] { Bushes(18) } },
            new PlanetBiomeSettings { biomeName = "Violet plains", color = new Color(0.32f, 0.14f, 0.55f), elevationMin = 0.08f, elevationMax = 0.45f, slopeMax = 20f },
            new PlanetBiomeSettings { biomeName = "Spines", color = new Color(0.15f, 0.55f, 0.42f), elevationMin = 0.15f, elevationMax = 0.6f, latitudeMin = 0.2f, latitudeMax = 0.9f, slopeMax = 30f, props = new[] { Trees(40) } },
            new PlanetBiomeSettings { biomeName = "Crystal", color = new Color(0.75f, 0.86f, 0.45f), elevationMin = 0.55f, elevationMax = 1f, slopeMax = 50f },
            new PlanetBiomeSettings { biomeName = "Cliff", color = new Color(0.25f, 0.12f, 0.35f), slopeMin = 32f, slopeMax = 90f, elevationMin = 0.05f, elevationMax = 1f, weight = 1.3f, props = new[] { Rocks(24) } }
        };
    }

    private static PlanetBiomeSettings[] Ice()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Ice shore", color = new Color(0.70f, 0.82f, 0.90f), elevationMin = 0f, elevationMax = 0.16f, slopeMax = 20f },
            new PlanetBiomeSettings { biomeName = "Snowfield", color = new Color(0.90f, 0.94f, 0.97f), elevationMin = 0.08f, elevationMax = 0.7f, slopeMax = 24f },
            new PlanetBiomeSettings { biomeName = "Glacier", color = new Color(0.62f, 0.78f, 0.88f), elevationMin = 0.45f, elevationMax = 1f, latitudeMin = 0.35f, latitudeMax = 1f },
            new PlanetBiomeSettings { biomeName = "Ice cliff", color = new Color(0.45f, 0.55f, 0.62f), slopeMin = 28f, slopeMax = 90f, elevationMin = 0.05f, elevationMax = 1f, weight = 1.3f, props = new[] { Rocks(18) } }
        };
    }

    private static PlanetBiomeSettings[] Volcanic()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Lava shore", color = new Color(0.45f, 0.12f, 0.05f), elevationMin = 0f, elevationMax = 0.14f, slopeMax = 24f },
            new PlanetBiomeSettings { biomeName = "Basalt", color = new Color(0.14f, 0.08f, 0.08f), elevationMin = 0.06f, elevationMax = 0.6f, slopeMax = 26f, props = new[] { Rocks(30) } },
            new PlanetBiomeSettings { biomeName = "Magma", color = new Color(0.95f, 0.28f, 0.05f), elevationMin = 0.5f, elevationMax = 1f, slopeMax = 50f },
            new PlanetBiomeSettings { biomeName = "Caldera", color = new Color(0.20f, 0.08f, 0.06f), slopeMin = 30f, slopeMax = 90f, elevationMin = 0.05f, elevationMax = 1f, weight = 1.4f, props = new[] { Rocks(22) } }
        };
    }

    private static PlanetBiomeSettings[] Rock()
    {
        return new[]
        {
            new PlanetBiomeSettings { biomeName = "Gravel shore", color = new Color(0.55f, 0.48f, 0.38f), elevationMin = 0f, elevationMax = 0.14f, slopeMax = 22f },
            new PlanetBiomeSettings { biomeName = "Canyon", color = new Color(0.48f, 0.32f, 0.22f), elevationMin = 0.05f, elevationMax = 0.45f, slopeMin = 8f, slopeMax = 40f, props = new[] { Rocks(24) } },
            new PlanetBiomeSettings { biomeName = "Stone", color = new Color(0.42f, 0.40f, 0.36f), elevationMin = 0.2f, elevationMax = 1f, slopeMax = 35f },
            new PlanetBiomeSettings { biomeName = "Cliff", color = new Color(0.32f, 0.30f, 0.28f), slopeMin = 32f, slopeMax = 90f, elevationMin = 0.05f, elevationMax = 1f, weight = 1.4f, props = new[] { Rocks(40) } }
        };
    }
}
