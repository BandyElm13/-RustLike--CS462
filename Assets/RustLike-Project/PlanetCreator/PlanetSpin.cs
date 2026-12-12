// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Turns the planet around its up axis while the game is playing.
/// A kinematic Rigidbody (the hub orbit) is spun in FixedUpdate so it stays smooth.
/// </summary>
public class PlanetSpin : MonoBehaviour
{
    [Tooltip("Degrees per second. Negative spins the other way. 0 stops the planet.")]
    public float degreesPerSecond = 2f;

    private Rigidbody body;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic) body = null;
    }

    private void Update()
    {
        if (body != null) return;
        transform.Rotate(Vector3.up, degreesPerSecond * Time.deltaTime, Space.Self);
    }

    private void FixedUpdate()
    {
        if (body == null) return;
        body.MoveRotation(body.rotation * Quaternion.Euler(0f, degreesPerSecond * Time.fixedDeltaTime, 0f));
    }
}
