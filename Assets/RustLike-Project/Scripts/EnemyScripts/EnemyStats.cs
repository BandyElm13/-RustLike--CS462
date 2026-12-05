// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// PARENT enemy: shared health/score/death + spherical Rigidbody/GravityBody locomotion.
/// Attach exactly ONE subclass on the root (GunEnemyStats OR SwordEnemyStats), never this
/// base alone and never base+subclass together. Keep GravityBody, Rigidbody, root collider.
///
/// Difficulty: the "Difficulty" multipliers below scale the prefab's own Health / Speed / Damage /
/// Attack Rate when the enemy spawns (1 = the old values). Smart AI: predicts where the player is
/// going, flanks instead of walking in a straight line, weaves when the player aims at it, spreads
/// out from other enemies, sidesteps when stuck, chases whoever shot it, backs off when badly hurt
/// and then re-engages. Turn "Smart AI" off on a prefab to get the old straight-line chase.
/// </summary>
[RequireComponent(typeof(GravityBody))]
[RequireComponent(typeof(Rigidbody))]
public class EnemyStats : MonoBehaviour
{
    public enum MoveState { Wander, Chase }

    [Header("Shared health (override defaults on subclasses via Reset / inspector)")]
    [SerializeField] protected int maxHealth = 100;

    [Header("Score / Boss")]
    [Tooltip("Points for killing this enemy.")]
    [SerializeField] private int scoreValue = 10;
    [Tooltip("Points when killed in the dungeon (0 = same as Score Value).")]
    [SerializeField] private int dungeonScoreValue = 0;
    [Tooltip("Mega Laser hit: 1 = kills outright. Less (boss) = takes that fraction of max health per beam instead.")]
    [SerializeField, Range(0.05f, 1f)] private float megaLaserDamage = 1f;

    // Global team score (ScoreDisplay reads this). Reset per run by PressPlay.
    public static int currentScore = 10;

    // Start every Play session at 0, even with Domain Reload off (e.g. Play pressed in a planet scene).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetScoreOnPlay() => currentScore = 0;

    [Header("Target")]
    public Transform player;
    [Tooltip("Start chasing when the player is closer than this.")]
    public float detectRange = 20f;
    [Tooltip("Stop chasing when farther than this (keep above Detect Range).")]
    public float loseRange = 28f;

    [Header("Shared movement")]
    [Tooltip("Used when subclass does not force a stop. Subclasses may override via HaltDistance.")]
    public float stopDistance = 1.5f;
    public float wanderSpeed = 3f;
    public float chaseSpeed = 5f;
    public float turnSpeed = 360f;
    public float groundStick = 2f;
    public float groundCheckDistance = 1.1f;
    public LayerMask groundMask = ~0;

    [Header("Wander")]
    public Vector2 wanderInterval = new Vector2(2f, 5f);
    [Range(0f, 1f)] public float idleChance = 0.25f;

    [Header("Difficulty (multiplies the values above; 1 = old behaviour)")]
    [Tooltip("Max Health x this when the enemy spawns.")]
    [SerializeField] protected float healthMultiplier = 1.5f;
    [Tooltip("Wander and Chase speed x this.")]
    [SerializeField] protected float speedMultiplier = 1.25f;
    [Tooltip("Damage per hit (gun shot / sword swing) x this.")]
    [SerializeField] protected float damageMultiplier = 1.2f;
    [Tooltip("How often it attacks x this (1.2 = 20% faster shots / re-swings).")]
    [SerializeField] protected float attackRateMultiplier = 1.2f;

    [Header("Smart AI")]
    [Tooltip("OFF = the old straight-line chase / stand-still shooting.")]
    [SerializeField] protected bool smartAI = true;
    [Tooltip("Seconds ahead it predicts where the player is running to (0 = aim at where they are now).")]
    [SerializeField] protected float leadPlayerTime = 0.6f;
    [Tooltip("Max degrees it swings out to the side to come at you from an angle (fades out up close).")]
    [SerializeField] protected float flankAngle = 35f;
    [Tooltip("Distance over which the flank angle fades to a straight charge.")]
    [SerializeField] protected float flankFadeDistance = 10f;
    [Tooltip("Side-to-side weaving strength while the player's crosshair is on it (0 = never weaves).")]
    [SerializeField, Range(0f, 1.5f)] protected float dodgeStrength = 0.7f;
    [Tooltip("Seconds between weave direction changes (randomised +-40%).")]
    [SerializeField] protected float dodgeSwitchTime = 0.7f;
    [Tooltip("Speed boost when it is close to its attack distance (last rush in).")]
    [SerializeField] protected float closingBurst = 1.2f;
    [Tooltip("Keep at least this far from other enemies so they don't stack in one line.")]
    [SerializeField] protected float separationRadius = 2.5f;
    [Tooltip("If it has barely moved for this long while trying to walk, it sidesteps around the obstacle.")]
    [SerializeField] protected float stuckCheckTime = 0.75f;
    [Tooltip("Seconds it keeps chasing after being shot, even from out of range.")]
    [SerializeField] protected float aggroMemory = 8f;
    [Tooltip("Below this fraction of health it backs off once, then comes back (0 = never).")]
    [SerializeField, Range(0f, 1f)] protected float retreatHealthFraction = 0.3f;
    [Tooltip("Seconds it backs off for (then re-engages).")]
    [SerializeField] protected float retreatTime = 1.2f;

