// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Coordinates the two first-person hands. Put it on the Player, next to FirstPersonController and PlayerShooting.
///  - Idle / run: from FirstPersonController (run while moving on the ground and not aiming).
///  - Shoot: PlayerShooting calls PlayShoot() on every shot.
///  - Powerups: PlayGrab() for a pickup, PlayUse() to insert one (Gun_Insert and Def_Receive start together).
///    PowerupInventory calls these (G near a powerup, F to use the selected hotbar slot).
/// </summary>
public class FirstPersonHands : MonoBehaviour
{
    [Tooltip("The gun hand. Found among the Player's children if left empty.")]
    [SerializeField] private FirstPersonHand rightHand;
    [Tooltip("The receiving hand. Found among the Player's children if left empty.")]
    [SerializeField] private FirstPersonHand leftHand;
    [Tooltip("Only play the run animation while sprinting (otherwise any movement on the ground counts).")]
    [SerializeField] private bool runOnlyWhenSprinting = false;

    [Header("Debug (off: PowerupInventory owns G / F now)")]
    [SerializeField] private bool enableDebugKeys = false;
    [SerializeField] private KeyCode debugGrabKey = KeyCode.G;
    [SerializeField] private KeyCode debugUseKey = KeyCode.F;

    private FirstPersonController controller;

    public FirstPersonHand RightHand => rightHand;
    public FirstPersonHand LeftHand => leftHand;

    /// <summary>True while a grab/insert/receive is playing. PlayerShooting holds fire during it.</summary>
    public bool IsBusy =>
        (rightHand != null && rightHand.IsPlayingPowerupAction) ||
        (leftHand != null && leftHand.IsPlayingPowerupAction);

    private void Awake()
    {
        controller = GetComponent<FirstPersonController>();

        if (rightHand == null || leftHand == null)
        {
            foreach (FirstPersonHand hand in GetComponentsInChildren<FirstPersonHand>(true))
            {
                if (hand.HandSide == FirstPersonHand.Side.Right && rightHand == null) rightHand = hand;
                else if (hand.HandSide == FirstPersonHand.Side.Left && leftHand == null) leftHand = hand;
            }
        }

        if (rightHand == null) Debug.LogWarning("FirstPersonHands: no right hand (FirstPersonHand, Side = Right) found.", this);
        if (leftHand == null) Debug.LogWarning("FirstPersonHands: no left hand (FirstPersonHand, Side = Left) found.", this);
    }

    private void Update()
    {
        bool running = false;
        if (controller != null && controller.enabled) // disabled while downed / paused: its IsMoving is stale
        {
            bool moving = runOnlyWhenSprinting ? controller.IsSprinting && controller.IsMoving : controller.IsMoving;
            running = moving && controller.IsGrounded && !controller.IsAiming;
        }
        if (rightHand != null) rightHand.SetRunning(running);
        if (leftHand != null) leftHand.SetRunning(running);

        if (enableDebugKeys)
        {
            if (Input.GetKeyDown(debugGrabKey)) PlayGrab();
            if (Input.GetKeyDown(debugUseKey)) PlayUse();
        }
    }

    /// <summary>Finger-gun shot on the right hand.</summary>
    public void PlayShoot()
    {
        if (rightHand != null) rightHand.PlayShoot();
    }

    /// <summary>Pick up a powerup: the right hand grabs a USB. Returns false if the hands are busy.</summary>
    public bool PlayGrab()
    {
        if (IsBusy || rightHand == null) return false;
        return rightHand.PlayGrab();
    }

    /// <summary>Use a powerup: the right hand inserts the USB while the left arm receives it. Returns false if busy.</summary>
    /// <param name="speed">Animation speed for this insert (1 = normal, 2 = twice as fast).</param>
    /// <param name="newUsb">False when stacking onto a powerup already in the arm (no extra USB appears).</param>
    public bool PlayUse(float speed = 1f, bool newUsb = true)
    {
        if (IsBusy || rightHand == null || leftHand == null) return false;
        rightHand.PlayInsert(leftHand.StackCount, speed); // count before this insert's OnReceiveSwap adds one
        leftHand.PlayReceive(speed, newUsb);
        return true;
    }

    /// <summary>Right hand open (gun idle), left hand closed (fist idle). Used after a station revive.</summary>
    public void SnapIdle()
    {
        if (rightHand != null) rightHand.SnapIdle();
        if (leftHand != null) leftHand.SnapIdle();
    }

    /// <summary>Clear the USBs stacked on the left arm.</summary>
    public void ResetStack()
    {
        if (leftHand != null) leftHand.ResetStack();
    }

    /// <summary>Hide one USB from the left arm (a powerup ended and its spot is free again).</summary>
    public void PopStack()
    {
        if (leftHand != null) leftHand.PopStack();
    }
}
