using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What each powerup does once used (F). All tuning values live here. On the Player, next to
/// PowerupInventory. Each effect starts after the hands finish inserting the USB, and when it's done
/// the powerup is unequipped (freeing its spot and its USB on the arm).
///   Health     - refill health to full, then unequip.
///   Ammo       - refill energy to full, then unequip.
///   Speed      - move faster until you've traveled Speed Distance, then back to normal + unequip.
///   Jump Boost - jump higher for Jump Count jumps, then back to normal + unequip.
///   Damage     - gun damage x Damage Multiplier for Damage Duration seconds, then unequip.
///   Mega Laser - the next shot also fires a huge beam that kills every enemy along it, then unequip.
/// Several of the same kind can be active at once; their boosts multiply.
/// </summary>
public class PowerupEffects : MonoBehaviour
{
    [Header("Health")]
    [Tooltip("Seconds to fill health to full (0 = instant).")]
    [SerializeField] private float healthRefillSeconds = 0.6f;

    [Header("Ammo")]
    [Tooltip("Seconds to fill energy to full (0 = instant).")]
    [SerializeField] private float ammoRefillSeconds = 0.6f;

    [Header("Speed")]
    [Tooltip("Walk and sprint speed are multiplied by this while active.")]
    [SerializeField] private float speedMultiplier = 1.6f;
    [Tooltip("World units traveled before the boost wears off.")]
    [SerializeField] private float speedDistance = 150f;

    [Header("Jump Boost")]
    [Tooltip("Jump height is multiplied by this while active.")]
    [SerializeField] private float jumpMultiplier = 2.5f;
    [Tooltip("Jumps before the boost wears off.")]
    [SerializeField] private int jumpCount = 5;
    [Tooltip("Played on each boosted jump (SFX/jump_boost_jump).")]
    [SerializeField] private AudioClip jumpBoostSound;
    [SerializeField, Range(0f, 1f)] private float jumpBoostVolume = 0.8f;

    [Header("Damage")]
    [Tooltip("Gun damage is multiplied by this while active.")]
    [SerializeField] private float damageMultiplier = 2f;
    [Tooltip("Seconds the boost lasts.")]
    [SerializeField] private float damageDuration = 15f;

    [Header("Mega Laser")]
    [Tooltip("Radius of the beam's kill zone.")]
    [SerializeField] private float laserRadius = 1.5f;
    [SerializeField] private float laserRange = 200f;
    [Tooltip("Width of the visible beam at the start of its fade.")]
    [SerializeField] private float laserWidth = 1.2f;
    [Tooltip("Seconds the beam takes to fade out.")]
    [SerializeField] private float laserFadeSeconds = 0.5f;
    [SerializeField, ColorUsage(false, true)] private Color laserColor = new Color(1f, 0.8f, 0.1f, 1f);
    [SerializeField] private AudioClip laserSound;
    [SerializeField, Range(0f, 1f)] private float laserVolume = 1f;
    [Tooltip("Screen shake strength when the laser fires.")]
    [SerializeField] private float laserShakeStrength = 1f;
    [SerializeField] private float laserShakeSeconds = 0.45f;

    private PowerupInventory inventory;
    private FirstPersonHands hands;
    private FirstPersonController controller;
    private PlayerShooting shooting;
    private AudioSource audioSource;

    private int speedActive, jumpActive, damageActive;

    /// <summary>One equipped powerup and what it's doing right now (shown by ActivePowerupsPanel).</summary>
    public class ActiveEffect
    {
        public PowerupType Type;
        public string Status;
    }

    private readonly List<ActiveEffect> active = new List<ActiveEffect>();
    private readonly List<ActiveEffect> armedLasers = new List<ActiveEffect>();

