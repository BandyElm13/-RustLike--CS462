// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The ship's "brain" in the Hub. Put this on the Starship (root object).
///
///  - Keeps the ship parked in orbit around the current planet (it follows the planet around the Sun
///    and slowly circles it), and carries the player along while they walk around inside.
///  - Travel: plays the planetary injection cinematic. The ship burns out of orbit and flies a curve to the
///    selected planet's orbit while the camera chases it from outside. The fuel cost depends on distance.
///  - Remembers the current planet and fuel between scenes (see ShipState at the bottom of this file).
///
/// Screen1Script calls TravelTo(). LandLaunchScript uses the parking helpers to land/launch.
///
/// Setup: place the Starship next to the Home planet exactly how you want it to sit in orbit
/// (window facing the planet). That placement is copied for every planet, scaled to the planet's size.
/// </summary>
[DefaultExecutionOrder(100)] // runs after the player controller and the planets each physics step
public class PlanetaryInjectionTransition : MonoBehaviour
{
    [Header("Ship & Planets")]
    [Tooltip("The ship that moves. Empty = this object.")]
    [SerializeField] private Transform ship;
    [Tooltip("Planet the ship starts at in a new run (your home planet, e.g. XP2-010). " +
             "Empty = the planet named in 'Start Planet Name', or else the planet the Starship is placed next to.")]
    [SerializeField] private PlanetOrbit homePlanet;
    [Tooltip("Used only if Home Planet is empty: the PlanetOrbit name of the starting planet.")]
    [SerializeField] private string startPlanetName = "XP2-010";
    [Tooltip("Planets shown on the monitors, in order. Empty = every PlanetOrbit in the scene, sorted by distance from the Sun.")]
    [SerializeField] private List<PlanetOrbit> planets = new List<PlanetOrbit>();
    [Tooltip("The player in this scene. Empty = the object tagged Player. Keep the Player OUTSIDE the Starship in the Hierarchy.")]
    [SerializeField] private Transform player;
    [Tooltip("Optional empty INSIDE the Starship (child of it) where the player stands when the Hub loads. " +
             "Empty = wherever you placed the Player relative to the ship.")]
    [SerializeField] private Transform playerSpawnPoint;

    [Header("Parking Orbit")]
    [Tooltip("ON (recommended): while the ship is parked (you walking around inside, or looking at a monitor) the ship " +
             "and the planets' orbits hold still, so the floor never moves out from under you. Planets still spin, and " +
             "the orbits run again during the travel cinematic. " +
             "OFF: the ship keeps orbiting and tries to drag the player along. With a big/fast system (e.g. a planet " +
             "25000 units from the Sun at 4 deg/s moves ~1700 units/second) it leaves the player behind in space.")]
    [UnityEngine.Serialization.FormerlySerializedAs("holdStillWhileWalking")]
    [SerializeField] private bool holdStillInOrbit = true;
    [Tooltip("Safety net: if the player ever ends up outside the ship's hull, or drops more than Rescue Drop Distance " +
             "below the spawn spot (e.g. through a gap in the floor), put them back at the spawn spot.")]
    [SerializeField] private bool rescuePlayer = true;
    [SerializeField] private float rescueDropDistance = 4f;
    [Tooltip("How fast the ship circles the planet it is parked at (degrees per second). 0 = hold position. Keep it small.")]
    [SerializeField] private float orbitDegreesPerSecond = 1f;

    [Header("Fuel (one ship tank)")]
    [Tooltip("Size of the ship's fuel tank. Fuel never goes above this.")]
    [SerializeField] private float maxFuel = 100f;
    [Tooltip("Fuel at the start of a new run (capped at Max Fuel).")]
    [SerializeField] private float startingFuel = 100f;
    [Tooltip("Fuel used to launch from a planet's surface back into orbit.")]
    [SerializeField] private float launchFuelCost = 10f;
    [Tooltip("Flat fuel cost of any trip between planets.")]
    [SerializeField] private float tripBaseCost = 5f;
    [Tooltip("Extra fuel for a trip right across the solar system. Shorter trips cost a share of this " +
             "(distance / system width), so costs fit the tank whatever size your system is.")]
    [SerializeField] private float tripDistanceCost = 40f;
    [Tooltip("Fuel recharged per second while parked in orbit (solar panels). Stops at Max Fuel. 0 = off.")]
    [SerializeField] private float fuelRechargePerSecond = 0.25f;

    [Header("Travel Cinematic")]
    [Tooltip("World units per second used to work out how long a trip takes.")]
    [SerializeField] private float travelSpeed = 60f;
    [SerializeField] private float minTravelSeconds = 4f;
    [SerializeField] private float maxTravelSeconds = 10f;
    [Tooltip("Local axis that points out of the ship's nose (the way it flies). (0,0,1) = forward. " +
             "If the ship flies sideways or backwards, change this, e.g. (0,1,0) for a standing rocket.")]
    [SerializeField] private Vector3 noseAxis = Vector3.forward;
    [Tooltip("How quickly the ship turns to face where it's flying.")]
    [SerializeField] private float turnSharpness = 3f;
    [Tooltip("Field of view added at top speed for a little 'warp' feel.")]
    [SerializeField] private float fovKick = 15f;

    [Header("Chase Camera")]
    [Tooltip("Distance behind the ship for cinematic shots. 0 = automatic from the ship's size.")]
    [SerializeField] private float chaseDistance = 0f;
    [Tooltip("Height above the ship for cinematic shots, as a fraction of the chase distance.")]
    [SerializeField] private float chaseHeight = 0.35f;
    [Tooltip("Seconds to blend between the player's view and the chase view.")]
    [SerializeField] private float cameraBlendSeconds = 1.25f;

