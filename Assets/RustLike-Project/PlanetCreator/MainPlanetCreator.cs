// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Drop this on a sphere. Pick an environment or a preset, then press Build Planet.
/// The mesh is built in code, so the planet does not come from Blender.
///
/// Leave the transform scale at 1 and use Radius for the size.
/// A walkable planet needs Gravity and a solid collider, and it should not have a Rigidbody.
/// Add Planet Swim to the player and Planet Buoyancy to crates.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("RustLike/Main Planet Creator")]
public class MainPlanetCreator : MonoBehaviour
{
    private const string WaterChildName = "Planet Water";
    private const string LodChildName = "Planet LOD";

    [Header("Shape")]
    [Tooltip("Radius in this object's local units. Leave the transform scale at 1 so this number is the real size.")]
    [Min(0.5f)] public float radius = 100f;
    [Tooltip("Icosphere subdivisions. 2 is coarse, 4 is a good planet, 6 is heavy.")]
    [Range(2, 6)] public int detail = 4;
    [Tooltip("Change this, or press Randomize Seed, to get a different landscape.")]
    public int seed = 1;
    [Tooltip("Rebuild the ground in the Scene view while you edit. Props update when you press Build Planet.")]
    public bool liveUpdate;
    [Tooltip("A second, coarser mesh for when the planet is small on screen. The collider always uses the full mesh.")]
    public bool useLod;

    [HideInInspector] public int latitude = 48;
    [HideInInspector] public int longitude = 48;
    [HideInInspector] public float terrainHeight = 0.05f;

    [Header("Look")]
    [Tooltip("Built-in biome mix used when Preset is empty.")]
    public PlanetEnvironment environment = PlanetEnvironment.Life;
    [Tooltip("Optional saved biomes, hill sizes, and water colors. Wins over Environment when assigned.")]
    public PlanetWorldPreset preset;
    [Tooltip("Starting gravity, spin, and water. Press Apply Preset to copy it into the fields.")]
    public PlanetReality reality = PlanetReality.Earthlike;

    [Header("Terrain")]
    [Tooltip("Broad continents and oceans, as a fraction of the radius.")]
    [Range(0f, 0.2f)] public float continentStrength = 0.045f;
    [Tooltip("Mountain ridges, as a fraction of the radius.")]
    [Range(0f, 0.2f)] public float ridgeStrength = 0.028f;
    [Tooltip("Small bumps, as a fraction of the radius.")]
    [Range(0f, 0.1f)] public float detailStrength = 0.008f;
    [Tooltip("How wide the flat sand is, as a fraction of the radius.")]
    [Range(0f, 0.08f)] public float beachWidth = 0.015f;
    [Tooltip("Trees, rocks, and bushes from the biomes. Turn off for a bare planet.")]
    public bool scatterProps = true;

    [Header("Water")]
    public bool water = true;
    [Tooltip("Water shell radius, as a fraction of the planet radius. 1 sits at the middle of the hills.")]
    [Range(0.5f, 1.3f)] public float seaLevel = 1f;
    [Tooltip("On: water uses the environment color. Off: water uses the colors below.")]
    public bool useEnvironmentWater = true;
    public Color waterColor = new Color(0.12f, 0.38f, 0.75f, 0.80f);
    [Tooltip("Color where the water is thin, near beaches.")]
    public Color shallowColor = new Color(0.20f, 0.55f, 0.62f, 0.78f);
    [Tooltip("Color where the water is deep.")]
    public Color deepColor = new Color(0.03f, 0.16f, 0.32f, 0.92f);
    public Color foamColor = new Color(0.85f, 0.92f, 0.95f, 1f);
    [Tooltip("How far the waves move, in local units.")]
    [Min(0f)] public float waveHeight = 0.4f;
    [Tooltip("How fast the waves move.")]
    [Min(0f)] public float waveSpeed = 1f;

    [Header("Behaviors")]
    [Tooltip("Pulls Gravity Body objects toward this planet's center.")]
    public bool useGravity = true;
    [Tooltip("Same units as Gravity Attractor. About 20 feels like the robot planet.")]
    [Min(0f)] public float gravity = 20f;
    [Tooltip("Spin while the game is playing. Skipped when this object already has Planet Axis Spin.")]
    public bool spin = true;
    [Tooltip("Degrees per second around this object's up axis.")]
    public float spinDegreesPerSecond = 2f;
    [Tooltip("A collider on the hills so the player can walk. Water is visual only.")]
    public bool solidCollider = true;

