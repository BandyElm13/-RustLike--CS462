// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Drop this on a sphere. Pick an environment and a reality, then press Build Planet
/// in the inspector. The mesh is built in code, so the planet does not come from Blender.
///
/// Environment chooses the colors. Reality is a preset for gravity, spin, hills, and water.
/// Press Apply Reality Preset to copy that preset into the fields, then change anything you want.
/// Build Planet uses the fields as they are.
///
/// Walkable planets need Gravity and a solid collider, and they should not have a Rigidbody.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("RustLike/Main Planet Creator")]
public class MainPlanetCreator : MonoBehaviour
{
    private const string WaterChildName = "Planet Water";

    [Header("Shape")]
    [Tooltip("Radius in this object's local units. Leave the transform scale at 1 so this number is the real size.")]
    [Min(0.5f)] public float radius = 100f;
    [Tooltip("North-south detail. Higher is smoother and slower to build.")]
    [Range(8, 96)] public int latitude = 48;
    [Tooltip("East-west detail. Higher is smoother and slower to build.")]
    [Range(8, 96)] public int longitude = 48;
    [Tooltip("Hills, as a fraction of the radius. 0.05 is gentle. 0.1 is rough.")]
    [Range(0f, 0.4f)] public float terrainHeight = 0.05f;
    [Tooltip("Change this to get a different set of hills.")]
    public int seed = 1;

    [Header("Environment")]
    [Tooltip("Colors for the ground, and the water color when Use Environment Water is on.")]
    public PlanetEnvironment environment = PlanetEnvironment.Robot;

    [Header("Reality")]
    [Tooltip("Preset copied by Apply Reality Preset. Build Planet does not read this on its own.")]
    public PlanetReality reality = PlanetReality.Earthlike;

    [Header("Water")]
    public bool water = true;
    [Tooltip("Water shell radius, as a fraction of the planet radius. 1 sits at the middle of the hills.")]
    [Range(0.5f, 1.3f)] public float seaLevel = 1f;
    [Tooltip("On: water uses the environment color. Off: water uses Water Color.")]
    public bool useEnvironmentWater = true;
    public Color waterColor = new Color(0.28f, 0.42f, 0.22f, 0.82f);
    [Tooltip("How far the waves move, in local units.")]
    [Min(0f)] public float waveHeight = 0.4f;
    [Tooltip("How fast the waves move.")]
    [Min(0f)] public float waveSpeed = 1f;

    [Header("Behaviors")]
    [Tooltip("Pulls Gravity Body objects toward this planet's center.")]
    public bool useGravity = true;
    [Tooltip("Same units as Gravity Attractor. About 20 feels like the robot planet.")]
    [Min(0f)] public float gravity = 20f;
    [Tooltip("Spin while the game is playing.")]
    public bool spin = true;
    [Tooltip("Degrees per second around this object's up axis.")]
    public float spinDegreesPerSecond = 2f;
    [Tooltip("A collider on the hills so the player can walk. Water is visual only.")]
    public bool solidCollider = true;

    [ContextMenu("Apply Reality Preset")]
    public void ApplyPreset()
    {
        PlanetRealityProfile profile = PlanetRealityProfile.For(reality);
        PlanetPalette palette = PlanetPalette.For(environment);
        gravity = profile.Gravity;
        spinDegreesPerSecond = profile.SpinDegreesPerSecond;
        spin = !Mathf.Approximately(profile.SpinDegreesPerSecond, 0f);
        terrainHeight = profile.TerrainHeight;
        seaLevel = profile.SeaLevel;
        water = profile.Water;
        waterColor = palette.Water;
    }

    [ContextMenu("Build Planet")]
    public void Build()
    {
        radius = Mathf.Max(0.5f, radius);
        latitude = Mathf.Clamp(latitude, 8, 96);
        longitude = Mathf.Clamp(longitude, 8, 96);
        terrainHeight = Mathf.Clamp(terrainHeight, 0f, 0.4f);
        seaLevel = Mathf.Clamp(seaLevel, 0.5f, 1.3f);

        PlanetPalette palette = PlanetPalette.For(environment);
        Mesh land = PlanetMeshBuilder.Land(radius, latitude, longitude, terrainHeight, seaLevel, water, seed, palette);

        MeshFilter filter = GetOrAdd<MeshFilter>();
        MeshRenderer renderer = GetOrAdd<MeshRenderer>();
        // Drop the collider's hold on the old mesh before that mesh is deleted.
        MeshCollider held = GetComponent<MeshCollider>();
        if (held != null) held.sharedMesh = null;
        ReplaceMesh(filter, land);
        ApplySurfaceMaterial(renderer);

        ApplyCollider(land);
        ApplyWater(palette);
        ApplyGravity();
        ApplySpin();
    }

    private void OnValidate()
    {
        radius = Mathf.Max(0.5f, radius);
        latitude = Mathf.Clamp(latitude, 8, 96);
        longitude = Mathf.Clamp(longitude, 8, 96);
        terrainHeight = Mathf.Clamp(terrainHeight, 0f, 0.4f);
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
        // Cook the hull now so Unity does not warn that the collision data is missing.
        Physics.BakeMesh(land.GetInstanceID(), false);
        collider.sharedMesh = null;
        collider.sharedMesh = land;
    }

    private void ApplyWater(PlanetPalette palette)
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

        int detail = Mathf.Clamp(Mathf.Min(latitude, longitude) / 2, 8, 48);
        Mesh shell = PlanetMeshBuilder.Water(radius * seaLevel, detail, detail);
        ReplaceMesh(filter, shell);

        Color color = useEnvironmentWater ? palette.Water : waterColor;
        ApplyWaterMaterial(renderer, color);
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
        // Hub planets already spin with Planet Axis Spin. Do not add a second spin on top of it.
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
        Material material = ReuseOrCreate(renderer, "PlanetCreator Surface", "RustLike/Planet Surface", "Universal Render Pipeline/Lit");
        if (material == null) return;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        renderer.sharedMaterial = material;
    }

    private void ApplyWaterMaterial(Renderer renderer, Color color)
    {
        Material material = ReuseOrCreate(renderer, "PlanetCreator Water", "RustLike/Planet Water", "Universal Render Pipeline/Lit");
        if (material == null) return;
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_WaveHeight")) material.SetFloat("_WaveHeight", waveHeight);
        if (material.HasProperty("_WaveSpeed")) material.SetFloat("_WaveSpeed", waveSpeed);
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
