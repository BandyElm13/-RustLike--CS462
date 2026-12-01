using UnityEngine;

/// <summary>
/// Moves a planet in a circle around the Sun, and holds the info the ship needs about it
/// (name, can you land, which scene to load, how far out the ship parks).
///
/// Setup: put this on every planet in the Hub (e.g. XP1-001, XP2-010 = home, XP3-011, XP4-100).
///   - Place the planet in the scene where you want it; its distance to the Sun becomes its orbit radius.
///   - Keep the planets level with the Sun (same Y) so the orbits are flat.
///   - Do NOT put a GravityAttractor on Hub planets (the player inside the ship would fall toward it).
///
/// A kinematic Rigidbody is added automatically so the planet moves smoothly in physics time
/// (the ship and the player follow it in FixedUpdate too, so nothing jitters).
/// The orbit angle is remembered between scene loads, so planets are where you left them.
/// </summary>
[DefaultExecutionOrder(-50)]
public class PlanetOrbit : MonoBehaviour
{
    [Header("Planet Info")]
    [Tooltip("Name shown on the ship monitors. Also used to remember which planet the ship is at, " +
             "so it must match ReturnToShip's 'Planet Name' in the planet scene. Empty = this object's name.")]
    [SerializeField] private string planetName = "";
    [Tooltip("Only landable planets accept the land button. Others show RESTRICTED ACCESS.")]
    [SerializeField] private bool canLand = false;
    [Tooltip("Scene loaded when the ship lands here (must be in Build Profiles > Scene List).")]
    [SerializeField] private string landingSceneName = "";

    [Header("Orbit Around The Sun")]
    [Tooltip("The Sun. Empty = the object named 'Sun' in the scene.")]
    [SerializeField] private Transform sun;
    [Tooltip("Degrees per second around the Sun. Keep it slow (0.5 - 3). Outer planets usually go slower.")]
    [SerializeField] private float orbitDegreesPerSecond = 1f;
    [Tooltip("Axis of the orbit. Leave at (0,1,0) for a flat orbit.")]
    [SerializeField] private Vector3 orbitAxis = Vector3.up;
    [Tooltip("Orbit radius. 0 = use the distance from the Sun where you placed the planet.")]
    [SerializeField] private float orbitRadiusOverride = 0f;

    [Header("Ship Parking")]
    [Tooltip("Distance from the planet's center where the ship parks in orbit. 0 = automatic (scaled to the planet's size).")]
    [SerializeField] private float shipOrbitDistance = 0f;
    [Tooltip("Planet surface radius used for landing. 0 = measured from the planet's renderers.")]
    [SerializeField] private float surfaceRadius = 0f;

    public string PlanetName => string.IsNullOrWhiteSpace(planetName) ? gameObject.name : planetName.Trim();
    public bool CanLand => canLand;
    public string LandingSceneName => landingSceneName;
    public Transform Sun => sun;
    public float OrbitRadius { get; private set; }
    public float OrbitDegreesPerSecond => orbitDegreesPerSecond;
    public float ShipOrbitDistance => shipOrbitDistance;
    /// <summary>Seconds for one trip around the Sun. 0 if it doesn't orbit.</summary>
    public float OrbitPeriodSeconds => Mathf.Approximately(orbitDegreesPerSecond, 0f) ? 0f : 360f / Mathf.Abs(orbitDegreesPerSecond);
    /// <summary>Current angle (degrees) around the Sun.</summary>
    public float Angle => angle;

    /// <summary>
    /// Where the planet is this physics step. Use this from FixedUpdate (the Rigidbody's position
    /// only updates after the physics step). From Update/LateUpdate use transform.position.
    /// </summary>
    public Vector3 OrbitPosition { get; private set; }

    /// <summary>
    /// When true, every planet holds its place in its orbit (they keep spinning on their axis).
    /// Set by PlanetaryInjectionTransition while the player walks around the ship, so the ship can stay still.
    /// </summary>
    public static bool Paused;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPaused() => Paused = false;

