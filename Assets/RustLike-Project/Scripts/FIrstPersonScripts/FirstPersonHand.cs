// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives one first-person hand (an instance of rustlike_hands.fbx) and receives its animation events.
/// It must sit on the same GameObject as the hand's Animator, because Unity only delivers animation
/// events (OnGrabSwap / OnInsertSwap / OnReceiveSwap) to components on the Animator's object.
///
/// Both hands use HandAnimator.controller. It has one state per clip and no transitions, so this
/// script picks the state with CrossFade. FirstPersonHands (on the Player) tells it what to play.
///
///   Right hand: Gun_Idle, Gun_Run, Gun_Shoot, Gun_Grab (event OnGrabSwap), Gun_Insert (event OnInsertSwap)
///   Left hand:  Def_Idle, Def_Run, Def_Receive (event OnReceiveSwap)
///
/// USB meshes:
///   - "USB" (held in the fingers): shown by OnGrabSwap until Gun_Grab ends; shown when Gun_Insert
///     starts and hidden by OnInsertSwap. Never shown on the left hand.
///   - "USB.001/.002/.003" (on the arm panel): each OnReceiveSwap shows the next one. Never shown on the right hand.
/// </summary>
[RequireComponent(typeof(Animator))]
public class FirstPersonHand : MonoBehaviour
{
    public enum Side { Right, Left }

    [Tooltip("Right = gun hand (Gun_* clips). Left = receiving hand (Def_* clips).")]
    [SerializeField] private Side side = Side.Right;
    [Tooltip("Optional. If set and the Animator has no controller yet, this is assigned on Awake (use HandAnimator).")]
    [SerializeField] private RuntimeAnimatorController handController;
    [Tooltip("Blend time (seconds) between idle/run and into actions.")]
    [SerializeField] private float crossFade = 0.12f;
    [Tooltip("Blend time into the shoot animation. Kept short so it feels snappy.")]
    [SerializeField] private float shootCrossFade = 0.04f;
    [Tooltip("Blend time into the run animation. Shorter than Cross Fade so running kicks in quickly. " +
             "Run playback speed and the left hand's half-cycle offset are set on the run states in HandAnimator.")]
    [SerializeField] private float runCrossFade = 0.05f;

    [Header("Insert position offset (right hand)")]
    [Tooltip("Added to the hand's local position while Gun_Insert plays, until OnInsertSwap (with no USBs stacked yet).")]
    [SerializeField] private Vector3 insertPositionOffset = new Vector3(0.4f, 0f, -0.2f);
    [Tooltip("Extra X offset per USB already stacked on the other arm, so the hand reaches the next free slot.")]
    [SerializeField] private float insertOffsetXPerUsb = 0.1f;
    [Tooltip("How quickly the hand moves into and back out of the insert offset.")]
    [SerializeField] private float insertOffsetSpeed = 10f;

    /// <summary>Extra local position offset from other scripts (PlayerShooting's aim-down-sights).</summary>
    public Vector3 ExternalOffset { get; set; }

    [Header("USB meshes (found by name if left empty)")]
    [Tooltip("The USB drive held in the fingers (object named 'USB').")]
    [SerializeField] private Transform heldUsb;
    [Tooltip("The USB drives that stack on the arm panel, in order (USB.001, USB.002, USB.003).")]
    [SerializeField] private Transform[] stackedUsbs;

    // State names in HandAnimator.controller.
    private const string GunIdle = "Gun_Idle", GunRun = "Gun_Run", GunShoot = "Gun_Shoot",
                         GunGrab = "Gun_Grab", GunInsert = "Gun_Insert",
                         DefIdle = "Def_Idle", DefRun = "Def_Run", DefReceive = "Def_Receive";

    public Side HandSide => side;
    /// <summary>True while a grab, insert or receive animation is playing (shooting doesn't count).</summary>
    public bool IsPlayingPowerupAction => currentAction != null && currentAction != GunShoot;
    /// <summary>How many arm-panel USBs are visible (0 to the number of stacked USBs).</summary>
    public int StackCount => stackCount;

