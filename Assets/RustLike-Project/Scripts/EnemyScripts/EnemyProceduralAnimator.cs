// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hard-coded robotic animation layer for the gun and sword robots. No clips needed.
///
/// Layers ON TOP of the existing Animator (EnemyAnimations / Attack clips are untouched):
///   - VisualScale child: stomp bob, thud, footfall squash, lean, waddle, lunge, recoil,
///     hit jolt + glitch shake, boot-up and death sequence.
///   - Rig bones by name (legs, knees, spine, neck, shoulders), rotated in LateUpdate.
///     Missing bones are simply skipped.
///
/// Motion is "servo" style: targets are quantized and chased by an under-damped spring
/// (snap, overshoot, settle) instead of smooth sine curves.
///
/// Auto-added by EnemyStats. Picks the Gun or Sword tuning automatically.
/// Never touches the root transform or Rigidbody (EnemyStats / GravityBody own those).
/// All "H" distances are fractions of the enemy's body height, so one set of numbers scales
/// across both robots.
/// </summary>
[DisallowMultipleComponent]
public class EnemyProceduralAnimator : MonoBehaviour
{
    public enum RobotProfile { Auto, Gun, Sword }

    // ------------------------------------------------------------------ tuning

    [Serializable]
    public class Tuning
    {
        [Header("Walk (distances are fractions of body height)")]
        [Tooltip("Distance per footstep as a fraction of body height. Smaller = quicker, choppier steps.")]
        public float stepLength = 0.8f;
        [Tooltip("Body rise between footfalls (fraction of body height).")]
        public float bobLift = 0.022f;
        [Tooltip("Downward thud added on every footfall (body heights per second). Raise for heavier stomps.")]
        public float thudKick = 4.8f;
        [Tooltip("Squash added on every footfall. Raise for a more rubbery stomp.")]
        public float squashKick = 5f;
        [Tooltip("Leg swing in degrees (hips).")]
        public float legSwing = 30f;
        [Tooltip("Extra knee bend in degrees while a leg lifts.")]
        public float kneeBend = 36f;
        [Tooltip("Leg angles snap to multiples of this many degrees (ratchet look). 0 = smooth.")]
        public float legQuantize = 6f;
        [Tooltip("Side-to-side body roll in degrees.")]
        public float waddle = 5f;
        [Tooltip("Torso twist in degrees, in time with the steps.")]
        public float torsoTwist = 4f;
        [Tooltip("Forward lean in degrees at full speed.")]
        public float lean = 11f;
        [Tooltip("Lean multiplier while chasing the player.")]
        public float chaseLeanMultiplier = 1.35f;
        [Tooltip("Backward jolt (deg/sec) when starting to move.")]
        public float startKick = 540f;
        [Tooltip("Forward brake jolt (deg/sec) when stopping.")]
        public float stopKick = 600f;

        [Header("Servo feel")]
        [Tooltip("Spring speed for the body (Hz). Higher = snappier.")]
        public float servoFrequency = 9f;
        [Tooltip("0.2 = very bouncy, 0.5 = slight overshoot, 1 = no overshoot.")]
        [Range(0.1f, 1.2f)] public float servoDamping = 0.45f;
        [Tooltip("Spring speed for head snaps (Hz).")]
        public float headFrequency = 15f;
        [Tooltip("Head targets snap to multiples of this many degrees.")]
        public float headQuantize = 10f;

        [Header("Idle scanning and twitch")]
        [Tooltip("Seconds between look-around snaps (min, max).")]
        public Vector2 scanInterval = new Vector2(0.4f, 1.3f);
        [Tooltip("Max head turn in degrees while scanning.")]
        public float scanYaw = 65f;
        [Tooltip("Max head tilt in degrees while scanning.")]
        public float scanPitch = 12f;
        [Tooltip("Seconds between random servo twitches (min, max).")]
        public Vector2 twitchInterval = new Vector2(0.25f, 0.9f);
        [Tooltip("Twitch strength (deg/sec of spring kick).")]
        public float twitchKick = 800f;
        [Tooltip("Engine hum vibration height (fraction of body height) while standing.")]
        public float humAmount = 0.0025f;
        [Tooltip("Engine hum frequency in Hz.")]
        public float humFrequency = 22f;

        [Header("Target lock")]
        [Tooltip("Max head turn toward the player in degrees.")]
        public float lockMaxYaw = 75f;
        [Tooltip("Small hop (body heights/sec) when the enemy first locks on.")]
        public float lockOnKick = 3.5f;
        [Tooltip("Spine forward jolt (deg/sec) when the enemy first locks on.")]
        public float lockOnSpineKick = 400f;

        [Header("Attack windup / recoil (layered on the Attack clip)")]
        [Tooltip("How far the body crouches during windup / aim (fraction of body height).")]
        public float windupCrouch = 0.03f;
        [Tooltip("Lean during windup in degrees. Positive = forward (gun aim), negative = rear back (sword).")]
        public float windupLean = 6f;
        [Tooltip("Spine arch during windup in degrees.")]
        public float windupSpine = 8f;
        [Tooltip("Gun: how much of the windup pose is held while aimed (0-1).")]
        [Range(0f, 1f)] public float aimedWeight = 0.5f;
        [Tooltip("Safety: windup is released after this many seconds if no strike arrives.")]
        public float maxWindupTime = 1.6f;
        [Tooltip("Gun: backward kick per shot (body heights/sec).")]
        public float shotKick = 6.4f;
        [Tooltip("Gun: muzzle-up kick per shot (deg/sec).")]
        public float shotPitchKick = 600f;
        [Tooltip("Sword: forward lunge when the hit lands (body heights/sec).")]
        public float lungeKick = 9f;
        [Tooltip("Sword: forward pitch snap when the hit lands (deg/sec).")]
        public float lungePitchKick = 900f;

