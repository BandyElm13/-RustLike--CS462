using UnityEngine;

/// <summary>
/// Put one in the Hub scene. The Hub uses the normal Player prefab, but it's a safe area: this turns off
/// everything combat-related on the player before it starts, leaving just movement, the first-person hands
/// and the crosshair (the Hub's monitors and buttons are aimed at with it).
/// Turned off: the gun (PlayerShooting), the Health / Energy / Time / Score HUD (so the run timer doesn't
/// count here either), powerup pickup/hotbar/effects and the active-powerups panel.
/// It only disables components, so pause menu / ship scripts that toggle the gun leave it off.
/// </summary>
[DefaultExecutionOrder(-1000)] // run before the player's own Start, so their UI is never built
public class HubNoCombat : MonoBehaviour
{
    [Tooltip("The Hub player. Empty = the object tagged Player.")]
    [SerializeField] private GameObject player;
    [Tooltip("Keep the crosshair dot (used to aim at the Hub's screens and buttons).")]
    [SerializeField] private bool keepCrosshair = true;

    

    private void Start()
    {
        Disable<WaveCounterHUD>();
        Disable<MinimapHUD>();
        
        if (player == null) player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        Disable<PlayerShooting>();
        Disable<PowerupInventory>();
        Disable<PowerupEffects>();
        Disable<ActivePowerupsPanel>();

        // HUD (Player_Hud_V2): health, energy, run timer, score.
        Disable<HealthHUD>();   // also EnergyHUD (it's a HealthHUD)
        Disable<TimerHUD>();
        Disable<ScoreHUD>();
        Disable<ScoreDisplay>();
        if (!keepCrosshair) Disable<CrosshairHUD>();

        // No aiming down sights here either.
        FirstPersonController fpc = player.GetComponent<FirstPersonController>();
        if (fpc != null) fpc.IsAiming = false;
    }

    private void Disable<T>() where T : Behaviour
    {
        foreach (T c in player.GetComponentsInChildren<T>(true)) c.enabled = false;
    }
}
