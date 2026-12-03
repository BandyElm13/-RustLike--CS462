// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Day/night cycle: put this on the star object (StarLight: a sphere with a Directional Light
/// inside). It orbits the planet center at an adjustable speed and keeps the light pointed at
/// the planet, so the side facing the star is day and the far side is night.
///
/// Its look is saved in the Planet-1 scene: the sphere uses Baked/Star/StarSphere.mat (no fog, HDR), the
/// "StarGlow" child uses Baked/Star/StarGlow.mat, and the "StarBloomVolume" child uses
/// Baked/Star/StarBloomProfile (the player camera there has post-processing on). Edit those assets to
/// change the look. At runtime it only orbits, aims the light and turns the halo toward the camera.
/// </summary>
public class DayNightCycle : MonoBehaviour
{
    [Header("Orbit")]
    [Tooltip("What to orbit. Empty = the GravityAttractor in the scene (the planet).")]
    [SerializeField] private Transform planetCenter;
    [Tooltip("Seconds for one full day + night.")]
    [SerializeField] private float dayLengthSeconds = 300f;
    [Tooltip("Multiplier on the speed; change at runtime to speed up / slow down time (0 = paused).")]
    [SerializeField] private float timeScale = 1f;
    [Tooltip("Axis the star orbits around (world space). Tilt it for seasons-like angles.")]
    [SerializeField] private Vector3 orbitAxis = new Vector3(0f, 0.2f, 1f);

    [Header("Night speed")]
    [Tooltip("Optional: make nights pass faster/slower than days for the player. 1 = constant speed.")]
    [SerializeField] private float nightSpeedMultiplier = 1f;
    [Tooltip("Player used to judge day/night for Night Speed Multiplier. Empty = object tagged Player.")]
    [SerializeField] private Transform player;

    private Light starLight;
    private Transform glow;
    private Camera viewCamera;

    /// <summary>0..1 through the current cycle (useful for UI / sky tweaks).</summary>
    public float CycleProgress { get; private set; }

    private const string GlowName = "StarGlow";

    private void Start()
    {
        if (planetCenter == null) planetCenter = FindPlanet();
        starLight = GetComponentInChildren<Light>();
        glow = transform.Find(GlowName); // baked in the editor
    }

    private static Transform FindPlanet()
    {
        GravityAttractor attractor = GravityAttractor.Main != null
            ? GravityAttractor.Main
            : FindAnyObjectByType<GravityAttractor>();
        return attractor != null ? attractor.transform : null;
    }

    // Halo always faces the camera.
    private void LateUpdate()
    {
        if (glow == null) return;
        if (viewCamera == null) viewCamera = FindViewCamera();
        if (viewCamera != null)
            glow.rotation = Quaternion.LookRotation(glow.position - viewCamera.transform.position, viewCamera.transform.up);
    }

    private static Camera FindViewCamera()
    {
        FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
        if (fpc != null && fpc.Camera != null) return fpc.Camera;
        return Camera.main;
    }

    private void Update()
    {
        if (planetCenter == null || dayLengthSeconds <= 0f) return;

        float speed = 360f / dayLengthSeconds * timeScale;
        if (!Mathf.Approximately(nightSpeedMultiplier, 1f) && IsNightForPlayer()) speed *= nightSpeedMultiplier;

        Vector3 axis = orbitAxis.sqrMagnitude > 0.0001f ? orbitAxis.normalized : Vector3.forward;
        float step = speed * Time.deltaTime;
        transform.RotateAround(planetCenter.position, axis, step);
        CycleProgress = Mathf.Repeat(CycleProgress + step / 360f, 1f);

        AimLight();
    }

    // Directional light shines from the star toward the planet.
    private void AimLight()
    {
        if (planetCenter == null || starLight == null) return;
        Vector3 toPlanet = planetCenter.position - transform.position;
        if (toPlanet.sqrMagnitude > 0.0001f)
            starLight.transform.rotation = Quaternion.LookRotation(toPlanet.normalized);
    }

    private bool IsNightForPlayer()
    {
        if (player == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found == null) return false;
            player = found.transform;
        }
        Vector3 up = (player.position - planetCenter.position).normalized;
        Vector3 toStar = (transform.position - planetCenter.position).normalized;
        return Vector3.Dot(up, toStar) < 0f; // star is below the player's horizon
    }
}