        [Header("Hit reaction")]
        [Tooltip("Backward jolt on hit (body heights/sec).")]
        public float hitKick = 7.5f;
        [Tooltip("Random tilt jolt on hit (deg/sec).")]
        public float hitTiltKick = 800f;
        [Tooltip("Glitch shake length on hit (seconds).")]
        public float hitGlitchTime = 0.22f;
        [Tooltip("Glitch shake size (fraction of body height).")]
        public float glitchPosition = 0.012f;
        [Tooltip("Glitch shake rotation in degrees.")]
        public float glitchRotation = 3f;
        [Tooltip("Glitch refresh rate (jumps per second). Low = chunkier.")]
        public float glitchRate = 28f;

        [Header("Boot-up on spawn")]
        [Tooltip("Seconds of power-up glitch after spawning.")]
        public float bootTime = 0.55f;
        [Tooltip("How far it starts sagged (fraction of body height).")]
        public float bootSag = 0.07f;

        [Header("Death")]
        [Tooltip("Seconds of sparking stutter right after death.")]
        public float deathGlitchTime = 0.3f;
        [Tooltip("Seconds of power-down sag (legs fold, head drops).")]
        public float deathSagTime = 0.3f;
        [Tooltip("Seconds of stepped collapse before the enemy is removed.")]
        public float deathCollapseTime = 0.5f;
        [Tooltip("Final tip angle in degrees (90 = flat).")]
        public float deathTipAngle = 80f;
        [Tooltip("Number of jerks in the collapse.")]
        [Range(2, 10)] public int deathSteps = 5;
        [Tooltip("Sink during collapse (fraction of body height).")]
        public float deathSink = 0.12f;
        [Tooltip("Sag drop before collapsing (fraction of body height).")]
        public float deathSagDrop = 0.06f;

        [Header("Sparks (code-made particles)")]
        public int hitSparks = 5;
        public int deathSparks = 8;
        [Tooltip("Spark size as a fraction of body height.")]
        public float sparkSize = 0.025f;
        [Tooltip("Spark speed in body heights per second.")]
        public float sparkSpeed = 1.1f;

        public static Tuning GunDefaults()
        {
            return new Tuning(); // field initializers above are the gun robot: small, fast, twitchy
        }

        public static Tuning SwordDefaults()
        {
            Tuning t = new Tuning();
            t.stepLength = 0.55f;
            t.bobLift = 0.016f;
            t.thudKick = 5.5f;
            t.squashKick = 6.3f;
            t.legSwing = 20f;
            t.kneeBend = 24f;
            t.legQuantize = 5f;
            t.waddle = 3.5f;
            t.torsoTwist = 3f;
            t.lean = 5f;
            t.chaseLeanMultiplier = 1.25f;
            t.startKick = 300f;
            t.stopKick = 380f;
            t.servoFrequency = 6.5f;
            t.servoDamping = 0.5f;
            t.headFrequency = 9f;
            t.headQuantize = 15f;
            t.scanInterval = new Vector2(1.4f, 3.6f);
            t.scanYaw = 40f;
            t.scanPitch = 6f;
            t.twitchInterval = new Vector2(0.8f, 2.2f);
            t.twitchKick = 400f;
            t.humAmount = 0.0015f;
            t.humFrequency = 14f;
            t.lockMaxYaw = 55f;
            t.lockOnKick = 2f;
            t.lockOnSpineKick = 250f;
            t.windupCrouch = 0.05f;
            t.windupLean = -10f;
            t.windupSpine = -10f;
            t.aimedWeight = 0f;
            t.lungeKick = 9f;
            t.lungePitchKick = 900f;
            t.hitKick = 4.5f;
            t.hitTiltKick = 520f;
            t.hitGlitchTime = 0.18f;
            t.glitchPosition = 0.008f;
            t.glitchRotation = 2f;
            t.glitchRate = 22f;
            t.bootTime = 0.8f;
            t.bootSag = 0.05f;
            t.deathGlitchTime = 0.4f;
            t.deathSagTime = 0.45f;
            t.deathCollapseTime = 0.8f;
            t.deathTipAngle = 75f;
            t.deathSteps = 4;
            t.deathSink = 0.1f;
            t.deathSagDrop = 0.05f;
            t.hitSparks = 4;
            t.deathSparks = 12;
            t.sparkSize = 0.02f;
            t.sparkSpeed = 0.9f;
            return t;
        }
    }

    // ------------------------------------------------------------------ inspector

    [Header("Setup")]
    [Tooltip("Auto = Gun tuning on GunEnemyStats, Sword tuning on SwordEnemyStats.")]
    [SerializeField] private RobotProfile profile = RobotProfile.Auto;
    [Tooltip("Tick this if the robot leans or lunges backwards (model faces local -Z).")]
    [SerializeField] private bool flipFacing = false;
    [Tooltip("Leave empty to find the child named VisualScale (then a child Animator, then child 0).")]
    [SerializeField] private Transform visual;
    [Tooltip("Rotate legs, spine, neck, and shoulders by name on top of the Animator.")]
    [SerializeField] private bool useBoneMotion = true;
    [Tooltip("Spark particles on hit, shot, and death (made in code, no assets).")]
    [SerializeField] private bool useSparks = true;
    [SerializeField] private Color sparkColor = new Color(1f, 0.62f, 0.15f, 1f);