    public MoveState CurrentMoveState { get; private set; } = MoveState.Wander;
    public bool IsGrounded { get; private set; }
    public bool IsDead => isDead;
    public int CurrentHealth => currentEnemyHealth;
    public int MaxHealth => maxHealth;

    /// <summary>Robotic animation layer (auto-added). Subclasses call this for attack hooks.</summary>
    public EnemyProceduralAnimator Procedural => proceduralAnimator;

    protected PlayerStats playerStats;
    protected GravityBody gravityBody;
    protected Rigidbody rb;
    protected EnemyAnimations enemyAnimations;
    private EnemyHitFlash hitFlash;
    private EnemyProceduralAnimator proceduralAnimator;

    private int currentEnemyHealth;
    private WaveManager waveManager;
    private bool isDead;
    private Vector3 wanderDir;
    private bool wanderIdle;
    private float nextWanderPick;

    // smart AI state
    private Rigidbody playerBody;
    private FirstPersonController playerController;
    private float flankSign = 1f;
    private float weaveSign = 1f;
    private float nextWeaveFlip;
    private float strafeSign = 1f;
    private float nextStrafeFlip;
    private Vector3 stuckRefPos;
    private float lastUnstuckTime = -10f;
    private float lastUnstuckSign = 1f;
    private readonly RaycastHit[] wallHits = new RaycastHit[16];
    private float stuckRefTime;
    private Vector3 sidestepDir;
    private float sidestepUntil;
    private float aggroUntil;
    private float backOffUntil;
    private bool retreatedOnce;

    /// <summary>Subclass: while movementLocked (e.g. gun aiming/firing), circle-strafe instead of standing still.</summary>
    protected bool strafeWhileLocked;
    /// <summary>Subclass: preferred fighting distance (0 = walk up to Halt Distance). Gunners keep their range.</summary>
    protected float preferredRange;
    /// <summary>Fraction of chase speed used while strafing in combat.</summary>
    protected float combatStrafeSpeed = 0.6f;

    /// <summary>Damage after the Difficulty multiplier (at least 1).</summary>
    protected int ScaledDamage(int baseDamage) => Mathf.Max(1, Mathf.CeilToInt(baseDamage * Mathf.Max(0.01f, damageMultiplier)));
    /// <summary>Attack interval after the Difficulty multiplier (shorter = faster).</summary>
    protected float ScaledInterval(float baseInterval) => baseInterval / Mathf.Max(0.1f, attackRateMultiplier);
    /// <summary>Back away from the player for a moment (still facing them), then re-engage.</summary>
    protected void BackOff(float seconds) => backOffUntil = Mathf.Max(backOffUntil, Time.time + seconds);
    protected bool SmartAI => smartAI;

    /// <summary>Subclass: lock tangential walk (gun aim/hold). Turning may still happen.</summary>
    protected bool movementLocked;

    /// <summary>Subclass: prefer facing the player this frame.</summary>
    protected bool facePlayer;

    private static PhysicsMaterial noFriction;
    private static PhysicsMaterial NoFriction => noFriction != null ? noFriction : (noFriction = new PhysicsMaterial("EnemyNoFriction")
    {
        dynamicFriction = 0f,
        staticFriction = 0f,
        frictionCombine = PhysicsMaterialCombine.Minimum,
        bounciness = 0f,
        bounceCombine = PhysicsMaterialCombine.Minimum
    });

    protected virtual void Awake()
    {
        gravityBody = GetComponent<GravityBody>();
        gravityBody.alignToSurface = false;
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        // Velocity is set directly each step; friction would just snag enemies on hills and rocks.
        Collider col = GetComponent<Collider>();
        if (col != null && col.sharedMaterial == null)
            col.sharedMaterial = NoFriction;

        enemyAnimations = GetComponent<EnemyAnimations>();
        if (enemyAnimations == null)
            enemyAnimations = GetComponentInChildren<EnemyAnimations>();

        // Red overlay when shot (added here so every enemy prefab gets it).
        hitFlash = GetComponent<EnemyHitFlash>();
        if (hitFlash == null) hitFlash = gameObject.AddComponent<EnemyHitFlash>();

        // Walk bob / hit squash / death tip (added here so every enemy prefab gets it).
        proceduralAnimator = GetComponent<EnemyProceduralAnimator>();
        if (proceduralAnimator == null) proceduralAnimator = gameObject.AddComponent<EnemyProceduralAnimator>();
        proceduralAnimator.Bind(this);
    }

