// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Goes in the PLANET scene (e.g. Planet-1-RobotWorld), on the rocket/ship model that sits on the surface.
///
///  - When you arrive by ship (landed from the Hub), the player is placed next to the rocket.
///  - Stand within 'Radius' of the rocket for 'Seconds To Launch' (a countdown shows on screen).
///    Walk away and the countdown resets.
///  - When it hits zero you board, the rocket takes off, the screen fades, and the Hub loads with the ship
///    climbing back to orbit around this planet.
/// </summary>
public class ReturnToShip : MonoBehaviour
{
    [Header("Rocket")]
    [Tooltip("The rocket model that takes off. Empty = this object.")]
    [SerializeField] private Transform rocket;
    [Tooltip("Where the player appears when they arrive by ship. Empty = next to the rocket.")]
    [SerializeField] private Transform arrivalSpawnPoint;

    [Header("Boarding")]
    [Tooltip("How close (world units) the player must stand to the rocket.")]
    [SerializeField] private float radius = 6f;
    [Tooltip("Seconds the player has to stay in range before take-off.")]
    [SerializeField, Range(5f, 10f)] private float secondsToLaunch = 7f;

    [Header("Scenes")]
    [Tooltip("Name of the Hub scene (must be in Build Profiles > Scene List).")]
    [SerializeField] private string hubSceneName = "Hub";
    [Tooltip("This planet's name in the Hub (its PlanetOrbit 'Planet Name'). " +
             "Empty = the planet the ship landed from (best choice), or the Hub's home planet if you started here.")]
    [SerializeField] private string planetName = "";

    [Header("Take-Off Cinematic")]
    [SerializeField] private float takeOffSeconds = 4f;
    [Tooltip("How high the rocket climbs during the take-off shot.")]
    [SerializeField] private float takeOffHeight = 120f;
    [SerializeField] private float fadeSeconds = 1f;
    [Tooltip("Fill the ship's tank (up to its max) while landed. Launching back to orbit then uses some of it.")]
    [SerializeField] private bool refuelOnLaunch = true;
    [Tooltip("Seconds the player can't be hurt after arriving by ship, so enemies can't kill them as the scene opens.")]
    [SerializeField] private float arrivalGraceSeconds = 3f;
    [SerializeField] private AudioClip launchSound;
    [SerializeField] private AudioSource audioSource;

    private Transform player;
    private float timer;
    private bool launching;

    private void Awake()
    {
        if (rocket == null) rocket = transform;
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    private void Start()
    {
        player = ShipCinematics.FindPlayer();

        // Arrived from the Hub: start next to the rocket.
        if (ShipState.ArrivedByShip)
        {
            ShipState.ArrivedByShip = false;
            PlacePlayerAtRocket();
            ShipCinematics.GrantInvulnerability(arrivalGraceSeconds);
        }
    }

    private void Update()
    {
        if (launching) return;
        if (player == null)
        {
            player = ShipCinematics.FindPlayer();
            if (player == null) return;
        }

        bool inRange = Vector3.Distance(player.position, rocket.position) <= radius;
        if (!inRange)
        {
            ShipCinematics.HidePrompt(this); // also hides "WAITING FOR N PLAYERS" (timer stays 0 then)
            timer = 0f;
            return;
        }

        // Multiplayer: the ship only leaves with everyone on this planet who's still standing (credits too).
        int waiting = TeammatesNotHere();
        if (waiting > 0)
        {
            timer = 0f;
            ShipCinematics.ShowPrompt(this, $"WAITING FOR {waiting} PLAYER{(waiting == 1 ? "" : "S")}\n<size=70%>everyone must be near the ship</size>");
            return;
        }

        timer += Time.deltaTime;
        ShipCinematics.GrantInvulnerability(0.5f); // boarding: enemies can't hurt you during the countdown
        float left = Mathf.Max(0f, secondsToLaunch - timer);
        ShipCinematics.ShowPrompt(this, $"RETURNING TO ORBIT IN {left:0.0}s\n<size=70%>stay near the ship</size>");

        if (timer >= secondsToLaunch) StartCoroutine(LaunchRoutine());
    }

    private void OnDisable() => ShipCinematics.HidePrompt(this);

    // Teammates in this scene (not downed or dead) who aren't within Radius of the rocket yet. 0 in solo.
    private int TeammatesNotHere()
    {
        if (!MultiplayerSession.InGame) return 0;
        string scene = SceneManager.GetActiveScene().name;
        int count = 0;
        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (p.Id == MultiplayerSession.LocalId || !p.HasState || !p.Alive || p.ShipFrame || p.Scene != scene) continue;
            if (Vector3.Distance(p.Position, rocket.position) > radius) count++;
        }
        return count;
    }

