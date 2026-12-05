using UnityEngine;

/// <summary>
/// Slow / tanky melee enemy (EXAMPLE defaults — tune in inspector).
/// Sees the player, walks into reach, winds up, then swings. Damage happens only if the
/// sword trigger touches the player during the active frames, once per swing.
/// Smart AI (EnemyStats "Smart AI" on): swings again if you stay in reach, and after landing a hit
/// it hops back for a moment, then comes in again (hit-and-run). Damage uses the Difficulty multiplier.
/// Multiplayer: only the host runs this (puppets skip TickCombat). The host is the one who applies damage.
/// </summary>
public class SwordEnemyStats : EnemyStats
{
    [Header("Sword — EXAMPLE defaults (tunable)")]
    [Tooltip("EXAMPLE high damage per successful swing.")]
    [SerializeField] private int exampleDamage = 20;
    [Tooltip("Melee reach. Halt uses this so the sword can enter range.")]
    [SerializeField] private float attackRange = 2.2f;
    [Tooltip("Must leave attackRange + this to rearm.")]
    [SerializeField] private float exitSlop = 0.35f;
    [Tooltip("Fallback if attack clip never completes (unlock only; a miss stays a miss).")]
    [SerializeField] private float swingTimeout = 2.0f;
    [Tooltip("Smart AI: seconds before swinging again if the player stays in reach (Attack Rate multiplier speeds it up).")]
    [SerializeField] private float reswingDelay = 0.9f;
    [Tooltip("Smart AI: seconds it backs off after landing a hit, before re-engaging (0 = never).")]
    [SerializeField] private float backOffAfterHit = 0.5f;

    [Header("Wind-up (telegraph)")]
    [Tooltip("Seconds the sword rears back before the swing animation starts. No damage during this.")]
    [SerializeField] private float windupSeconds = 0.45f;
    [Tooltip("Colour the body flashes toward while rearing back.")]
    [SerializeField] private Color windupColor = new Color(1f, 0.35f, 0.08f, 1f);
    [Tooltip("How hard the wind-up tint pulses, 0-1.")]
    [SerializeField, Range(0f, 1f)] private float windupStrength = 0.85f;
    [Tooltip("Optional. Leave empty for a short generated tone.")]
    [SerializeField] private AudioClip windupSound;
    [SerializeField, Range(0f, 1f)] private float windupVolume = 0.7f;

    [Header("Hit window")]
    [Tooltip("Normalized Attack time when the sword hitbox turns on.")]
    [SerializeField, Range(0.05f, 0.9f)] private float hitWindowStart = 0.38f;
    [Tooltip("Normalized Attack time when the sword hitbox turns off.")]
    [SerializeField, Range(0.1f, 0.98f)] private float hitWindowEnd = 0.62f;
    [Tooltip("Hitbox size in metres (width, height, depth along the swing).")]
    [SerializeField] private Vector3 hitboxSize = new Vector3(1.5f, 1.2f, 1.5f);

    [Header("Hit feedback")]
    [Tooltip("Sparks at the contact point.")]
    [SerializeField] private Color hitSparkColor = new Color(1f, 0.85f, 0.4f, 1f);
    [Tooltip("How long those sparks last.")]
    [SerializeField] private float hitSparkLifetime = 0.35f;
    [Tooltip("Optional impact sound. Leave empty for a short generated hit.")]
    [SerializeField] private AudioClip hitSound;
    [SerializeField, Range(0f, 1f)] private float hitVolume = 0.85f;

    private bool inRange;
    private bool attackArmed = true;
    private bool pendingSlash;
    private bool swinging;
    private bool hitApplied;
    private bool animStarted;
    private float swingStartedTime;
    private float nextReswingTime;

    private BoxCollider hitCollider;
    private readonly Collider[] hitOverlaps = new Collider[8];
    private AudioSource voice;
    private Renderer[] bodyRenderers;
    private MaterialPropertyBlock tint;
    private bool tinting;
    private static AudioClip windupTone;
    private static AudioClip hitTone;

    private void Reset()
    {
        maxHealth = 150;
        wanderSpeed = 2.0f;
        chaseSpeed = 3.5f;
        detectRange = 20f;
        loseRange = 28f;
        stopDistance = 1.5f;
        exampleDamage = 20;
        attackRange = 2.2f;
        exitSlop = 0.35f;
        swingTimeout = 2.0f;
    }

    protected override void Start()
    {
        base.Start();
        BuildHitbox();
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 1f;
        voice.minDistance = 2f;
        voice.maxDistance = 24f;
        bodyRenderers = GetComponentsInChildren<Renderer>(true);
        tint = new MaterialPropertyBlock();
    }

    protected override void OnDied()
    {
        swinging = false;
        SetHitbox(false);
        PulseWindup(false);
    }

