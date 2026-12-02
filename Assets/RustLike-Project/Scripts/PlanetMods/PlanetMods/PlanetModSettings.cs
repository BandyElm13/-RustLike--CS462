using UnityEngine;

// All the tuning fields for PlanetMod, one small class per effect.
// The defaults below ARE the desolate robot-world look (the PlanetMod default preset).
// Size fields written as "fraction of radius" are multiplied by the planet's radius at runtime,
// so the same numbers work on any planet size. Pick another preset on the PlanetMod component for a different planet.

[System.Serializable]
public class PlanetModCitySettings
{
    [Tooltip("Flickering city lights on/off.")]
    public bool enabled = true;
    [Tooltip("Total number of light dots (one cheap mesh, not real Lights). Capped at 1500.")]
    [Range(0, 1500)] public int lightCount = 520;
    [Tooltip("How many separate cities (regions that can black out together).")]
    [Range(1, 24)] public int cityCount = 10;
    [Tooltip("City size, fraction of planet radius.")]
    public float cityRadius = 0.11f;
    [Tooltip("Dot size, fraction of planet radius.")]
    public float lightSize = 0.0045f;
    [Tooltip("Share of dots that are lone outposts outside the cities (they never join a blackout).")]
    [Range(0f, 0.5f)] public float outpostFraction = 0.12f;
    [Tooltip("Cities stay this many degrees away from the poles.")]
    [Range(0f, 89f)] public float maxLatitude = 68f;
    public Color warmColor = new Color(1f, 0.62f, 0.25f, 1f);
    public Color coolColor = new Color(0.45f, 0.8f, 1f, 1f);
    [Range(0f, 1f)] public float coolFraction = 0.25f;
    [Tooltip("Overall brightness multiplier.")]
    public float brightness = 1.3f;
    [Tooltip("Share of dots that glitch and fail like a broken power grid. 0 = a healthy steady grid.")]
    [Range(0f, 1f)] public float flickerAmount = 0.35f;
    [Tooltip("Seconds between glitches for one failing dot (min, max).")]
    public Vector2 failureInterval = new Vector2(8f, 40f);
    [Tooltip("Seconds a failed dot stays dead (min, max).")]
    public Vector2 deadTime = new Vector2(3f, 18f);
    [Tooltip("Seconds between whole-region blackouts (min, max). Make both huge (9999) to turn blackouts off.")]
    public Vector2 blackoutInterval = new Vector2(25f, 60f);
    [Tooltip("Seconds a blacked-out region stays dark (min, max).")]
    public Vector2 blackoutDuration = new Vector2(6f, 14f);
    [Tooltip("Seconds for a region to slowly come back on after a blackout.")]
    public float blackoutRecoverSeconds = 8f;
    [Tooltip("How visible the dots are on the sunlit side (0 = only on the night side, 1 = always).")]
    [Range(0f, 1f)] public float daySideVisibility = 0.12f;
    [Tooltip("How often the dots are refreshed. 15 is plenty.")]
    [Range(4f, 40f)] public float updatesPerSecond = 15f;
}

[System.Serializable]
public class PlanetModBeaconSettings
{
    [Tooltip("Blinking warning beacons + rotating searchlight on/off.")]
    public bool enabled = true;
    [Range(0, 16)] public int beaconCount = 5;
    public Color beaconColor = new Color(1f, 0.12f, 0.08f, 1f);
    [Tooltip("Beacon glow size, fraction of planet radius.")]
    public float beaconSize = 0.022f;
    [Tooltip("Seconds per blink (min, max). Each beacon picks its own.")]
    public Vector2 blinkPeriod = new Vector2(2.2f, 4.2f);
    [Tooltip("Glow left over between blinks (0 = fully off).")]
    [Range(0f, 0.5f)] public float idleGlow = 0.05f;

    [Header("Searchlight")]
    public bool searchlight = true;
    [Tooltip("How fast the beam sweeps, degrees per second.")]
    public float sweepDegreesPerSecond = 28f;
    [Tooltip("Beam tilt above the horizon in degrees. Slightly negative = the beam lands on the ground.")]
    public float beamElevation = -1f;
    [Tooltip("Tower height, fraction of planet radius.")]
    public float towerHeight = 0.035f;
    [Tooltip("Longest the beam can be, fraction of planet radius.")]
    public float beamMaxLength = 0.45f;
    [Tooltip("Beam width at the far end, as a fraction of its length.")]
    public float beamSpread = 0.1f;
    public Color beamColor = new Color(1f, 0.93f, 0.7f, 1f);
    [Range(0f, 1f)] public float beamOpacity = 0.22f;
    [Tooltip("Light pool where the beam hits the ground, fraction of planet radius.")]
    public float poolSize = 0.05f;
    [Tooltip("Add one real spot light so the beam lights the terrain.")]
    public bool realLight = true;
    [Tooltip("Spot light strength (scaled by planet size automatically).")]
    public float lightStrength = 2f;
}

