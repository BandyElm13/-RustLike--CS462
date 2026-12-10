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
    /// <summary>True from the moment bleed-out finishes until a station revive or the real death screen. Survives scene loads.</summary>
    public static bool FullyDead { get; private set; }
    /// <summary>Hub revive station paid for us. The next player spawn comes back alive at ReviveSpawn.</summary>
    public static bool PendingStationRevive { get; private set; }
    // FullyDead covers scene loads that are not our own follow (a teammate leaves the planet and lands again).
    public static bool IsSpectating => !PendingStationRevive && (FullyDead || WillResume || (current != null && current.spectating));
    /// <summary>The team wipe already happened. Stay dead until the death screen is actually loading.</summary>
    public static bool WaitingForDeathScreen => dieAfterLoad || goingToDeath;
    private static bool goingToDeath;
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
    private bool hasCamRest;
    private Vector3 camRestPos;
    private Quaternion camRestRot;
    private int reviveSnapFrames;
    private Vector3 reviveSnapPos;
    private Quaternion reviveSnapRot;
    private readonly List<MpPlayer> living = new List<MpPlayer>();
    private readonly List<MpPlayer> livingHere = new List<MpPlayer>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        FullyDead = false;
        PendingStationRevive = false;
        WillResume = false;
        resumeTargetId = -1;
        dieAfterLoad = false;
        goingToDeath = false;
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
            FullyDead = false;
            PendingStationRevive = false;
            WillResume = false;
            dieAfterLoad = false;
            goingToDeath = false;
            resumeTargetId = -1;
        }
    }

    /// <summary>Hub station paid for this player. Come back alive at ReviveSpawn (loading the hub first if needed).</summary>
    public static void ReviveFromStation()
    {
        PendingStationRevive = true;
        FullyDead = false;
        WillResume = false;
        dieAfterLoad = false;
        resumeTargetId = -1;

        if (current != null) current.DetachForRevive();

        string scene = SceneManager.GetActiveScene().name;
        if (scene != MpConfig.StartScene)
        {
            // A return-from-surface flag would play the launch cinematic and pull them off ReviveSpawn.
            ShipState.ArrivingFromSurface = false;
            if (!LoadingScreen.IsLoading) LoadingScreen.Load(MpConfig.StartScene);
            return;
        }

        PlayerStats stats = Object.FindAnyObjectByType<PlayerStats>();
        if (stats != null) ConsumeStationRevive(stats);
    }

    /// <summary>Called from PlayerStats.Start when a station revive is waiting. True = this player is alive again.</summary>
    public static bool ConsumeStationRevive(PlayerStats stats)
    {
        if (!PendingStationRevive || stats == null) return false;
        // The spawn point lives on the hub ship. Any other scene keeps the flag and loads the hub.
        if (SceneManager.GetActiveScene().name != MpConfig.StartScene && FindReviveSpawn() == null)
            return false;
        PendingStationRevive = false;
        FullyDead = false;
        WillResume = false;
        dieAfterLoad = false;
        resumeTargetId = -1;

        MpSpectate s = stats.GetComponent<MpSpectate>();
        if (s == null) s = stats.gameObject.AddComponent<MpSpectate>();
        s.FinishStationRevive(stats);
        return true;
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
            // The dungeon (or whoever we followed) is still finishing its load. Starting the death
            // screen now is ignored, and clearing FullyDead here spawned a living player in the dungeon.
            stats.isDead = true;
            PlayerStats.currentPlayerHealth = 0;
            Behaviour waitMove = stats.GetComponent<FirstPersonController>();
            if (waitMove != null) waitMove.enabled = false;
            Behaviour waitGun = stats.GetComponent<PlayerShooting>();
            if (waitGun != null) waitGun.enabled = false;
            foreach (FirstPersonHand hand in stats.GetComponentsInChildren<FirstPersonHand>(true))
                if (hand != null) hand.gameObject.SetActive(false);
            MpSpectate spec = stats.GetComponent<MpSpectate>();
            if (spec == null) spec = stats.gameObject.AddComponent<MpSpectate>();
            spec.stats = stats;
            if (!LoadingScreen.IsLoading) spec.EndToDeath();
            return true;
        }
        // Stay dead across every scene load, not only the ones spectate itself started.
        if (!FullyDead && !WillResume) return false;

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
        FullyDead = true;
        spectating = true;
        ending = false;
        departing = false;
        targetId = preferredId;
        s.isDead = true;
        PlayerStats.currentPlayerHealth = 0;

        controller = GetComponent<FirstPersonController>();
        body = GetComponent<Rigidbody>();
        if (controller != null) { controller.enabled = false; controller.HoldStill(); }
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
        RememberCameraRest(cam);
        float sens = controller != null ? controller.lookSensitivity : 2f;
        orbit = GetComponent<MpSpectateCamera>();
        if (orbit == null) orbit = gameObject.AddComponent<MpSpectateCamera>();
        orbit.Attach(cam, sens, transform);
        orbit.enabled = true;
        // The viewmodel camera is a layer-3 overlay bolted to this camera. Left on, it draws a
        // streak over whoever you are watching. A normal first-person view turns it back on.
        SetViewmodelCamera(cam, false);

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
        // Everyone died while a scene load was still up (the dungeon wipe). Start the death screen
        // once that load finishes, and stay dead until it does.
        if (dieAfterLoad && !LoadingScreen.IsLoading)
        {
            EndToDeath();
            return;
        }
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
        // The hub's own Start puts everyone on PlayerSpawnPoint. Snap after that so the station spawn wins.
        if (reviveSnapFrames > 0)
        {
            reviveSnapFrames--;
            SnapTo(reviveSnapPos, reviveSnapRot);
        }
        if (!spectating || ending || PauseMenu.IsPaused || LoadingScreen.IsLoading) return;
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // The corpse stays put. A robot walking into it must not drag it across the ground.
    private void FixedUpdate()
    {
        if (!spectating) return;
        if (controller == null) controller = GetComponent<FirstPersonController>();
        if (controller != null) controller.HoldStill();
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
        FullyDead = false;
        dieAfterLoad = false;
        goingToDeath = true;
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

    // Hands live on layer 3 and are drawn only by this overlay. Spectate moves the main camera,
    // so the overlay moves with it and would paint those meshes onto the teammate you watch.
    private static void SetViewmodelCamera(Camera main, bool on)
    {
        if (main == null) return;
        foreach (Camera c in main.GetComponentsInChildren<Camera>(true))
            if (c != null && c != main && c.gameObject.name == "Viewmodel Camera")
                c.enabled = on;
    }

    private void RememberCameraRest(Camera cam)
    {
        MpDowned downed = GetComponent<MpDowned>();
        if (downed != null && downed.TryCameraRest(out camRestPos, out camRestRot))
        {
            hasCamRest = true;
            return;
        }
        if (cam == null) return;
        camRestPos = cam.transform.localPosition;
        camRestRot = cam.transform.localRotation;
        hasCamRest = true;
    }

    // Stop watching without the death screen. The body is about to be replaced, or revived in place.
    private void DetachForRevive()
    {
        spectating = false;
        ending = true;
        Unhook();
        if (orbit != null) orbit.enabled = false;
        if (current == this) current = null;
    }

    private void FinishStationRevive(PlayerStats s)
    {
        spectating = false;
        ending = true;
        FullyDead = false;
        PendingStationRevive = false;
        Unhook();
        if (orbit != null) orbit.enabled = false;
        if (current == this) current = null;

        s.isDead = false;
        int max = Mathf.Max(1, PlayerStats.maxPlayerHealth);
        PlayerStats.currentPlayerHealth = max;

        if (controller == null) controller = GetComponent<FirstPersonController>();
        if (controller != null) { controller.ReleaseHold(); controller.enabled = true; }
        // The hub is a safe area. HubNoCombat already turned the gun off; turning it back on here
        // is why a station revive could shoot. A normal hub player cannot.
        bool inHub = SceneManager.GetActiveScene().name == MpConfig.StartScene
            || FindAnyObjectByType<HubNoCombat>() != null;
        Behaviour gun = GetComponent<PlayerShooting>();
        if (gun != null) gun.enabled = !inHub;

        FirstPersonHands hands = GetComponent<FirstPersonHands>();
        if (hands != null)
        {
            hands.enabled = true;
            foreach (FirstPersonHand hand in GetComponentsInChildren<FirstPersonHand>(true))
                if (hand != null) hand.gameObject.SetActive(true);
            // Both hands share a controller whose default state is the open gun pose. Waking them
            // after spectate put the closed left hand into that pose too.
            hands.SnapIdle();
        }

        CrosshairHUD cross = FindAnyObjectByType<CrosshairHUD>();
        if (cross != null)
        {
            Transform dot = cross.transform.Find("Crosshair_Dot");
            if (dot != null) dot.gameObject.SetActive(true);
        }

        Camera cam = GetComponentInChildren<Camera>(true);
        if (cam != null)
        {
            if (hasCamRest)
            {
                cam.transform.localPosition = camRestPos;
                cam.transform.localRotation = camRestRot;
            }
            cam.enabled = true;
            SetViewmodelCamera(cam, true);
            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = true;
            // Spectate hid the view models. Put each renderer back to the state it had, so the
            // hidden USB meshes on the arms stay hidden.
            MpSpectateCamera.RestoreViewModels();
        }

        GetComponent<FirstPersonHands>()?.ResetStack();

        Transform spawn = FindReviveSpawn();
        if (spawn != null)
        {
            reviveSnapPos = spawn.position;
            reviveSnapRot = spawn.rotation;
            reviveSnapFrames = 3;
            SnapTo(reviveSnapPos, reviveSnapRot);
        }

        Transform canvas = transform.Find("MP_Spectate_Canvas");
        if (canvas != null) Destroy(canvas.gameObject);
        if (hud != null) { Destroy(hud); hud = null; }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        ShipCinematics.GrantInvulnerability(2f);
    }

    private void SnapTo(Vector3 pos, Quaternion rot)
    {
        if (body == null) body = GetComponent<Rigidbody>();
        CharacterController cc = GetComponent<CharacterController>();
        bool ccWasOn = cc != null && cc.enabled;
        if (ccWasOn) cc.enabled = false;
        transform.SetPositionAndRotation(pos, rot);
        if (body != null)
        {
            body.position = pos;
            body.rotation = rot;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        Physics.SyncTransforms();
        if (ccWasOn) cc.enabled = true;
    }

    /// <summary>ReviveSpawn / RevivedSpawn, the empty the station revive places a player on.</summary>
    public static Transform FindReviveSpawn()
    {
        return FindNamed("ReviveSpawn", "RevivedSpawn", "ReviveSpawnPoint", "Revive Spawn", "Revived Spawn");
    }

    /// <summary>The revive station model on the hub ship.</summary>
    public static Transform FindReviveStation()
    {
        return FindNamed("ReviveStation", "Revive Station");
    }

    private static Transform FindNamed(params string[] names)
    {
        Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            for (int n = 0; n < names.Length; n++)
                if (string.Equals(all[i].name, names[n], System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
        }
        return null;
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