    protected override float GetHaltDistance()
    {
        return Mathf.Max(0.05f, attackRange);
    }

    protected override void TickCombat()
    {
        if (NetPuppet) return;
        if (!PlayerAlive())
        {
            ClearCombatFlags();
            return;
        }

        float dist = DistanceToPlayer();
        facePlayer = CurrentMoveState == MoveState.Chase || swinging;
        movementLocked = swinging;

        if (!inRange)
        {
            if (dist <= attackRange)
            {
                inRange = true;
                OnEnterRange();
            }
        }
        else if (dist > attackRange + exitSlop)
        {
            inRange = false;
            attackArmed = true;
            pendingSlash = false;
        }

        if (inRange)
            TryStartPending();

        if (SmartAI && inRange && !swinging && !pendingSlash && Time.time >= nextReswingTime && CanSeePlayer())
            TryBeginSwing();

        if (swinging)
            TickSwing();
        else
            SetHitbox(false);
    }

    private bool CanSeePlayer()
    {
        return HasLineOfSight(1.4f, groundMask);
    }

    private void OnEnterRange()
    {
        if (!attackArmed) return;
        attackArmed = false;
        if (!CanSeePlayer())
        {
            pendingSlash = true; // in reach but a wall is in the way: swing once it can see
            return;
        }

        if (TryBeginSwing())
            pendingSlash = false;
        else
            pendingSlash = true;
    }

    private void TryStartPending()
    {
        if (!pendingSlash || swinging) return;
        if (!inRange) { pendingSlash = false; return; }
        if (!CanSeePlayer()) return;
        if (TryBeginSwing())
            pendingSlash = false;
    }

    private bool TryBeginSwing()
    {
        if (swinging) return false;
        if (!PlayerAlive() || !CanSeePlayer()) return false;

        swinging = true;
        hitApplied = false;
        animStarted = false;
        swingStartedTime = Time.time;
        SetHitbox(false);
        if (Procedural != null) Procedural.BeginWindup();
        NetNotifyAttack(1); // teammates see the wind-up, not the swing yet
        PlayVoice(windupSound != null ? windupSound : WindupTone(), windupVolume);
        return true;
    }

    private void TickSwing()
    {
        float since = Time.time - swingStartedTime;
        bool winding = since < windupSeconds;
        PulseWindup(winding);

        if (winding)
        {
            SetHitbox(false);
            return;
        }

        if (!animStarted)
        {
            animStarted = true;
            if (enemyAnimations != null)
                enemyAnimations.PlayAttackOnceThenIdle();
            else
                Debug.LogWarning(name + ": SwordEnemyStats missing EnemyAnimations — timeout swing fallback.", this);
            if (Procedural != null) Procedural.PlayStrike();
            NetNotifyAttack(2); // teammates play the swing now
        }

        float norm = SwingNormalizedTime(since - windupSeconds);
        bool active = !hitApplied && norm >= hitWindowStart && norm <= Mathf.Max(hitWindowStart, hitWindowEnd);
        SetHitbox(active);

        bool done = enemyAnimations != null
            ? enemyAnimations.HasAttackCompletedOrTimedOut(swingTimeout, swingStartedTime + windupSeconds)
            : since >= windupSeconds + swingTimeout;

        if (!done) return;

        swinging = false;
        movementLocked = false;
        SetHitbox(false);
        PulseWindup(false);
        nextReswingTime = Time.time + ScaledInterval(reswingDelay);
        if (Procedural != null) Procedural.EndAttack();
        if (enemyAnimations != null)
            enemyAnimations.EnsureIdle();
        TryStartPending();
    }

    private float SwingNormalizedTime(float sinceAnim)
    {
        if (enemyAnimations != null && enemyAnimations.HasAnimator)
            return enemyAnimations.AttackNormalizedTime;
        return Mathf.Clamp01(sinceAnim / Mathf.Max(0.2f, swingTimeout));
    }

    /// <summary>Sword trigger touched something. One hit per swing, and only while the hitbox is on.</summary>
    public void NotifySwordContact(Collider other)
    {
        if (NetPuppet || !swinging || hitApplied || other == null) return;
        if (hitCollider == null || !hitCollider.enabled) return;
        if (other.transform.IsChildOf(transform)) return;

        PlayerStats stats = other.GetComponentInParent<PlayerStats>();
        if (stats != null)
        {
            if (stats.isDead) return;
            hitApplied = true;
            SetHitbox(false);
            stats.takeDamage(ScaledDamage(exampleDamage));
            ConnectFeedback(other.ClosestPoint(transform.position));
            if (SmartAI && backOffAfterHit > 0f) BackOff(backOffAfterHit);
            return;
        }

        if (NetDamageTarget == null) return;
        if (other.GetComponentInParent<MpRemoteAvatar>() == null) return;
        hitApplied = true;
        SetHitbox(false);
        NetDamageTarget(this, other.transform, ScaledDamage(exampleDamage));
        ConnectFeedback(other.ClosestPoint(transform.position));
        if (SmartAI && backOffAfterHit > 0f) BackOff(backOffAfterHit);
    }

