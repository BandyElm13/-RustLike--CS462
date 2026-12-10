// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Debug switches for the testing hub. Nothing here is saved, and it only runs after the password.
/// God mode keeps health too high for a normal hit to land a kill. Noclip flies the player and ignores gravity.
/// </summary>
public static class TestingCheats
{
    public static bool God { get; private set; }
    public static bool Noclip { get; private set; }
    public static float Speed { get; private set; } = 1f;
    public static float Jump { get; private set; } = 1f;
    public static float Damage { get; private set; } = 1f;

    private const int GodHealth = 50000;
    private const float FlySpeed = 16f;

    private static int savedMaxHealth = -1;
    private static bool noclipStored;
    private static bool gravityWasOn;
    private static bool bodyWasKinematic;
    private static bool controllerWasOn;

    public static void SetGod(bool on)
    {
        if (on && savedMaxHealth < 0) savedMaxHealth = Mathf.Max(1, PlayerStats.maxPlayerHealth);
        God = on;
        if (on || savedMaxHealth < 0) return;

        int max = savedMaxHealth;
        savedMaxHealth = -1;
        PlayerStats.maxPlayerHealth = max;
        if (PlayerStats.currentPlayerHealth > max) PlayerStats.currentPlayerHealth = max;
    }

    public static void SetNoclip(bool on)
    {
        Noclip = on;
        if (!on) RestoreNoclip();
    }

    public static void Reset()
    {
        SetGod(false);
        SetNoclip(false);
        SetSpeed(1f);
        SetJump(1f);
        SetDamage(1f);
    }

    public static void SetSpeed(float value)
    {
        Speed = value;
        foreach (FirstPersonController controller in Object.FindObjectsByType<FirstPersonController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            controller.SpeedMultiplier = value;
    }

    public static void SetJump(float value)
    {
        Jump = value;
        foreach (FirstPersonController controller in Object.FindObjectsByType<FirstPersonController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            controller.JumpMultiplier = value;
    }

    public static void SetDamage(float value)
    {
        Damage = value;
        foreach (PlayerShooting gun in Object.FindObjectsByType<PlayerShooting>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            gun.DamageMultiplier = value;
    }

    /// <summary>Called after the testing UI has decided whether play input is locked.</summary>
    public static void Apply(bool menuOpen)
    {
        // A value of 1 leaves the powerups alone. Anything else is held on, so a boost cannot turn it off.
        if (Speed != 1f || Jump != 1f)
        {
            foreach (FirstPersonController controller in Object.FindObjectsByType<FirstPersonController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (Speed != 1f) controller.SpeedMultiplier = Speed;
                if (Jump != 1f) controller.JumpMultiplier = Jump;
            }
        }
        if (Damage != 1f)
        {
            foreach (PlayerShooting gun in Object.FindObjectsByType<PlayerShooting>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                gun.DamageMultiplier = Damage;
        }

        PlayerStats body = Object.FindAnyObjectByType<PlayerStats>();
        if (God && (body == null || !body.isDead))
        {
            PlayerStats.maxPlayerHealth = GodHealth;
            PlayerStats.currentPlayerHealth = GodHealth;
        }

        Transform player = body != null ? body.transform : null;
        if (!Noclip || player == null) return;

        HoldNoclip(player);
        if (menuOpen) return;

        Camera cam = Camera.main;
        Transform look = cam != null ? cam.transform : player;
        float x = (GameKeys.Held(GameAction.Right) ? 1f : 0f) - (GameKeys.Held(GameAction.Left) ? 1f : 0f);
        float z = (GameKeys.Held(GameAction.Forward) ? 1f : 0f) - (GameKeys.Held(GameAction.Back) ? 1f : 0f);
        float y = (GameKeys.Held(GameAction.Jump) ? 1f : 0f) - (GameKeys.Held(GameAction.Slide) ? 1f : 0f);
        Vector3 move = look.right * x + look.forward * z + Vector3.up * y;
        if (move.sqrMagnitude > 1f) move.Normalize();
        float fast = GameKeys.Held(GameAction.Sprint) ? 2.5f : 1f;
        player.position += move * (FlySpeed * fast * Time.unscaledDeltaTime);
    }

    private static void HoldNoclip(Transform player)
    {
        GravityBody gravity = player.GetComponent<GravityBody>();
        Rigidbody body = player.GetComponent<Rigidbody>();
        FirstPersonController controller = player.GetComponent<FirstPersonController>();
        if (!noclipStored)
        {
            noclipStored = true;
            gravityWasOn = gravity == null || gravity.enabled;
            bodyWasKinematic = body != null && body.isKinematic;
            controllerWasOn = controller == null || controller.enabled;
        }
        if (gravity != null) gravity.enabled = false;
        if (controller != null) controller.enabled = false;
        if (body != null)
        {
            body.isKinematic = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    private static void RestoreNoclip()
    {
        if (!noclipStored) return;
        PlayerStats stats = Object.FindAnyObjectByType<PlayerStats>();
        Transform player = stats != null ? stats.transform : null;
        noclipStored = false;
        if (player == null) return;

        GravityBody gravity = player.GetComponent<GravityBody>();
        Rigidbody body = player.GetComponent<Rigidbody>();
        FirstPersonController controller = player.GetComponent<FirstPersonController>();
        if (gravity != null) gravity.enabled = gravityWasOn;
        if (body != null) body.isKinematic = bodyWasKinematic;
        if (controller != null && controllerWasOn && !TestingGate.Blocking)
            controller.enabled = true;
        else if (controller != null && controllerWasOn)
            TestingGate.Hold(controller);
    }
}
