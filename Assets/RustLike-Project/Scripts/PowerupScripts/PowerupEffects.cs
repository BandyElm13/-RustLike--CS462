// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What each powerup does once used (F). All tuning values live here. On the Player, next to
/// PowerupInventory. Each effect starts after the hands finish inserting the USB, and when it's done
/// the powerup is unequipped (freeing its spot and its USB on the arm).
///   Health     - add a full bar of health (overcharge up to Overcharge Max x max health), then unequip.
///   Ammo       - add a full bar of energy (same overcharge cap), then unequip.
///   Speed      - move faster until you've traveled Speed Distance, then back to normal + unequip.
///   Jump Boost - jump higher for Jump Count jumps, then back to normal + unequip.
///   Damage     - gun damage x Damage Multiplier for Damage Duration seconds, then unequip.
///   Mega Laser - the next Laser Shots shots also fire a huge beam that kills every enemy along it, then unequip.
/// Using one that is already active stacks onto it (x2, x3): it lasts longer / gets more uses, same strength.
/// Each stack still takes an equipped spot (an arm USB), so the 3 USBs cap it at x3.
/// </summary>
public class PowerupEffects : MonoBehaviour
{
    [Header("Health / Ammo overcharge")]
    [Tooltip("Health and Ammo powerups can fill up to this many times the normal max (2 = 200%). Regen/recharge only refill to the normal max.")]
    [SerializeField] private float overchargeMax = 2f;

    [Header("Health")]
    [Tooltip("Seconds to fill health to full (0 = instant).")]
    [SerializeField] private float healthRefillSeconds = 0.6f;

    [Header("Ammo")]
    [Tooltip("Seconds to fill energy to full (0 = instant).")]
    [SerializeField] private float ammoRefillSeconds = 0.25f;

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
    [Tooltip("How many shots fire the beam before the powerup is used up.")]
    [SerializeField] private int laserShots = 3;
    [Tooltip("Minimum seconds between beams, so holding the trigger (full auto) doesn't spend all shots at once.")]
    [SerializeField] private float laserCooldown = 0.6f;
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
    private float nextLaserTime;

    /// <summary>One equipped powerup and what it's doing right now (shown by ActivePowerupsPanel).</summary>
    public class ActiveEffect
    {
        public PowerupType Type;
        public string Status;
        public float Left;     // what's left: meters (Speed), jumps, seconds (Damage) or shots (Mega Laser)
        public int Count = 1;  // stacks (x2, x3)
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

        // Already running? Stack onto it: more time/uses, same strength.
        ActiveEffect same = active.Find(e => e != effect && e.Type == type && e.Left > 0f);
        if (same != null && StackAmount(type) > 0f)
        {
            active.Remove(effect);
            same.Count++;
            same.Left += StackAmount(type);
            if (type == PowerupType.MegaLaser) SetLaserStatus(same);
            yield break; // stacks share 'same's arm USB / equipped spot (PowerupInventory added none)
        }

        switch (type)
        {
            case PowerupType.Health: yield return Health(effect); break;
            case PowerupType.Ammo: yield return Ammo(effect); break;
            case PowerupType.Speed: yield return Speed(effect); break;
            case PowerupType.JumpBoost: yield return Jump(effect); break;
            case PowerupType.Damage: yield return Damage(effect); break;
            case PowerupType.MegaLaser:
                effect.Left = Mathf.Max(1, laserShots);
                SetLaserStatus(effect);
                armedLasers.Add(effect);
                yield break; // finished in OnFired, after the last shot
        }
        Done(effect);
    }

    private void Done(ActiveEffect effect)
    {
        active.Remove(effect);
        if (inventory != null) inventory.Unequip(effect.Type); // one spot + one arm USB, however many stacks
    }

    // How much one more of this type adds (0 = doesn't stack: Health/Ammo are instant).
    private float StackAmount(PowerupType type)
    {
        switch (type)
        {
            case PowerupType.Speed: return speedDistance;
            case PowerupType.JumpBoost: return jumpCount;
            case PowerupType.Damage: return damageDuration;
            case PowerupType.MegaLaser: return Mathf.Max(1, laserShots);
            default: return 0f;
        }
    }

    private static void SetStatus(ActiveEffect e, string text) =>
        e.Status = (e.Count > 1 ? "x" + e.Count + "  " : "") + text;

    // ------------------------------------------------------------------ effects

    private IEnumerator Health(ActiveEffect effect)
    {
        effect.Status = "Recharging...";
        float start = PlayerStats.currentPlayerHealth;
        float max = PlayerStats.maxPlayerHealth;
        float target = Mathf.Max(start, Mathf.Min(start + max, max * overchargeMax));
        for (float t = 0f; t < healthRefillSeconds; t += Time.deltaTime)
        {
            PlayerStats.currentPlayerHealth = Mathf.RoundToInt(Mathf.Lerp(start, target, t / healthRefillSeconds));
            yield return null;
        }
        PlayerStats.currentPlayerHealth = Mathf.RoundToInt(target);
    }