    // ---- Public state for the monitors / land button ----
    public Transform Ship => ship;
    public Transform Player => player;
    public Camera PlayerCamera => ShipCinematics.FindPlayerCamera(player);
    public IReadOnlyList<PlanetOrbit> Planets => planets;
    public PlanetOrbit CurrentPlanet { get; private set; }
    /// <summary>The starting (home) planet.</summary>
    public PlanetOrbit HomePlanet => homePlanet;
    public PlanetOrbit TravelTarget { get; private set; }
    public bool IsTravelling { get; private set; }
    public bool IsParked => parked;
    public bool IsBusy => IsTravelling || ShipCinematics.IsPlaying;
    public float Fuel => Mathf.Max(0f, ShipState.Fuel);
    public float MaxFuel => maxFuel;
    public float LaunchFuelCost => launchFuelCost;
    /// <summary>Set by LandLaunchScript while landing/launching so Screen 1 can show it. Null = normal.</summary>
    public string StatusOverride { get; set; }
    public float CameraBlendSeconds => cameraBlendSeconds;

    public string StatusText
    {
        get
        {
            if (!string.IsNullOrEmpty(StatusOverride)) return StatusOverride;
            if (IsTravelling && TravelTarget != null) return "INJECTION BURN -> " + TravelTarget.PlanetName;
            return CurrentPlanet != null ? "IN ORBIT: " + CurrentPlanet.PlanetName : "DRIFTING";
        }
    }

    private Rigidbody shipBody;
    private Rigidbody playerBody;
    private bool parked;
    private float orbitAngle;

    // Authored layout, measured from where the ship was placed next to the home planet.
    private Vector3 parkDirection = Vector3.back;
    private Quaternion parkRotation = Quaternion.identity;
    private float parkRatio = 3f; // parking distance / planet radius
    private float shipSize;
    private Renderer[] shipRenderers;
    private Vector3 authoredPlayerLocalPos;
    private Vector3 authoredPlayerLocalFwd = Vector3.forward;

    private void Awake()
    {
        if (ship == null) ship = transform;
        shipSize = MeasureShip();
        if (player == null) player = ShipCinematics.FindPlayer();
        if (player != null)
        {
            // A Rigidbody player nested under the moving ship gets moved twice (by the parent AND by physics)
            // and flies off. Take it out of the ship; the scripts carry it when needed.
            if (player.IsChildOf(ship))
            {
                Debug.LogWarning("PlanetaryInjectionTransition: the Player was a child of the Starship. Moving it out " +
                                 "(drag the Player out of the Starship in the Hierarchy to stop this warning).", this);
                player.SetParent(null, true);
            }
            playerBody = player.GetComponent<Rigidbody>();

            // Inside the ship "down" is the ship's floor, not a planet. If a planet in the Hub still has a
            // GravityAttractor (e.g. the Planet1Model prefab), this stops it pulling the player out of the ship.
            GravityBody gravity = player.GetComponent<GravityBody>();
            if (gravity != null) gravity.useWorldGravity = true;
        }

        planets.RemoveAll(p => p == null);
        if (planets.Count == 0)
        {
            planets.AddRange(FindObjectsByType<PlanetOrbit>());
            planets.Sort((a, b) => a.OrbitRadius.CompareTo(b.OrbitRadius));
        }
        if (homePlanet == null) homePlanet = FindPlanet(startPlanetName);
        if (homePlanet == null) homePlanet = NearestPlanetToShip(); // the one you parked the ship beside
        if (homePlanet != null && !planets.Contains(homePlanet)) planets.Insert(0, homePlanet);

        if (homePlanet == null)
        {
            // e.g. the Starship prefab was used in a planet scene with these scripts still on it.
            Debug.LogWarning("PlanetaryInjectionTransition: no planets (PlanetOrbit) in this scene, so the ship controls are off.", this);
            enabled = false;
            return;
        }

        // Planets have not moved yet (PlanetOrbit waits until Start), so this is the layout you built.
        parkRotation = ship.rotation;
        if (player != null)
        {
            authoredPlayerLocalPos = ship.InverseTransformPoint(player.position);
            authoredPlayerLocalFwd = Quaternion.Inverse(ship.rotation) * player.forward;
        }
        if (homePlanet != null)
        {
            Vector3 offset = ship.position - homePlanet.transform.position;
            float radius = Mathf.Max(0.01f, homePlanet.SurfaceRadius);
            float ratio = offset.magnitude / radius;
            if (offset.sqrMagnitude < 0.0001f || ratio < 1.1f || ratio > 50f)
            {
                Debug.LogWarning("PlanetaryInjectionTransition: the Starship isn't placed near the Home planet. " +
                                 "Using a default parking spot. Move the Starship next to Home (window facing it) to choose your own.", this);
                offset = -ship.forward;
                ratio = 3f;
            }
            parkDirection = offset.normalized;
            parkRatio = ratio;
        }

        shipBody = ship.GetComponent<Rigidbody>();
        if (shipBody == null) shipBody = ship.gameObject.AddComponent<Rigidbody>();
        shipBody.isKinematic = true;
        shipBody.useGravity = false;
        shipBody.interpolation = RigidbodyInterpolation.Interpolate;

        ShipState.MaxFuel = Mathf.Max(1f, maxFuel);
        if (ShipState.Fuel < 0f) ShipState.SetFuel(startingFuel); // new run
        else ShipState.SetFuel(ShipState.Fuel);                     // clamp anything carried over
    }

    private void Start()
    {
        // Planets are in their saved spots now. Put the ship in orbit around the current planet.
        CurrentPlanet = FindPlanet(ShipState.CurrentPlanetName) ?? homePlanet;
        if (CurrentPlanet == null) return;
        ShipState.CurrentPlanetName = CurrentPlanet.PlanetName;
        orbitAngle = ShipState.ShipOrbitAngle;

        // 1) Ship first, 2) then the player to a safe spot inside it, with all motion cleared.
        Pose pose = ParkingPose(CurrentPlanet, CurrentPlanet.transform.position);
        TeleportShip(pose);
        PlacePlayerInShip();
        parked = true;
        // Set before the first physics step so the planets can't slide away from the freshly parked ship.
        PlanetOrbit.Paused = holdStillInOrbit;
    }

