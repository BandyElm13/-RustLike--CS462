// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Floats a Rigidbody on the nearest planet's water. Up is away from the planet center,
/// not world up, so it matches SphericalGravity.
/// Put this on crates and debris. The player uses Planet Swim instead.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlanetBuoyancy : MonoBehaviour
{
    [Tooltip("1 cancels gravity. Above 1 floats up. Below 1 still sinks.")]
    public float buoyancy = 1.25f;
    [Tooltip("How hard the water slows sideways drift while submerged.")]
    public float waterDrag = 1.5f;
    public float waterAngularDrag = 1f;
    [Tooltip("Empty: the nearest planet that has Planet Info.")]
    public PlanetInfo planet;

    private Rigidbody body;
    private float savedDrag;
    private float savedAngular;
    private bool saved;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (GetComponent<PlanetSwim>() != null) return;
        if (planet == null || !planet.hasWater) planet = PlanetSwim.NearestPlanet(transform.position);
        if (planet == null || !planet.hasWater || body.isKinematic) return;

        Vector3 up = planet.UpAt(body.worldCenterOfMass);
        bool under = planet.IsUnderWater(body.worldCenterOfMass);
        if (!under)
        {
            RestoreDrag();
            return;
        }

        if (!saved)
        {
            savedDrag = body.linearDamping;
            savedAngular = body.angularDamping;
            saved = true;
        }
        body.linearDamping = waterDrag;
        body.angularDamping = waterAngularDrag;

        float gravity = GravityAt(planet);
        body.AddForce(up * gravity * buoyancy, ForceMode.Acceleration);

        float radial = Vector3.Dot(body.linearVelocity, up);
        float depth = planet.WaterRadiusWorld(body.worldCenterOfMass) - Vector3.Distance(body.worldCenterOfMass, planet.Center);
        float target = Mathf.Clamp(depth * 2f, -1f, 3f);
        Vector3 tangent = Vector3.ProjectOnPlane(body.linearVelocity, up);
        body.linearVelocity = tangent + up * Mathf.Lerp(radial, target, 0.2f);
    }

    private void OnDisable() => RestoreDrag();

    private void RestoreDrag()
    {
        if (!saved || body == null) return;
        body.linearDamping = savedDrag;
        body.angularDamping = savedAngular;
        saved = false;
    }

    public static float GravityAt(PlanetInfo info)
    {
        if (info == null) return 20f;
        GravityAttractor attractor = info.GetComponent<GravityAttractor>();
        return attractor != null ? attractor.gravity : 20f;
    }
}