    protected virtual void Start()
    {
        // Difficulty multipliers (applied once, to this spawned copy only).
        maxHealth = Mathf.Max(1, Mathf.RoundToInt(maxHealth * Mathf.Max(0.01f, healthMultiplier)));
        wanderSpeed *= Mathf.Max(0.01f, speedMultiplier);
        chaseSpeed *= Mathf.Max(0.01f, speedMultiplier);

        currentEnemyHealth = maxHealth;
        waveManager = FindAnyObjectByType<WaveManager>();

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (player != null)
        {
            playerStats = player.GetComponentInParent<PlayerStats>();
            playerBody = player.GetComponentInParent<Rigidbody>();
            playerController = player.GetComponentInParent<FirstPersonController>();
        }

        // Each enemy picks its own flank side / strafe side, so a group spreads around the player.
        flankSign = Random.value < 0.5f ? -1f : 1f;
        strafeSign = Random.value < 0.5f ? -1f : 1f;
        stuckRefPos = transform.position;
        stuckRefTime = Time.time;

        if (enemyAnimations != null)
            enemyAnimations.Bind(this);

        PickWanderDirection();
        OnEnemyStart();
    }

    protected virtual void OnEnemyStart() { }

    // Every live enemy in the scene (any spawner: WaveManager, dungeon rooms, bosses).
    // Read by MinimapHUD to draw enemy dots. Maintained in OnEnable/OnDisable below.
    private static readonly System.Collections.Generic.List<EnemyStats> activeEnemies = new System.Collections.Generic.List<EnemyStats>();
    public static System.Collections.Generic.IReadOnlyList<EnemyStats> ActiveEnemies => activeEnemies;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetActiveEnemiesOnPlay() => activeEnemies.Clear();

    protected virtual void OnEnable()
    {
        if (!activeEnemies.Contains(this)) activeEnemies.Add(this);
    }

    protected virtual void OnDisable()
    {
        activeEnemies.Remove(this);
        if (enemyAnimations != null)
            enemyAnimations.ForceReleaseHold();
    }

    protected virtual void Update()
    {
        if (isDead) return;
        if (NetPuppet) return; // multiplayer: a copy of the host's enemy (no AI here)
        if (NetChooseTarget != null && Time.time >= netRetargetAt)
        {
            netRetargetAt = Time.time + 0.5f;
            Transform t = NetChooseTarget(this); // multiplayer: go after the nearest / aggro'd player
            if (t != null && t != player) SetTarget(t);
        }
        TickCombat();
    }

    // ------------------------------------------------------------------ multiplayer hooks
    // All unused in solo (the hooks stay null, NetPuppet stays false), so solo plays exactly as before.

    /// <summary>Multiplayer: this copy only mirrors the host's enemy (no AI / physics / score here).</summary>
    public bool NetPuppet { get; set; }
    /// <summary>Multiplayer: which player to go after (null = keep the current one).</summary>
    public static System.Func<EnemyStats, Transform> NetChooseTarget;
    /// <summary>Multiplayer: is a target that has no PlayerStats here (a teammate on another PC) alive?</summary>
    public static System.Func<EnemyStats, Transform, bool> NetTargetAlive;
    /// <summary>Multiplayer: hurt a teammate on another PC. Returns true if it was handled.</summary>
    public static System.Func<EnemyStats, Transform, int, bool> NetDamageTarget;
    /// <summary>Multiplayer: a mirrored enemy was hit here; send the damage to the host. True = handled.</summary>
    public static System.Func<EnemyStats, int, bool> NetForwardDamage;
    /// <summary>Multiplayer: this enemy attacked (0 = gun shot, 1 = sword wind-up, 2 = sword strike).</summary>
    public static event System.Action<EnemyStats, int> NetAttack;
    public EnemyAnimations Animations => enemyAnimations;
    private float netRetargetAt;
    private float netLocalHitAt = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNetHooks()
    {
        NetChooseTarget = null; NetTargetAlive = null; NetDamageTarget = null; NetForwardDamage = null; NetAttack = null;
    }

    /// <summary>Chase a different player (multiplayer: a teammate's stand-in counts too).</summary>
    public void SetTarget(Transform target)
    {
        player = target;
        playerStats = target != null ? target.GetComponentInParent<PlayerStats>() : null;
        playerBody = target != null && playerStats != null ? target.GetComponentInParent<Rigidbody>() : null;
        playerController = target != null ? target.GetComponentInParent<FirstPersonController>() : null;
    }

    /// <summary>Multiplayer: health / chase state from the host for a mirrored enemy.</summary>
    public void NetSync(int health, int max, MoveState state)
    {
        if (isDead) return;
        if (health < currentEnemyHealth && Time.time > netLocalHitAt + 0.3f)
        {
            if (hitFlash != null) hitFlash.Flash();
            if (proceduralAnimator != null) proceduralAnimator.PlayHit();
        }
        maxHealth = Mathf.Max(1, max);
        currentEnemyHealth = Mathf.Clamp(health, 0, maxHealth);
        CurrentMoveState = state;
    }