[System.Serializable]
public class PlanetModStormSettings
{
    [Tooltip("Lightning flashes + thunder on/off.")]
    public bool enabled = true;
    [Tooltip("Number of storm cells lightning can come from.")]
    [Range(1, 8)] public int stormCells = 3;
    [Tooltip("Storm cell size, fraction of planet radius.")]
    public float cellRadius = 0.25f;
    [Tooltip("Seconds between flashes (min, max).")]
    public Vector2 flashInterval = new Vector2(1.5f, 6f);
    [Tooltip("Cloud top height above the surface, fraction of planet radius.")]
    public float cloudHeight = 0.09f;
    public Color flashColor = new Color(0.7f, 0.82f, 1f, 1f);
    [Tooltip("Draw a jagged lightning bolt.")]
    public bool bolts = true;
    [Tooltip("Bolt thickness, fraction of planet radius.")]
    public float boltWidth = 0.004f;
    [Tooltip("Draw a big soft flash in the clouds.")]
    public bool cloudFlash = true;
    [Tooltip("Cloud flash size, fraction of planet radius.")]
    public float cloudFlashSize = 0.22f;
    [Tooltip("Probability a strike is on the side facing the camera.")]
    [Range(0f, 1f)] public float visibleSideBias = 0.8f;
    [Tooltip("Add one real light that flashes with each strike.")]
    public bool realLight = true;
    public float lightStrength = 3f;

    [Header("Thunder")]
    public bool thunder = true;
    [Range(0f, 1f)] public float thunderVolume = 0.55f;
    [Tooltip("Seconds between flash and thunder (min, max).")]
    public Vector2 thunderDelay = new Vector2(0.15f, 0.9f);
}

[System.Serializable]
public class PlanetModHazeSettings
{
    [Tooltip("Toxic haze shell on/off.")]
    public bool enabled = true;
    [Range(1, 2)] public int layers = 2;
    [Tooltip("Haze height above the surface, fraction of planet radius (inner layer, outer layer).")]
    public Vector2 heights = new Vector2(0.035f, 0.07f);
    [Tooltip("Haze colour. Sickly green by default; try rust (0.7, 0.35, 0.12).")]
    public Color color = new Color(0.45f, 0.65f, 0.18f, 1f);
    [Range(0f, 1f)] public float opacity = 0.5f;
    [Tooltip("How much of the sky the haze covers (0 = wisps, 1 = solid).")]
    [Range(0f, 1f)] public float coverage = 0.5f;
    [Tooltip("Haze drift in degrees per second, RELATIVE to the surface. The surface already spins, so 0.8 = a little faster than the planet.")]
    public float extraSpin = 0.8f;
    [Tooltip("Brightness on the planet's night side (0 = black, 1 = same as day).")]
    [Range(0f, 1f)] public float nightBrightness = 0.25f;
}

[System.Serializable]
public class PlanetModSmokeSettings
{
    [Tooltip("Smoke plumes on/off.")]
    public bool enabled = true;
    [Range(0, 16)] public int plumeCount = 6;
    [Tooltip("Plume height, fraction of planet radius.")]
    public float height = 0.12f;
    [Tooltip("Plume thickness at the top, fraction of planet radius.")]
    public float thickness = 0.012f;
    [Tooltip("Seconds a smoke puff lives (longer = taller, thinner-looking column).")]
    public float lifetime = 11f;
    [Tooltip("Puffs per second per plume.")]
    public float rate = 7f;
    [Tooltip("Sideways wind, fraction of planet radius per second.")]
    public float wind = 0.0035f;
    public Color baseColor = new Color(0.22f, 0.17f, 0.13f, 1f);
    public Color topColor = new Color(0.4f, 0.4f, 0.42f, 1f);
    [Range(0f, 1f)] public float opacity = 0.55f;
}