    private IEnumerator LaunchRoutine()
    {
        launching = true;
        ShipCinematics.HidePrompt(this);
        ShipCinematics.Begin();

        // "Board": freeze and hide the player, and watch the take-off from where they stood.
        Camera cam = ShipCinematics.FindPlayerCamera(player);
        ShipCinematics.FrozenPlayer frozen = ShipCinematics.FreezePlayer(player, null, true);
        ShipCinematics.CameraHandle camHandle = ShipCinematics.TakeCamera(cam);

        if (launchSound != null && audioSource != null) audioSource.PlayOneShot(launchSound, GameAudioSettings.Sfx);

        Vector3 up = PlanetUp(rocket.position);
        Vector3 start = rocket.position;
        Vector3 watchFrom = camHandle != null ? camHandle.Camera.transform.position : start - rocket.forward * radius;
        bool fading = false;

        for (float t = 0f; t < takeOffSeconds; t += Time.deltaTime)
        {
            float u = t / takeOffSeconds;
            rocket.position = start + up * (takeOffHeight * u * u); // accelerate upward
            if (camHandle != null)
            {
                Vector3 look = rocket.position - watchFrom;
                if (look.sqrMagnitude > 0.001f)
                    camHandle.SetPose(new Pose(watchFrom, Quaternion.LookRotation(look, up)), 8f);
            }
            if (!fading && t >= takeOffSeconds - fadeSeconds)
            {
                fading = true;
                StartCoroutine(ShipCinematics.FadeToBlack(fadeSeconds));
            }
            yield return null;
        }
        yield return ShipCinematics.FadeToBlack(0.1f);

        // Empty name: keep the planet we landed from (ShipState already has it). If the run started on
        // this planet (no Hub visit yet) it stays null and the Hub puts the ship at the home planet.
        if (!string.IsNullOrWhiteSpace(planetName)) ShipState.CurrentPlanetName = planetName.Trim();
        ShipState.ArrivingFromSurface = true;
        if (refuelOnLaunch) ShipState.FillTank(); // capped at the tank size, never more
        SceneManager.LoadScene(hubSceneName);

        // Only reached if the load failed; give control back.
        if (camHandle != null) camHandle.Release();
        ShipCinematics.Unfreeze(frozen);
    }

    private void PlacePlayerAtRocket()
    {
        if (player == null) return;

        Vector3 up = PlanetUp(rocket.position);
        Vector3 pos;
        Quaternion rot;
        if (arrivalSpawnPoint != null)
        {
            pos = arrivalSpawnPoint.position;
            rot = arrivalSpawnPoint.rotation;
        }
        else
        {
            Vector3 side = Vector3.ProjectOnPlane(rocket.right, up).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
            pos = rocket.position + side * (radius + 2f) + up * 2f; // just outside the boarding radius
            rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(rocket.position - pos, up), up);
        }

        Rigidbody body = player.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.position = pos;
            body.rotation = rot;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        }
        player.SetPositionAndRotation(pos, rot);
        Physics.SyncTransforms();
    }

    // On a round planet "up" points away from the GravityAttractor; on a flat map it's world up.
    private static Vector3 PlanetUp(Vector3 at)
    {
        GravityAttractor attractor = GravityAttractor.Main != null ? GravityAttractor.Main : FindAnyObjectByType<GravityAttractor>();
        if (attractor == null) return Vector3.up;
        Vector3 up = at - attractor.Center;
        return up.sqrMagnitude > 0.0001f ? up.normalized : Vector3.up;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
        Gizmos.DrawWireSphere(rocket != null ? rocket.position : transform.position, radius);
    }
}
