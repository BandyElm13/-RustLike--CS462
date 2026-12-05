// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Multiplayer spectating for the LOCAL player, after they are fully dead.
/// MpDowned keeps them on the ground while the bleed-out timer is running: they cannot spectate yet.
/// When that timer expires and a teammate is still up, MpDowned calls TryBegin instead of the death screen.
///   - Mouse orbits the teammate you are watching (you look around them; you do not steer them).
///   - Move Left / Move Right (A and D by default) switch who you watch. The HUD shows those keys.
///   - Teammates in your scene are preferred. If nobody here is still up, you follow one into their scene.
///   - While you are down (timer still going) this never starts. If nobody is left up, the death screen runs.
///   - Esc still opens the pause menu so you can quit.
/// </summary>
[DefaultExecutionOrder(20)]
public class MpSpectate : MonoBehaviour
{
    // WillResume covers the gap while a follow-load destroys this object and the next scene's player wakes up.
    public static bool IsSpectating => WillResume || (current != null && current.spectating);
    /// <summary>The next scene load should come back into spectate (following a teammate across scenes).</summary>
    public static bool WillResume { get; private set; }
    public static MpPlayer Watched => current != null ? current.watched : null;

    private static MpSpectate current;
    private static int resumeTargetId = -1;
    private static bool dieAfterLoad;

