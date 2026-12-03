// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Fast / fragile ranged enemy (EXAMPLE defaults — tune in inspector).
/// Sight (range + LOS): stop, play aim/attack anim ONCE, hold end pose, then fire
/// hitscan on an interval while still visible. Do not fire during the aim clip.
/// Lose sight: release pose, resume wander/chase. Re-acquire plays aim once again.
/// Weapon is part of the model — no separate weapon scripts.
/// Smart AI (EnemyStats "Smart AI" on): keeps strafing / circling the player while aiming and firing
/// instead of standing still, backs up if the player gets too close, and holds its Preferred Range.
/// Damage and fire rate use the Difficulty multipliers on EnemyStats.
/// </summary>
public class GunEnemyStats : EnemyStats
{
    public enum GunPhase { Idle, Aiming, Holding }

    [Header("Gun — EXAMPLE defaults (tunable)")]
    [Tooltip("EXAMPLE low damage per hitscan tick (10 = one HUD segment).")]
    [SerializeField] private int exampleDamage = 5;
    [Tooltip("How far the gunner can see/engage the player.")]
    [SerializeField] private float sightRange = 18f;
    [Tooltip("Seconds between shots while holding and the player stays visible.")]
    [SerializeField] private float fireInterval = 1.0f;
    [Tooltip("Eye height along surface-up for LOS when muzzle is unset (keeps ray off planet mesh).")]
    [SerializeField] private float eyeHeight = 1.2f;
    [Tooltip("Optional muzzle on the attached weapon mesh. Empty = eye-height origin.")]
    [SerializeField] private Transform muzzle;
    [Tooltip("Include player AND environment so walls block. Default Everything — not player-only.")]
    [SerializeField] private LayerMask losAndHitscanMask = ~0;
    [Tooltip("Max seconds to wait for aim clip before forcing hold (unlock fallback only).")]
    [SerializeField] private float aimTimeout = 2.5f;
    [Tooltip("Smart AI: distance it likes to fight from, as a fraction of Sight Range (it circles there).")]
    [SerializeField, Range(0.2f, 1f)] private float preferredRangeFraction = 0.6f;
    [Tooltip("Smart AI: keep moving (strafe) while aiming and shooting.")]
    [SerializeField] private bool strafeWhileShooting = true;

    [Header("Shot tracer")]
    [Tooltip("Color of the streak drawn for each enemy shot (Resources/Tracer).")]
    [SerializeField] private Color tracerColor = new Color(1f, 0.2f, 0.15f, 1f);
    private static BulletTracer tracerPrefab;

    public GunPhase Phase { get; private set; } = GunPhase.Idle;

    private float nextFireTime;
    private float aimStartedTime;

    private void Reset()
    {
        // EXAMPLE gunner defaults — inspector edits after add are kept on load.
        maxHealth = 40;          // Low Health example
        wanderSpeed = 4.5f;      // Fast example
        chaseSpeed = 6.5f;       // Fast example
        detectRange = 20f;
        loseRange = 30f;
        stopDistance = 1.5f;
        exampleDamage = 5;       // Low Damage example
        sightRange = 18f;
        fireInterval = 1.0f;
        eyeHeight = 1.2f;
        aimTimeout = 2.5f;
        losAndHitscanMask = ~0;
    }

    protected override void OnEnemyStart()
    {
        strafeWhileLocked = strafeWhileShooting;
    }

    protected override void TickCombat()
    {
        if (!PlayerAlive())
        {
            ReleaseSight();
            return;
        }

        float dist = DistanceToPlayer();
        bool inSightRange = dist <= sightRange;
        bool seesPlayer = inSightRange && HasLineOfSight(eyeHeight, losAndHitscanMask, muzzle);

        facePlayer = seesPlayer || Phase != GunPhase.Idle;
        // Smart AI: hold a fighting distance only while it can see you; otherwise come find you.
        preferredRange = seesPlayer ? sightRange * preferredRangeFraction : 0f;

        if (seesPlayer)
        {
            movementLocked = true;

            if (Phase == GunPhase.Idle)
            {
                BeginAim();
            }
            else if (Phase == GunPhase.Aiming)
            {
                bool aimDone = enemyAnimations != null
                    ? enemyAnimations.HasAttackCompletedOrTimedOut(aimTimeout, aimStartedTime)
                    : Time.time >= aimStartedTime + aimTimeout;

                if (aimDone)
                    EnterHold();
            }
            else if (Phase == GunPhase.Holding)
            {
                if (enemyAnimations != null)
                    enemyAnimations.MaintainHoldPose();

                if (Time.time >= nextFireTime)
                {
                    TryHitscan();
                    nextFireTime = Time.time + ScaledInterval(fireInterval);
                }
            }
        }
        else
        {
            ReleaseSight();
        }
    }

    private void BeginAim()
    {
        Phase = GunPhase.Aiming;
        aimStartedTime = Time.time;
        nextFireTime = float.PositiveInfinity;

        if (enemyAnimations != null)
            enemyAnimations.PlayAttackOnceForHold();
        else
            Debug.LogWarning(name + ": GunEnemyStats missing EnemyAnimations — aim uses timeout only.", this);
    }

    private void EnterHold()
    {
        Phase = GunPhase.Holding;
        if (enemyAnimations != null)
            enemyAnimations.EnterHoldAtEndOfAttack();
        nextFireTime = Time.time; // first shot when hold begins (after aim)
    }

    private void ReleaseSight()
    {
        if (Phase == GunPhase.Idle && !movementLocked)
            return;

        Phase = GunPhase.Idle;
        movementLocked = false;
        facePlayer = false;
        if (enemyAnimations != null)
            enemyAnimations.ReleaseHoldToIdle();
    }

    private void TryHitscan()
    {
        if (!PlayerAlive()) return;
        // Live LOS required at fire time (occlusion / out of range cancels the shot)
        if (!HasLineOfSight(eyeHeight, losAndHitscanMask, muzzle)) return;
        if (Procedural != null) Procedural.PlayShot(); // per-shot recoil (EnemyProceduralAnimator)
        ShowShot();
        NetNotifyAttack(0); // multiplayer: teammates see the shot
        DamagePlayer(ScaledDamage(exampleDamage)); // the local player, or (multiplayer) a teammate
    }

    /// <summary>Draws this enemy's shot streak toward its target (multiplayer copies call it too).</summary>
    public void ShowShot()
    {
        if (tracerPrefab == null)
        {
            GameObject go = Resources.Load<GameObject>("Tracer");
            if (go == null) return;
            tracerPrefab = go.GetComponent<BulletTracer>();
            if (tracerPrefab == null) return;
        }
        Vector3 from = muzzle != null ? muzzle.position : transform.position + transform.up * eyeHeight;
        Vector3 to = player != null ? player.position + player.up * 1.2f : from + transform.forward * sightRange;
        BulletTracer t = Instantiate(tracerPrefab);
        t.coreColor = Color.Lerp(tracerColor, Color.white, 0.4f);
        t.tailColor = tracerColor;
        t.Fire(from, to);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, sightRange);
    }
}
