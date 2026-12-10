// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// God mode for the testing hub. Nothing here is saved, and it only runs after the password.
/// Health stays too high for a normal hit to land a kill.
/// </summary>
public static class TestingCheats
{
    public static bool God { get; private set; }

    private const int GodHealth = 50000;
    private static int savedMaxHealth = -1;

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

    public static void Reset() => SetGod(false);

    /// <summary>Called while the testing hub is unlocked, so god mode keeps health filled.</summary>
    public static void Apply()
    {
        if (!God) return;
        PlayerStats body = Object.FindAnyObjectByType<PlayerStats>();
        if (body != null && body.isDead) return;
        PlayerStats.maxPlayerHealth = GodHealth;
        PlayerStats.currentPlayerHealth = GodHealth;
    }
}