    /// <summary>Equipped powerups, oldest first.</summary>
    public IReadOnlyList<ActiveEffect> Active => active;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        inventory = GetComponent<PowerupInventory>();
        hands = GetComponent<FirstPersonHands>();
        controller = GetComponent<FirstPersonController>();
        shooting = GetComponent<PlayerShooting>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        // The "ACTIVE POWERUPS" list on the right of the screen.
        if (GetComponent<ActivePowerupsPanel>() == null) gameObject.AddComponent<ActivePowerupsPanel>();
    }

    private void OnEnable()
    {
        PowerupInventory.PowerupUsed += OnPowerupUsed;
        if (shooting != null) shooting.Fired += OnFired;
    }

    private void OnDisable()
    {
        PowerupInventory.PowerupUsed -= OnPowerupUsed;
        if (shooting != null) shooting.Fired -= OnFired;
    }

    private void OnPowerupUsed(PowerupType type) => StartCoroutine(Run(type));

    private IEnumerator Run(PowerupType type)
    {
        var effect = new ActiveEffect { Type = type, Status = "Installing..." };
        active.Add(effect);

        // Start once the USB is in the arm (the insert animation has finished).
        yield return new WaitUntil(() => hands == null || !hands.IsBusy);

        switch (type)
        {
            case PowerupType.Health: yield return Health(effect); break;
            case PowerupType.Ammo: yield return Ammo(effect); break;
            case PowerupType.Speed: yield return Speed(effect); break;
            case PowerupType.JumpBoost: yield return Jump(effect); break;
            case PowerupType.Damage: yield return Damage(effect); break;
            case PowerupType.MegaLaser:
                effect.Status = "ACTIVE";
                armedLasers.Add(effect);
                yield break; // finished in OnFired, on the next shot
        }
        Done(effect);
    }

    private void Done(ActiveEffect effect)
    {
        active.Remove(effect);
        if (inventory != null) inventory.Unequip(effect.Type);
    }

    // ------------------------------------------------------------------ effects

    private IEnumerator Health(ActiveEffect effect)
    {
        effect.Status = "Recharging...";
        float start = PlayerStats.currentPlayerHealth;
        for (float t = 0f; t < healthRefillSeconds; t += Time.deltaTime)
        {
            PlayerStats.currentPlayerHealth = Mathf.RoundToInt(Mathf.Lerp(start, PlayerStats.maxPlayerHealth, t / healthRefillSeconds));
            yield return null;
        }
        PlayerStats.currentPlayerHealth = PlayerStats.maxPlayerHealth;
    }

    private IEnumerator Ammo(ActiveEffect effect)
    {
        effect.Status = "Recharging...";
        float start = PlayerShooting.energy;
        for (float t = 0f; t < ammoRefillSeconds; t += Time.deltaTime)
        {
            PlayerShooting.energy = Mathf.Lerp(start, PlayerShooting.maxEnergy, t / ammoRefillSeconds);
            yield return null;
        }
        PlayerShooting.energy = PlayerShooting.maxEnergy;
    }

    private IEnumerator Speed(ActiveEffect effect)
    {
        speedActive++;
        ApplyBoosts();

        float traveled = 0f;
        Vector3 last = transform.position;
        while (traveled < speedDistance)
        {
            effect.Status = Mathf.CeilToInt(speedDistance - traveled) + "m left";
            yield return null;
            traveled += Vector3.Distance(transform.position, last);
            last = transform.position;
        }

        speedActive--;
        ApplyBoosts();
    }

    private IEnumerator Jump(ActiveEffect effect)
    {
        jumpActive++;
        ApplyBoosts();

        int jumps = 0;
        System.Action counter = () =>
        {
            jumps++;
            if (jumpBoostSound != null) audioSource.PlayOneShot(jumpBoostSound, jumpBoostVolume * GameAudioSettings.Sfx);
        };
        if (controller != null) controller.Jumped += counter;
        while (jumps < jumpCount && controller != null)
        {
            int left = jumpCount - jumps;
            effect.Status = left + (left == 1 ? " jump left" : " jumps left");
            yield return null;
        }
        if (controller != null) controller.Jumped -= counter;

        jumpActive--;
        ApplyBoosts();
    }

    private IEnumerator Damage(ActiveEffect effect)
    {
        damageActive++;
        ApplyBoosts();
        for (float left = damageDuration; left > 0f; left -= Time.deltaTime)
        {
            effect.Status = "x" + damageMultiplier.ToString("0.#") + "  " + left.ToString("0.0") + "s left";
            yield return null;
        }
        damageActive--;
        ApplyBoosts();
    }

    private void ApplyBoosts()
    {
        if (controller != null)
        {
            controller.SpeedMultiplier = Mathf.Pow(speedMultiplier, speedActive);
            controller.JumpMultiplier = Mathf.Pow(jumpMultiplier, jumpActive);
        }
        if (shooting != null) shooting.DamageMultiplier = Mathf.Pow(damageMultiplier, damageActive);
    }

    // ------------------------------------------------------------------ mega laser

    private void OnFired(Ray ray, Vector3 muzzle)
    {
        if (armedLasers.Count == 0) return;
        ActiveEffect laser = armedLasers[0];
        armedLasers.RemoveAt(0);

        // Kill every enemy the beam touches (it goes through walls); remember where, for effects.
        var killed = new HashSet<EnemyStats>();
        var killSpots = new List<Vector3>();
        foreach (RaycastHit hit in Physics.SphereCastAll(ray, laserRadius, laserRange, ~0, QueryTriggerInteraction.Ignore))
        {
            EnemyStats enemy = hit.collider.GetComponentInParent<EnemyStats>();
            if (enemy == null || enemy.IsDead || !killed.Add(enemy)) continue;
            killSpots.Add(enemy.transform.position + enemy.transform.up * 1f);
            enemy.Kill();
        }

        // First world surface along the beam (for an impact burst); the beam itself keeps going.
        bool hitWorld = false;
        RaycastHit worldHit = default;
        float nearest = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, laserRange, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<EnemyStats>() != null) continue;
            if (h.distance < nearest) { nearest = h.distance; worldHit = h; hitWorld = true; }
        }

        if (laserSound != null) audioSource.PlayOneShot(laserSound, laserVolume * GameAudioSettings.Sfx);
        if (controller != null) CameraShake.Shake(controller.Camera, laserShakeStrength, laserShakeSeconds);

        Color gold = laserColor;
        Color hot = new Color(1f, 0.95f, 0.8f);

        // Muzzle: big flash, a burst of sparks forward, a quick light pop.
        ShotEffects.Flash(muzzle, gold * 1.5f, laserWidth * 2.5f, 0.25f);
        ShotEffects.Sparks(muzzle, ray.direction, hot, 24, 14f, 0.08f, 0.35f);
        ShotEffects.LightPop(muzzle, gold, 8f, 18f, 0.3f);

        // Each enemy it kills: a gold burst.
        foreach (Vector3 spot in killSpots)
        {
            ShotEffects.Flash(spot, gold * 1.5f, laserWidth * 3f, 0.35f);
            ShotEffects.Sparks(spot, -ray.direction, hot, 28, 12f, 0.08f, 0.5f);
        }

        // Where it hits the world: impact burst.
        if (hitWorld)
        {
            ShotEffects.Flash(worldHit.point + worldHit.normal * 0.2f, gold * 1.5f, laserWidth * 3f, 0.4f);
            ShotEffects.Sparks(worldHit.point, worldHit.normal, hot, 36, 12f, 0.09f, 0.6f);
            ShotEffects.LightPop(worldHit.point + worldHit.normal * 0.5f, gold, 6f, 14f, 0.35f);
        }

        StartCoroutine(LaserBeam(muzzle, ray.GetPoint(laserRange), ray.direction));
        Done(laser);
    }

    // Three glowing layers (wide gold halo, gold beam, white-hot core) plus a flickering crackle line.
    private IEnumerator LaserBeam(Vector3 from, Vector3 to, Vector3 dir)
    {
        GameObject beam = new GameObject("MegaLaserBeam");
        Color gold = laserColor;
        LineRenderer halo = BeamLayer(beam.transform, "Halo");
        LineRenderer body = BeamLayer(beam.transform, "Body");
        LineRenderer core = BeamLayer(beam.transform, "Core");
        LineRenderer crackle = BeamLayer(beam.transform, "Crackle");
        foreach (LineRenderer l in new[] { halo, body, core }) { l.positionCount = 2; l.SetPosition(0, from); l.SetPosition(1, to); }

        const int crackPoints = 40;
        crackle.positionCount = crackPoints;
        Vector3 side = Vector3.Cross(dir, Vector3.up);
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(dir, Vector3.right);
        side.Normalize();
        Vector3 up = Vector3.Cross(side, dir).normalized;

        for (float t = 0f; t < laserFadeSeconds; t += Time.deltaTime)
        {
            float k = 1f - t / laserFadeSeconds;
            float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 40f, 0.5f);
            float w = laserWidth * k * flicker;

            SetLayer(halo, w * 2.4f, gold, 0.45f * k);
            SetLayer(body, w, gold, k);
            SetLayer(core, w * 0.35f, Color.white, k);

            // crackle: a thin jagged line re-randomised every frame, hugging the beam
            for (int i = 0; i < crackPoints; i++)
            {
                float f = i / (crackPoints - 1f);
                Vector3 p = Vector3.Lerp(from, to, f * f); // denser near the muzzle
                float jitter = laserWidth * 0.6f * k;
                p += side * Random.Range(-jitter, jitter) + up * Random.Range(-jitter, jitter);
                crackle.SetPosition(i, p);
            }
            SetLayer(crackle, laserWidth * 0.12f * k, new Color(1f, 0.9f, 0.6f), k);

            yield return null;
        }

        Destroy(beam);
    }

    private static LineRenderer BeamLayer(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer l = go.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.numCapVertices = 6;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        if (ShotEffects.BeamMaterial != null) l.sharedMaterial = ShotEffects.BeamMaterial;
        return l;
    }

    private static void SetLayer(LineRenderer l, float width, Color color, float alpha)
    {
        l.widthMultiplier = width;
        Color c = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
        l.startColor = c;
        l.endColor = new Color(c.r, c.g, c.b, c.a * 0.6f); // fades a little toward the far end
    }
}
