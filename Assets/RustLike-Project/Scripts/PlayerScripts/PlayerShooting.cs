// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Player gun: hold left mouse for full-auto hitscan fire from the screen center, hold right
/// mouse to aim down sights. Ammo is infinite; each shot costs energy, which recharges after
/// a short pause (shown by EnergyHUD), so you can still run dry and wait for it to refill.
/// The tracer starts at the hand's muzzle (tracerPoint).
/// </summary>
public class PlayerShooting : MonoBehaviour
{
    [Header("Shooting")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float shootRange = 100f;
    [SerializeField] private int damage = 25;

    [Tooltip("Tiny spark + flash where each shot lands.")]
    [SerializeField] private bool impactSparks = true;

    /// <summary>Powerup hook (PowerupEffects): shot damage is multiplied by this. 1 = normal.</summary>
    public float DamageMultiplier { get; set; } = 1f;
    /// <summary>Raised on every shot with the aim ray (from the screen center) and the muzzle position.</summary>
    public event System.Action<Ray, Vector3> Fired;
    [SerializeField] private BulletTracer tracerPrefab;
    [Tooltip("Where tracers start: the tip of the hand model. Falls back to a child named 'Muzzle'.")]
    [SerializeField] private Transform tracerPoint;

    [Header("Timing Variables")]
    private float timestamp;
    public static float energy = 0f;
    /// <summary>Energy capacity of the current player (EnergyHUD scales its bar to this).</summary>
    public static float maxEnergy = 30f;
    private float chargeBuffer = 0f;
    [Tooltip("Seconds between shots while the fire button is held (full auto).")]
    [SerializeField] private float fireRate = 0.12f;
    [Tooltip("Energy regained per second once recharging starts.")]
    [SerializeField] private float chargeRate = 1f;
    [Tooltip("Seconds after the last shot before energy starts recharging.")]
    [SerializeField] private float chargeDelay = 2f;
    [Tooltip("Shots in a full charge (each shot costs Energy Cost).")]
    [SerializeField] private float energyMax = 30f;
    [SerializeField] private float energyCost = 1f;

    [Header("Sound")]
    [Tooltip("Played on every shot (SFX/ShootSound).")]
    [SerializeField] private AudioClip shootSound;
    [SerializeField, Range(0f, 1f)] private float shootVolume = 0.6f;
    [SerializeField] private Vector2 shootPitchRange = new Vector2(0.9f, 1.1f);

    [Header("While the Damage powerup is active")]
    [Tooltip("Tracer and impact color while Damage Multiplier is above 1.")]
    [SerializeField] private Color damageTracerColor = new Color(1f, 0.15f, 0.1f, 1f);
    [Tooltip("Shot sound pitch is multiplied by this while boosted (lower = heavier).")]
    [SerializeField] private float damagePitchMultiplier = 0.8f;

    [Header("Aim Down Sights (hold right mouse)")]
    [Tooltip("The hand/gun model under the camera. Falls back to a camera child named 'Player-Hand'.")]
    [SerializeField] private Transform handModel;
    [Tooltip("Hand's local position while aiming, as an offset from where it normally sits.")]
    [SerializeField] private Vector3 aimHandOffset = new Vector3(0.9f, 0.35f, 0f);
    [Tooltip("How quickly the hand and zoom move in/out of aim.")]
    [SerializeField] private float aimSpeed = 12f;

    [Header("First-person hands")]
    [Tooltip("Plays the shoot animation and holds fire during powerup animations. Found on this object if empty.")]
    [SerializeField] private FirstPersonHands hands;

    private FirstPersonController controller;
    private AudioSource shootAudio;
    private Vector3 handRestPosition;
    private FirstPersonHand handDriver;
    private Vector3 aimOffsetCurrent;
    private Color? laserColorOverride;

    /// <summary>Sets a custom color for the laser beam and impact sparks (null = default orange).</summary>
    public void SetLaserColor(Color? color) => laserColorOverride = color;

    private bool Boosted => DamageMultiplier > 1.01f;

    private void Start()
    {
        controller = GetComponent<FirstPersonController>();

        if (playerCamera == null)
            playerCamera = controller != null && controller.Camera != null ? controller.Camera : Camera.main;

        // Fall back to Assets/Resources/Tracer.prefab if none is assigned on the prefab.
        if (tracerPrefab == null)
            tracerPrefab = Resources.Load<BulletTracer>("Tracer");

        if (hands == null) hands = GetComponent<FirstPersonHands>();

        if (handModel == null && playerCamera != null)
            handModel = playerCamera.transform.Find("Player-Hand");
        if (handModel == null && hands != null && hands.RightHand != null)
            handModel = hands.RightHand.transform;
        if (handModel != null)
        {
            handRestPosition = handModel.localPosition;
            // A first-person hand positions itself (it also adds its insert offset), so feed it the aim offset instead.
            handDriver = handModel.GetComponent<FirstPersonHand>();
        }

        if (tracerPoint == null)
            tracerPoint = FindChildRecursive(handModel != null ? handModel : transform, "Muzzle");

        shootAudio = gameObject.AddComponent<AudioSource>();
        shootAudio.playOnAwake = false;
        shootAudio.spatialBlend = 0f;

        // energy is static, so it would otherwise start at 0 (or carry over from a previous run).
        maxEnergy = energyMax;
        energy = energyMax;
        chargeBuffer = 0f;
    }

    private void Update()
    {
        // Aim down sights while right mouse is held.
        bool aiming = Input.GetMouseButton(1);
        if (controller != null) controller.IsAiming = aiming;
        aimOffsetCurrent = Vector3.Lerp(aimOffsetCurrent, aiming ? aimHandOffset : Vector3.zero, aimSpeed * Time.deltaTime);
        if (handDriver != null)
            handDriver.ExternalOffset = aimOffsetCurrent;
        else if (handModel != null)
            handModel.localPosition = handRestPosition + aimOffsetCurrent;

        // Full auto: keep firing while left mouse is held (not while the hands are grabbing or inserting a powerup).
        bool handsBusy = hands != null && hands.IsBusy;
        if (Input.GetMouseButton(0) && !handsBusy)
        {
            if (canShoot()) Shoot();
        }

        // Energy recharge
        chargeBuffer -= Time.deltaTime;
        if ((energy < energyMax) && (chargeBuffer <= 0f))
            energy = Mathf.Min(energyMax, energy + chargeRate * Time.deltaTime);
    }

    private bool canShoot()
    {
        if ((Time.time < timestamp) || (energy < energyCost)) return false;
        timestamp = Time.time + fireRate;
        return true;
    }

    private void Shoot()
    {
        energy -= energyCost;
        chargeBuffer = chargeDelay;
        PlayerStats.NotifyCombat(); // firing counts as combat (slows health regen)
        if (hands != null) hands.PlayShoot();

        if (shootSound != null)
        {
            shootAudio.pitch = Random.Range(shootPitchRange.x, shootPitchRange.y) * (Boosted ? damagePitchMultiplier : 1f);
            shootAudio.PlayOneShot(shootSound, shootVolume * GameAudioSettings.Sfx);
        }

        Ray ray = playerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f)
        );

