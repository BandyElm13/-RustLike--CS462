// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PlayerStats : MonoBehaviour
{
    public static int currentPlayerHealth = 100;
    /// <summary>Max health of the current player (HealthHUD scales its bar to this).</summary>
    public static int maxPlayerHealth = 100;

    [Header("Health")]
    [SerializeField] private int maxHealth = 100;
    [Tooltip("Health regained per second once regeneration starts.")]
    [SerializeField] private float regenPerSecond = 3f;
    [Tooltip("Seconds without taking damage before health starts regenerating.")]
    [SerializeField] private float regenDelay = 4f;
    [Tooltip("Seconds out of combat (no damage taken, no shots fired) before regen speeds up.")]
    [SerializeField] private float outOfCombatDelay = 5f;
    [Tooltip("Health regained per second once out of combat.")]
    [SerializeField] private float outOfCombatRegenPerSecond = 15f;

    /// <summary>Time.time of the last combat action (hit taken or shot fired).</summary>
    public static float LastCombatTime { get; private set; } = -999f;

    /// <summary>Call when the player does something that counts as combat (e.g. firing).</summary>
    public static void NotifyCombat() => LastCombatTime = Time.time;

    // Must match a scene name added to File > Build Profiles (Scene List)
    [SerializeField] private string gameOverScene = "DeathScene";

    [Tooltip("Testing only: E = take 10 damage, R = heal 10. Off by default (E is the ability key).")]
    [SerializeField] private bool enableDebugKeys = false;

    [Header("Damage Indication")]
    [Tooltip("Full-screen vignette flashed when the player takes damage (UI/VignettePNG).")]
    [SerializeField] private Texture2D damageVignette;
    [SerializeField] private Color vignetteColor = Color.white;
    [Tooltip("Seconds from the hit until the vignette has fully faded out.")]
    [SerializeField] private float vignetteDuration = 1f;
    [Tooltip("Higher = drops off faster right after the hit (1 = linear fade).")]
    [SerializeField] private float vignetteFadeSharpness = 2.5f;
    [Tooltip("Sound played when the player takes damage (SFX/DamageSound).")]
    [SerializeField] private AudioClip damageSound;
    [SerializeField, Range(0f, 1f)] private float damageSoundVolume = 0.8f;
    [SerializeField] private Vector2 damagePitchRange = new Vector2(0.85f, 1.15f);
    [Tooltip("Camera kick when this player is hit. Tune on the player.")]
    [SerializeField] private float hitShakeStrength = 0.35f;
    [Tooltip("How long that kick lasts.")]
    [SerializeField] private float hitShakeDuration = 0.22f;

    [Header("Low Health Vignette")]
    [Tooltip("Below this fraction of max health the vignette stays on, getting stronger as health drops (0 = off).")]
    [SerializeField, Range(0f, 1f)] private float lowHealthStart = 0.5f;
    [Tooltip("Vignette strength at 0 health (1 = as strong as a hit).")]
    [SerializeField, Range(0f, 1f)] private float lowHealthMaxStrength = 0.8f;
    [Tooltip("Heartbeat-like pulse on top of it (0 = steady).")]
    [SerializeField, Range(0f, 0.5f)] private float lowHealthPulse = 0.15f;

    public bool isDead;

    private RawImage vignetteImage;
    private AudioSource damageAudio;
    private float vignetteTimer;
    private float regenCooldown;   // counts down after a hit; regen runs at 0
    private float regenBuffer;     // fractional health waiting to be added

    void Awake()
    {
        // A station revive is loading the hub to come back alive. Don't force the dead pose.
        if (MpSpectate.PendingStationRevive) return;
        // Still dead from an earlier scene (followed a teammate, or someone landed and pulled this scene in).
        if (!MpSpectate.FullyDead && !MpSpectate.WillResume) return;
        isDead = true;
        currentPlayerHealth = 0;
        Behaviour move = GetComponent<FirstPersonController>();
        if (move != null) move.enabled = false;
        Behaviour gun = GetComponent<PlayerShooting>();
        if (gun != null) gun.enabled = false;
    }

    void Start()
    {
        maxPlayerHealth = Mathf.Max(1, maxHealth);
        if (MpSpectate.ConsumeStationRevive(this))
        {
            SetUpDamageIndication();
            return;
        }
        // Revive was paid while another scene was still loading. Stay dead until the hub comes up.
        if (MpSpectate.PendingStationRevive)
        {
            isDead = true;
            currentPlayerHealth = 0;
            Behaviour waitMove = GetComponent<FirstPersonController>();
            if (waitMove != null) waitMove.enabled = false;
            Behaviour waitGun = GetComponent<PlayerShooting>();
            if (waitGun != null) waitGun.enabled = false;
            SetUpDamageIndication();
            return;
        }
        // Any scene load while fully dead stays in spectate. A fresh Start used to set full health,
        // which respawned dead players when a teammate left the planet and came back.
        if (MpSpectate.TryResume(this))
        {
            SetUpDamageIndication();
            return;
        }

        // Automatically resets player health to full whenever you press Start/Play
        currentPlayerHealth = maxPlayerHealth;
        isDead = false;
        LastCombatTime = -999f;
        Debug.Log("Player Health Initialized = " + currentPlayerHealth);

        SetUpDamageIndication();
    }

    public void takeDamage(int amount)
    {
        if (isDead) return;
        if (ShipCinematics.PlayerInvulnerable) return; // no damage during ship take-off/landing/travel (HubScripts)
        if (PauseMenu.MpPaused) return;                // multiplayer pause: the world runs on, but you're safe

        currentPlayerHealth -= amount;
        if (currentPlayerHealth < 0) currentPlayerHealth = 0;

        if (amount > 0)
        {
            ShowDamage();
            regenCooldown = regenDelay; // getting hit pauses regeneration
            regenBuffer = 0f;
            NotifyCombat();
        }

        if (currentPlayerHealth <= 0)
        {
            PlayerDeath();
        }
    }

    private void Regenerate()
    {
        if (isDead || currentPlayerHealth >= maxPlayerHealth) { regenBuffer = 0f; return; }

        if (regenCooldown > 0f)
        {
            regenCooldown -= Time.deltaTime;
            return;
        }

        // Out of combat for a while (no hits, no shots): regenerate much faster.
        bool outOfCombat = Time.time - LastCombatTime >= outOfCombatDelay;
        float rate = outOfCombat ? outOfCombatRegenPerSecond : regenPerSecond;

        // Health is an int, so bank fractions until a whole point is ready.
        regenBuffer += rate * Time.deltaTime;
        int whole = Mathf.FloorToInt(regenBuffer);
        if (whole <= 0) return;

        regenBuffer -= whole;
        currentPlayerHealth = Mathf.Min(maxPlayerHealth, currentPlayerHealth + whole);
    }

    private void SetUpDamageIndication()
    {
        // Own audio source so the hit sound's pitch doesn't affect other player sounds.
        damageAudio = gameObject.AddComponent<AudioSource>();
        damageAudio.playOnAwake = false;
        damageAudio.spatialBlend = 0f;

        if (damageVignette == null) return;

        // Screen-space overlay above the HUD, drawn but never blocking clicks.
        Transform canvas = HoloPanel.CreateCanvas(transform, "DamageVignette_Canvas", 100);
        RectTransform rect = HoloPanel.NewRect("DamageVignette", canvas);
        HoloPanel.Stretch(rect, 0f); // fill the screen

        vignetteImage = rect.gameObject.AddComponent<RawImage>();
        vignetteImage.texture = damageVignette;
        vignetteImage.raycastTarget = false;
        SetVignetteAlpha(0f);
    }

    private void ShowDamage()
    {
        vignetteTimer = vignetteDuration; // restart the flash on every hit

        if (damageSound != null && damageAudio != null)
        {
            damageAudio.pitch = Random.Range(damagePitchRange.x, damagePitchRange.y);
            damageAudio.PlayOneShot(damageSound, damageSoundVolume * GameAudioSettings.Sfx);
        }

        Camera cam = GetComponentInChildren<Camera>();
        if (cam != null)
            CameraShake.Shake(cam, hitShakeStrength, hitShakeDuration);
    }

    private void UpdateVignette()
    {
        if (vignetteImage == null) return;

        // Hit flash: 1 at the hit, fading to 0.
        float flash = 0f;
        if (vignetteTimer > 0f)
        {
            vignetteTimer -= Time.deltaTime;
            float t = Mathf.Clamp01(vignetteTimer / Mathf.Max(0.01f, vignetteDuration));
            flash = Mathf.Pow(t, vignetteFadeSharpness);
        }

        // Low health: stays on below lowHealthStart and gets stronger the lower health is.
        float low = 0f;
        float frac = maxPlayerHealth > 0 ? currentPlayerHealth / (float)maxPlayerHealth : 1f;
        if (!isDead && lowHealthStart > 0f && frac < lowHealthStart)
        {
            float k = 1f - frac / lowHealthStart; // 0 at the threshold, 1 at 0 health
            float pulse = 1f - lowHealthPulse * (0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(4f, 8f, k)));
            low = lowHealthMaxStrength * k * pulse;
        }

        SetVignetteAlpha(Mathf.Max(flash, low));
    }

    private void SetVignetteAlpha(float alpha)
    {
        Color c = vignetteColor;
        c.a *= alpha;
        vignetteImage.color = c;
        vignetteImage.enabled = alpha > 0.001f;
    }

    private void PlayerDeath()
    {
        isDead = true;

        // Multiplayer only: fall over and wait for a teammate to revive you (hold T) instead of dying.
        // Solo (or no teammate left standing): returns false and the normal death below runs.
        if (MpDowned.TryGoDown(this, FinishDeath)) return;

        FinishDeath();
    }

    // The normal death: death screen. Multiplayer calls this when nobody is left to spectate.
    public void ShowDeathScreen() => FinishDeath();

    private void FinishDeath()
    {
        isDead = true;
        Debug.Log("Player died! Loading " + gameOverScene);

        // Freeze the run time so the death screen shows how long this run lasted.
        RunTimer.Stop();

        // FirstPersonController locks the cursor; free it so the death screen can be clicked
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // The death theme is started by DeathSequence in the death scene.
        LoadingScreen.Load(gameOverScene);
    }

    void Update()
    {
        UpdateVignette();
        Regenerate();

        if (!enableDebugKeys) return;

        // Press E to take 10 damage (1 segment)
        if(Input.GetKeyDown(KeyCode.E))
        {
            takeDamage(10);
            Debug.Log("New damage: " + currentPlayerHealth);
        }

        // Press R to add 10 health back (1 segment)
        if(Input.GetKeyDown(KeyCode.R))
        {
            if (currentPlayerHealth < maxPlayerHealth)
            {
                currentPlayerHealth += 10;
                if (currentPlayerHealth > maxPlayerHealth) currentPlayerHealth = maxPlayerHealth;
                Debug.Log("Healed! Current Health: " + currentPlayerHealth);
            }
        }
    }
}