    private Animator animator;
    private readonly Dictionary<string, float> clipLengths = new Dictionary<string, float>();

    private string currentAction;     // null when idling/running
    private float actionEndTime;
    private string currentLocomotion; // the idle/run state we are in (or blending to)
    private bool wantRun;
    private bool snapOnEnable;

    private bool insertOffsetActive;
    private Vector3 activeInsertOffset; // insertPositionOffset adjusted for the stack count
    private Vector3 currentInsertOffset;
    private Vector3 appliedOffset; // total offset currently added to localPosition

    private Renderer[] heldUsbRenderers = new Renderer[0];
    private readonly List<Renderer[]> stackedUsbRenderers = new List<Renderer[]>();
    private int stackCount;
    private bool skipReceiveUsb; // this insert stacks onto an existing USB: don't show a new one

    private string IdleState => side == Side.Right ? GunIdle : DefIdle;
    private string RunState => side == Side.Right ? GunRun : DefRun;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator.runtimeAnimatorController == null && handController != null)
            animator.runtimeAnimatorController = handController;
        animator.applyRootMotion = false;

        CacheClipLengths();
        FindUsbMeshes();

        // Start with every USB hidden.
        SetRenderers(heldUsbRenderers, false);
        foreach (Renderer[] r in stackedUsbRenderers) SetRenderers(r, false);
        stackCount = 0;

        // Snap straight into this hand's idle (the controller's default state is Gun_Idle).
        currentLocomotion = IdleState;
        if (animator.runtimeAnimatorController != null)
            animator.Play(currentLocomotion, 0, 0f);
        else
            Debug.LogWarning($"{name}: FirstPersonHand has no Animator Controller. Assign HandAnimator.", this);
    }

    private void OnEnable()
    {
        // Waking the hand (spectate, then a wipe or a revive) restarts the controller's default
        // state, which is Gun_Idle for both hands. Snap on the next Update, once the animator is live.
        snapOnEnable = true;
    }

    private void Update()
    {
        if (snapOnEnable)
        {
            snapOnEnable = false;
            SnapIdle();
        }

        if (currentAction != null && Time.time >= actionEndTime)
            FinishAction();

        if (currentAction == null)
        {
            string target = wantRun ? RunState : IdleState;
            if (target != currentLocomotion) CrossFadeToLocomotion();
        }
    }

    private void LateUpdate()
    {
        // Smooth toward the insert offset while it's active, and back to zero afterwards.
        Vector3 insertTarget = insertOffsetActive ? activeInsertOffset : Vector3.zero;
        currentInsertOffset = Vector3.Lerp(currentInsertOffset, insertTarget, 1f - Mathf.Exp(-insertOffsetSpeed * Time.deltaTime));

        // Apply only the change since last frame, so the hand's own position (set in the editor) stays the base.
        Vector3 total = ExternalOffset + currentInsertOffset;
        transform.localPosition += total - appliedOffset;
        appliedOffset = total;
    }

    // ---------------------------------------------------------------- Commands (from FirstPersonHands)

    /// <summary>Choose run or idle. Applied whenever no action is playing.</summary>
    public void SetRunning(bool running) => wantRun = running;

    /// <summary>
    /// Drop any action and play this hand's idle immediately. The right hand is the open gun pose
    /// (Gun_Idle); the left hand is the closed fist (Def_Idle). Turning the hand back on after spectate
    /// restarts the controller's default state, which is Gun_Idle for both hands, so revive has to snap.
    /// </summary>
    public void SnapIdle()
    {
        currentAction = null;
        actionEndTime = 0f;
        wantRun = false;
        insertOffsetActive = false;
        currentLocomotion = IdleState;
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            animator.Play(IdleState, 0, 0f);
    }

    /// <summary>Right hand: play the finger-gun shot (restarts it on every shot in full auto).</summary>
    public void PlayShoot()
    {
        if (side != Side.Right || IsPlayingPowerupAction) return;

        if (currentAction == GunShoot)
            animator.Play(GunShoot, 0, 0f); // already shooting: restart instantly
        else
            CrossFadeTo(GunShoot, shootCrossFade);

        BeginAction(GunShoot);
    }

    /// <summary>Right hand: grab a USB (powerup pickup). The USB appears on OnGrabSwap and hides when the clip ends.</summary>
    public bool PlayGrab()
    {
        if (side != Side.Right || IsPlayingPowerupAction) return false;
        CrossFadeTo(GunGrab, crossFade);
        BeginAction(GunGrab);
        return true;
    }

    /// <summary>Right hand: insert the USB into the other arm. The USB starts visible and hides on OnInsertSwap.</summary>
    /// <param name="usbsAlreadyStacked">USBs already on the other arm; each shifts the hand's X offset by insertOffsetXPerUsb.</param>
    public bool PlayInsert(int usbsAlreadyStacked = 0, float speed = 1f)
    {
        if (side != Side.Right || IsPlayingPowerupAction) return false;
        SetRenderers(heldUsbRenderers, true);
        activeInsertOffset = insertPositionOffset + new Vector3(insertOffsetXPerUsb * Mathf.Max(0, usbsAlreadyStacked), 0f, 0f);
        insertOffsetActive = true;
        animator.speed = speed; // back to 1 in FinishAction
        CrossFadeTo(GunInsert, crossFade);
        BeginAction(GunInsert);
        return true;
    }

    /// <summary>Left hand: receive the USB. Each OnReceiveSwap shows the next stacked USB.</summary>
    public bool PlayReceive(float speed = 1f, bool newUsb = true)
    {
        if (side != Side.Left || IsPlayingPowerupAction) return false;
        skipReceiveUsb = !newUsb;
        animator.speed = speed; // back to 1 in FinishAction
        CrossFadeTo(DefReceive, crossFade);
        BeginAction(DefReceive);
        return true;
    }

    /// <summary>Hide all the stacked arm-panel USBs (for example when powerups are used up or on respawn).</summary>
    public void ResetStack()
    {
        foreach (Renderer[] r in stackedUsbRenderers) SetRenderers(r, false);
        stackCount = 0;
    }

    /// <summary>Hide the last stacked arm-panel USB (a powerup finished, freeing its spot).</summary>
    public void PopStack()
    {
        if (stackCount <= 0) return;
        stackCount--;
        SparkAt(stackedUsbRenderers[stackCount]); // the used-up USB shorts out as it disappears
        SetRenderers(stackedUsbRenderers[stackCount], false);
    }

    // ---------------------------------------------------------------- Animation events
    // These are called by name by the clips' animation events (set in the rustlike_hands.fbx import settings).

    /// <summary>Gun_Grab: the fingers close on the USB, so show it (hidden again when the clip ends).</summary>
    public void OnGrabSwap()
    {
        if (side == Side.Right) SetRenderers(heldUsbRenderers, true);
    }

    /// <summary>Gun_Insert: the USB has gone into the other arm, so hide it.</summary>
    public void OnInsertSwap()
    {
        if (side != Side.Right) return;
        SetRenderers(heldUsbRenderers, false);
        insertOffsetActive = false; // USB is in: ease the hand back
    }

    /// <summary>Def_Receive: the USB has arrived, so show the next stacked USB on the arm panel.</summary>
    public void OnReceiveSwap()
    {
        if (skipReceiveUsb) { skipReceiveUsb = false; return; } // stacked onto a USB that is already in
        if (side != Side.Left || stackCount >= stackedUsbRenderers.Count) return;
        SetRenderers(stackedUsbRenderers[stackCount], true);
        stackCount++;
    }

    // ---------------------------------------------------------------- Internals

    // Small electric spark burst + flash at the middle of a USB (close to the camera, so it's kept tiny).
    // The hands are drawn by their own overlay camera (only the hands' layer, near clip 0.1); the main camera
    // can't see this close (near clip 0.3) and is drawn under the hands. So the effects go on the hands' layer,
    // parented to this hand and simulated locally, so they show up and move with the arm.
    private void SparkAt(Renderer[] usb)
    {
        if (usb == null || usb.Length == 0 || usb[0] == null) return;
        Bounds b = usb[0].bounds;
        for (int i = 1; i < usb.Length; i++) if (usb[i] != null) b.Encapsulate(usb[i].bounds);
        Color electric = new Color(0.55f, 0.85f, 1f);
        OnHandLayer(ShotEffects.Sparks(b.center, usb[0].transform.up, electric, 10, 1.5f, 0.012f, 0.3f), usb[0].gameObject.layer);
        OnHandLayer(ShotEffects.Flash(b.center, electric, 0.08f, 0.08f), usb[0].gameObject.layer);
    }

    private void OnHandLayer(ParticleSystem ps, int layer)
    {
        if (ps == null) return;
        ps.gameObject.layer = layer;
        ps.transform.SetParent(transform, true);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
    }

    private void BeginAction(string state)
    {
        currentAction = state;
        actionEndTime = Time.time + GetClipLength(state) / Mathf.Max(0.01f, animator.speed);
    }

    private void FinishAction()
    {
        // If the clip ended before its event fired (e.g. a blend skipped it), still end in the right state.
        if (currentAction == GunGrab || currentAction == GunInsert)
            SetRenderers(heldUsbRenderers, false);
        insertOffsetActive = false;
        animator.speed = 1f;

        currentAction = null;
        CrossFadeToLocomotion();
    }

    /// <summary>Blend to run or idle. Run uses the quicker blend and this hand's start offset.</summary>
    private void CrossFadeToLocomotion()
    {
        if (!wantRun)
        {
            CrossFadeTo(IdleState, crossFade);
            return;
        }

        CrossFadeTo(RunState, runCrossFade);
    }

    /// <param name="startTime">Where to start in the destination clip, in seconds.</param>
    private void CrossFadeTo(string state, float fade, float startTime = 0f)
    {
        if (animator.runtimeAnimatorController == null) return;
        animator.CrossFadeInFixedTime(state, fade, 0, startTime);
        if (state == IdleState || state == RunState) currentLocomotion = state;
        else currentLocomotion = null; // forces a blend back to idle/run after the action
    }

    private void CacheClipLengths()
    {
        clipLengths.Clear();
        if (animator.runtimeAnimatorController == null) return;
        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            // FBX clips are named like "Armature|Gun_Shoot"; key them by the part after the '|'.
            string key = clip.name;
            int bar = key.LastIndexOf('|');
            if (bar >= 0) key = key.Substring(bar + 1);
            clipLengths[key] = clip.length;
        }
    }

    private float GetClipLength(string state)
    {
        return clipLengths.TryGetValue(state, out float length) && length > 0f ? length : 0.5f;
    }

    private void FindUsbMeshes()
    {
        if (heldUsb == null) heldUsb = FindChildRecursive(transform, "USB");
        heldUsbRenderers = heldUsb != null ? heldUsb.GetComponentsInChildren<Renderer>(true) : new Renderer[0];

        if (stackedUsbs == null || stackedUsbs.Length == 0)
        {
            var found = new List<Transform>();
            foreach (string n in new[] { "USB.001", "USB.002", "USB.003" })
            {
                Transform t = FindChildRecursive(transform, n);
                if (t != null) found.Add(t);
            }
            stackedUsbs = found.ToArray();
        }

        stackedUsbRenderers.Clear();
        foreach (Transform t in stackedUsbs)
            if (t != null) stackedUsbRenderers.Add(t.GetComponentsInChildren<Renderer>(true));

        if (heldUsbRenderers.Length == 0)
            Debug.LogWarning($"{name}: couldn't find the 'USB' mesh under this hand.", this);
        if (stackedUsbRenderers.Count == 0)
            Debug.LogWarning($"{name}: couldn't find the 'USB.001/.002/.003' meshes under this hand.", this);
    }

    private static void SetRenderers(Renderer[] renderers, bool visible)
    {
        foreach (Renderer r in renderers)
            if (r != null) r.enabled = visible;
    }

    private static Transform FindChildRecursive(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
            Transform found = FindChildRecursive(child, childName);
            if (found != null) return found;
        }
        return null;
    }
}