    /// <summary>Multiplayer: the host says this enemy died. Same death as normal, without score / wave count.</summary>
    public void NetKill()
    {
        if (isDead) return;
        isDead = true;
        currentEnemyHealth = 0;
        movementLocked = false;
        if (enemyAnimations != null)
            enemyAnimations.ForceReleaseHold();
        OnEnemyDeath();
        DisableBodyForDeath();
        if (proceduralAnimator != null && proceduralAnimator.HasVisual)
            proceduralAnimator.PlayDeath(() => { if (this != null) Destroy(gameObject); });
        else
            Destroy(gameObject);
    }

    /// <summary>Hurt the current target (multiplayer: may be a teammate on another PC).</summary>
    protected void DamagePlayer(int amount)
    {
        if (playerStats != null) playerStats.takeDamage(amount);
        else if (NetDamageTarget != null) NetDamageTarget(this, player, amount);
    }

    protected void NetNotifyAttack(int kind) => NetAttack?.Invoke(this, kind);

    /// <summary>Subclass combat / sight / melee logic.</summary>
    protected virtual void TickCombat() { }

    /// <summary>Subclass cleanup when this enemy dies (hitboxes, tints). Shared score/death stays here.</summary>
    protected virtual void OnDied() { }

    protected virtual void FixedUpdate()
    {
        if (isDead || NetPuppet) return;

        Vector3 pos = rb.position;
        Vector3 up = gravityBody.UpDirection;
        IsGrounded = Physics.Raycast(pos, -up, groundCheckDistance, groundMask, QueryTriggerInteraction.Ignore);

        UpdateMoveState(pos);
        RunLocomotion(pos, up);
    }

    private void UpdateMoveState(Vector3 pos)
    {
        if (player == null || TargetIgnored())
        {
            if (CurrentMoveState == MoveState.Chase) PickWanderDirection();
            CurrentMoveState = MoveState.Wander;
            return;
        }

        float dist = Vector3.Distance(pos, player.position);
        bool aggro = smartAI && Time.time < aggroUntil;
        if (CurrentMoveState == MoveState.Wander && (dist <= detectRange || aggro))
            CurrentMoveState = MoveState.Chase;
        else if (CurrentMoveState == MoveState.Chase && dist > loseRange && !aggro)
        {
            CurrentMoveState = MoveState.Wander;
            PickWanderDirection();
        }
    }

    private void RunLocomotion(Vector3 pos, Vector3 up)
    {
        if (smartAI)
        {
            RunSmartLocomotion(pos, up);
            return;
        }

        Vector3 moveDir = Vector3.zero;
        float speed = 0f;

        bool wantFace = facePlayer && player != null;
        bool locked = movementLocked;

        if (locked)
        {
            speed = 0f;
            if (wantFace && player != null)
            {
                Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - pos, up);
                if (toPlayer.sqrMagnitude > 0.0001f)
                    moveDir = toPlayer.normalized;
            }
        }
        else if (CurrentMoveState == MoveState.Chase && player != null)
        {
            Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - pos, up);
            float halt = GetHaltDistance();
            float dist3 = Vector3.Distance(pos, player.position);

