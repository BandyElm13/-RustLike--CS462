// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Looks only: the USB stick and its bubble gently bob together, the stick spins inside, and a soft
/// glow in the powerup's color surrounds it (shows through fog, so powerups stand out on the planet).
/// Put it on the powerup root and drag the USB child into Model (the "Bubble" child is found by name).
///
/// The model centering and the "Glow" quad (material in Baked/Powerups) are saved in each powerup prefab;
/// change the glow by editing Baked/Powerups/PowerupGlow_*.mat (_Color) or the Glow child's scale.
/// </summary>
public class PowerupAesthetic : MonoBehaviour
{
    [Tooltip("The part that floats and spins (the USB stick).")]
    [SerializeField] private Transform model;
    [Tooltip("The sphere around the stick; floats with it. Empty = child named \"Bubble\".")]
    [SerializeField] private Transform bubble;
    [Tooltip("Middle of the bubble, relative to this object: the stick spins around this point.")]
    [SerializeField] private Vector3 center = new Vector3(0f, 1f, 0f);
    [Tooltip("How far it bobs up and down.")]
    [SerializeField] private float floatHeight = 0.1f;
    [Tooltip("Bobs per second.")]
    [SerializeField] private float floatSpeed = 0.8f;
    [Tooltip("Degrees per second around the up axis.")]
    [SerializeField] private float spinSpeed = 60f;

    private float lastBob;
    private float phase;
    private Transform glow;
    private Camera viewCamera;

    private void Start()
    {
        if (model == null) model = transform;
        if (bubble == null) bubble = transform.Find("Bubble");
        phase = Random.value * 10f; // so many powerups don't bob in sync
        glow = (bubble != null ? bubble : transform).Find(GlowName); // baked in the editor
    }

    private const string GlowName = "Glow";

    private void Update()
    {
        float bob = Mathf.Sin((Time.time + phase) * floatSpeed * Mathf.PI * 2f) * floatHeight;
        Vector3 step = transform.up * (bob - lastBob);
        model.position += step;
        if (bubble != null) bubble.position += step; // the glow is the bubble's child, so it floats too
        lastBob = bob;

        // Spin around the stick's own middle, using the powerup's up (works on the planet too).
        Vector3 pivot = transform.TransformPoint(center) + transform.up * bob;
        model.RotateAround(pivot, transform.up, spinSpeed * Time.deltaTime);
    }

    // Halo always faces the camera.
    private void LateUpdate()
    {
        if (glow == null) return;
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera != null)
            glow.rotation = Quaternion.LookRotation(glow.position - viewCamera.transform.position, viewCamera.transform.up);
    }
}