    private IEnumerator Ammo(ActiveEffect effect)
    {
        effect.Status = "Recharging...";
        float start = PlayerShooting.energy;
        float max = PlayerShooting.maxEnergy;
        float target = Mathf.Max(start, Mathf.Min(start + max, max * overchargeMax));
        for (float t = 0f; t < ammoRefillSeconds; t += Time.deltaTime)
        {
            PlayerShooting.energy = Mathf.Lerp(start, target, t / ammoRefillSeconds);
            yield return null;
        }
        PlayerShooting.energy = target;
    }

    private IEnumerator Speed(ActiveEffect effect)
    {
        speedActive++;
        ApplyBoosts();

        effect.Left = speedDistance;
        Vector3 last = transform.position;
        while (effect.Left > 0f)
        {
            SetStatus(effect, Mathf.CeilToInt(effect.Left) + "m left");
            yield return null;
            effect.Left -= Vector3.Distance(transform.position, last);
            last = transform.position;
        }

        speedActive--;
        ApplyBoosts();
    }

    private IEnumerator Jump(ActiveEffect effect)
    {
        jumpActive++;
        ApplyBoosts();

        effect.Left = jumpCount;
        System.Action counter = () =>
        {
            effect.Left--;
            if (jumpBoostSound != null) audioSource.PlayOneShot(jumpBoostSound, jumpBoostVolume * GameAudioSettings.Sfx);
        };
        if (controller != null) controller.Jumped += counter;
        while (effect.Left > 0f && controller != null)
        {
            int left = Mathf.CeilToInt(effect.Left);
            SetStatus(effect, left + (left == 1 ? " jump left" : " jumps left"));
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
        for (effect.Left = damageDuration; effect.Left > 0f; effect.Left -= Time.deltaTime)
        {
            SetStatus(effect, effect.Left.ToString("0.0") + "s left");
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
        if (armedLasers.Count == 0 || Time.time < nextLaserTime) return;
        nextLaserTime = Time.time + laserCooldown;
        ActiveEffect laser = armedLasers[0];
        laser.Left--;
        if (laser.Left > 0f) SetLaserStatus(laser);
        else { armedLasers.RemoveAt(0); Done(laser); }

        // Kill every enemy the beam touches (it goes through walls); remember where, for effects.
        var killed = new HashSet<EnemyStats>();
        var killSpots = new List<Vector3>();
        foreach (RaycastHit hit in Physics.SphereCastAll(ray, laserRadius, laserRange, ~0, QueryTriggerInteraction.Ignore))
        {
            EnemyStats enemy = hit.collider.GetComponentInParent<EnemyStats>();
            if (enemy == null || enemy.IsDead || !killed.Add(enemy)) continue;
            killSpots.Add(enemy.transform.position + enemy.transform.up * 1f);
            enemy.HitByMegaLaser(); // kills (the boss only loses part of its health)
        }

        LaserFired?.Invoke(muzzle, ray.direction); // multiplayer: teammates draw it too
        ShowLaser(muzzle, ray, killSpots, true);
    }

    /// <summary>Raised when the local player's Mega Laser fires (muzzle, direction). MpGameScene sends it to teammates.</summary>
    public static event System.Action<Vector3, Vector3> LaserFired;

    /// <summary>Draw a teammate's Mega Laser (looks and sound only; their PC does the kills).</summary>
    public void ShowRemoteLaser(Vector3 muzzle, Vector3 direction) =>
        ShowLaser(muzzle, new Ray(muzzle, direction.normalized), null, false);

    private void ShowLaser(Vector3 muzzle, Ray ray, List<Vector3> killSpots, bool local)
    {
        // First world surface along the beam (for an impact burst); the beam itself keeps going.
        bool hitWorld = false;
        RaycastHit worldHit = default;
        float nearest = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, laserRange, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<EnemyStats>() != null) continue;
            if (h.distance < nearest) { nearest = h.distance; worldHit = h; hitWorld = true; }
        }

        if (laserSound != null)
        {
            if (local) audioSource.PlayOneShot(laserSound, laserVolume * GameAudioSettings.Sfx);
            else AudioSource.PlayClipAtPoint(laserSound, muzzle, laserVolume * GameAudioSettings.Sfx);
        }
        if (local && controller != null) CameraShake.Shake(controller.Camera, laserShakeStrength, laserShakeSeconds);

        Color gold = laserColor;
        Color hot = new Color(1f, 0.95f, 0.8f);

        // Muzzle: big flash, a burst of sparks forward, a quick light pop.
        ShotEffects.Flash(muzzle, gold * 1.5f, laserWidth * 2.5f, 0.25f);
        ShotEffects.Sparks(muzzle, ray.direction, hot, 24, 14f, 0.08f, 0.35f);
        ShotEffects.LightPop(muzzle, gold, 8f, 18f, 0.3f);

        // Each enemy it kills: a gold burst.
        if (killSpots != null)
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
    }

    private static void SetLaserStatus(ActiveEffect e)
    {
        int left = Mathf.CeilToInt(e.Left);
        SetStatus(e, left + (left == 1 ? " shot left" : " shots left"));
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