[System.Serializable]
public class PlanetModDebrisSettings
{
    [Tooltip("Orbiting junk on/off.")]
    public bool enabled = true;
    [Range(0, 40)] public int count = 14;
    [Tooltip("Orbit distance from the planet centre, in planet radii (min, max). Keep above the haze.")]
    public Vector2 orbitRadii = new Vector2(1.22f, 1.9f);
    [Tooltip("Piece size, fraction of planet radius (min, max).")]
    public Vector2 size = new Vector2(0.012f, 0.04f);
    [Tooltip("Orbit speed in degrees per second (min, max). Direction is random.")]
    public Vector2 orbitSpeed = new Vector2(0.25f, 1.1f);
    [Tooltip("Tumble speed in degrees per second (min, max).")]
    public Vector2 tumbleSpeed = new Vector2(4f, 28f);
    [Tooltip("Share of pieces with a blinking light.")]
    [Range(0f, 1f)] public float blinkFraction = 0.4f;
    [Tooltip("Blink glow size, fraction of planet radius.")]
    public float blinkSize = 0.014f;
    public Color blinkColorA = new Color(1f, 0.15f, 0.1f, 1f);
    public Color blinkColorB = new Color(0.3f, 1f, 0.45f, 1f);
    public Color blinkColorC = new Color(1f, 1f, 1f, 1f);
    [Tooltip("Colours of the metal (three variants are used).")]
    public Color metalA = new Color(0.34f, 0.35f, 0.38f, 1f);
    public Color metalB = new Color(0.45f, 0.28f, 0.18f, 1f);
    public Color metalC = new Color(0.22f, 0.24f, 0.27f, 1f);
    [Tooltip("Shape mix: relative weights for satellite, station module, junk pile, hull plate.")]
    public Vector4 shapeWeights = new Vector4(1f, 1f, 1.2f, 1f);
}

[System.Serializable]
public class PlanetModMeteorSettings
{
    [Tooltip("Meteor strikes on/off.")]
    public bool enabled = true;
    [Tooltip("Seconds between strikes (min, max).")]
    public Vector2 interval = new Vector2(5f, 12f);
    [Tooltip("Seconds a meteor takes to fall (min, max).")]
    public Vector2 fallTime = new Vector2(0.9f, 1.6f);
    [Tooltip("Streak length, fraction of planet radius.")]
    public float streakLength = 0.14f;
    [Tooltip("Streak width, fraction of planet radius.")]
    public float streakWidth = 0.005f;
    public Color streakColor = new Color(1f, 0.78f, 0.45f, 1f);
    [Tooltip("Impact flash size, fraction of planet radius.")]
    public float flashSize = 0.07f;
    [Tooltip("Impact flash length in seconds.")]
    public float flashSeconds = 0.4f;
    [Tooltip("Crater glow size, fraction of planet radius (min, max).")]
    public Vector2 craterSize = new Vector2(0.018f, 0.034f);
    [Tooltip("Seconds a crater glow takes to fade away.")]
    public float craterFadeSeconds = 45f;
    [Tooltip("Most craters glowing at once (the oldest is reused).")]
    [Range(1, 16)] public int maxCraters = 6;
    public Color craterColor = new Color(1f, 0.38f, 0.08f, 1f);
    [Tooltip("Sparks thrown up on impact.")]
    [Range(0, 60)] public int sparks = 22;
    [Tooltip("Probability a strike lands on the side facing the camera.")]
    [Range(0f, 1f)] public float visibleSideBias = 0.8f;
    [Tooltip("Add one real light that flashes on impact.")]
    public bool realLight = true;
    public float lightStrength = 2f;
}

[System.Serializable]
public class PlanetModAuroraSettings
{
    [Tooltip("Polar aurora on/off.")]
    public bool enabled = true;
    public bool northPole = true;
    public bool southPole = true;
    [Tooltip("Aurora ring latitude in degrees (90 = at the pole).")]
    [Range(30f, 85f)] public float latitude = 68f;
    [Tooltip("Height of the curtains, fraction of planet radius (bottom, top).")]
    public Vector2 heights = new Vector2(0.02f, 0.115f);
    public Color lowColor = new Color(0.25f, 1f, 0.45f, 1f);
    public Color highColor = new Color(0.65f, 0.25f, 1f, 1f);
    [Range(0f, 2f)] public float brightness = 0.9f;
    [Tooltip("How fast the ripples travel.")]
    public float rippleSpeed = 0.6f;
    [Tooltip("Degrees the ring waves in and out.")]
    public float wobble = 3f;
    [Tooltip("How visible it is on the sunlit side (0 = night only).")]
    [Range(0f, 1f)] public float daySideVisibility = 0.35f;
    [Range(8f, 40f)] public float updatesPerSecond = 20f;
}
