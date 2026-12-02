using UnityEngine;

/// <summary>Which look to use. Pick one on the PlanetMod component, then right-click the component > "Apply Preset".</summary>
public enum PlanetModPreset
{
    /// <summary>Desolate robot world (the default). Broken power grid, green toxic haze, smoke, storms, junk in orbit.</summary>
    DesolateRobotWorld,
    /// <summary>A living, healthy world. A first draft: a steady glowing grid, thin pale clouds, aurora, tidy satellites. Tune to taste.</summary>
    LivingWorld,
}

public static class PlanetModPresets
{
    public static void Apply(PlanetMod mod, PlanetModPreset preset)
    {
        // Every settings class defaults to the desolate robot-world look, so a fresh copy IS that preset.
        mod.city = new PlanetModCitySettings();
        mod.beacons = new PlanetModBeaconSettings();
        mod.storms = new PlanetModStormSettings();
        mod.haze = new PlanetModHazeSettings();
        mod.smoke = new PlanetModSmokeSettings();
        mod.debris = new PlanetModDebrisSettings();
        mod.meteors = new PlanetModMeteorSettings();
        mod.aurora = new PlanetModAuroraSettings();

        if (preset == PlanetModPreset.LivingWorld) LivingWorld(mod);
    }

    private static void LivingWorld(PlanetMod mod)
    {
        // healthy, steady city grid
        PlanetModCitySettings c = mod.city;
        c.lightCount = 420;
        c.cityCount = 12;
        c.warmColor = new Color(1f, 0.86f, 0.55f, 1f);
        c.coolColor = new Color(0.8f, 0.92f, 1f, 1f);
        c.coolFraction = 0.35f;
        c.flickerAmount = 0.04f;
        c.blackoutInterval = new Vector2(9999f, 9999f);
        c.brightness = 1.2f;

        // a couple of friendly green beacons, no searchlight
        PlanetModBeaconSettings b = mod.beacons;
        b.beaconCount = 3;
        b.beaconColor = new Color(0.35f, 1f, 0.55f, 1f);
        b.blinkPeriod = new Vector2(3f, 5f);
        b.searchlight = false;

        // gentle weather
        PlanetModStormSettings st = mod.storms;
        st.stormCells = 2;
        st.flashInterval = new Vector2(6f, 20f);
        st.thunderVolume = 0.4f;
        st.lightStrength = 2f;

        // thin, pale clouds
        PlanetModHazeSettings h = mod.haze;
        h.color = new Color(0.85f, 0.92f, 1f, 1f);
        h.opacity = 0.32f;
        h.coverage = 0.4f;
        h.extraSpin = 0.5f;
        h.nightBrightness = 0.3f;

        // a few thin, pale steam columns
        PlanetModSmokeSettings sm = mod.smoke;
        sm.plumeCount = 3;
        sm.baseColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        sm.topColor = new Color(0.85f, 0.85f, 0.88f, 1f);
        sm.opacity = 0.35f;

        // tidy satellites, little junk
        PlanetModDebrisSettings d = mod.debris;
        d.count = 9;
        d.shapeWeights = new Vector4(2.5f, 1f, 0.2f, 0.2f);
        d.blinkColorA = new Color(0.3f, 1f, 0.5f, 1f);
        d.blinkColorB = new Color(1f, 1f, 1f, 1f);
        d.metalA = new Color(0.62f, 0.64f, 0.68f, 1f);
        d.metalB = new Color(0.55f, 0.5f, 0.4f, 1f);
        d.metalC = new Color(0.4f, 0.42f, 0.46f, 1f);

        // rare shooting stars
        PlanetModMeteorSettings m = mod.meteors;
        m.interval = new Vector2(12f, 28f);
        m.maxCraters = 3;
        m.craterFadeSeconds = 25f;

        // aurora: classic green-blue
        PlanetModAuroraSettings a = mod.aurora;
        a.lowColor = new Color(0.2f, 1f, 0.55f, 1f);
        a.highColor = new Color(0.3f, 0.55f, 1f, 1f);
        a.brightness = 0.8f;
    }
}