    /// <summary>Biomes the next build will paint and scatter. Preset wins when it has any.</summary>
    public PlanetBiomeSettings[] ActiveBiomes()
    {
        if (preset != null)
        {
            PlanetBiomeSettings[] fromPreset = preset.ResolvedBiomes();
            if (fromPreset != null && fromPreset.Length > 0) return fromPreset;
        }
        return PlanetRealityProfile.Biomes(environment);
    }

    [ContextMenu("Apply Preset")]
    public void ApplyPreset()
    {
        if (preset != null)
        {
            continentStrength = preset.continentStrength;
            ridgeStrength = preset.ridgeStrength;
            detailStrength = preset.detailStrength;
            beachWidth = preset.beachWidth;
            seaLevel = preset.seaLevel;
            water = preset.water;
            gravity = preset.gravity;
            shallowColor = preset.shallowColor;
            deepColor = preset.deepColor;
            foamColor = preset.foamColor;
            waterColor = preset.shallowColor;
            useEnvironmentWater = false;
            terrainHeight = continentStrength + ridgeStrength;
            return;
        }

        PlanetRealityProfile profile = PlanetRealityProfile.For(reality);
        PlanetPalette palette = PlanetPalette.For(environment);
        gravity = profile.Gravity;
        spinDegreesPerSecond = profile.SpinDegreesPerSecond;
        spin = !Mathf.Approximately(profile.SpinDegreesPerSecond, 0f);
        terrainHeight = profile.TerrainHeight;
        continentStrength = profile.TerrainHeight * 0.55f;
        ridgeStrength = profile.TerrainHeight * 0.35f;
        detailStrength = profile.TerrainHeight * 0.10f;
        seaLevel = profile.SeaLevel;
        water = profile.Water;
        waterColor = palette.Water;
        shallowColor = palette.Water;
        deepColor = Color.Lerp(palette.Water, Color.black, 0.55f);
        deepColor.a = Mathf.Min(1f, palette.Water.a + 0.1f);
        foamColor = new Color(0.90f, 0.95f, 0.98f, 1f);
        useEnvironmentWater = true;
    }

    [ContextMenu("Build Planet")]
    public void Build() => Rebuild(true);

    /// <summary>Rebuild the mesh. Pass false to leave trees and rocks where they are.</summary>
    public void Rebuild(bool withProps)
    {
        radius = Mathf.Max(0.5f, radius);
        detail = Mathf.Clamp(detail, 2, 6);
        continentStrength = Mathf.Clamp(continentStrength, 0f, 0.2f);
        ridgeStrength = Mathf.Clamp(ridgeStrength, 0f, 0.2f);
        detailStrength = Mathf.Clamp(detailStrength, 0f, 0.1f);
        beachWidth = Mathf.Clamp(beachWidth, 0f, 0.08f);
        seaLevel = Mathf.Clamp(seaLevel, 0.5f, 1.3f);

        PlanetTerrainSettings settings = PlanetTerrainSettings.FromCreator(this);
        PlanetBiomeSettings[] biomes = ActiveBiomes();
        Mesh land = PlanetMeshBuilder.Land(settings, biomes, detail);

        MeshFilter filter = GetOrAdd<MeshFilter>();
        MeshRenderer renderer = GetOrAdd<MeshRenderer>();
        MeshCollider held = GetComponent<MeshCollider>();
        if (held != null) held.sharedMesh = null;
        ReplaceMesh(filter, land);
        ApplySurfaceMaterial(renderer);
        ApplyCollider(land);
        ApplyWater();
        ApplyInfo();
        ApplyGravity();
        ApplySpin();
        ApplyLod(settings, biomes, renderer);
        if (withProps) PlanetProps.Scatter(this, settings, biomes);
        PushPlanetModRadius(land);
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(gameObject);
#endif
    }

    private void OnValidate()
    {
        radius = Mathf.Max(0.5f, radius);
        detail = Mathf.Clamp(detail, 2, 6);
        continentStrength = Mathf.Clamp(continentStrength, 0f, 0.2f);
        ridgeStrength = Mathf.Clamp(ridgeStrength, 0f, 0.2f);
        detailStrength = Mathf.Clamp(detailStrength, 0f, 0.1f);
        beachWidth = Mathf.Clamp(beachWidth, 0f, 0.08f);
        seaLevel = Mathf.Clamp(seaLevel, 0.5f, 1.3f);
        gravity = Mathf.Max(0f, gravity);
        waveHeight = Mathf.Max(0f, waveHeight);
        waveSpeed = Mathf.Max(0f, waveSpeed);
    }