    /// <summary>True while the player is walking around (not frozen in a monitor view or cinematic).</summary>
    private bool PlayerWalking => playerBody != null && !playerBody.isKinematic;

    private void OnDisable() => PlanetOrbit.Paused = false;

    private void FixedUpdate()
    {
        if (!parked || CurrentPlanet == null) return;

        float dt = Time.fixedDeltaTime;
        if (fuelRechargePerSecond > 0f && ShipState.Fuel < ShipState.MaxFuel)
            ShipState.AddFuel(fuelRechargePerSecond * dt); // AddFuel stops at Max Fuel

        // Parked: freeze the ship and the planets' orbits so the floor never moves under the player.
        // (A planet far from the Sun moves tens of units every physics step; nothing can carry a walking
        // Rigidbody player along reliably at that speed, so the ship would simply fly off without them.)
        PlanetOrbit.Paused = holdStillInOrbit;

        if (rescuePlayer && PlayerWalking && PlayerLost(out string why))
        {
            Debug.LogWarning($"PlanetaryInjectionTransition: the player {why}; putting them back at the spawn spot. " +
                             "If this keeps happening, check the floor collider (see HUB_SETUP_GUIDE troubleshooting).", this);
            PlacePlayerInShip();
        }

        if (holdStillInOrbit) return;

        orbitAngle = Mathf.Repeat(orbitAngle + orbitDegreesPerSecond * dt, 360f);
        ShipState.ShipOrbitAngle = orbitAngle;

        Pose target = ParkingPose(CurrentPlanet, CurrentPlanet.OrbitPosition);
        Vector3 oldPos = shipBody.position;
        Vector3 step = target.position - oldPos;

        shipBody.MovePosition(target.position);
        shipBody.MoveRotation(target.rotation);

        // Only with Hold Still In Orbit OFF: carry a walking player by adding the ship's motion to
        // their velocity (the controller resets velocity every step, so it's re-added every step).
        // Skipped for big jumps or if the player isn't actually aboard, so it can never fling them.
        if (PlayerWalking && step.magnitude < 5f && IsAboard(playerBody.position))
        {
            Vector3 spin = Vector3.up * (orbitDegreesPerSecond * Mathf.Deg2Rad);
            Vector3 carry = step / dt + Vector3.Cross(spin, playerBody.position - oldPos);
            playerBody.linearVelocity += Vector3.ClampMagnitude(carry, 50f);
        }
    }

    // Roughly inside the ship (within its size from the ship's renderer center).
    private bool IsAboard(Vector3 point)
    {
        Bounds hull = ShipBounds();
        hull.Expand(1f);
        return hull.Contains(point);
    }