    private void ConnectFeedback(Vector3 point)
    {
        PlayVoice(hitSound != null ? hitSound : HitTone(), hitVolume);
        Burst(point);
    }

    private void ClearCombatFlags()
    {
        inRange = false;
        attackArmed = true;
        pendingSlash = false;
        swinging = false;
        movementLocked = false;
        facePlayer = false;
        SetHitbox(false);
        PulseWindup(false);
        if (Procedural != null) Procedural.EndAttack();
        if (enemyAnimations != null)
            enemyAnimations.EnsureIdle();
    }

    private void BuildHitbox()
    {
        var go = new GameObject("SwordHitbox");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 1.15f, attackRange * 0.55f);
        go.transform.localRotation = Quaternion.identity;

        hitCollider = go.AddComponent<BoxCollider>();
        hitCollider.isTrigger = true;
        hitCollider.size = hitboxSize;
        hitCollider.enabled = false;

        // Own body so the trigger is not glued onto the enemy's movement collider.
        Rigidbody body = go.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        SwordHitbox sensor = go.AddComponent<SwordHitbox>();
        sensor.owner = this;
    }

    private void SetHitbox(bool on)
    {
        if (hitCollider == null) return;
        if (hitCollider.enabled != on)
            hitCollider.enabled = on;
        // A player already standing in the swing won't get OnTriggerEnter when the box turns on.
        if (on) SweepHitbox();
    }

    private void SweepHitbox()
    {
        if (hitApplied || hitCollider == null) return;
        Transform box = hitCollider.transform;
        Vector3 center = box.TransformPoint(hitCollider.center);
        Vector3 half = Vector3.Scale(hitCollider.size, box.lossyScale) * 0.5f;
        int count = Physics.OverlapBoxNonAlloc(center, half, hitOverlaps, box.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            NotifySwordContact(hitOverlaps[i]);
    }

    private void PulseWindup(bool on)
    {
        if (bodyRenderers == null) return;
        if (!on)
        {
            if (!tinting) return;
            tinting = false;
            for (int i = 0; i < bodyRenderers.Length; i++)
                if (bodyRenderers[i] != null) bodyRenderers[i].SetPropertyBlock(null);
            return;
        }

        tinting = true;
        float pulse = 0.45f + 0.55f * Mathf.Sin(Time.time * 22f);
        Color c = Color.Lerp(Color.white, windupColor, pulse * windupStrength);
        tint.SetColor("_BaseColor", c);
        tint.SetColor("_Color", c);
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            if (bodyRenderers[i] == null || bodyRenderers[i] is ParticleSystemRenderer) continue;
            bodyRenderers[i].SetPropertyBlock(tint);
        }
    }

    private void PlayVoice(AudioClip clip, float volume)
    {
        if (voice == null || clip == null) return;
        voice.PlayOneShot(clip, volume * GameAudioSettings.Sfx);
    }

    private void Burst(Vector3 point)
    {
        var go = new GameObject("SwordHitSparks");
        go.transform.position = point;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = hitSparkLifetime;
        main.startLifetime = hitSparkLifetime;
        main.startSpeed = 3.5f;
        main.startSize = 0.12f;
        main.startColor = hitSparkColor;
        main.maxParticles = 24;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.12f;
        ps.Play();
        Destroy(go, hitSparkLifetime + 0.25f);
    }

    private static AudioClip WindupTone()
    {
        if (windupTone == null) windupTone = MakeTone(180f, 0.28f, false);
        return windupTone;
    }

    private static AudioClip HitTone()
    {
        if (hitTone == null) hitTone = MakeTone(90f, 0.12f, true);
        return hitTone;
    }

    private static AudioClip MakeTone(float freq, float seconds, bool noise)
    {
        const int rate = 22050;
        int n = Mathf.Max(1, Mathf.CeilToInt(rate * seconds));
        float[] data = new float[n];
        var rng = new System.Random(17);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = 1f - t / seconds;
            float sample = Mathf.Sin(2f * Mathf.PI * freq * t);
            if (noise) sample = sample * 0.4f + ((float)rng.NextDouble() * 2f - 1f) * 0.6f;
            data[i] = sample * env * env;
        }
        AudioClip clip = AudioClip.Create(noise ? "sword-hit" : "sword-windup", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.8f);
        Vector3 center = transform.position + transform.up * 1.15f + transform.forward * (attackRange * 0.55f);
        Gizmos.matrix = Matrix4x4.TRS(center, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, hitboxSize);
        Gizmos.matrix = Matrix4x4.identity;
    }
}
