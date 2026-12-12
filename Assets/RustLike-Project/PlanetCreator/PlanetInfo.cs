// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Numbers the rest of the game can read: center, land radius, and sea radius.
/// Spherical gravity uses the Gravity Attractor on this object. This component
/// tells swimming, buoyancy, and props where the water sits.
/// </summary>
public class PlanetInfo : MonoBehaviour
{
    [Tooltip("Land radius in local units. Build Planet writes this.")]
    public float radius = 100f;
    [Tooltip("Sea radius in local units, before waves.")]
    public float seaRadius = 100f;
    public float waveHeight = 0.4f;
    public float waveSpeed = 1f;
    public bool hasWater = true;

    public Vector3 Center => transform.position;

    public float WorldScale
    {
        get
        {
            Vector3 s = transform.lossyScale;
            return (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
        }
    }

    public float RadiusWorld => radius * WorldScale;

    /// <summary>Water surface at this world point, including the moving wave, in world units from the center.</summary>
    public float WaterRadiusWorld(Vector3 worldPos)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos);
        float len = local.magnitude;
        Vector3 onShell = len > 0.0001f ? local / len * seaRadius : Vector3.up * seaRadius;
        float wave = PlanetWaves.Sample(onShell, Time.time, waveSpeed, waveHeight);
        return (seaRadius + wave) * WorldScale;
    }

    public bool IsUnderWater(Vector3 worldPos)
    {
        if (!hasWater) return false;
        return Vector3.Distance(worldPos, Center) < WaterRadiusWorld(worldPos);
    }

    public Vector3 UpAt(Vector3 worldPos)
    {
        Vector3 away = worldPos - Center;
        return away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.up;
    }

    private void LateUpdate() => PushWaterShader();

    /// <summary>Hands the water shader this planet's center and sea radius.</summary>
    public void PushWaterShader()
    {
        Transform water = transform.Find("Planet Water");
        if (water == null) return;
        Renderer renderer = water.GetComponent<Renderer>();
        if (renderer == null || renderer.sharedMaterial == null) return;
        Material material = renderer.sharedMaterial;
        float scale = WorldScale;
        if (material.HasProperty("_PlanetCenter")) material.SetVector("_PlanetCenter", Center);
        if (material.HasProperty("_SeaRadius")) material.SetFloat("_SeaRadius", seaRadius * scale);
        if (material.HasProperty("_WaveHeight")) material.SetFloat("_WaveHeight", waveHeight);
        if (material.HasProperty("_WaveSpeed")) material.SetFloat("_WaveSpeed", waveSpeed);
        if (material.HasProperty("_FoamWidth"))
            material.SetFloat("_FoamWidth", Mathf.Max(waveHeight * 4f, seaRadius * 0.02f) * scale);
    }
}