    private void ApplyCollider(Mesh land)
    {
        MeshCollider collider = GetComponent<MeshCollider>();
        if (!solidCollider)
        {
            if (collider != null) collider.enabled = false;
            return;
        }

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            if (collider != null) collider.enabled = false;
            Debug.LogWarning("Main Planet Creator left the collider off. A moving Rigidbody cannot use this hill mesh. Remove the Rigidbody on a walkable planet.", this);
            return;
        }

        if (collider == null) collider = GetOrAdd<MeshCollider>();
        collider.enabled = true;
        collider.convex = false;
        Physics.BakeMesh(land.GetInstanceID(), false);
        collider.sharedMesh = null;
        collider.sharedMesh = land;
    }

    private void ApplyWater()
    {
        Transform child = transform.Find(WaterChildName);
        if (!water)
        {
            if (child != null) child.gameObject.SetActive(false);
            return;
        }

        if (child == null)
        {
            GameObject created = new GameObject(WaterChildName);
            created.transform.SetParent(transform, false);
            child = created.transform;
        }

        child.gameObject.SetActive(true);
        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;

        MeshFilter filter = child.GetComponent<MeshFilter>();
        if (filter == null) filter = child.gameObject.AddComponent<MeshFilter>();
        MeshRenderer renderer = child.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = child.gameObject.AddComponent<MeshRenderer>();

        Mesh shell = PlanetMeshBuilder.Shell(radius * seaLevel, Mathf.Clamp(detail - 1, 2, 5));
        ReplaceMesh(filter, shell);
        ApplyWaterMaterial(renderer);
    }

    private void ApplyInfo()
    {
        PlanetInfo info = GetOrAdd<PlanetInfo>();
        info.radius = radius;
        info.seaRadius = radius * seaLevel;
        info.waveHeight = waveHeight;
        info.waveSpeed = waveSpeed;
        info.hasWater = water;
        info.PushWaterShader();
    }

    private void ApplyLod(PlanetTerrainSettings settings, PlanetBiomeSettings[] biomes, Renderer highRenderer)
    {
        Transform child = transform.Find(LodChildName);
        LODGroup group = GetComponent<LODGroup>();
        if (!useLod)
        {
            if (group != null) group.enabled = false;
            if (child != null) child.gameObject.SetActive(false);
            return;
        }

        if (child == null)
        {
            GameObject created = new GameObject(LodChildName);
            created.transform.SetParent(transform, false);
            child = created.transform;
        }

        child.gameObject.SetActive(true);
        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;

        MeshFilter filter = child.GetComponent<MeshFilter>();
        if (filter == null) filter = child.gameObject.AddComponent<MeshFilter>();
        MeshRenderer renderer = child.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = child.gameObject.AddComponent<MeshRenderer>();
        ReplaceMesh(filter, PlanetMeshBuilder.Land(settings, biomes, Mathf.Max(1, detail - 2)));
        ApplySurfaceMaterial(renderer);

        if (group == null) group = gameObject.AddComponent<LODGroup>();
        group.enabled = true;
        LOD[] lods =
        {
            new LOD(0.15f, new Renderer[] { highRenderer }),
            new LOD(0.02f, new Renderer[] { renderer })
        };
        group.SetLODs(lods);
        group.RecalculateBounds();
    }

    private void ApplyGravity()
    {
        GravityAttractor attractor = GetComponent<GravityAttractor>();
        if (!useGravity)
        {
            if (attractor != null) attractor.enabled = false;
            return;
        }

        if (attractor == null) attractor = GetOrAdd<GravityAttractor>();
        attractor.enabled = true;
        attractor.gravity = gravity;
    }

    private void ApplySpin()
    {
        if (GetComponent<PlanetAxisSpin>() != null)
        {
            PlanetSpin extra = GetComponent<PlanetSpin>();
            if (extra != null) extra.enabled = false;
            return;
        }

        PlanetSpin spinner = GetComponent<PlanetSpin>();
        if (!spin)
        {
            if (spinner != null) spinner.enabled = false;
            return;
        }

        if (spinner == null) spinner = GetOrAdd<PlanetSpin>();
        spinner.enabled = true;
        spinner.degreesPerSecond = spinDegreesPerSecond;
    }

    private void ApplySurfaceMaterial(Renderer renderer)
    {
        renderer.enabled = true;
        Material material = ReuseOrCreate(renderer, "PlanetCreator Surface", "RustLike/Planet Surface", "Universal Render Pipeline/Unlit");
        if (material == null) return;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        renderer.sharedMaterial = material;
    }

    private void ApplyWaterMaterial(Renderer renderer)
    {
        PlanetPalette palette = PlanetPalette.For(environment);
        Color shallow = useEnvironmentWater ? palette.Water : shallowColor;
        Color deep = useEnvironmentWater ? Color.Lerp(palette.Water, Color.black, 0.55f) : deepColor;
        Color foam = useEnvironmentWater ? new Color(0.90f, 0.95f, 0.98f, 1f) : foamColor;
        if (useEnvironmentWater) deep.a = Mathf.Min(1f, palette.Water.a + 0.1f);

        Material material = ReuseOrCreate(renderer, "PlanetCreator Water", "RustLike/Planet Water", "Universal Render Pipeline/Unlit");
        if (material == null) return;
        if (material.HasProperty("_Color")) material.SetColor("_Color", shallow);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", shallow);
        if (material.HasProperty("_Shallow")) material.SetColor("_Shallow", shallow);
        if (material.HasProperty("_Deep")) material.SetColor("_Deep", deep);
        if (material.HasProperty("_Foam")) material.SetColor("_Foam", foam);
        if (material.HasProperty("_WaveHeight")) material.SetFloat("_WaveHeight", waveHeight);
        if (material.HasProperty("_WaveSpeed")) material.SetFloat("_WaveSpeed", waveSpeed);
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void PushPlanetModRadius(Mesh land)
    {
#if UNITY_EDITOR
        PlanetMod mod = GetComponent<PlanetMod>();
        if (mod == null || land == null) return;
        Vector3 extents = land.bounds.extents;
        float localOuter = Mathf.Max(extents.x, Mathf.Max(extents.y, extents.z)) * 1.08f;
        float waterOuter = radius * seaLevel + waveHeight;
        localOuter = Mathf.Max(localOuter, waterOuter);
        Vector3 scale = transform.lossyScale;
        float worldOuter = Mathf.Max(
            localOuter * Mathf.Abs(scale.x),
            Mathf.Max(localOuter * Mathf.Abs(scale.y), localOuter * Mathf.Abs(scale.z)));

        UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(mod);
        UnityEditor.SerializedProperty prop = so.FindProperty("radiusOverride");
        if (prop == null) return;
        prop.floatValue = worldOuter;
        so.ApplyModifiedProperties();
#endif
    }

    private static Material ReuseOrCreate(Renderer renderer, string materialName, string shaderName, string fallbackShader)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null)
        {
            Debug.LogError("Planet creator could not find shader " + shaderName + ". Using " + fallbackShader + ".");
            shader = Shader.Find(fallbackShader);
        }
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");

        Material current = renderer.sharedMaterial;
        if (shader == null) return current;
        if (current != null && current.name == materialName && current.shader == shader) return current;

        Material created = new Material(shader);
        created.name = materialName;
        if (current != null && current.name == materialName)
            DestroyGeneratedMaterial(current);
        return created;
    }

    private static void ReplaceMesh(MeshFilter filter, Mesh next)
    {
        Mesh previous = filter.sharedMesh;
        filter.sharedMesh = next;
        DestroyGenerated(previous);
    }

    private static void DestroyGenerated(Mesh mesh)
    {
        if (mesh == null) return;
        if (mesh.name != PlanetMeshBuilder.LandName && mesh.name != PlanetMeshBuilder.WaterName) return;
#if UNITY_EDITOR
        if (UnityEditor.AssetDatabase.Contains(mesh)) return;
        if (!Application.isPlaying)
        {
            Object.DestroyImmediate(mesh);
            return;
        }
#endif
        Object.Destroy(mesh);
    }

    private static void DestroyGeneratedMaterial(Material material)
    {
        if (material == null) return;
        if (material.name != "PlanetCreator Surface" && material.name != "PlanetCreator Water") return;
#if UNITY_EDITOR
        if (UnityEditor.AssetDatabase.Contains(material)) return;
        if (!Application.isPlaying)
        {
            Object.DestroyImmediate(material);
            return;
        }
#endif
        Object.Destroy(material);
    }

    private T GetOrAdd<T>() where T : Component
    {
        T found = GetComponent<T>();
        if (found != null) return found;
        return gameObject.AddComponent<T>();
    }
}
