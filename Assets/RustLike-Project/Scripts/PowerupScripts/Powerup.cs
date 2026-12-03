// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;

public enum PowerupType { Health, Ammo, JumpBoost, Speed, Damage, MegaLaser }

/// <summary>
/// A powerup lying in the world (on each Powerup_* prefab). PowerupInventory on the Player finds the
/// nearest one, prompts "G to Grab X", and removes it when grabbed. No effects yet.
/// </summary>
public class Powerup : MonoBehaviour
{
    [SerializeField] private PowerupType type;

    public PowerupType Type => type;

    /// <summary>Every powerup currently in the scene (so the player doesn't have to search the scene).</summary>
    public static readonly List<Powerup> All = new List<Powerup>();

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public static string DisplayName(PowerupType t)
    {
        switch (t)
        {
            case PowerupType.JumpBoost: return "Jump Boost";
            case PowerupType.MegaLaser: return "Mega Laser";
            default: return t.ToString();
        }
    }

    /// <summary>Same colors as the bubbles: health pink, ammo orange, jump green, speed aqua, damage red, laser gold.</summary>
    public static Color ColorOf(PowerupType t)
    {
        switch (t)
        {
            case PowerupType.Health: return new Color(1f, 0.41f, 0.71f);
            case PowerupType.Ammo: return new Color(1f, 0.47f, 0f);
            case PowerupType.JumpBoost: return new Color(0.2f, 1f, 0.3f);
            case PowerupType.Speed: return new Color(0f, 1f, 0.95f);
            case PowerupType.Damage: return new Color(1f, 0.08f, 0.08f);
            default: return new Color(1f, 0.8f, 0.1f); // MegaLaser
        }
    }
}
