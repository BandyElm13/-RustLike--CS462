// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// A saved planet: which biomes mix, how rough the ground is, and the water colors.
/// Create one from the inspector with Create Preset, or from Assets > Create > RustLike > Planet Preset.
/// </summary>
[CreateAssetMenu(fileName = "PlanetPreset", menuName = "RustLike/Planet Preset")]
public class PlanetWorldPreset : ScriptableObject
{
    [Tooltip("Biome assets. Used when this list has one. Otherwise the inline biomes below are used.")]
    public PlanetBiome[] biomeAssets;

    [Tooltip("Biomes stored on this preset. Forests, beaches, rock, and the rest.")]
    public PlanetBiomeSettings[] biomes;

    [Header("Terrain")]
    [Tooltip("Broad land and ocean. Fraction of the planet radius.")]
    public float continentStrength = 0.045f;
    [Tooltip("Mountain ridges. Fraction of the planet radius.")]
    public float ridgeStrength = 0.028f;
    [Tooltip("Small bumps. Fraction of the planet radius.")]
    public float detailStrength = 0.008f;
    [Tooltip("How wide the flat sand is, as a fraction of the radius.")]
    public float beachWidth = 0.015f;
    [Tooltip("Water radius as a fraction of the planet radius. 1 is the middle of the hills.")]
    public float seaLevel = 1f;

    [Header("Water")]
    public Color shallowColor = new Color(0.20f, 0.55f, 0.62f, 0.78f);
    public Color deepColor = new Color(0.03f, 0.16f, 0.32f, 0.92f);
    public Color foamColor = new Color(0.85f, 0.92f, 0.95f, 1f);

    [Header("Behavior")]
    public float gravity = 20f;
    public bool water = true;

    public PlanetBiomeSettings[] ResolvedBiomes()
    {
        if (biomeAssets != null && biomeAssets.Length > 0)
        {
            int count = 0;
            for (int i = 0; i < biomeAssets.Length; i++)
                if (biomeAssets[i] != null && biomeAssets[i].settings != null) count++;
            if (count > 0)
            {
                PlanetBiomeSettings[] fromAssets = new PlanetBiomeSettings[count];
                int n = 0;
                for (int i = 0; i < biomeAssets.Length; i++)
                    if (biomeAssets[i] != null && biomeAssets[i].settings != null)
                        fromAssets[n++] = biomeAssets[i].settings;
                return fromAssets;
            }
        }
        return biomes;
    }
}