    private PlayerStats stats;
    private FirstPersonController controller;
    private Rigidbody body;
    private MpSpectateCamera orbit;
    private MpSpectateHud hud;
    private bool spectating;
    private bool ending;
    private bool departing;
    private bool crosshairHidden;
    private int targetId = -1;
    private MpPlayer watched;
    private bool forceSnap = true;
    private readonly List<MpPlayer> living = new List<MpPlayer>();
    private readonly List<MpPlayer> livingHere = new List<MpPlayer>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        WillResume = false;
        resumeTargetId = -1;
        dieAfterLoad = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void HookScenes()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name == MpConfig.MainMenuScene || scene.name == MpConfig.DeathScene)
        {
            WillResume = false;
            dieAfterLoad = false;
            resumeTargetId = -1;
        }
    }

    /// <summary>
    /// Bleed-out is over. Returns true if we are spectating (caller must NOT load the death screen).
    /// Returns false when nobody is left to watch, or this isn't a multiplayer game.
    /// </summary>
    public static bool TryBegin(PlayerStats stats)
    {
        if (stats == null || !MultiplayerSession.InGame || IsSpectating) return false;
        if (CountWatchable(null) == 0) return false;

        MpSpectate s = stats.GetComponent<MpSpectate>();
        if (s == null) s = stats.gameObject.AddComponent<MpSpectate>();
        s.Begin(stats, -1, true);
        return true;
    }

    /// <summary>Called from PlayerStats.Start after a follow-load. True = this player stays dead and spectating.</summary>
    public static bool TryResume(PlayerStats stats)
    {
        if (stats == null) return false;
        if (dieAfterLoad)
        {
            dieAfterLoad = false;
            WillResume = false;
            resumeTargetId = -1;
            stats.isDead = true;
            PlayerStats.currentPlayerHealth = 0;
            stats.ShowDeathScreen();
            return true;
        }
        if (!WillResume) return false;

        WillResume = false;
        int id = resumeTargetId;
        resumeTargetId = -1;
        MpSpectate s = stats.GetComponent<MpSpectate>();
        if (s == null) s = stats.gameObject.AddComponent<MpSpectate>();
        s.Begin(stats, id, false);
        return true;
    }

    private void Begin(PlayerStats s, int preferredId, bool announce)
    {
        stats = s;
        current = this;
        spectating = true;
        ending = false;
        departing = false;
        targetId = preferredId;
        s.isDead = true;
        PlayerStats.currentPlayerHealth = 0;

        controller = GetComponent<FirstPersonController>();
        body = GetComponent<Rigidbody>();
        if (controller != null) controller.enabled = false;
        Behaviour gun = GetComponent<PlayerShooting>();
        if (gun != null) gun.enabled = false;

        FirstPersonHands hands = GetComponent<FirstPersonHands>();
        if (hands != null)
        {
            hands.enabled = false;
            foreach (FirstPersonHand hand in GetComponentsInChildren<FirstPersonHand>(true))
                if (hand != null) hand.gameObject.SetActive(false);
        }

        Camera cam = GetComponentInChildren<Camera>(true);
        float sens = controller != null ? controller.lookSensitivity : 2f;
        orbit = GetComponent<MpSpectateCamera>();
        if (orbit == null) orbit = gameObject.AddComponent<MpSpectateCamera>();
        orbit.Attach(cam, sens, transform);

        hud = GetComponent<MpSpectateHud>();
        if (hud == null) hud = gameObject.AddComponent<MpSpectateHud>();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Hook();
        bool snap = false;
        if (Collect(ref snap)) Present(snap);
        if (hud != null) hud.Refresh();
        HideCrosshair();

        if (announce && !ending)
            MpToast.Show("YOU DIED - spectating your team", MpUi.Red, 4f, MultiplayerSession.Local != null ? MultiplayerSession.Local.Color : (Color?)null, true);
    }

    private void Hook()
    {
        MultiplayerSession.AllDownReceived -= OnAllDown;
        MultiplayerSession.SessionEnded -= OnSessionEnded;
        MultiplayerSession.AllDownReceived += OnAllDown;
        MultiplayerSession.SessionEnded += OnSessionEnded;
    }

    private void Unhook()
    {
        MultiplayerSession.AllDownReceived -= OnAllDown;
        MultiplayerSession.SessionEnded -= OnSessionEnded;
    }

    private void OnAllDown() => EndToDeath();
    private void OnSessionEnded(string reason) => EndToDeath();

    private void Update()
    {
        if (!spectating || ending) return;

        if (!MultiplayerSession.InGame) { EndToDeath(); return; }
        if (controller != null && controller.enabled) controller.enabled = false;
        Behaviour gun = GetComponent<PlayerShooting>();
        if (gun != null && gun.enabled) gun.enabled = false;
        if (!crosshairHidden) HideCrosshair();

        bool busy = departing || PauseMenu.IsPaused || LoadingScreen.IsLoading || ShipCinematics.IsPlaying;
        int dir = 0;
        if (!busy)
        {
            if (GameKeys.Down(GameAction.Left)) dir--;
            if (GameKeys.Down(GameAction.Right)) dir++;
        }

        bool snap = false;
        if (!Collect(ref snap)) return;
        if (dir != 0 && Step(dir)) snap = true;
        Present(snap);

        if (!busy && orbit != null)
            orbit.Look(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));

        if (hud != null) hud.Refresh();
    }

    private void LateUpdate()
    {
        if (!spectating || ending || PauseMenu.IsPaused || LoadingScreen.IsLoading) return;
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // Keep the body where it fell: gravity, but no sliding off (same idea as MpDowned).
    private void FixedUpdate()
    {
        if (!spectating || body == null || body.isKinematic) return;
        Vector3 up = transform.up;
        body.linearVelocity = up * Mathf.Min(0f, Vector3.Dot(body.linearVelocity, up));
    }

    // Fills who's watchable. False = nobody left, and the death screen has been requested.
    private bool Collect(ref bool snap)
    {
        living.Clear();
        livingHere.Clear();
        string scene = SceneManager.GetActiveScene().name;
        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (!CanWatch(p)) continue;
            living.Add(p);
            if (p.Scene == scene) livingHere.Add(p);
        }

        List<MpPlayer> list = livingHere.Count > 0 ? livingHere : living;
        if (list.Count == 0)
        {
            watched = null;
            if (orbit != null) orbit.SetTarget(null, false);
            EndToDeath();
            return false;
        }

        if (IndexOf(list, targetId) < 0)
        {
            targetId = list[0].Id;
            snap = true;
        }
        watched = Find(list, targetId);
        if (forceSnap) { snap = true; forceSnap = false; }
        return true;
    }

    // Move Left = previous, Move Right = next. True when the watched player actually changed.
    private bool Step(int dir)
    {
        List<MpPlayer> list = livingHere.Count > 0 ? livingHere : living;
        if (list.Count == 0) return false;
        int i = IndexOf(list, targetId);
        if (i < 0) i = 0;
        int next = i + dir;
        next %= list.Count;
        if (next < 0) next += list.Count;
        if (list[next].Id == targetId) return false;
        targetId = list[next].Id;
        watched = list[next];
        return true;
    }

    private void Present(bool snap)
    {
        if (ending || departing) return;
        string scene = SceneManager.GetActiveScene().name;
        // Nobody left in this scene: load the scene the person we're watching is in.
        if (livingHere.Count == 0 && watched != null && watched.Scene != scene)
        {
            Follow(watched);
            return;
        }

        Transform view = null;
        MpGameScene game = MpGameScene.Instance;
        if (game != null && watched != null && game.Avatars.TryGetValue(watched.Id, out MpRemoteAvatar avatar) && avatar != null)
            view = avatar.transform;
        if (orbit != null) orbit.SetTarget(view, snap);
    }

    private void Follow(MpPlayer who)
    {
        if (departing || ending || who == null || LoadingScreen.IsLoading) return;
        if (who.Scene == MpConfig.DeathScene || who.Scene == MpConfig.MainMenuScene) return;
        if (!Application.CanStreamedLevelBeLoaded(who.Scene)) return;

        departing = true;
        WillResume = true;
        resumeTargetId = who.Id;
        spectating = true;
        LoadingScreen.Load(who.Scene);
    }

    private void EndToDeath()
    {
        if (ending) return;
        if (LoadingScreen.IsLoading)
        {
            dieAfterLoad = true;
            return;
        }

        ending = true;
        spectating = false;
        dieAfterLoad = false;
        WillResume = false;
        resumeTargetId = -1;
        Unhook();
        if (current == this) current = null;
        if (stats != null) stats.ShowDeathScreen();
    }

    private void HideCrosshair()
    {
        CrosshairHUD cross = FindAnyObjectByType<CrosshairHUD>();
        if (cross == null) return;
        Transform dot = cross.transform.Find("Crosshair_Dot");
        if (dot == null) return;
        dot.gameObject.SetActive(false);
        crosshairHidden = true;
    }

    private void OnDestroy()
    {
        Unhook();
        if (current == this) current = null;
        // A follow-load destroys this object. Keep IsSpectating true (WillResume) until the new scene resumes.
        if (!WillResume) spectating = false;
    }

    private static bool CanWatch(MpPlayer p)
    {
        return p != null && p.Id != MultiplayerSession.LocalId && p.HasState && p.Alive
            && !string.IsNullOrEmpty(p.Scene) && p.Scene != MpConfig.DeathScene && p.Scene != MpConfig.MainMenuScene;
    }

    private static int CountWatchable(string sceneOrNull)
    {
        int n = 0;
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (CanWatch(p) && (sceneOrNull == null || p.Scene == sceneOrNull)) n++;
        return n;
    }

    private static int IndexOf(List<MpPlayer> list, int id)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].Id == id) return i;
        return -1;
    }

    private static MpPlayer Find(List<MpPlayer> list, int id)
    {
        int i = IndexOf(list, id);
        return i >= 0 ? list[i] : null;
    }
}
