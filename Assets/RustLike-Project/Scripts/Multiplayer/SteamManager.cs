// RustLike's SteamManager (replaces the Steamworks.NET sample SteamManager.cs: keep only ONE in the project).
// Based on the Steamworks.NET sample, with these changes:
//   - Starts by itself (no scene component needed). If a SteamManager is already in a scene, that one is used
//     and Steam is never initialised twice.
//   - Never quits the game. If Steam isn't running / not logged in / the DLL is missing, Initialized stays false,
//     FailReason says why, and the rest of the game (solo, IP / LAN multiplayer) works normally.
//   - Does NOT call RestartAppIfNecessary (that quits the game when not launched from Steam). App id 480
//     comes from steam_appid.txt next to the .exe (and in the project root for the Editor).
//   - Compiles to an inactive stub when the Steamworks.NET package isn't installed (no STEAMWORKS_NET define).

using UnityEngine;
#if STEAMWORKS_NET
using System;
using System.Text;
using Steamworks;
#endif

[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public class SteamManager : MonoBehaviour
{
    /// <summary>Spacewar, Valve's public test app. Change this and steam_appid.txt when RustLike has its own app id.</summary>
    public const uint AppId = 480;

    private static SteamManager s_instance;
    private bool m_bInitialized;

    /// <summary>Steam is running, logged in and SteamAPI.Init succeeded.</summary>
    public static bool Initialized => s_instance != null && s_instance.m_bInitialized;
    /// <summary>Why Steam isn't available ("" when it is).</summary>
    public static string FailReason { get; private set; } = "";
    public static SteamManager Instance => s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { s_instance = null; FailReason = ""; }

    /// <summary>Creates the SteamManager if no scene has one (called automatically after the first scene loads).</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void EnsureExists()
    {
        if (s_instance != null) return;
        if (FindAnyObjectByType<SteamManager>() != null) return; // a scene instance will set itself up
        new GameObject("SteamManager").AddComponent<SteamManager>();
    }

#if STEAMWORKS_NET
    private SteamAPIWarningMessageHook_t m_SteamAPIWarningMessageHook;

    [AOT.MonoPInvokeCallback(typeof(SteamAPIWarningMessageHook_t))]
    private static void SteamAPIDebugTextHook(int nSeverity, StringBuilder pchDebugText) => Debug.LogWarning(pchDebugText);
#endif

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(this); // already running (e.g. back in the Main Menu): never Init twice
            return;
        }
        if (transform.parent != null)
        {
            // DontDestroyOnLoad needs a root object: run from our own root object instead of this nested one.
            Destroy(this);
            if (s_instance == null) new GameObject("SteamManager").AddComponent<SteamManager>();
            return;
        }
        s_instance = this;
        DontDestroyOnLoad(gameObject);

#if STEAMWORKS_NET
        try
        {
            if (!Packsize.Test())
                Debug.LogWarning("[Steamworks.NET] Packsize test failed: wrong Steamworks.NET build for this platform.");
            if (!DllCheck.Test())
                Debug.LogWarning("[Steamworks.NET] DllCheck failed: a steam_api DLL may be the wrong version.");

            m_bInitialized = SteamAPI.Init();
            if (!m_bInitialized)
            {
                FailReason = SteamAPI.IsSteamRunning()
                    ? "Steam didn't start the game API (check steam_appid.txt = 480 next to the game)."
                    : "Steam isn't running (start Steam and log in, then restart the game).";
                Debug.LogWarning("[Steamworks.NET] SteamAPI.Init() failed: " + FailReason + " IP / LAN multiplayer still works.");
            }
            else FailReason = "";
        }
        catch (DllNotFoundException e)
        {
            m_bInitialized = false;
            FailReason = "steam_api64.dll not found next to the game.";
            Debug.LogWarning("[Steamworks.NET] Could not load steam_api: " + e.Message + ". IP / LAN multiplayer still works.");
        }
        catch (Exception e)
        {
            m_bInitialized = false;
            FailReason = "Steam failed to start (" + e.Message + ").";
            Debug.LogWarning("[Steamworks.NET] " + FailReason + " IP / LAN multiplayer still works.");
        }
#else
        m_bInitialized = false;
        FailReason = "Steamworks.NET isn't installed in this build.";
#endif
    }

#if STEAMWORKS_NET
    private void OnEnable()
    {
        if (s_instance == null) s_instance = this;
        if (!m_bInitialized || m_SteamAPIWarningMessageHook != null) return;
        m_SteamAPIWarningMessageHook = SteamAPIDebugTextHook;
        SteamClient.SetWarningMessageHook(m_SteamAPIWarningMessageHook);
    }

    private void Update()
    {
        if (m_bInitialized) SteamAPI.RunCallbacks();
    }

    private void OnDestroy()
    {
        if (s_instance != this) return;
        s_instance = null;
        if (!m_bInitialized) return;
        m_bInitialized = false;
        try { SteamAPI.Shutdown(); } catch { }
    }
#else
    private void OnDestroy() { if (s_instance == this) s_instance = null; }
#endif
}