    /// <summary>World bounds of all the ship's renderers (body, monitors, button...).</summary>
    private Bounds ShipBounds()
    {
        bool any = false;
        Bounds b = new Bounds(ship.position, Vector3.one * ShipSize() * 2f);
        if (shipRenderers == null) shipRenderers = ship.GetComponentsInChildren<Renderer>();
        foreach (Renderer r in shipRenderers)
        {
            if (r == null || r is ParticleSystemRenderer || (player != null && r.transform.IsChildOf(player))) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private bool PlayerLost(out string why)
    {
        why = null;
        if (player == null || playerBody == null) return false;
        Vector3 p = playerBody.position;
        Bounds hull = ShipBounds();
        hull.Expand(2f);
        if (!hull.Contains(p)) { why = "left the ship's hull"; return true; }
        float drop = Vector3.Dot(SpawnPose().position - p, ship.up);
        if (drop > rescueDropDistance) { why = $"fell {drop:0.0} units below the spawn spot"; return true; }
        return false;
    }

    /// <summary>Where the player stands inside the ship: the spawn point, or where you placed them relative to the ship.</summary>
    private Pose SpawnPose()
    {
        Vector3 pos;
        Vector3 fwd;
        if (playerSpawnPoint != null)
        {
            pos = playerSpawnPoint.position;
            fwd = playerSpawnPoint.forward;
        }
        else
        {
            pos = ship.TransformPoint(authoredPlayerLocalPos);
            fwd = ship.rotation * authoredPlayerLocalFwd;
        }
        // Keep the player upright (world gravity in the Hub); only take the facing.
        fwd = Vector3.ProjectOnPlane(fwd, Vector3.up);
        Quaternion rot = fwd.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(fwd, Vector3.up)
                                                    : (player != null ? player.rotation : Quaternion.identity);
        return new Pose(pos, rot);
    }

    /// <summary>
    /// Puts the player at the spawn point (or the same spot relative to the ship as you placed them),
    /// facing the same way, with velocity cleared and physics synced, so nothing can push or launch them.
    /// </summary>
    private void PlacePlayerInShip()
    {
        if (player == null) return;
        Pose pose = SpawnPose();
        TeleportPlayer(pose.position, pose.rotation);
    }

    /// <summary>Teleport the player safely (Rigidbody and/or CharacterController).</summary>
    public void TeleportPlayer(Vector3 pos, Quaternion rot)
    {
        if (player == null) return;
        CharacterController cc = player.GetComponent<CharacterController>();
        bool ccWasOn = cc != null && cc.enabled;
        if (ccWasOn) cc.enabled = false; // a CharacterController ignores/undoes transform moves while enabled

        player.SetPositionAndRotation(pos, rot);
        if (playerBody != null)
        {
            playerBody.position = pos;
            playerBody.rotation = rot;
            if (!playerBody.isKinematic)
            {
                playerBody.linearVelocity = Vector3.zero;
                playerBody.angularVelocity = Vector3.zero;
            }
        }
        Physics.SyncTransforms();
        if (ccWasOn) cc.enabled = true;
    }

    // ------------------------------------------------------------------ Travel

    private PlanetOrbit NearestPlanetToShip()
    {
        PlanetOrbit best = null;
        float bestDist = float.MaxValue;
        foreach (PlanetOrbit p in planets)
        {
            if (p == null) continue;
            // Measured from the surface so a big planet further away doesn't lose to a tiny close one.
            float d = Vector3.Distance(ship.position, p.transform.position) - p.SurfaceRadius;
            if (d < bestDist) { bestDist = d; best = p; }
        }
        return best;
    }

    public PlanetOrbit FindPlanet(string planetName)
    {
        if (string.IsNullOrEmpty(planetName)) return null;
        foreach (PlanetOrbit p in planets)
            if (p != null && string.Equals(p.PlanetName, planetName, System.StringComparison.OrdinalIgnoreCase))
                return p;
        return null;
    }

    public float DistanceTo(PlanetOrbit target)
    {
        if (target == null || CurrentPlanet == null) return 0f;
        return Vector3.Distance(CurrentPlanet.transform.position, target.transform.position);
    }

    /// <summary>
    /// Fuel a trip from the current planet would cost right now (the planets move, so it changes):
    /// Trip Base Cost + Trip Distance Cost x (distance / width of the solar system).
    /// </summary>
    public int FuelCost(PlanetOrbit target)
    {
        if (target == null || target == CurrentPlanet) return 0;
        float share = Mathf.Clamp01(DistanceTo(target) / SystemWidth());
        return Mathf.CeilToInt(tripBaseCost + share * tripDistanceCost);
    }

    // Widest possible trip: across the biggest orbit (2 x radius). Used to scale trip costs.
    private float SystemWidth()
    {
        float maxRadius = 0f;
        foreach (PlanetOrbit p in planets) if (p != null) maxRadius = Mathf.Max(maxRadius, p.OrbitRadius);
        return Mathf.Max(1f, maxRadius * 2f);
    }

    public bool CanTravelTo(PlanetOrbit target, out string reason)
    {
        reason = "";
        if (target == null) { reason = "NO DESTINATION SELECTED"; return false; }
        if (IsTravelling || !string.IsNullOrEmpty(StatusOverride)) { reason = "SHIP BUSY"; return false; }
        if (target == CurrentPlanet) { reason = "ALREADY IN ORBIT OF " + target.PlanetName.ToUpper(); return false; }
        int cost = FuelCost(target);
        if (ShipState.Fuel < cost) { reason = $"NOT ENOUGH FUEL: TRIP {cost}, TANK {Mathf.FloorToInt(Fuel)}"; return false; }
        return true;
    }

    /// <summary>Start the injection cinematic to the target planet. Returns false (with a monitor message) if not allowed.</summary>
    public bool TravelTo(PlanetOrbit target)
    {
        if (!CanTravelTo(target, out string reason))
        {
            ShipState.Flash(reason);
            return false;
        }
        StartCoroutine(TravelRoutine(target, FuelCost(target)));
        return true;
    }

    private IEnumerator TravelRoutine(PlanetOrbit to, int cost)
    {
        IsTravelling = true;
        TravelTarget = to;
        ShipCinematics.Begin();
        ShipState.UseFuel(cost);
        ShipState.Flash($"INJECTION BURN: {to.PlanetName.ToUpper()}  (-{cost} FUEL)", 3f);

        EnterCinematicMode();
        ShipCinematics.FrozenPlayer frozen = ShipCinematics.FreezePlayer(player, ship, true);
        ShipCinematics.CameraHandle cam = ShipCinematics.TakeCamera(PlayerCamera);
        PlanetOrbit.Paused = false; // the solar system moves while we fly (the player is locked to the ship)

        PlanetOrbit from = CurrentPlanet;
        Vector3 p0 = ship.position;
        Vector3 outDir = from != null ? (p0 - from.transform.position).normalized : ship.TransformDirection(Nose);
        Quaternion travelRot = ship.rotation;
        Vector3 flyDir = ship.TransformDirection(Nose);
        Vector3 lastPos = p0;

        float duration = Mathf.Clamp(Vector3.Distance(p0, ParkingPoseNow(to).position) / Mathf.Max(1f, travelSpeed),
                                     minTravelSeconds, Mathf.Max(minTravelSeconds, maxTravelSeconds));
        float baseFov = cam != null ? cam.BaseFov : 60f;
        float chase = ChaseDistance();
        float t = 0f;

        // Fly the curve.
        while (t < duration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / duration);
            float s = u * u * (3f - 2f * u);

            Pose end = ParkingPoseNow(to);
            Vector3 inDir = (end.position - to.transform.position).normalized;
            float handle = Vector3.Distance(p0, end.position) * 0.35f;
            Vector3 pos = Bezier(p0, p0 + outDir * handle, end.position + inDir * handle, end.position, s);

            Vector3 moved = pos - lastPos;
            lastPos = pos;
            if (moved.sqrMagnitude > 0.000001f) flyDir = moved.normalized;

            Vector3 nose = travelRot * Nose;
            Quaternion face = Quaternion.FromToRotation(nose, flyDir) * travelRot;
            travelRot = Quaternion.Slerp(travelRot, face, 1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, u));
            ship.SetPositionAndRotation(pos, Quaternion.Slerp(travelRot, end.rotation, settle));

            if (cam != null)
            {
                Pose chasePose = ChasePose(pos, flyDir, chase);
                float blendIn = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(0.01f, cameraBlendSeconds));
                // No extra smoothing: the chase pose is already smooth, and smoothing a camera that follows
                // a ship moving hundreds of units per second makes it lag far behind (outside the ship).
                cam.SetPose(Lerp(cam.HomePose, chasePose, blendIn), 0f);
                cam.Camera.fieldOfView = baseFov + fovKick * Mathf.Sin(u * Mathf.PI);
            }
            yield return null;
        }

        CurrentPlanet = to;
        ShipState.CurrentPlanetName = to.PlanetName;
        PlanetOrbit.Paused = holdStillInOrbit; // arrived: stop the orbits again before the camera returns