        // Don't let the ray hit the player's own colliders.
        bool didHit = false;
        RaycastHit hit = default;
        RaycastHit[] hits = Physics.RaycastAll(ray, shootRange, ~0, QueryTriggerInteraction.Ignore);
        float closest = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance < closest) { closest = h.distance; hit = h; didHit = true; }
        }

        Color? tint = laserColorOverride ?? (Boosted ? damageTracerColor : (Color?)null);
        if (tracerPrefab != null)
        {
            BulletTracer tracer = Instantiate(tracerPrefab);
            if (tint.HasValue)
            {
                Color c = tint.Value;
                tracer.coreColor = Color.Lerp(c, Color.white, 0.55f);
                tracer.tailColor = c;
            }
            tracer.Fire(tracerPoint ? tracerPoint.position : ray.origin, didHit ? hit.point : ray.GetPoint(shootRange));
        }

        if (didHit)
        {
            EnemyStats enemy = hit.collider.GetComponentInParent<EnemyStats>();
            if (enemy != null) enemy.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(damage * DamageMultiplier)));

            // Small impact spark: uses selected powerup color if active, otherwise default orange/amber.
            if (impactSparks)
            {
                bool onEnemy = enemy != null;
                Color c = tint ?? (onEnemy ? new Color(1f, 0.45f, 0.1f) : new Color(1f, 0.85f, 0.55f));
                ShotEffects.Sparks(hit.point, hit.normal, c, onEnemy ? 9 : 5, onEnemy ? 7f : 4f, 0.05f, 0.22f);
                ShotEffects.Flash(hit.point + hit.normal * 0.05f, c, onEnemy ? 0.45f : 0.3f, 0.06f);
            }
        }

        Fired?.Invoke(ray, tracerPoint ? tracerPoint.position : ray.origin);
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindChildRecursive(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
