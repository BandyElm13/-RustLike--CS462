using UnityEngine;

/// <summary>
/// Multiplayer settings. Everything works WITHOUT this component (the defaults below are used).
/// To tweak them in the Inspector: add an empty GameObject to the Main Menu scene, add this component,
/// change the values. They are copied into MpConfig when the scene starts.
/// </summary>
public class MultiplayerSettings : MonoBehaviour
{
    [Header("Network")]
    [Tooltip("TCP port the host listens on (players joining type the host's IP, and this port if it isn't 7777).")]
    public int defaultPort = 7777;
    [Tooltip("UDP port used to find games on the same network (LAN). Must be the same on every computer.")]
    public int discoveryPort = 47777;
    [Tooltip("Player state updates per second.")]
    public float sendRate = 15f;

    [Header("Scenes (must match Build Profiles > Scene List)")]
    public string mainMenuScene = "Main Menu";
    [Tooltip("Scene everyone loads when the host presses Launch Mission (same as the Play button).")]
    public string startScene = "Hub";
    public string deathScene = "DeathScene";

    [Header("Downed / Revive")]
    [Tooltip("Key a living player HOLDS next to a downed teammate.")]
    public KeyCode reviveKey = KeyCode.T;
    [Tooltip("How close (world units) you must be to revive.")]
    public float reviveRange = 3f;
    [Tooltip("Seconds T must be held.")]
    public float reviveHoldSeconds = 3f;
    [Tooltip("Health after being revived, as % of max health.")]
    [Range(1, 100)] public int reviveHealthPercent = 50;
    [Tooltip("Seconds a downed player waits for a revive before the normal death screen. 0 = wait forever (until everyone is down).")]
    public float bleedOutSeconds = 90f;

    [Header("Shared enemies")]
    [Tooltip("Scenes where each player keeps their OWN enemies (not shared). Every other combat scene with a WaveManager is shared.")]
    public string[] perPlayerScenes = { "Dungeon" };
    [Tooltip("Shared enemy updates per second.")]
    public float enemySyncRate = 10f;

    private void Awake() => Apply();
    private void OnValidate() { if (Application.isPlaying) Apply(); }

    private void Apply()
    {
        MpConfig.Port = defaultPort;
        MpConfig.DiscoveryPort = discoveryPort;
        MpConfig.SendRate = Mathf.Max(2f, sendRate);
        MpConfig.MainMenuScene = mainMenuScene;
        MpConfig.StartScene = startScene;
        MpConfig.DeathScene = deathScene;
        MpConfig.ReviveKey = reviveKey;
        MpConfig.ReviveRange = reviveRange;
        MpConfig.ReviveHoldSeconds = Mathf.Max(0.2f, reviveHoldSeconds);
        MpConfig.ReviveHealthPercent = reviveHealthPercent;
        MpConfig.BleedOutSeconds = bleedOutSeconds;
        MpConfig.PerPlayerScenes = perPlayerScenes ?? new string[0];
        MpConfig.EnemySyncRate = Mathf.Clamp(enemySyncRate, 2f, 30f);
    }
}

/// <summary>Current multiplayer settings (defaults, or whatever a MultiplayerSettings component set).</summary>
public static class MpConfig
{
    public const int MaxPlayers = 4;
    public const int ProtocolVersion = 2;

    public static int Port = 7777;
    public static int DiscoveryPort = 47777;
    public static float SendRate = 15f;
    public static string MainMenuScene = "Main Menu";
    public static string StartScene = "Hub";
    public static string DeathScene = "DeathScene";
    public static KeyCode ReviveKey = KeyCode.T;
    public static float ReviveRange = 3f;
    public static float ReviveHoldSeconds = 3f;
    public static int ReviveHealthPercent = 50;
    public static float BleedOutSeconds = 90f;
    /// <summary>Scenes where every player keeps their own enemies (not shared). The Hub has no combat.</summary>
    public static string[] PerPlayerScenes = { "Dungeon" };
    /// <summary>Shared enemy updates per second (sent by whoever runs the enemies in that scene).</summary>
    public static float EnemySyncRate = 10f;

    /// <summary>Slot colours, matching the astronaut concepts: yellow, red, blue, green.</summary>
    public static readonly Color[] SlotColors =
    {
        new Color(0.94f, 0.80f, 0.13f), // 1 yellow / gold trim from the concept art
        new Color(0.82f, 0.12f, 0.14f), // 2 red glow from the concept art
        new Color(0.07f, 0.48f, 0.95f), // 3 blue glow from the concept art
        new Color(0.39f, 0.86f, 0.41f), // 4 green glow from the concept art
    };
    public static readonly string[] SlotColorNames = { "Yellow", "Red", "Blue", "Green" };

    public static Color SlotColor(int slot) => SlotColors[Mathf.Clamp(slot, 0, SlotColors.Length - 1)];
}