        // Settle into orbit while the camera goes back to the player.
        float back = 0f;
        Pose chaseEnd = cam != null ? cam.CurrentPose : default;
        while (cam != null && back < cameraBlendSeconds)
        {
            back += Time.deltaTime;
            ship.SetPositionAndRotation(ParkingPoseNow(to).position, ParkingPoseNow(to).rotation);
            float w = Mathf.SmoothStep(0f, 1f, back / cameraBlendSeconds);
            cam.SetPose(Lerp(chaseEnd, cam.HomePose, w), 0f);
            cam.Camera.fieldOfView = baseFov;
            yield return null;
        }

        ExitCinematicMode();
        if (cam != null) cam.Release();
        ShipCinematics.Unfreeze(frozen);

        ShipState.Flash(to.CanLand
            ? $"ORBIT ESTABLISHED: {to.PlanetName.ToUpper()}. LANDING PERMITTED."
            : $"ORBIT ESTABLISHED: {to.PlanetName.ToUpper()}. RESTRICTED ACCESS - NO LANDING.", 4f);

        TravelTarget = null;
        IsTravelling = false;
        ShipCinematics.End();
    }

    // ------------------------------------------------------------------ Helpers (also used by LandLaunchScript)

    private Vector3 Nose => noseAxis.sqrMagnitude > 0.0001f ? noseAxis.normalized : Vector3.forward;

    /// <summary>Where the ship parks around a planet at a given planet position.</summary>
    public Pose ParkingPose(PlanetOrbit planet, Vector3 planetPosition)
    {
        Quaternion around = Quaternion.AngleAxis(orbitAngle, Vector3.up);
        return new Pose(planetPosition + around * parkDirection * ParkingDistance(planet), around * parkRotation);
    }

    /// <summary>Parking pose using the planet's visible position (use from Update / coroutines).</summary>
    public Pose ParkingPoseNow(PlanetOrbit planet) => ParkingPose(planet, planet.transform.position);

    /// <summary>World direction from the planet's center out to the parking spot.</summary>
    public Vector3 ParkingDirection => Quaternion.AngleAxis(orbitAngle, Vector3.up) * parkDirection;

    public float ParkingDistance(PlanetOrbit planet)
    {
        if (planet == null) return 0f;
        if (planet.ShipOrbitDistance > 0f) return planet.ShipOrbitDistance;
        return Mathf.Max(planet.SurfaceRadius * parkRatio, planet.SurfaceRadius + ShipSize());
    }

    /// <summary>Stop the parked-orbit motion so a cinematic can move the ship by hand.</summary>
    public void EnterCinematicMode()
    {
        parked = false;
        if (shipBody != null) shipBody.interpolation = RigidbodyInterpolation.None;
    }

    /// <summary>Back to normal parked orbit around CurrentPlanet.</summary>
    public void ExitCinematicMode()
    {
        if (CurrentPlanet != null)
        {
            Pose pose = ParkingPoseNow(CurrentPlanet);
            ship.SetPositionAndRotation(pose.position, pose.rotation);
        }
        if (shipBody != null)
        {
            shipBody.position = ship.position;
            shipBody.rotation = ship.rotation;
            shipBody.interpolation = RigidbodyInterpolation.Interpolate;
        }
        parked = true;
        PlanetOrbit.Paused = holdStillInOrbit;
    }

    /// <summary>Size of the ship (largest bounds extent), used for camera distance and landing height.</summary>
    public float ShipSize()
    {
        if (shipSize <= 0f) shipSize = MeasureShip();
        return shipSize;
    }

    private float MeasureShip()
    {
        bool any = false;
        Bounds b = default;
        foreach (Renderer r in ship.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || (player != null && r.transform.IsChildOf(player))) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? Mathf.Max(0.5f, Mathf.Max(b.extents.x, b.extents.y, b.extents.z)) : 5f;
    }

    public float ChaseDistance() => chaseDistance > 0f ? chaseDistance : ShipSize() * 3f;

    /// <summary>A camera spot behind and above the ship looking at it.</summary>
    public Pose ChasePose(Vector3 shipPos, Vector3 forward, float distance)
    {
        Vector3 up = Vector3.up;
        if (Mathf.Abs(Vector3.Dot(forward.normalized, up)) > 0.95f) up = ship.forward;
        Vector3 camPos = shipPos - forward.normalized * distance + up * distance * chaseHeight;
        return new Pose(camPos, Quaternion.LookRotation(shipPos - camPos, up));
    }

    public static Pose Lerp(Pose a, Pose b, float t) =>
        new Pose(Vector3.Lerp(a.position, b.position, t), Quaternion.Slerp(a.rotation, b.rotation, t));

    private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    // Moves the ship instantly. (The player is placed afterwards by PlacePlayerInShip.)
    private void TeleportShip(Pose pose)
    {
        ship.SetPositionAndRotation(pose.position, pose.rotation);
        if (shipBody != null)
        {
            shipBody.position = pose.position;
            shipBody.rotation = pose.rotation;
        }
        Physics.SyncTransforms();
    }
}

// =====================================================================================
// Shared helpers for the hub scripts. These are plain classes (not components), kept in
// this file so the hub world stays at the 8 scripts from the plan.
// =====================================================================================

/// <summary>
/// Ship state that survives scene loads (Hub -> Planet 1 -> Hub). Static, like RunTimer.
/// Call ShipState.ResetRun() when a brand-new run starts (e.g. from PressPlay) to go back to Home with full fuel.
/// </summary>
public static class ShipState
{
    /// <summary>Planet the ship is at (matches PlanetOrbit.PlanetName). Null = the home planet.</summary>
    public static string CurrentPlanetName;
    /// <summary>Fuel left in the ship's tank. -1 = not set yet (the Hub fills it with Starting Fuel).</summary>
    public static float Fuel = -1f;
    /// <summary>Tank size (set by the Hub's PlanetaryInjectionTransition).</summary>
    public static float MaxFuel = 100f;