    /// <summary>Planet radius in world units (for landing and parking distance).</summary>
    public float SurfaceRadius
    {
        get
        {
            if (surfaceRadius > 0f) return surfaceRadius;
            if (measuredRadius <= 0f) measuredRadius = MeasureRadius();
            return measuredRadius;
        }
    }

    private Rigidbody body;
    private Vector3 startOffset;   // sun -> planet at angle 0, flattened onto the orbit plane
    private Vector3 axis;
    private float angle;
    private float measuredRadius;
    private bool ready;

    private void Awake()
    {
        if (sun == null)
        {
            GameObject found = GameObject.Find("Sun");
            if (found != null) sun = found.transform;
        }
        if (sun == null)
            Debug.LogWarning($"PlanetOrbit ({name}): no Sun assigned or found by name 'Sun'. The planet will stay still.", this);

        axis = orbitAxis.sqrMagnitude > 0.0001f ? orbitAxis.normalized : Vector3.up;

        if (sun != null)
        {
            Vector3 offset = Vector3.ProjectOnPlane(transform.position - sun.position, axis);
            if (offset.sqrMagnitude < 0.0001f) offset = Vector3.ProjectOnPlane(Vector3.forward, axis);
            OrbitRadius = orbitRadiusOverride > 0f ? orbitRadiusOverride : offset.magnitude;
            startOffset = offset.normalized * OrbitRadius;
        }

        body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        // NOTE: the planet is not moved in Awake on purpose. PlanetaryInjectionTransition reads the
        // planets' placed (authored) positions in its Awake to work out where the ship parks.
        OrbitPosition = transform.position;
    }

    private void Start()
    {
        // Pick up where this planet was the last time the Hub was open.
        if (ShipState.TryGetOrbitAngle(PlanetName, out float saved)) angle = saved;
        ready = sun != null;
        if (ready)
        {
            OrbitPosition = ComputePosition(angle);
            transform.position = OrbitPosition;
            body.position = OrbitPosition;
        }
    }

    private void FixedUpdate()
    {
        if (!ready) return;
        if (Paused) { body.MovePosition(OrbitPosition); return; } // hold still (keeps the Rigidbody settled)
        angle = Mathf.Repeat(angle + orbitDegreesPerSecond * Time.fixedDeltaTime, 360f);
        OrbitPosition = ComputePosition(angle);
        body.MovePosition(OrbitPosition);
    }

    private void OnDisable()
    {
        if (ready) ShipState.SetOrbitAngle(PlanetName, angle);
    }

    /// <summary>Where this planet would be at a given angle around the Sun.</summary>
    public Vector3 ComputePosition(float atAngle)
    {
        if (sun == null) return transform.position;
        return sun.position + Quaternion.AngleAxis(atAngle, axis) * startOffset;
    }

    private float MeasureRadius()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return Mathf.Max(0.5f, transform.lossyScale.x * 0.5f);
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
    }

    private void OnDrawGizmosSelected()
    {
        Transform s = sun;
        if (s == null)
        {
            GameObject found = GameObject.Find("Sun");
            if (found != null) s = found.transform;
        }
        if (s == null) return;

        Vector3 ax = orbitAxis.sqrMagnitude > 0.0001f ? orbitAxis.normalized : Vector3.up;
        Vector3 offset = Vector3.ProjectOnPlane(transform.position - s.position, ax);
        float r = orbitRadiusOverride > 0f ? orbitRadiusOverride : offset.magnitude;
        if (r <= 0.01f) return;
        offset = offset.normalized * r;

        Gizmos.color = canLand ? Color.green : Color.yellow;
        Vector3 prev = s.position + offset;
        for (int i = 1; i <= 64; i++)
        {
            Vector3 next = s.position + Quaternion.AngleAxis(i * 360f / 64f, ax) * offset;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
