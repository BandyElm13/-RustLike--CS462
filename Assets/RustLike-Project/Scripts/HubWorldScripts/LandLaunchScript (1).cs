// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The red button on the ship's console. Put this on the red button object (inside the Starship).
///
/// LAND: look at the button and press E while in orbit of a landable planet (Can Land ticked on its PlanetOrbit). The ship
///       descends to the planet in the Hub, the screen fades, and the planet's scene loads (with the rocket).
///       At Planet 2 / Planet 3 (or Home) the button only answers RESTRICTED ACCESS.
/// LAUNCH: when you come back from a planet (ReturnToShip in the planet scene), the Hub opens with the
///       ship on that planet's surface and this script flies it back up to orbit.
///
/// The button only works for the planet the ship is currently orbiting, and not while travelling.
/// </summary>
[DefaultExecutionOrder(110)] // after PlanetaryInjectionTransition has parked the ship
public class LandLaunchScript : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The PlanetaryInjectionTransition on the Starship. Empty = found automatically.")]
    [SerializeField] private PlanetaryInjectionTransition shipController;

    [Header("Button")]
    [Tooltip("How far from the player's camera the button can be pressed.")]
    [SerializeField] private float interactDistance = 8f;
    [Tooltip("Aim assist: the button also counts if it's within this many degrees of the crosshair. 0 = crosshair only.")]
    [SerializeField] private float aimAssistDegrees = 8f;
    [Tooltip("Print what the interaction ray hits to the Console when you press the key.")]
    [SerializeField] private bool debugInteraction = false;
    [Tooltip("How far the button sinks when pressed (local units). 0 = no animation.")]
    [SerializeField] private float pressDepth = 0.02f;
    [SerializeField] private AudioClip pressSound;
    [SerializeField] private AudioSource audioSource;

    [Header("Landing / Launch Cinematic")]
    [SerializeField] private float descentSeconds = 5f;
    [SerializeField] private float ascentSeconds = 5f;
    [Tooltip("Seconds of fade to black before the planet scene loads.")]
    [SerializeField] private float fadeSeconds = 1f;
    [Tooltip("Turn the ship so its underside faces the planet while landing.")]
    [SerializeField] private bool alignBottomToPlanet = true;
    [Tooltip("Local axis that points out of the TOP of the ship (away from the ground when landed).")]
    [SerializeField] private Vector3 shipUpAxis = Vector3.up;
    [Tooltip("Optional sound for the engines during landing/launch.")]
    [SerializeField] private AudioClip engineSound;

    public bool IsBusy { get; private set; }

    private Vector3 restLocalPos;

    private void Awake()
    {
        if (shipController == null) shipController = FindAnyObjectByType<PlanetaryInjectionTransition>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        restLocalPos = transform.localPosition;
        ShipCinematics.EnsureCollider(transform);

        if (shipController == null)
            Debug.LogError("LandLaunchScript: no PlanetaryInjectionTransition found. Put one on the Starship.", this);
    }

    private void Start()
    {
        // Coming back from a planet: play the launch from its surface up to orbit.
        if (ShipState.ArrivingFromSurface)
        {
            ShipState.ArrivingFromSurface = false;
            if (shipController != null && shipController.CurrentPlanet != null)
                StartCoroutine(LaunchRoutine(shipController.CurrentPlanet));
        }
    }

    private void Update()
    {
        if (shipController == null || !shipController.isActiveAndEnabled || IsBusy || ShipCinematics.IsPlaying || shipController.IsBusy)
        {
            if (debugInteraction && GameKeys.Down(GameAction.Land))
                Debug.Log($"LandLaunchScript: button ignored. controller={(shipController != null ? (shipController.isActiveAndEnabled ? "ok" : "DISABLED") : "MISSING")}, " +
                          $"busy={IsBusy}, cinematicPlaying={ShipCinematics.IsPlaying}, shipBusy={(shipController != null && shipController.IsBusy)}", this);
            ShipCinematics.HidePrompt(this);
            return;
        }

        Camera cam = shipController.PlayerCamera;
        bool pressed = GameKeys.Down(GameAction.Land);
        System.Text.StringBuilder log = debugInteraction && pressed ? new System.Text.StringBuilder("LandLaunchScript: ") : null;
        float aim = ShipCinematics.AimAt(transform, cam, shipController.Player, shipController.Ship, interactDistance, aimAssistDegrees, log);
        if (log != null) Debug.Log(log.ToString(), this);
        if (aim < 0f)
        {
            ShipCinematics.HidePrompt(this);
            return;
        }

        PlanetOrbit planet = shipController.CurrentPlanet;
        bool canLand = planet != null && planet.CanLand;
        string where = planet != null ? planet.PlanetName : "?";
        ShipCinematics.ShowPrompt(this, canLand
            ? $"[{GameKeys.KeyName(GameAction.Land)}] Land on {where}"
            : $"[{GameKeys.KeyName(GameAction.Land)}] Land  <color=#FF4444>(RESTRICTED ACCESS)</color>");

        if (pressed) Press();
    }

    private void OnDisable() => ShipCinematics.HidePrompt(this);

    /// <summary>Press the button (also callable from a UI Button / other script).</summary>
    public void Press()
    {
        if (shipController == null || IsBusy || shipController.IsBusy) return;

        StartCoroutine(PressAnimation());
        if (pressSound != null && audioSource != null) audioSource.PlayOneShot(pressSound, GameAudioSettings.Sfx);

        PlanetOrbit planet = shipController.CurrentPlanet;
        if (planet == null) return;

        if (!planet.CanLand)
        {
            ShipState.Flash($"RESTRICTED ACCESS - LANDING ON {planet.PlanetName.ToUpper()} DENIED", 3f);
            ShipCinematics.ShowPrompt(this, "<color=#FF4444>RESTRICTED ACCESS</color>");
            return;
        }
        if (string.IsNullOrEmpty(planet.LandingSceneName))
        {
            Debug.LogError($"LandLaunchScript: {planet.PlanetName} can land but has no Landing Scene Name set on its PlanetOrbit.", planet);
            ShipState.Flash("LANDING COMPUTER ERROR: NO SURFACE DATA", 3f);
            return;
        }

        StartCoroutine(LandRoutine(planet));
    }

    private IEnumerator PressAnimation()
    {
        if (pressDepth <= 0f) yield break;
        Vector3 down = restLocalPos - Vector3.up * pressDepth;
        for (float t = 0f; t < 0.1f; t += Time.deltaTime) { transform.localPosition = Vector3.Lerp(restLocalPos, down, t / 0.1f); yield return null; }
        for (float t = 0f; t < 0.15f; t += Time.deltaTime) { transform.localPosition = Vector3.Lerp(down, restLocalPos, t / 0.15f); yield return null; }
        transform.localPosition = restLocalPos;
    }

    // ------------------------------------------------------------------ Land (Hub -> planet scene)

    private IEnumerator LandRoutine(PlanetOrbit planet)
    {
        IsBusy = true;
        ShipCinematics.Begin();
        ShipCinematics.HidePrompt(this);
        shipController.StatusOverride = "LANDING: " + planet.PlanetName;
        ShipState.Flash("DESCENT INITIATED", descentSeconds);
        PlayEngine();

        Transform ship = shipController.Ship;
        shipController.EnterCinematicMode();
        ShipCinematics.FrozenPlayer frozen = ShipCinematics.FreezePlayer(shipController.Player, ship, true);
        ShipCinematics.CameraHandle cam = ShipCinematics.TakeCamera(shipController.PlayerCamera);

        Vector3 outDir = (ship.position - planet.transform.position).normalized;
        float startDist = Vector3.Distance(ship.position, planet.transform.position);
        float endDist = planet.SurfaceRadius + shipController.ShipSize() * 0.5f;
        Quaternion startRot = ship.rotation;
        Quaternion landedRot = LandedRotation(startRot, outDir);
        Vector3 side = Vector3.Cross(outDir, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(outDir, Vector3.up).normalized : Vector3.right;
        float chase = shipController.ChaseDistance();

        for (float t = 0f; t < descentSeconds; t += Time.deltaTime)
        {
            float u = Mathf.Clamp01(t / descentSeconds);
            float s = Mathf.SmoothStep(0f, 1f, u);
            Vector3 center = planet.transform.position; // the planet keeps orbiting the Sun
            Vector3 pos = center + outDir * Mathf.Lerp(startDist, endDist, s);
            ship.SetPositionAndRotation(pos, Quaternion.Slerp(startRot, landedRot, Mathf.SmoothStep(0f, 1f, u * 1.5f)));

            if (cam != null)
            {
                // Above and to the side, looking down at the ship as it drops toward the surface.
                Vector3 camPos = pos + outDir * chase * 0.8f + side * chase * 0.6f;
                Pose shot = new Pose(camPos, Quaternion.LookRotation(pos - camPos, outDir));
                float blend = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, shipController.CameraBlendSeconds));
                cam.SetPose(PlanetaryInjectionTransition.Lerp(cam.HomePose, shot, blend), 8f);
            }

            if (t >= descentSeconds - fadeSeconds && t - Time.deltaTime < descentSeconds - fadeSeconds)
                StartCoroutine(ShipCinematics.FadeToBlack(fadeSeconds));
            yield return null;
        }

        yield return ShipCinematics.FadeToBlack(0.1f); // make sure it's fully black

        ShipState.CurrentPlanetName = planet.PlanetName;
        ShipState.ArrivedByShip = true;
        SceneManager.LoadScene(planet.LandingSceneName);
        // (Nothing to restore: the scene is being replaced. Kept for safety if the load fails.)
        if (cam != null) cam.Release();
        ShipCinematics.Unfreeze(frozen);
    }

    // ------------------------------------------------------------------ Launch (planet surface -> orbit, on Hub load)

    private IEnumerator LaunchRoutine(PlanetOrbit planet)
    {
        IsBusy = true;
        ShipCinematics.Begin();
        shipController.StatusOverride = "LAUNCH: LEAVING " + planet.PlanetName;
        ShipState.UseFuel(shipController.LaunchFuelCost); // getting back to orbit burns fuel
        ShipState.Flash($"LAUNCH SEQUENCE  (-{Mathf.CeilToInt(shipController.LaunchFuelCost)} FUEL)", ascentSeconds);
        PlayEngine();

        Transform ship = shipController.Ship;
        shipController.EnterCinematicMode();
        ShipCinematics.FrozenPlayer frozen = ShipCinematics.FreezePlayer(shipController.Player, ship, true);
        ShipCinematics.CameraHandle cam = ShipCinematics.TakeCamera(shipController.PlayerCamera);

        Vector3 outDir = shipController.ParkingDirection;
        float surfaceDist = planet.SurfaceRadius + shipController.ShipSize() * 0.5f;
        Pose orbit = shipController.ParkingPoseNow(planet);
        Quaternion landedRot = LandedRotation(orbit.rotation, outDir);
        Vector3 side = Vector3.Cross(outDir, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(outDir, Vector3.up).normalized : Vector3.right;
        float chase = shipController.ChaseDistance();

        // Start on the surface (this happens before the first frame is drawn, under the fade-in).
        ship.SetPositionAndRotation(planet.transform.position + outDir * surfaceDist, landedRot);
        if (cam != null)
        {
            Vector3 startCam = ship.position + outDir * chase * 0.5f + side * chase;
            cam.SetPose(new Pose(startCam, Quaternion.LookRotation(ship.position - startCam, outDir)), 0f);
        }

        for (float t = 0f; t < ascentSeconds; t += Time.deltaTime)
        {
            float u = Mathf.Clamp01(t / ascentSeconds);
            float s = u * u; // speeds up as it climbs
            orbit = shipController.ParkingPoseNow(planet);
            float dist = Mathf.Lerp(surfaceDist, Vector3.Distance(orbit.position, planet.transform.position), Mathf.SmoothStep(0f, 1f, s));
            Vector3 pos = planet.transform.position + outDir * dist;
            ship.SetPositionAndRotation(pos, Quaternion.Slerp(landedRot, orbit.rotation, Mathf.SmoothStep(0.3f, 1f, u)));

            if (cam != null)
            {
                Vector3 camPos = pos + outDir * chase * 0.5f + side * chase;
                cam.SetPose(new Pose(camPos, Quaternion.LookRotation(pos - camPos, outDir)), 6f);
            }
            yield return null;
        }

        // Back to the player's own view.
        if (cam != null)
        {
            Pose from = cam.CurrentPose;
            for (float t = 0f; t < shipController.CameraBlendSeconds; t += Time.deltaTime)
            {
                orbit = shipController.ParkingPoseNow(planet);
                ship.SetPositionAndRotation(orbit.position, orbit.rotation);
                cam.SetPose(PlanetaryInjectionTransition.Lerp(from, cam.HomePose,
                    Mathf.SmoothStep(0f, 1f, t / shipController.CameraBlendSeconds)), 0f);
                yield return null;
            }
            cam.Release();
        }

        shipController.ExitCinematicMode();
        ShipCinematics.Unfreeze(frozen);
        shipController.StatusOverride = null;
        ShipState.Flash($"ORBIT ESTABLISHED: {planet.PlanetName.ToUpper()}", 3f);
        ShipCinematics.End();
        IsBusy = false;
    }

    private Quaternion LandedRotation(Quaternion rot, Vector3 outDir)
    {
        if (!alignBottomToPlanet) return rot;
        Vector3 up = shipUpAxis.sqrMagnitude > 0.0001f ? shipUpAxis.normalized : Vector3.up;
        return Quaternion.FromToRotation(rot * up, outDir) * rot;
    }

    private void PlayEngine()
    {
        if (engineSound != null && audioSource != null) audioSource.PlayOneShot(engineSound, GameAudioSettings.Sfx);
    }
}