    /// <summary>Set the fuel, always kept between 0 and MaxFuel.</summary>
    public static void SetFuel(float amount) => Fuel = Mathf.Clamp(amount, 0f, MaxFuel);
    public static void AddFuel(float amount) => SetFuel(Mathf.Max(0f, Fuel) + amount);
    public static void UseFuel(float amount) => SetFuel(Mathf.Max(0f, Fuel) - amount);
    public static void FillTank() => SetFuel(MaxFuel);
    /// <summary>Angle of the ship around its planet, so it comes back to the same spot.</summary>
    public static float ShipOrbitAngle;
    /// <summary>Set when the ship lands; the planet scene uses it to put the player next to the rocket.</summary>
    public static bool ArrivedByShip;
    /// <summary>Set by ReturnToShip; the Hub plays the launch-to-orbit cinematic when it sees it.</summary>
    public static bool ArrivingFromSurface;

    private static readonly Dictionary<string, float> orbitAngles = new Dictionary<string, float>();

    public static string Message { get; private set; } = "";
    private static float messageUntil;

    /// <summary>Show a short message on the ship's main monitor.</summary>
    public static void Flash(string message, float seconds = 3f)
    {
        Message = message ?? "";
        messageUntil = Time.unscaledTime + seconds;
    }

    public static bool HasMessage => !string.IsNullOrEmpty(Message) && Time.unscaledTime < messageUntil;

    public static bool TryGetOrbitAngle(string planetName, out float angle) =>
        orbitAngles.TryGetValue(planetName ?? "", out angle);

    public static void SetOrbitAngle(string planetName, float angle) => orbitAngles[planetName ?? ""] = angle;

    public static void ResetRun()
    {
        CurrentPlanetName = null;
        Fuel = -1f;
        MaxFuel = 100f;
        ShipOrbitAngle = 0f;
        ArrivedByShip = false;
        ArrivingFromSurface = false;
        orbitAngles.Clear();
        Message = "";
        messageUntil = 0f;
    }

    // Start every Play session fresh, even if Domain Reload is turned off in the editor.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => ResetRun();
}

/// <summary>
/// Cinematic helpers: freeze the player, borrow their camera, prompts, and screen fades.
/// </summary>
public static class ShipCinematics
{
    private static int playing;

    /// <summary>True while any hub cinematic (monitor view, travel, landing) is running.</summary>
    public static bool IsPlaying => playing > 0;
    public static void Begin() => playing++;
    public static void End() => playing = Mathf.Max(0, playing - 1);

    private static float invulnerableUntil = -1f;

    /// <summary>
    /// True while the player must not take damage: during any ship cinematic (travel, landing, launch,
    /// monitor view) and for a short grace time requested with GrantInvulnerability (boarding countdown,
    /// arriving on a planet). PlayerStats.takeDamage and EnemyStats.PlayerAlive check this.
    /// </summary>
    public static bool PlayerInvulnerable => IsPlaying || Time.time < invulnerableUntil;

