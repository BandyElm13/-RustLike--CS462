// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// The same wave the water shader draws. Buoyancy and swimming sample this
/// so a crate floats on the visible surface, not on a flat math sphere.
/// </summary>
public static class PlanetWaves
{
    public static float Sample(Vector3 localPointOnShell, float time, float speed, float height)
    {
        float wave = Mathf.Sin(localPointOnShell.x * 0.15f + time * speed)
            * Mathf.Sin(localPointOnShell.z * 0.15f + time * speed * 0.73f);
        return wave * height;
    }
}