            if (dist3 > halt)
            {
                if (toPlayer.sqrMagnitude > 0.0001f)
                {
                    moveDir = toPlayer.normalized;
                    speed = chaseSpeed;
                }
            }
            else if (toPlayer.sqrMagnitude > 0.0001f)
            {
                moveDir = toPlayer.normalized;
                speed = 0f;
            }
        }
        else
        {
            WanderStep(up, out moveDir, out speed);
        }

        Quaternion aligned = TurnTowards(moveDir, up);
        Vector3 fwd = Vector3.ProjectOnPlane(aligned * Vector3.forward, up).normalized;
        Vector3 vel = fwd * speed;
        if (speed > 0.05f)
        {
            vel = AvoidStuck(pos, up, vel);
            vel = SteerAroundWalls(pos, up, vel);
        }
        else
        {
            stuckRefPos = pos;
            stuckRefTime = Time.time;
        }
        ApplyVelocity(vel, up);
    }

    private void WanderStep(Vector3 up, out Vector3 moveDir, out float speed)
    {
        moveDir = Vector3.zero;
        speed = 0f;
        if (Time.time >= nextWanderPick) PickWanderDirection();
        Vector3 w = Vector3.ProjectOnPlane(wanderDir, up);
        if (w.sqrMagnitude > 0.0001f)
        {
            moveDir = w.normalized;
            wanderDir = moveDir;
            speed = wanderIdle ? 0f : wanderSpeed;
        }
    }

    private Quaternion TurnTowards(Vector3 faceDir, Vector3 up)
    {
        Quaternion rot = rb.rotation;
        Quaternion aligned = Quaternion.FromToRotation(rot * Vector3.up, up) * rot;
        if (faceDir != Vector3.zero)
        {
            Quaternion look = Quaternion.LookRotation(faceDir, up);
            aligned = Quaternion.RotateTowards(aligned, look, turnSpeed * Time.fixedDeltaTime);
        }
        rb.MoveRotation(aligned);
        return aligned;
    }

    private void ApplyVelocity(Vector3 tangential, Vector3 up)
    {
        float fallSpeed = Vector3.Dot(rb.linearVelocity, up);
        if (IsGrounded && fallSpeed <= 0f) fallSpeed = -groundStick;
        rb.linearVelocity = tangential + up * fallSpeed;
    }

    // ------------------------------------------------------------------ smart AI

    private void RunSmartLocomotion(Vector3 pos, Vector3 up)
    {
        Vector3 faceDir = Vector3.zero;
        Vector3 move = Vector3.zero;   // desired tangential velocity

        Vector3 toPlayer = player != null ? Vector3.ProjectOnPlane(player.position - pos, up) : Vector3.zero;
        bool hasDir = toPlayer.sqrMagnitude > 0.0001f;
        Vector3 playerDir = hasDir ? toPlayer.normalized : Vector3.zero;
        float dist = player != null ? Vector3.Distance(pos, player.position) : float.MaxValue;
        Vector3 side = Vector3.Cross(up, playerDir); // to the enemy's left/right around the player

        bool backingOff = Time.time < backOffUntil && player != null && hasDir;

        if (movementLocked)
        {
            // Aiming / shooting: face the player, and keep moving so it isn't a sitting duck.
            if (facePlayer && hasDir) faceDir = playerDir;
            if (strafeWhileLocked && hasDir)
                move = CombatStrafe(dist, playerDir, side) * chaseSpeed * combatStrafeSpeed;
        }
        else if (backingOff)
        {
            // Step back while still facing the player (dodging a bit), then come back.
            faceDir = playerDir;
            move = (-playerDir + side * strafeSign * 0.6f).normalized * chaseSpeed * 0.85f;
        }
        else if (CurrentMoveState == MoveState.Chase && player != null && hasDir)
        {
            float halt = GetHaltDistance();
            if (preferredRange > halt && dist <= preferredRange)
            {
                // Ranged enemy already in its range: circle and keep distance.
                faceDir = playerDir;
                move = CombatStrafe(dist, playerDir, side) * chaseSpeed * combatStrafeSpeed;
            }
            else if (dist > halt)
            {
                // Head for where the player WILL be, coming in from an angle.
                Vector3 target = player.position;
                if (playerBody != null && leadPlayerTime > 0f)
                {
                    Vector3 pv = Vector3.ProjectOnPlane(playerBody.linearVelocity, up);
                    float t = Mathf.Min(leadPlayerTime, dist / Mathf.Max(1f, chaseSpeed));
                    target += Vector3.ClampMagnitude(pv * t, dist * 0.75f);
                }
                Vector3 toTarget = Vector3.ProjectOnPlane(target - pos, up);
                Vector3 dir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : playerDir;

                float fade = flankFadeDistance > 0.01f ? Mathf.Clamp01((dist - halt) / flankFadeDistance) : 0f;
                dir = Quaternion.AngleAxis(flankSign * flankAngle * fade, up) * dir;

                if (PlayerAimingAtMe(pos))
                    dir = (dir + Vector3.Cross(up, dir) * WeaveSign() * dodgeStrength).normalized;

                float speed = chaseSpeed;
                if (dist < halt + 4f) speed *= Mathf.Max(1f, closingBurst);
                move = dir * speed;
                faceDir = facePlayer ? playerDir : dir;
            }
            else
            {
                // In attack reach: face the player; weave if being aimed at.
                faceDir = playerDir;
                if (PlayerAimingAtMe(pos))
                    move = side * WeaveSign() * dodgeStrength * chaseSpeed * 0.5f;
            }
        }
        else
        {
            WanderStep(up, out Vector3 wDir, out float wSpeed);
            faceDir = wDir;
            move = wDir * wSpeed;
        }

        if (move.sqrMagnitude > 0.01f)
        {
            float maxSpeed = move.magnitude;
            move += Separation(pos, up) * maxSpeed;
            move = Vector3.ClampMagnitude(move, maxSpeed);
            move = AvoidStuck(pos, up, move);
            move = SteerAroundWalls(pos, up, move);
        }
        else
        {
            stuckRefPos = pos;
            stuckRefTime = Time.time;
        }

        if (faceDir == Vector3.zero && move.sqrMagnitude > 0.01f) faceDir = move.normalized;
        TurnTowards(faceDir, up);
        ApplyVelocity(Vector3.ProjectOnPlane(move, up), up);
    }

    // Sideways around the player (switching sides now and then), plus in/out to hold the preferred range.
    private Vector3 CombatStrafe(float dist, Vector3 playerDir, Vector3 side)
    {
        if (Time.time >= nextStrafeFlip)
        {
            if (Random.value < 0.6f) strafeSign = -strafeSign;
            nextStrafeFlip = Time.time + Random.Range(1.0f, 2.5f);
        }
        Vector3 dir = side * strafeSign;
        if (PlayerAimingAtMe(transform.position)) dir *= 1.3f; // juke harder when aimed at

        if (preferredRange > 0f)
        {
            if (dist < preferredRange * 0.6f) dir -= playerDir * 0.9f;       // too close: back up
            else if (dist > preferredRange * 1.1f) dir += playerDir * 0.6f;  // drifting away: close in
        }
        return dir.sqrMagnitude > 0.0001f ? Vector3.ClampMagnitude(dir, 1f) : Vector3.zero;
    }

    private float WeaveSign()
    {
        if (Time.time >= nextWeaveFlip)
        {
            weaveSign = -weaveSign;
            nextWeaveFlip = Time.time + dodgeSwitchTime * Random.Range(0.6f, 1.4f);
        }
        return weaveSign;
    }

    // Is the player's crosshair (roughly) on this enemy?
    private bool PlayerAimingAtMe(Vector3 pos)
    {
        if (dodgeStrength <= 0f || playerController == null || playerController.CameraTransform == null) return false;
        Transform cam = playerController.CameraTransform;
        Vector3 to = (pos + transform.up * 1f) - cam.position;
        float d = to.magnitude;
        if (d < 0.5f || d > 60f) return false;
        return Vector3.Angle(cam.forward, to) < 10f;
    }

    // Push away from nearby enemies (0..1 strength).
    private Vector3 Separation(Vector3 pos, Vector3 up)
    {
        if (separationRadius <= 0f) return Vector3.zero;
        Vector3 push = Vector3.zero;
        for (int i = 0; i < activeEnemies.Count; i++)
        {
            EnemyStats e = activeEnemies[i];
            if (e == null || e == this || e.isDead) continue;
            Vector3 away = Vector3.ProjectOnPlane(pos - e.transform.position, up);
            float d = away.magnitude;
            if (d >= separationRadius || d < 0.001f) continue;
            push += away / d * (1f - d / separationRadius);
        }
        return Vector3.ClampMagnitude(push, 1f);
    }

    // If it has hardly moved while trying to walk, commit to a new direction for a second or two.
    private Vector3 AvoidStuck(Vector3 pos, Vector3 up, Vector3 move)
    {
        if (Time.time < sidestepUntil)
            return sidestepDir * move.magnitude;

        // Prefabs still store the old 0.75s. A wall needs closer to a second before giving up on the slide.
        float window = Mathf.Max(stuckCheckTime, 1.25f);
        if (Time.time - stuckRefTime >= window)
        {
            float moved = Vector3.ProjectOnPlane(pos - stuckRefPos, up).magnitude;
            float expected = move.magnitude * (Time.time - stuckRefTime);
            stuckRefPos = pos;
            stuckRefTime = Time.time;

            if (expected > 0.8f && moved < 0.4f && moved < expected * 0.3f)
            {
                Vector3 fwd = move.normalized;
                float sign = Random.value < 0.5f ? -1f : 1f;
                if (Time.time - lastUnstuckTime < window + 1.6f)
                    sign = -lastUnstuckSign; // the last escape also failed: try the other way
                lastUnstuckSign = sign;
                lastUnstuckTime = Time.time;
                Vector3 side = Vector3.Cross(up, fwd) * sign;
                sidestepDir = (side - fwd * 0.35f).normalized;
                if (sidestepDir.sqrMagnitude < 0.01f)
                    sidestepDir = side.sqrMagnitude > 0.01f ? side.normalized : fwd;
                sidestepUntil = Time.time + 1.5f;
                flankSign = sign;
                strafeSign = sign;
                if (CurrentMoveState == MoveState.Wander)
                    wanderDir = sidestepDir;
                return sidestepDir * move.magnitude;
            }
        }
        return move;
    }

    // Open ground (no wall in the probes) returns the chase velocity unchanged.
    private Vector3 SteerAroundWalls(Vector3 pos, Vector3 up, Vector3 move)
    {
        Vector3 dir = Vector3.ProjectOnPlane(move, up);
        float speed = dir.magnitude;
        if (speed < 0.05f) return move;
        dir /= speed;

        float ahead = Mathf.Clamp(speed * 0.35f, 0.9f, 2.2f);
        Vector3 origin = pos + up * 0.75f;

        if (!WallAhead(origin, dir, ahead, up, out RaycastHit hit))
        {
            Vector3 left = Quaternion.AngleAxis(-35f, up) * dir;
            Vector3 right = Quaternion.AngleAxis(35f, up) * dir;
            bool blockedLeft = WallAhead(origin, left, ahead * 0.85f, up, out _);
            bool blockedRight = WallAhead(origin, right, ahead * 0.85f, up, out _);
            if (blockedLeft == blockedRight) return move;
            Vector3 open = blockedLeft ? right : left;
            return Vector3.Slerp(dir, open, 0.6f).normalized * speed;
        }

        Vector3 wall = Vector3.ProjectOnPlane(hit.normal, up);
        if (wall.sqrMagnitude < 0.0001f) return move;
        wall.Normalize();
        Vector3 slide = Vector3.ProjectOnPlane(dir, wall);
        if (slide.sqrMagnitude < 0.04f)
        {
            Vector3 side = Vector3.Cross(up, wall);
            if (player != null)
            {
                Vector3 to = Vector3.ProjectOnPlane(player.position - pos, up);
                if (Vector3.Dot(side, to) < 0f) side = -side;
            }
            else if (Vector3.Dot(side, dir) < 0f) side = -side;
            slide = side;
        }
        return slide.normalized * speed;
    }

    private bool WallAhead(Vector3 origin, Vector3 dir, float dist, Vector3 up, out RaycastHit best)
    {
        best = default;
        if (dir.sqrMagnitude < 0.0001f) return false;
        int count = Physics.SphereCastNonAlloc(origin, 0.3f, dir.normalized, wallHits, dist, groundMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            Collider c = wallHits[i].collider;
            if (c == null) continue;
            if (c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<EnemyStats>() != null) continue;
            if (c.GetComponentInParent<PlayerStats>() != null) continue;
            if (Vector3.Dot(wallHits[i].normal, up) > 0.45f) continue; // floor / ramp, not a wall
            if (wallHits[i].distance < nearest)
            {
                nearest = wallHits[i].distance;
                best = wallHits[i];
                found = true;
            }
        }
        return found;
    }

    /// <summary>Distance at which chase speed becomes zero. Subclasses may tighten this.</summary>
    protected virtual float GetHaltDistance()
    {
        return Mathf.Max(0.05f, stopDistance);
    }

    private void PickWanderDirection()
    {
        Vector3 up = gravityBody != null ? gravityBody.UpDirection : transform.up;
        wanderDir = Vector3.ProjectOnPlane(Random.onUnitSphere, up).normalized;
        wanderIdle = Random.value < idleChance;
        nextWanderPick = Time.time + Random.Range(wanderInterval.x, wanderInterval.y);
    }

    protected virtual void OnCollisionEnter(Collision c)
    {
        if (movementLocked) return;
        if (CurrentMoveState != MoveState.Wander)
        {
            // Smart AI: bumped into a wall while chasing -> try the other side.
            if (smartAI && c.rigidbody == null && Time.time >= sidestepUntil)
            {
                Vector3 u = gravityBody.UpDirection;
                foreach (ContactPoint cp in c.contacts)
                    if (Vector3.Dot(cp.normal, u) < 0.5f) { flankSign = -flankSign; strafeSign = -strafeSign; break; }
            }
            return;
        }
        Vector3 up = gravityBody.UpDirection;
        foreach (ContactPoint cp in c.contacts)
        {
            if (Vector3.Dot(cp.normal, up) < 0.5f)
            {
                wanderDir = Vector3.Reflect(wanderDir, cp.normal);
                break;
            }
        }
    }

    public void TakeDamage(int amount)
    {
        if (isDead) return;
        if (amount <= 0) return;

        // Multiplayer: a mirrored enemy -> show the hit here, the host applies the damage.
        if (NetPuppet && NetForwardDamage != null && NetForwardDamage(this, amount))
        {
            netLocalHitAt = Time.time;
            if (hitFlash != null) hitFlash.Flash();
            if (proceduralAnimator != null) proceduralAnimator.PlayHit();
            return;
        }

        if (hitFlash != null) hitFlash.Flash();
        if (proceduralAnimator != null) proceduralAnimator.PlayHit();

        currentEnemyHealth -= amount;
        if (currentEnemyHealth <= 0)
        {
            currentEnemyHealth = 0;
            EnemyDeath();
            return;
        }

        if (smartAI)
        {
            // Shot: hunt the player down even from far away, and change flank side.
            aggroUntil = Time.time + aggroMemory;
            if (player != null) CurrentMoveState = MoveState.Chase;
            nextWeaveFlip = 0f;

            // Badly hurt: back off once, then come back.
            if (!retreatedOnce && retreatHealthFraction > 0f && currentEnemyHealth <= maxHealth * retreatHealthFraction)
            {
                retreatedOnce = true;
                BackOff(retreatTime);
            }
        }
    }

    /// <summary>Hit by the Mega Laser: kills, unless this enemy (the boss) only takes part of its health.</summary>
    public void HitByMegaLaser()
    {
        if (megaLaserDamage >= 1f) Kill();
        else TakeDamage(Mathf.CeilToInt(maxHealth * megaLaserDamage));
    }

    /// <summary>Kill outright (e.g. fell off the map). Counts as a normal death.</summary>
    public void Kill()
    {
        if (isDead) return;
        if (NetPuppet && NetForwardDamage != null && NetForwardDamage(this, 1000000)) return; // multiplayer: host kills it
        currentEnemyHealth = 0;
        EnemyDeath();
    }

    private void EnemyDeath()
    {
        if (isDead) return;
        isDead = true;
        OnDied();

        movementLocked = false;
        if (enemyAnimations != null)
            enemyAnimations.ForceReleaseHold();

        bool inDungeon = dungeonScoreValue > 0 && FindAnyObjectByType<ProceduralDungeons.DungeonGenerator>() != null;
        currentScore += inDungeon ? dungeonScoreValue : scoreValue;
        Debug.Log("Enemy Defeated! Global Score: " + currentScore);

        if (waveManager != null)
            waveManager.EnemyDied();

        OnEnemyDeath();
        DisableBodyForDeath();

        if (proceduralAnimator != null && proceduralAnimator.HasVisual)
            proceduralAnimator.PlayDeath(() => { if (this != null) Destroy(gameObject); });
        else
            Destroy(gameObject);
    }

    /// <summary>
    /// Stop combat, physics, and attack clips so the death tip can play.
    /// Score and WaveManager were already updated by EnemyDeath.
    /// </summary>
    private void DisableBodyForDeath()
    {
        Collider[] cols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            cols[i].enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.detectCollisions = false;
            rb.isKinematic = true;
        }

        if (gravityBody != null)
            gravityBody.enabled = false;

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
            animators[i].enabled = false;
    }

    protected virtual void OnEnemyDeath() { }

    protected float DistanceToPlayer()
    {
        if (player == null) return float.MaxValue;
        return Vector3.Distance(transform.position, player.position);
    }

    // Multiplayer: a target in the pause menu (or a teammate who is down / gone) is ignored completely:
    // the enemy wanders off instead of crowding them. Always false in solo.
    private bool TargetIgnored() =>
        playerStats != null ? PauseMenu.MpPaused : NetTargetAlive != null && !NetTargetAlive(this, player);

    protected bool PlayerAlive()
    {
        // Multiplayer: a teammate's stand-in has no PlayerStats here; ask the session instead.
        if (player != null && playerStats == null && NetTargetAlive != null)
            return NetTargetAlive(this, player) && !ShipCinematics.PlayerInvulnerable;
        return player != null && playerStats != null && !playerStats.isDead
            && !ShipCinematics.PlayerInvulnerable  // enemies stop targeting during ship cinematics (HubScripts)
            && !PauseMenu.MpPaused;                // or while this player has the menu open in multiplayer
    }

    /// <summary>
    /// Line of sight from an elevated origin (avoids planet ground) to the player collider/pivot.
    /// Skips this enemy's hierarchy; nearest other collider must be the player.
    /// </summary>
    protected bool HasLineOfSight(float eyeHeight, LayerMask mask, Transform aimOrigin = null)
    {
        if (!PlayerAlive()) return false;

        Vector3 up = gravityBody != null ? gravityBody.UpDirection : transform.up;
        Vector3 origin = aimOrigin != null
            ? aimOrigin.position
            : transform.position + up * eyeHeight;

        Vector3 target = player.position;
        Collider pc = player.GetComponentInParent<Collider>();
        if (pc == null) pc = player.GetComponentInChildren<Collider>();
        if (pc != null) target = pc.bounds.center;

        Vector3 to = target - origin;
        float dist = to.magnitude;
        if (dist < 0.05f) return true;

        Vector3 dir = to / dist;
        int m = mask.value != 0 ? mask.value : ~0;

        // Multiplayer: a teammate's stand-in has no collider: visible if nothing solid is in between.
        if (playerStats == null)
        {
            foreach (RaycastHit h in Physics.RaycastAll(origin, dir, Mathf.Max(0f, dist - 0.6f), m, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || IsUnder(transform, h.collider.transform)) continue;
                if (h.collider.GetComponentInParent<EnemyStats>() != null || h.collider.GetComponentInParent<PlayerStats>() != null) continue;
                return false;
            }
            return true;
        }

        RaycastHit[] hits = Physics.RaycastAll(origin, dir, dist + 0.05f, m, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
            return false;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;
            if (IsUnder(transform, hit.collider.transform)) continue;

            PlayerStats ps = hit.collider.GetComponentInParent<PlayerStats>();
            return ps != null && ps == playerStats;
        }
        return false;
    }

    protected static bool IsUnder(Transform root, Transform t)
    {
        while (t != null)
        {
            if (t == root) return true;
            t = t.parent;
        }
        return false;
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, loseRange);
    }
}
