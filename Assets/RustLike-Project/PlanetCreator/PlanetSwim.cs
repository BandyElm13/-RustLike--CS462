// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Swimming for the existing first-person player. Add this next to First Person Controller.
/// It does not edit that script. It runs after it and rewrites velocity while you are in the water.
/// Up is away from the planet, matching SphericalGravity.
/// </summary>
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(Rigidbody))]
public class PlanetSwim : MonoBehaviour
{
    [Tooltip("How fast you swim, in units per second.")]
    public float swimSpeed = 4.5f;
    [Tooltip("Tint the fog while your head is under. Restored when you surface.")]
    public bool underwaterFog = true;
    public Color underwaterColor = new Color(0.05f, 0.22f, 0.32f, 1f);
    public float underwaterDensity = 0.045f;

    private Rigidbody body;
    private GravityBody gravityBody;
    private Camera view;
    private PlanetInfo planet;
    private bool underFog;
    private bool fogWasOn;
    private Color fogColor;
    private float fogDensity;
    private FogMode fogMode;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        gravityBody = GetComponent<GravityBody>();
        view = GetComponentInChildren<Camera>();
    }

    private void FixedUpdate()
    {
        if (planet == null || !planet.hasWater || Vector3.Distance(transform.position, planet.Center) > planet.RadiusWorld * 3f)
            planet = NearestPlanet(transform.position);
        if (planet == null || !planet.hasWater) return;

        Vector3 up = gravityBody != null ? gravityBody.UpDirection : planet.UpAt(transform.position);
        Vector3 head = view != null ? view.transform.position : transform.position + up * 1.6f;
        Vector3 feet = transform.position;
        bool headUnder = planet.IsUnderWater(head);
        bool feetUnder = planet.IsUnderWater(feet);
        if (!headUnder && !feetUnder) return;

        float gravity = gravityBody != null ? gravityBody.CurrentGravity : PlanetBuoyancy.GravityAt(planet);
        body.AddForce(up * gravity * (headUnder ? 1.02f : 0.35f), ForceMode.Acceleration);

        Vector3 tangent = Vector3.ProjectOnPlane(body.linearVelocity, up);
        float radial = Vector3.Dot(body.linearVelocity, up);
        if (headUnder)
        {
            Vector3 look = view != null ? view.transform.forward : transform.forward;
            Vector3 wish = Vector3.ProjectOnPlane(look, up) * MoveAxis(GameAction.Forward, GameAction.Back)
                + Vector3.ProjectOnPlane(view != null ? view.transform.right : transform.right, up) * MoveAxis(GameAction.Right, GameAction.Left);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            tangent = wish * swimSpeed;
            float depth = planet.WaterRadiusWorld(head) - Vector3.Distance(head, planet.Center);
            radial = Mathf.Lerp(radial, Mathf.Clamp(depth * 3f, -1.5f, 4f), 0.4f);
        }
        else
        {
            tangent *= 0.65f;
        }
        body.linearVelocity = tangent + up * radial;
    }

    private void LateUpdate()
    {
        if (!underwaterFog) return;
        if (planet == null) return;
        Vector3 up = gravityBody != null ? gravityBody.UpDirection : planet.UpAt(transform.position);
        Vector3 head = view != null ? view.transform.position : transform.position + up * 1.6f;
        bool under = planet.hasWater && planet.IsUnderWater(head);
        if (!under)
        {
            if (underFog)
            {
                RenderSettings.fog = fogWasOn;
                RenderSettings.fogColor = fogColor;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogMode = fogMode;
                underFog = false;
            }
            else
            {
                fogWasOn = RenderSettings.fog;
                fogColor = RenderSettings.fogColor;
                fogDensity = RenderSettings.fogDensity;
                fogMode = RenderSettings.fogMode;
            }
            return;
        }

        if (!underFog)
        {
            fogWasOn = RenderSettings.fog;
            fogColor = RenderSettings.fogColor;
            fogDensity = RenderSettings.fogDensity;
            fogMode = RenderSettings.fogMode;
            underFog = true;
        }
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = underwaterColor;
        RenderSettings.fogDensity = underwaterDensity;
    }

    private void OnDisable()
    {
        if (!underFog) return;
        RenderSettings.fog = fogWasOn;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogMode = fogMode;
        underFog = false;
    }

    public static PlanetInfo NearestPlanet(Vector3 worldPos)
    {
        PlanetInfo[] planets = Object.FindObjectsByType<PlanetInfo>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        PlanetInfo best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < planets.Length; i++)
        {
            if (planets[i] == null) continue;
            float d = (planets[i].Center - worldPos).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = planets[i];
            }
        }
        return best;
    }

    private static float MoveAxis(GameAction positive, GameAction negative)
    {
        float value = 0f;
        if (GameKeys.Held(positive)) value += 1f;
        if (GameKeys.Held(negative)) value -= 1f;
        return value;
    }
}