    /// <summary>Keep the player invulnerable for at least this many more seconds.</summary>
    public static void GrantInvulnerability(float seconds) =>
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        playing = 0;
        invulnerableUntil = -1f;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // A scene change kills running coroutines, so nothing is "playing" anymore.
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) playing = 0;
    }

    public static Transform FindPlayer()
    {
        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found != null) return found.transform;
        FirstPersonController fpc = Object.FindAnyObjectByType<FirstPersonController>();
        return fpc != null ? fpc.transform : null;
    }

    public static Camera FindPlayerCamera(Transform player)
    {
        if (player != null)
        {
            FirstPersonController fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null && fpc.Camera != null) return fpc.Camera;
            Camera cam = player.GetComponentInChildren<Camera>();
            if (cam != null) return cam;
        }
        return Camera.main;
    }

    /// <summary>
    /// How well the player is aiming at 'target' (a monitor, the button...).
    /// Returns 0 when the crosshair ray hits it, the aim error in degrees when it's within the aim-assist cone,
    /// or -1 when it can't be used (too far, not aimed at, or something that isn't part of the ship is in the way).
    ///  - Ship parts (body, window, other screens) never block: only colliders outside 'shipRoot' do.
    ///  - The player's own colliders are ignored.
    ///  - 'log' (optional) collects what the ray hit, for debugging.
    /// </summary>
    public static float AimAt(Transform target, Camera cam, Transform player, Transform shipRoot,
                              float range, float coneDegrees, System.Text.StringBuilder log = null)
    {
        if (target == null || cam == null) { log?.Append($"[{(target != null ? target.name : "null")}] no camera\n"); return -1f; }
        Vector3 origin = cam.transform.position;
        Vector3 forward = cam.transform.forward;

        // 1) Straight ray: is the target anywhere along it before a non-ship blocker?
        RaycastHit[] hits = Physics.RaycastAll(origin, forward, range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        log?.Append($"[{target.name}] camera '{cam.name}', range {range:0.0}, {hits.Length} hit(s):");
        foreach (RaycastHit hit in hits)
        {
            log?.Append($" {hit.transform.name}@{hit.distance:0.00}");
            if (player != null && hit.transform.IsChildOf(player)) continue;
            if (hit.transform == target || hit.transform.IsChildOf(target)) { log?.Append(" => HIT TARGET\n"); return 0f; }
            if (shipRoot != null && hit.transform.IsChildOf(shipRoot)) continue; // ship body / window: see through
            log?.Append(" => blocked\n");
            return -1f;
        }

        // 2) Aim assist: close enough to the crosshair and nothing outside the ship in between.
        if (coneDegrees <= 0f) { log?.Append(" => missed\n"); return -1f; }
        Collider[] colliders = target.GetComponentsInChildren<Collider>();
        float best = -1f;
        foreach (Collider c in colliders)
        {
            if (c == null || !c.enabled) continue;
            Bounds b = c.bounds;
            Vector3 alongAim = origin + forward * Mathf.Max(0.1f, Vector3.Dot(b.center - origin, forward));
            Vector3 point = b.ClosestPoint(alongAim);
            Vector3 to = point - origin;
            float dist = to.magnitude;
            if (dist > range || dist < 0.001f) continue;
            float angle = Vector3.Angle(forward, to);
            if (angle > coneDegrees || (best >= 0f && angle >= best)) continue;
            if (IsBlocked(origin, point, target, player, shipRoot)) continue;
            best = angle;
        }
        log?.Append(best >= 0f ? $" => aim assist {best:0.0} deg\n" : $" => missed (outside {coneDegrees:0}-deg cone or range)\n");
        return best;
    }

    private static bool IsBlocked(Vector3 from, Vector3 to, Transform target, Transform player, Transform shipRoot)
    {
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.001f) return false;
        foreach (RaycastHit hit in Physics.RaycastAll(from, dir / dist, dist - 0.02f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = hit.transform;
            if (t == target || t.IsChildOf(target)) continue;
            if (player != null && t.IsChildOf(player)) continue;
            if (shipRoot != null && t.IsChildOf(shipRoot)) continue;
            return true;
        }
        return false;
    }

    /// <summary>Old yes/no version of AimAt (crosshair only, no aim assist).</summary>
    public static bool IsLookingAt(Transform target, Camera cam, Transform player, float range) =>
        AimAt(target, cam, player, null, range, 0f) >= 0f;

    /// <summary>Make sure something can be aimed at: adds a collider if it (and its children) have none.</summary>
    public static void EnsureCollider(Transform target)
    {
        if (target == null || target.GetComponentInChildren<Collider>() != null) return;
        MeshFilter mf = target.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
            target.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        else
            target.gameObject.AddComponent<BoxCollider>();
    }

    // ---------------------------------------------------------------- Player freeze

    public sealed class FrozenPlayer
    {
        public Transform player;
        public Transform oldParent;
        public Behaviour controller;
        public Behaviour shooting;
        public Rigidbody body;
        public bool wasKinematic;
        public RigidbodyInterpolation interpolation;
        public readonly List<Renderer> hidden = new List<Renderer>();
    }

    /// <summary>
    /// Stops the player moving/looking/shooting. Optionally parents them to 'parentTo' (the ship) so they
    /// ride along, and hides the first-person hand so it doesn't float in front of a cinematic camera.
    /// </summary>
    public static FrozenPlayer FreezePlayer(Transform player, Transform parentTo, bool hideViewModel)
    {
        if (player == null) return null;
        FrozenPlayer f = new FrozenPlayer { player = player, oldParent = player.parent };

        FirstPersonController fpc = player.GetComponent<FirstPersonController>();
        if (fpc != null && fpc.enabled) { fpc.enabled = false; f.controller = fpc; }

        PlayerShooting gun = player.GetComponentInChildren<PlayerShooting>();
        if (gun != null && gun.enabled) { gun.enabled = false; f.shooting = gun; }

        f.body = player.GetComponent<Rigidbody>();
        if (f.body != null)
        {
            f.wasKinematic = f.body.isKinematic;
            f.interpolation = f.body.interpolation;
            if (!f.body.isKinematic) f.body.linearVelocity = Vector3.zero;
            f.body.isKinematic = true;
            f.body.interpolation = RigidbodyInterpolation.None;
        }

        if (parentTo != null) player.SetParent(parentTo, true);

        if (hideViewModel)
        {
            Camera cam = FindPlayerCamera(player);
            if (cam != null && cam.transform.IsChildOf(player))
            {
                foreach (Renderer r in cam.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; f.hidden.Add(r); }
            }
        }
        return f;
    }

    public static void Unfreeze(FrozenPlayer f)
    {
        if (f == null || f.player == null) return;

        f.player.SetParent(f.oldParent, true);
        Physics.SyncTransforms(); // physics must see the player's real spot before it becomes dynamic again
        foreach (Renderer r in f.hidden) if (r != null) r.enabled = true;

        if (f.body != null)
        {
            f.body.position = f.player.position;
            f.body.rotation = f.player.rotation;
            f.body.isKinematic = f.wasKinematic;
            if (!f.body.isKinematic) f.body.linearVelocity = Vector3.zero;
            f.body.interpolation = f.interpolation;
        }
        if (f.shooting != null) f.shooting.enabled = true;
        if (f.controller != null) f.controller.enabled = true;
    }

    // ---------------------------------------------------------------- Camera borrowing

    /// <summary>
    /// The player's camera, detached so a script can fly it around. Release() puts it back exactly where it was.
    /// (Reusing the player's camera keeps its post-processing and audio listener.)
    /// </summary>
    public sealed class CameraHandle
    {
        public Camera Camera { get; }
        public float BaseFov { get; }
        private readonly Transform parent;
        private readonly Vector3 localPos;
        private readonly Quaternion localRot;
        private bool released;

        public CameraHandle(Camera cam)
        {
            Camera = cam;
            BaseFov = cam.fieldOfView;
            parent = cam.transform.parent;
            localPos = cam.transform.localPosition;
            localRot = cam.transform.localRotation;
            cam.transform.SetParent(null, true);
        }

        /// <summary>Where the camera normally sits on the player right now (moves with the ship).</summary>
        public Pose HomePose => parent != null
            ? new Pose(parent.TransformPoint(localPos), parent.rotation * localRot)
            : new Pose(localPos, localRot);

        public Pose CurrentPose => new Pose(Camera.transform.position, Camera.transform.rotation);

        /// <summary>Move toward a pose. smoothing 0 = snap; higher = snappier follow.</summary>
        public void SetPose(Pose target, float smoothing)
        {
            if (Camera == null) return;
            if (smoothing <= 0f)
            {
                Camera.transform.SetPositionAndRotation(target.position, target.rotation);
                return;
            }
            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            Camera.transform.SetPositionAndRotation(
                Vector3.Lerp(Camera.transform.position, target.position, k),
                Quaternion.Slerp(Camera.transform.rotation, target.rotation, k));
        }

        public void Release()
        {
            if (released || Camera == null) return;
            released = true;
            Camera.transform.SetParent(parent, false);
            Camera.transform.localPosition = localPos;
            Camera.transform.localRotation = localRot;
            Camera.fieldOfView = BaseFov;
        }
    }

    public static CameraHandle TakeCamera(Camera cam) => cam != null ? new CameraHandle(cam) : null;

    // ---------------------------------------------------------------- On-screen prompt

    // Drawn like the powerup "G to Grab X" prompt: an amber HoloPanel just below the crosshair.
    private static GameObject promptCanvas;
    private static HoloPanel promptPanel;
    private static TextMeshProUGUI promptText;
    private static object promptOwner;
    private static string promptRaw;
    private static TMP_FontAsset promptFont;

    private const float PromptY = -150f;          // same spot as the powerup grab prompt
    private const float PromptFontSize = 32f;

    /// <summary>True while a prompt is on screen (the powerup grab prompt moves down so they don't overlap).</summary>
    public static bool PromptShowing => promptPanel != null && promptPanel.gameObject.activeInHierarchy;

    /// <summary>Show a prompt (e.g. "[E] Use console" is shown as "E to Use console"). Owner = the script showing it.</summary>
    public static void ShowPrompt(object owner, string text)
    {
        if (promptCanvas == null)
        {
            promptCanvas = HoloPanel.CreateCanvas(null, "Hub Prompt Canvas", 500).gameObject;
            promptPanel = null;
        }

        // A new prompt (different script, or it was hidden) gets the little hologram glitch; a prompt that
        // just updates its text (the return-to-ship countdown) doesn't.
        bool fresh = owner != promptOwner || promptPanel == null || !promptPanel.gameObject.activeSelf;
        promptOwner = owner;
        if (text != promptRaw || promptPanel == null)
        {
            promptRaw = text;
            SetPromptText(FormatPrompt(text));
        }
        promptPanel.gameObject.SetActive(true);
        if (fresh) promptPanel.Glitch();
    }

    /// <summary>Hide the prompt, but only if this owner is the one showing it.</summary>
    public static void HidePrompt(object owner)
    {
        if (promptPanel == null || promptOwner != owner) return;
        promptPanel.gameObject.SetActive(false);
        promptOwner = null;
    }

    // "[E] Use X" -> "E to Use X" with the key highlighted, matching "G to Grab X".
    private static string FormatPrompt(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, @"^\[([^\]]+)\]\s*", "<color=#FFD180>$1</color> to ");
    }

    // Size the panel to the text (rebuilt only when the size actually changes, e.g. a two-line prompt).
    private static void SetPromptText(string formatted)
    {
        if (promptFont == null) promptFont = HoloPanel.FindFont();

        if (promptText == null)
        {
            // measuring text: kept active (measuring is reliable then) but fully transparent
            promptText = HoloPanel.NewText(promptCanvas.transform, "Measure", "", PromptFontSize, new Color(0f, 0f, 0f, 0f), promptFont);
        }
        Vector2 pref = promptText.GetPreferredValues(formatted);
        Vector2 size = new Vector2(Mathf.Clamp(pref.x + 70f, 420f, 1400f), Mathf.Max(64f, pref.y + 28f));

        if (promptPanel == null || Vector2.Distance(promptPanel.Size, size) > 8f)
        {
            if (promptPanel != null) Object.Destroy(promptPanel.gameObject);
            promptPanel = HoloPanel.Create(promptCanvas.transform, "Prompt", size);
            promptPanel.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, PromptY);
            TextMeshProUGUI label = HoloPanel.NewText(promptPanel.Content, "Text", "", PromptFontSize, HoloPanel.Orange, promptFont);
            HoloPanel.Stretch(label.rectTransform, 0f);
        }

        TextMeshProUGUI shown = promptPanel.Content.GetComponentInChildren<TextMeshProUGUI>(true);
        shown.text = formatted;
    }

    // ---------------------------------------------------------------- Screen fade

    private static Image fadeImage;

    /// <summary>
    /// Fade the screen to black (or back). The black overlay survives scene loads and fades back in
    /// by itself after the next scene opens.
    /// </summary>
    public static IEnumerator FadeToBlack(float seconds)
    {
        Image img = GetFadeImage();
        float start = img.color.a;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            SetFade(Mathf.Lerp(start, 1f, t / seconds));
            yield return null;
        }
        SetFade(1f);
    }

    private static Image GetFadeImage()
    {
        if (fadeImage != null) return fadeImage;
        GameObject go = new GameObject("Hub Screen Fade");
        Object.DontDestroyOnLoad(go);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        fadeImage = new GameObject("Black").AddComponent<Image>();
        fadeImage.transform.SetParent(go.transform, false);
        fadeImage.rectTransform.anchorMin = Vector2.zero;
        fadeImage.rectTransform.anchorMax = Vector2.one;
        fadeImage.rectTransform.offsetMin = Vector2.zero;
        fadeImage.rectTransform.offsetMax = Vector2.zero;
        fadeImage.color = new Color(0f, 0f, 0f, 0f);
        fadeImage.raycastTarget = false;
        go.AddComponent<FadeInAfterLoad>();
        return fadeImage;
    }

    private static void SetFade(float alpha)
    {
        if (fadeImage == null) return;
        fadeImage.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
        fadeImage.enabled = alpha > 0.001f;
    }

    // Lives on the fade overlay. After a new scene loads, fades the black away.
    private sealed class FadeInAfterLoad : MonoBehaviour
    {
        private const float FadeInSeconds = 1f;

        private void OnEnable() => SceneManager.sceneLoaded += OnLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnLoaded;

        private void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            StopAllCoroutines();
            StartCoroutine(FadeIn());
        }

        private IEnumerator FadeIn()
        {
            yield return null; // let the new scene place things first
            float start = fadeImage != null ? fadeImage.color.a : 0f;
            for (float t = 0f; t < FadeInSeconds; t += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(start, 0f, t / FadeInSeconds));
                yield return null;
            }
            SetFade(0f);
        }
    }
}
