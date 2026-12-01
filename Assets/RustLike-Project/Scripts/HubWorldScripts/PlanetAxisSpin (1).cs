using UnityEngine;

/// <summary>
/// Spins a planet (or the sun) around its own axis, like a day/night rotation.
/// Put it on the same object as PlanetOrbit, or on its own on the Sun.
///
/// If the object has a Rigidbody (PlanetOrbit adds a kinematic one automatically), the spin is
/// applied through the Rigidbody in FixedUpdate so it stays smooth next to the moving ship.
/// Otherwise it just rotates the transform every frame.
/// </summary>
public class PlanetAxisSpin : MonoBehaviour
{
    [Header("Spin")]
    [Tooltip("Degrees per second around the spin axis. Negative spins the other way.")]
    [SerializeField] private float degreesPerSecond = 10f;
    [Tooltip("Local axis the planet spins around. (0,1,0) = the planet's own up.")]
    [SerializeField] private Vector3 spinAxis = Vector3.up;

    [Header("Axial Tilt")]
    [Tooltip("Tilts the planet this many degrees (around world X) once at the start, like Earth's 23.5 degrees.")]
    [SerializeField] private float axialTilt = 0f;

    /// <summary>Seconds for one full spin (a "day"). 0 if the planet doesn't spin.</summary>
    public float DayLengthSeconds => Mathf.Approximately(degreesPerSecond, 0f) ? 0f : 360f / Mathf.Abs(degreesPerSecond);
    public float AxialTilt => axialTilt;

    private Rigidbody body;
    private Vector3 worldAxis;

    private void Start()
    {
        if (!Mathf.Approximately(axialTilt, 0f))
            transform.rotation = Quaternion.AngleAxis(axialTilt, Vector3.right) * transform.rotation;

        if (spinAxis.sqrMagnitude < 0.0001f) spinAxis = Vector3.up;

        // The axis is fixed in space after the tilt (a real planet doesn't wobble).
        worldAxis = transform.TransformDirection(spinAxis.normalized);

        body = GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic) body = null; // never fight real physics
        if (body != null) body.rotation = transform.rotation;
    }

    private void Update()
    {
        if (body != null) return;
        transform.Rotate(worldAxis, degreesPerSecond * Time.deltaTime, Space.World);
    }

    private void FixedUpdate()
    {
        if (body == null) return;
        body.MoveRotation(Quaternion.AngleAxis(degreesPerSecond * Time.fixedDeltaTime, worldAxis) * body.rotation);
    }
}
