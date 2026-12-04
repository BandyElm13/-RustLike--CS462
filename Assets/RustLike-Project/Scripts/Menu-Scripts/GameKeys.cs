// This file was written or refactored with the assistance of AI coding tools
using System;
using UnityEngine;

/// <summary>Keyboard actions the player can rebind (Settings → Controls). Mouse buttons, Esc and 1-0 stay fixed.</summary>
public enum GameAction { Forward, Back, Left, Right, Jump, Sprint, Slide, Use, Drop, Interact, Revive, Land }

/// <summary>
/// Rebindable keys, saved per machine in PlayerPrefs (like GameAudioSettings).
/// Gameplay asks GameKeys.Held / Down(action) instead of a hard-coded KeyCode.
/// Rebinding: a menu calls BeginCapture(action), then UpdateCapture() every frame until it returns true.
/// The next key pressed becomes the binding (Esc cancels); if another action used that key, the two swap.
/// </summary>
public static class GameKeys
{
    private static readonly KeyCode[] Defaults =
    {
        KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D,        // Forward, Back, Left, Right
        KeyCode.Space, KeyCode.LeftShift, KeyCode.LeftControl,
        KeyCode.F, KeyCode.Q, KeyCode.E, KeyCode.T,         // Use, Drop, Interact (grab powerups, Hub screens), Revive
        KeyCode.L                                           // Land (Hub ship console)
    };

    private static readonly string[] Names =
        { "Move Forward", "Move Back", "Move Left", "Move Right", "Jump", "Sprint", "Slide", "Use Powerup", "Drop Powerup", "Interact / Grab", "Revive Teammate", "Land Ship" };

    private static KeyCode[] keys;

    public static int Count => Defaults.Length;
    public static string ActionName(GameAction a) => Names[(int)a];

    public static KeyCode Get(GameAction a)
    {
        Load();
        return keys[(int)a];
    }

    public static bool Held(GameAction a) => Input.GetKey(Get(a));
    public static bool Down(GameAction a) => Input.GetKeyDown(Get(a));

    /// <summary>Short readable key name ("Left Shift", "E", "Space").</summary>
    public static string KeyName(KeyCode k)
    {
        string s = k.ToString();
        if (s.StartsWith("Alpha")) return s.Substring(5);
        if (s.StartsWith("Left") && s.Length > 4) return "Left " + s.Substring(4);
        if (s.StartsWith("Right") && s.Length > 5) return "Right " + s.Substring(5);
        return s;
    }

    public static string KeyName(GameAction a) => KeyName(Get(a));

    public static void Set(GameAction a, KeyCode key)
    {
        Load();
        int i = (int)a;
        for (int j = 0; j < keys.Length; j++)
            if (j != i && keys[j] == key) { keys[j] = keys[i]; Save(j); } // taken: swap
        keys[i] = key;
        Save(i);
    }

    public static void ResetAll()
    {
        Load();
        for (int i = 0; i < keys.Length; i++) { keys[i] = Defaults[i]; Save(i); }
    }

    // ------------------------------------------------------------------ look sensitivity

    /// <summary>Mouse look multiplier (1 = normal, 0.1-2), set in Settings → Controls. FirstPersonController uses it.</summary>
    public static float Sensitivity => sensitivity > 0f ? sensitivity : (sensitivity = PlayerPrefs.GetFloat("look_sensitivity", 1f));
    private static float sensitivity;

    public static void SetSensitivity(float value)
    {
        sensitivity = Mathf.Clamp(value, 0.1f, 2f);
        PlayerPrefs.SetFloat("look_sensitivity", sensitivity);
        PlayerPrefs.Save();
    }

    // ------------------------------------------------------------------ rebinding

    /// <summary>The action waiting for a key press, or null.</summary>
    public static GameAction? Capturing { get; private set; }
    private static int captureFrame;

    public static void BeginCapture(GameAction a)
    {
        Capturing = a;
        captureFrame = Time.frameCount; // ignore the click / Enter that started it
    }

    public static void CancelCapture() => Capturing = null;

    /// <summary>Call every frame while Capturing. True once it finished (key set or Esc cancelled).</summary>
    public static bool UpdateCapture()
    {
        if (Capturing == null) return false;
        if (Time.frameCount == captureFrame || !Input.anyKeyDown) return false;
        if (Input.GetKeyDown(KeyCode.Escape)) { Capturing = null; return true; }

        foreach (KeyCode k in (KeyCode[])Enum.GetValues(typeof(KeyCode)))
        {
            if (k == KeyCode.None || k >= KeyCode.Mouse0) continue; // keyboard only (mouse/joystick stay fixed)
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) continue; // hotbar keys
            if (!Input.GetKeyDown(k)) continue;
            Set(Capturing.Value, k);
            Capturing = null;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ storage

    private static void Load()
    {
        if (keys != null) return;
        keys = new KeyCode[Defaults.Length];
        for (int i = 0; i < keys.Length; i++)
            keys[i] = (KeyCode)PlayerPrefs.GetInt("Key_" + (GameAction)i, (int)Defaults[i]);
    }

    private static void Save(int i)
    {
        PlayerPrefs.SetInt("Key_" + (GameAction)i, (int)keys[i]);
        PlayerPrefs.Save();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { keys = null; Capturing = null; sensitivity = 0f; }
}