    [Header("Gun robot (small, fast, twitchy)")]
    [SerializeField] private Tuning gunTuning = Tuning.GunDefaults();

    [Header("Sword robot (large, heavy, slow stomps)")]
    [SerializeField] private Tuning swordTuning = Tuning.SwordDefaults();

    // ------------------------------------------------------------------ helpers

    private struct Spring
    {
        public float x, v;

        public void Step(float target, float freq, float damping, float dt)
        {
            float w = 6.2831853f * Mathf.Max(0.01f, freq);
            int n = Mathf.Clamp(Mathf.CeilToInt(dt * w / 0.6f), 1, 24);
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                v += (w * w * (target - x) - 2f * damping * w * v) * h;
                x += v * h;
            }
            if (float.IsNaN(x) || float.IsNaN(v)) { x = target; v = 0f; }
        }

        public void Snap(float value) { x = value; v = 0f; }
    }

    /// <summary>Rotates a rig bone by a WORLD-space delta on top of whatever the Animator wrote.</summary>
    private class BoneDriver
    {
        public Transform t;
        private Quaternion baseLocal;
        private Quaternion applied;
        private bool has;

        public bool Valid => t != null;

        public void Apply(Quaternion worldDelta)
        {
            if (t == null) return;

            Quaternion cur = t.localRotation;
            // If the Animator did not rewrite this bone this frame, keep our stored base
            // so offsets never stack up.
            if (has && Quaternion.Angle(cur, applied) < 0.001f)
                cur = baseLocal;
            baseLocal = cur;

            Transform p = t.parent;
            Quaternion offset = p != null
                ? Quaternion.Inverse(p.rotation) * worldDelta * p.rotation
                : worldDelta;

            applied = offset * baseLocal;
            t.localRotation = applied;
            has = true;
        }

        public void Restore()
        {
            if (t != null && has)
                t.localRotation = baseLocal;
            has = false;
        }
    }

    private static readonly Color[] SparkPalette =
    {
        new Color(1f, 0.70f, 0.28f, 1f),
        new Color(1f, 0.83f, 0.37f, 1f),
        new Color(1f, 0.95f, 0.69f, 1f),
        new Color(1f, 0.48f, 0.18f, 1f)
    };

    // ------------------------------------------------------------------ state

    private EnemyStats owner;
    private GunEnemyStats gun;
    private Rigidbody rb;
    private GravityBody gravityBody;
    private Tuning tun;
    private bool isGun;
    private EnemyRobotAudio voice;

    private float bodyH = 2f;      // local body height (visual local units)
    private float bodyHWorld = 2f; // world body height
    private float fs = 1f;         // facing sign

    private Vector3 baselinePos;
    private Quaternion baselineRot = Quaternion.identity;
    private Vector3 baselineScale = Vector3.one;
    private bool hasBaseline;
    private bool loggedMissingVisual;

    private BoneDriver spine = new BoneDriver();
    private BoneDriver neck = new BoneDriver();
    private BoneDriver shoulderL = new BoneDriver();
    private BoneDriver shoulderR = new BoneDriver();
    private BoneDriver upperL = new BoneDriver();
    private BoneDriver upperR = new BoneDriver();
    private BoneDriver middleL = new BoneDriver();
    private BoneDriver middleR = new BoneDriver();
    private BoneDriver lowerL = new BoneDriver();
    private BoneDriver lowerR = new BoneDriver();

    // springs (distances in body heights, angles in degrees; "forward" = positive)
    private Spring sY, sZ, sPitch, sRoll, sYaw, sSquash;
    private Spring sHeadYaw, sHeadPitch, sSpinePitch;
    private Spring sLegL, sLegR, sKneeL, sKneeR, sShL, sShR;
    private Spring sAttack;

    // gait
    private float phase;
    private int lastStrike = -1;
    private float moveW;
    private bool wasMoving;
    private float refSpeed = 4f;

    // head / scan
    private float scanTimer;
    private float scanYawTarget;
    private float scanPitchTarget;
    private float twitchTimer;
    private bool wasLocked;

    // attack
    private bool windupActive;
    private float windupTimer;

    // glitch
    private float glitchTimer, glitchDur = 0.01f, glitchAmp, glitchNext;
    private Vector3 glitchPos;
    private Vector2 glitchRot;

    // boot
    private float bootTimer;

    // death
    private bool dying;
    private float deathT;
    private int deathStepIdx = -1;
    private float deathSide = 1f;
    private float deathSparkTimer;
    private float deathTwitchTimer;
    private Spring sTip;
    private Action deathCallback;
    private bool deathFinished;

    // sparks
    private ParticleSystem sparks;
    private bool sparkFailed;

    public bool HasVisual => visual != null && hasBaseline;

    // ------------------------------------------------------------------ setup

    public void Bind(EnemyStats stats)
    {
        owner = stats;
        gun = stats as GunEnemyStats;
        rb = GetComponent<Rigidbody>();
        gravityBody = GetComponent<GravityBody>();

        EnsureVisual();
        CacheBaseline();
        PickTuning();
        MeasureBody();
        CacheBones();
        StartBoot();
    }

    private void Awake()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (gravityBody == null) gravityBody = GetComponent<GravityBody>();
        if (voice == null) voice = GetComponent<EnemyRobotAudio>();
        if (voice == null) voice = gameObject.AddComponent<EnemyRobotAudio>();
        if (tun == null)
        {
            EnsureVisual();
            CacheBaseline();
            PickTuning();
            MeasureBody();
            CacheBones();
        }
    }

    private void PickTuning()
    {
        RobotProfile p = profile;
        if (p == RobotProfile.Auto)
        {
            if (GetComponent<GunEnemyStats>() != null) p = RobotProfile.Gun;
            else if (GetComponent<SwordEnemyStats>() != null) p = RobotProfile.Sword;
            else p = RobotProfile.Gun;
        }
        isGun = p == RobotProfile.Gun;
        tun = isGun ? gunTuning : swordTuning;
        if (tun == null) tun = isGun ? Tuning.GunDefaults() : Tuning.SwordDefaults();
        fs = flipFacing ? -1f : 1f;
    }

    private void MeasureBody()
    {
        float local = 0f;
        CapsuleCollider cap = GetComponent<CapsuleCollider>();
        if (cap != null) local = cap.height;

        if (local < 0.1f)
        {
            Renderer[] rs = GetComponentsInChildren<Renderer>(true);
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            for (int i = 0; i < rs.Length; i++)
            {
                if (!(rs[i] is MeshRenderer) && !(rs[i] is SkinnedMeshRenderer)) continue;
                if (!any) { b = rs[i].bounds; any = true; }
                else b.Encapsulate(rs[i].bounds);
            }
            float sy = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
            local = any ? b.size.y / sy : 2f;
        }

        bodyH = Mathf.Max(0.1f, local);
        bodyHWorld = bodyH * Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));

        refSpeed = (owner != null && owner.chaseSpeed > 0.1f) ? owner.chaseSpeed : 4f;
    }

    private void EnsureVisual()
    {
        if (visual != null && visual != transform) return;

        Transform found = FindNamedChild(transform, "VisualScale");
        if (found == null)
        {
            Animator anim = GetComponentInChildren<Animator>(true);
            if (anim != null && anim.transform != transform)
                found = anim.transform;
        }
        if (found == null && transform.childCount > 0)
            found = transform.GetChild(0);
        if (found == transform)
            found = null;

        visual = found;
        if (visual == null && !loggedMissingVisual)
        {
            loggedMissingVisual = true;
            Debug.LogWarning(name + ": EnemyProceduralAnimator found no VisualScale child. Procedural motion is skipped.", this);
        }
    }

    private static Transform FindNamedChild(Transform root, string childName)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform c = root.GetChild(i);
            if (c.name == childName) return c;
        }
        for (int i = 0; i < root.childCount; i++)
        {
            Transform c = FindNamedChild(root.GetChild(i), childName);
            if (c != null) return c;
        }
        return null;
    }

    private void CacheBaseline()
    {
        if (visual == null || hasBaseline) return;
        baselinePos = visual.localPosition;
        baselineRot = visual.localRotation;
        baselineScale = visual.localScale;
        hasBaseline = true;
    }

    private static string Norm(string s)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
            if (char.IsLetter(s[i])) sb.Append(char.ToLowerInvariant(s[i]));
        return sb.ToString();
    }

    private static bool IsOneOf(string n, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
            if (n == names[i]) return true;
        return false;
    }

    private void CacheBones()
    {
        if (!useBoneMotion) return;
        Transform root = visual != null ? visual : transform;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == root) continue;
            // Meshes share names with bones (Neck, Shoulder-L...). Only drive real bones.
            if (t.GetComponent<MeshFilter>() != null || t.GetComponent<SkinnedMeshRenderer>() != null) continue;

            string n = Norm(t.name);
            if (!spine.Valid && n == "spine") spine.t = t;
            else if (!neck.Valid && n == "neck") neck.t = t;
            else if (!shoulderL.Valid && n == "shoulderl") shoulderL.t = t;
            else if (!shoulderR.Valid && n == "shoulderr") shoulderR.t = t;
            else if (!upperL.Valid && IsOneOf(n, "upperlegl", "upperrlegl")) upperL.t = t;
            else if (!upperR.Valid && IsOneOf(n, "upperlegr", "upperrlegr")) upperR.t = t;
            else if (!middleL.Valid && n == "middlelegl") middleL.t = t;
            else if (!middleR.Valid && n == "middlelegr") middleR.t = t;
            else if (!lowerL.Valid && n == "lowerlegl") lowerL.t = t;
            else if (!lowerR.Valid && n == "lowerlegr") lowerR.t = t;
        }
    }

    private void RestoreBones()
    {
        spine.Restore(); neck.Restore(); shoulderL.Restore(); shoulderR.Restore();
        upperL.Restore(); upperR.Restore(); middleL.Restore(); middleR.Restore();
        lowerL.Restore(); lowerR.Restore();
    }

    public void RestoreBaseline()
    {
        if (hasBaseline && visual != null)
        {
            visual.localPosition = baselinePos;
            visual.localRotation = baselineRot;
            visual.localScale = baselineScale;
        }
        RestoreBones();
    }

    private void OnDisable()
    {
        if (!dying) RestoreBaseline();
    }

    private void OnDestroy()
    {
        if (sparks != null)
            Destroy(sparks.gameObject, 2f); // let the last sparks finish in the world
    }

    // ------------------------------------------------------------------ events

    private void StartBoot()
    {
        if (tun == null || bootTimer > 0f) return;
        bootTimer = Mathf.Max(0f, tun.bootTime);
        if (bootTimer <= 0f) return;

        sY.Snap(-tun.bootSag);
        sSquash.x = 0.1f;
        StartGlitch(bootTimer, 1.6f);
        scanTimer = 0.05f;
        twitchTimer = 0.05f;
    }

    /// <summary>Hit reaction: sharp jolt, tilt, glitch shake, sparks.</summary>
    public void PlayHit()
    {
        if (dying || tun == null) return;

        sZ.v -= tun.hitKick;
        sPitch.v -= tun.hitTiltKick * UnityEngine.Random.Range(0.4f, 1f);
        sRoll.v += tun.hitTiltKick * UnityEngine.Random.Range(-1f, 1f);
        sHeadYaw.v += tun.hitTiltKick * UnityEngine.Random.Range(-1f, 1f);
        sSquash.v += tun.squashKick * 0.5f;
        StartGlitch(tun.hitGlitchTime, 1f);
        EmitSparks(tun.hitSparks, 0.55f);
    }

    /// <summary>Sword: swing started. Crouch and rear back until the hit lands.</summary>
    public void BeginWindup()
    {
        if (dying) return;
        windupActive = true;
        windupTimer = 0f;
    }

    /// <summary>Sword: hit frame reached. Release the windup into a lunge.</summary>
    public void PlayStrike()
    {
        if (dying || tun == null) return;
        windupActive = false;
        sZ.v += tun.lungeKick;
        sPitch.v += tun.lungePitchKick;
        sSpinePitch.v += tun.lungePitchKick * 0.5f;
        sSquash.v += tun.squashKick * 0.4f;
        StartGlitch(0.08f, 0.5f);
        if (voice != null) voice.PlaySlam();
    }

    /// <summary>Gun: one shot fired. Per-shot recoil kick and a muzzle spark.</summary>
    public void PlayShot()
    {
        if (dying || tun == null) return;
        sZ.v -= tun.shotKick;
        sPitch.v -= tun.shotPitchKick;
        sHeadPitch.v -= tun.shotPitchKick * 0.5f;
        sSpinePitch.v -= tun.shotPitchKick * 0.4f;
        sSquash.v += tun.squashKick * 0.25f;
        EmitSparks(3, 0.65f, 0.45f);
        if (voice != null) voice.PlayShot();
    }

    /// <summary>Swing finished or cancelled. Safe to call every frame.</summary>
    public void EndAttack()
    {
        windupActive = false;
    }

    /// <summary>
    /// Sparking stutter, power-down sag, stepped collapse, then onComplete (EnemyStats destroys).
    /// Only the first call does anything.
    /// </summary>
    public void PlayDeath(Action onComplete)
    {
        if (dying) return;
        dying = true;
        deathCallback = onComplete;
        deathFinished = false;
        windupActive = false;
        deathT = 0f;
        deathStepIdx = -1;
        deathSide = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        sTip.Snap(0f);

        if (tun == null || visual == null || !hasBaseline)
        {
            FinishDeath();
            return;
        }

        StartGlitch(tun.deathGlitchTime, 2.2f);
        EmitSparks(tun.deathSparks, 1f);
    }

    private void FinishDeath()
    {
        if (deathFinished) return;
        deathFinished = true;

        if (sparks != null)
        {
            // keep the last sparks alive after the enemy is gone
            sparks.transform.SetParent(null, true);
            Destroy(sparks.gameObject, 2f);
            sparks = null;
        }

        Action cb = deathCallback;
        deathCallback = null;
        if (cb != null) cb();
    }

    private void StartGlitch(float seconds, float amount)
    {
        float fade = glitchDur > 0f ? Mathf.Clamp01(glitchTimer / glitchDur) : 0f;
        glitchAmp = Mathf.Max(glitchAmp * fade, amount);
        glitchDur = Mathf.Max(0.02f, seconds);
        glitchTimer = glitchDur;
        glitchNext = 0f;
    }

    // ------------------------------------------------------------------ main loop

    private Vector3 UpDir()
    {
        return gravityBody != null ? gravityBody.UpDirection : transform.up;
    }

    private float Quant(float value, float step)
    {
        return step > 0.01f ? Mathf.Round(value / step) * step : value;
    }

    private void LateUpdate()
    {
        if (visual == null || !hasBaseline || tun == null) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        Vector3 up = UpDir();
        Vector3 vel = rb != null ? rb.linearVelocity : Vector3.zero;
        float speed = Vector3.ProjectOnPlane(vel, up).magnitude;
        bool moving = !dying && speed > 0.3f;

        // ---- targets for this frame (all forward-positive, body-height / degree units)
        float tY = 0f, tZ = 0f, tPitch = 0f, tRoll = 0f, tYaw = 0f, tSquash = 0f;
        float tHeadYaw = 0f, tHeadPitch = 0f, tSpinePitch = 0f;
        float tLegL = 0f, tLegR = 0f, tKneeL = 0f, tKneeR = 0f, tShL = 0f, tShR = 0f;
        float hum = 0f;
        float headFreq = tun.headFrequency;

        // ---- attack pose weight
        float attackTarget = 0f;
        if (!dying)
        {
            if (gun != null)
            {
                if (gun.Phase == GunEnemyStats.GunPhase.Aiming) attackTarget = 1f;
                else if (gun.Phase == GunEnemyStats.GunPhase.Holding) attackTarget = tun.aimedWeight;
            }
            if (windupActive)
            {
                windupTimer += dt;
                if (windupTimer > tun.maxWindupTime) windupActive = false;
                else attackTarget = 1f;
            }
        }
        sAttack.Step(attackTarget, tun.servoFrequency * 1.3f, tun.servoDamping, dt);
        float aw = Mathf.Clamp(sAttack.x, -0.2f, 1.3f);
        float locoW = Mathf.Clamp01(1f - 0.6f * Mathf.Clamp01(aw));

        // ---- gait
        float targetMove = moving ? Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(speed / Mathf.Max(0.1f, refSpeed))) : 0f;
        moveW = Mathf.MoveTowards(moveW, targetMove, dt * 6f);

        if (moving)
        {
            float stepDist = Mathf.Max(0.05f, tun.stepLength) * bodyHWorld;
            phase += (speed / stepDist) * Mathf.PI * dt;
        }

        int strikeIdx = Mathf.FloorToInt((phase - Mathf.PI * 0.5f) / Mathf.PI);
        if (strikeIdx != lastStrike)
        {
            lastStrike = strikeIdx;
            if (moving) OnFootfall();
        }

        if (moving != wasMoving)
        {
            if (moving) sPitch.v -= tun.startKick;
            else sPitch.v += tun.stopKick;
            wasMoving = moving;
        }

        bool chasing = !dying && owner != null && owner.player != null &&
                       owner.CurrentMoveState == EnemyStats.MoveState.Chase;

        float gaitW = moveW * locoW;
        float sn = Mathf.Sin(phase);
        float cs = Mathf.Cos(phase);

        tY += tun.bobLift * (1f - Mathf.Abs(sn)) * gaitW;
        tPitch += tun.lean * gaitW * (chasing ? tun.chaseLeanMultiplier : 1f);
        tRoll += sn * tun.waddle * gaitW;
        tYaw += cs * tun.torsoTwist * gaitW;
        tLegL = Quant(sn * tun.legSwing * gaitW, tun.legQuantize);
        tLegR = Quant(-sn * tun.legSwing * gaitW, tun.legQuantize);
        tKneeL = Mathf.Max(0f, cs) * tun.kneeBend * gaitW;
        tKneeR = Mathf.Max(0f, -cs) * tun.kneeBend * gaitW;

        // ---- attack windup / aim pose
        tY -= tun.windupCrouch * aw;
        tPitch += tun.windupLean * aw;
        tSpinePitch += tun.windupSpine * aw;
        tKneeL += tun.kneeBend * 0.5f * Mathf.Clamp01(aw);
        tKneeR += tun.kneeBend * 0.5f * Mathf.Clamp01(aw);

        // ---- idle hum
        if (!moving && !dying)
            hum = Mathf.Sin(Time.time * tun.humFrequency * 6.2831853f) * tun.humAmount;

        // ---- head: target lock, otherwise scan + twitch
        bool locked = !dying && owner != null && owner.player != null &&
                      (chasing || aw > 0.4f);

        if (locked)
        {
            Vector3 to = Vector3.ProjectOnPlane(owner.player.position - transform.position, up);
            if (to.sqrMagnitude > 0.0001f)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward * fs, up);
                float bearing = Vector3.SignedAngle(fwd, to, up);
                tHeadYaw = Quant(Mathf.Clamp(bearing, -tun.lockMaxYaw, tun.lockMaxYaw), tun.headQuantize);
            }
            if (!wasLocked)
            {
                sY.v += tun.lockOnKick;
                sSpinePitch.v += tun.lockOnSpineKick;
                sHeadPitch.v += 300f;
                StartGlitch(0.08f, 0.4f);
            }
        }
        else if (!dying)
        {
            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                float yawRange = tun.scanYaw * (moving ? 0.45f : 1f);
                scanYawTarget = Quant(UnityEngine.Random.Range(-yawRange, yawRange), tun.headQuantize);
                scanPitchTarget = Quant(UnityEngine.Random.Range(-tun.scanPitch, tun.scanPitch), 4f);
                scanTimer = UnityEngine.Random.Range(tun.scanInterval.x, Mathf.Max(tun.scanInterval.x, tun.scanInterval.y));
            }
            tHeadYaw = scanYawTarget;
            tHeadPitch = scanPitchTarget;
        }
        wasLocked = locked;

        // ---- random servo twitches (head, shoulders)
        if (!dying)
        {
            twitchTimer -= dt;
            if (twitchTimer <= 0f)
            {
                twitchTimer = UnityEngine.Random.Range(tun.twitchInterval.x, Mathf.Max(tun.twitchInterval.x, tun.twitchInterval.y));
                float k = tun.twitchKick;
                switch (UnityEngine.Random.Range(0, 4))
                {
                    case 0: sHeadYaw.v += k * (UnityEngine.Random.value < 0.5f ? -1f : 1f); break;
                    case 1: sHeadPitch.v += k * (UnityEngine.Random.value < 0.5f ? -0.7f : 0.7f); break;
                    case 2: sShL.v += k * UnityEngine.Random.Range(-1f, 1f); break;
                    default: sShR.v += k * UnityEngine.Random.Range(-1f, 1f); break;
                }
            }
        }

        // ---- boot-up (spawn power-up)
        if (bootTimer > 0f)
        {
            bootTimer -= dt;
            if (UnityEngine.Random.value < dt * 10f)
                sHeadYaw.v += tun.twitchKick * UnityEngine.Random.Range(-1.5f, 1.5f);
            if (bootTimer <= 0f)
            {
                sY.v += tun.lockOnKick;     // final power-on hop
                sSquash.v += tun.squashKick * 0.4f;
            }
        }

        // ---- death timeline
        if (dying)
            UpdateDeath(dt, ref tY, ref tPitch, ref tRoll, ref tSquash, ref tHeadPitch,
                        ref tSpinePitch, ref tKneeL, ref tKneeR, ref tLegL, ref tLegR);

        // ---- step springs
        float f = tun.servoFrequency;
        float d = tun.servoDamping;
        sY.Step(tY, f, d, dt);
        sZ.Step(tZ, f, d, dt);
        sPitch.Step(tPitch, f * 0.8f, d, dt);
        sRoll.Step(tRoll, f, d, dt);
        sYaw.Step(tYaw, f, d, dt);
        sSquash.Step(tSquash, f, d * 0.8f, dt);
        sHeadYaw.Step(tHeadYaw, headFreq, d, dt);
        sHeadPitch.Step(tHeadPitch, headFreq, d, dt);
        sSpinePitch.Step(tSpinePitch, f, d, dt);
        sLegL.Step(tLegL, f * 1.6f, d, dt);
        sLegR.Step(tLegR, f * 1.6f, d, dt);
        sKneeL.Step(tKneeL, f * 1.6f, d, dt);
        sKneeR.Step(tKneeR, f * 1.6f, d, dt);
        sShL.Step(tShL, f * 1.4f, d, dt);
        sShR.Step(tShR, f * 1.4f, d, dt);
        if (dying) sTip.Step(TipTarget(), 14f, 0.38f, dt);

        // ---- glitch shake (chunky: refreshed at a low rate, not every frame)
        Vector3 gp = Vector3.zero;
        float gPitchDeg = 0f, gRollDeg = 0f;
        if (glitchTimer > 0f)
        {
            glitchTimer -= dt;
            glitchNext -= dt;
            if (glitchNext <= 0f)
            {
                glitchNext = 1f / Mathf.Max(1f, tun.glitchRate);
                glitchPos = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-1f, 1f));
                glitchRot = new Vector2(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f));
            }
            float fade = Mathf.Clamp01(glitchTimer / glitchDur);
            float a = glitchAmp * fade;
            gp = glitchPos * (tun.glitchPosition * a);
            gPitchDeg = glitchRot.x * tun.glitchRotation * a;
            gRollDeg = glitchRot.y * tun.glitchRotation * a;
            if (glitchTimer <= 0f) glitchAmp = 0f;
        }

        // ---- compose the VisualScale pose
        Vector3 offset = new Vector3(gp.x, sY.x + hum + gp.y, sZ.x * fs + gp.z * fs) * bodyH;
        Quaternion rot = Quaternion.Euler(
            (sPitch.x) * fs + gPitchDeg,
            sYaw.x,
            sRoll.x + gRollDeg + (dying ? sTip.x * deathSide : 0f));

        float sq = Mathf.Clamp(sSquash.x, -0.35f, 0.35f);
        Vector3 scale = baselineScale;
        scale.y *= 1f - sq;
        scale.x *= 1f + sq * 0.5f;
        scale.z *= 1f + sq * 0.5f;

        visual.localPosition = baselinePos + offset;
        visual.localRotation = baselineRot * rot;
        visual.localScale = scale;

        // ---- bones, on top of whatever the Animator just wrote
        if (useBoneMotion)
        {
            Vector3 right = visual.right;
            Vector3 vUp = visual.up;

            float headYaw = sHeadYaw.x;
            spine.Apply(Quaternion.AngleAxis(headYaw * 0.35f, vUp) * Quaternion.AngleAxis(sSpinePitch.x * fs, right));
            neck.Apply(Quaternion.AngleAxis(headYaw * 0.65f, vUp) * Quaternion.AngleAxis(sHeadPitch.x * fs, right));
            shoulderL.Apply(Quaternion.AngleAxis(sShL.x * fs, right));
            shoulderR.Apply(Quaternion.AngleAxis(sShR.x * fs, right));

            upperL.Apply(Quaternion.AngleAxis(-fs * sLegL.x, right));
            upperR.Apply(Quaternion.AngleAxis(-fs * sLegR.x, right));
            middleL.Apply(Quaternion.AngleAxis(fs * sKneeL.x, right));
            middleR.Apply(Quaternion.AngleAxis(fs * sKneeR.x, right));
            lowerL.Apply(Quaternion.AngleAxis(-fs * sKneeL.x * 0.5f, right));
            lowerR.Apply(Quaternion.AngleAxis(-fs * sKneeR.x * 0.5f, right));
        }

        if (dying && deathT >= DeathTotal())
            FinishDeath();
    }

    private void OnFootfall()
    {
        sY.v -= tun.thudKick;
        sSquash.v += tun.squashKick;
        sRoll.v += (UnityEngine.Random.value < 0.5f ? -1f : 1f) * tun.waddle * 30f;
        if (voice != null) voice.PlayFoot(!isGun, moveW);
    }

    // ------------------------------------------------------------------ death

    private float DeathTotal()
    {
        return Mathf.Max(0.05f, tun.deathGlitchTime + tun.deathSagTime + tun.deathCollapseTime);
    }

    private float TipTarget()
    {
        float start = tun.deathGlitchTime + tun.deathSagTime;
        if (deathT < start) return 0f;
        int steps = Mathf.Max(2, tun.deathSteps);
        float u = Mathf.Clamp01((deathT - start) / Mathf.Max(0.01f, tun.deathCollapseTime));
        int idx = Mathf.Min(steps, Mathf.FloorToInt(u * steps) + 1);
        return tun.deathTipAngle * idx / steps;
    }

    private void UpdateDeath(float dt, ref float tY, ref float tPitch, ref float tRoll, ref float tSquash,
                             ref float tHeadPitch, ref float tSpinePitch, ref float tKneeL, ref float tKneeR,
                             ref float tLegL, ref float tLegR)
    {
        deathT += dt;
        float g = tun.deathGlitchTime;
        float s = g + tun.deathSagTime;
        float total = DeathTotal();

        if (deathT < g)
        {
            // sparking stutter: keep the glitch alive, fire sparks, spasm the limbs
            if (glitchTimer < 0.05f) StartGlitch(0.1f, 2f);
            deathSparkTimer -= dt;
            if (deathSparkTimer <= 0f)
            {
                deathSparkTimer = 0.07f;
                EmitSparks(Mathf.Max(1, tun.deathSparks / 3), 1f);
            }
            deathTwitchTimer -= dt;
            if (deathTwitchTimer <= 0f)
            {
                deathTwitchTimer = 0.06f;
                float k = tun.twitchKick * 2f;
                sHeadYaw.v += k * UnityEngine.Random.Range(-1f, 1f);
                sLegL.v += k * UnityEngine.Random.Range(-1f, 1f);
                sLegR.v += k * UnityEngine.Random.Range(-1f, 1f);
                sRoll.v += k * 0.5f * UnityEngine.Random.Range(-1f, 1f);
            }
        }
        else
        {
            // power-down sag: legs fold, torso slumps forward, head drops
            tY -= tun.deathSagDrop;
            tPitch += 10f;
            tSpinePitch += 18f;
            tHeadPitch += 35f;
            tKneeL += tun.kneeBend * 1.3f;
            tKneeR += tun.kneeBend * 1.3f;
            tLegL += 10f;
            tLegR += 8f;
            tSquash += 0.05f;
        }

        if (deathT >= s)
        {
            float u = Mathf.Clamp01((deathT - s) / Mathf.Max(0.01f, tun.deathCollapseTime));
            tY -= tun.deathSink * u;

            int idx = Mathf.FloorToInt(u * Mathf.Max(2, tun.deathSteps));
            if (idx != deathStepIdx)
            {
                deathStepIdx = idx;
                sY.v -= tun.thudKick * 0.6f;       // each jerk drops with a thud
                sSquash.v += tun.squashKick * 0.4f;
                StartGlitch(0.1f, 1.2f);
                EmitSparks(Mathf.Max(2, tun.deathSparks / 3), 0.9f);
            }
        }

        if (deathT > total + 0.5f)
            FinishDeath(); // safety net if LateUpdate order ever skips the end check
    }

    // ------------------------------------------------------------------ sparks

    private void EnsureSparks()
    {
        if (sparks != null || sparkFailed || !useSparks) return;

        try
        {
            Material mat = null;
            Material src = Resources.Load<Material>("HitFlash"); // already shipped with the project
            if (src != null)
            {
                mat = new Material(src);
            }
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) mat = new Material(sh);
            }
            if (mat == null) { sparkFailed = true; return; }

            Color c = sparkColor; c.a = 1f;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);

            GameObject go = new GameObject("EnemySparks");
            go.transform.position = transform.position;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 150;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            ps.Play();
            sparks = ps;
        }
        catch (Exception e)
        {
            sparkFailed = true;
            Debug.LogWarning(name + ": sparks disabled (" + e.Message + ")", this);
        }
    }

    /// <param name="heightFraction">Where on the body to spawn (0 feet, 1 head).</param>
    /// <param name="forwardFraction">Push the spawn point forward (muzzle).</param>
    private void EmitSparks(int count, float heightFraction, float forwardFraction = 0f)
    {
        if (!useSparks || tun == null || count <= 0) return;
        EnsureSparks();
        if (sparks == null) return;

        Vector3 up = UpDir();
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward * fs, up).normalized;
        Vector3 origin = transform.TransformPoint(0f, bodyH * heightFraction, 0f) + fwd * (bodyHWorld * forwardFraction);

        if (!sparks.isPlaying) sparks.Play();

        ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (UnityEngine.Random.onUnitSphere + up * 0.6f).normalized;
            ep.position = origin + UnityEngine.Random.insideUnitSphere * (bodyHWorld * 0.06f);
            ep.velocity = dir * (tun.sparkSpeed * bodyHWorld * UnityEngine.Random.Range(0.5f, 1.4f));
            ep.startLifetime = UnityEngine.Random.Range(0.18f, 0.5f);
            ep.startSize = Mathf.Max(0.01f, tun.sparkSize * bodyHWorld * UnityEngine.Random.Range(0.6f, 1.4f));
            ep.startColor = SparkPalette[UnityEngine.Random.Range(0, SparkPalette.Length)];
            sparks.Emit(ep, 1);
        }
    }
}
