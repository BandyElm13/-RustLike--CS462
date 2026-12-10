// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Opens the testing hub for the player named Tyler123. The password is asked the first time a
/// mission scene finishes loading, in singleplayer and multiplayer. Nothing in this folder is
/// placed in a scene: it builds its own hologram when the game starts.
/// </summary>
[DefaultExecutionOrder(-32000)]
public class TestingGate : MonoBehaviour
{
    private const string ModName = "Tyler123";
    private const string Password = "potato";

    public static bool Blocking => instance != null && instance.blocking;

    /// <summary>Keep a behaviour off until the testing hub closes (used when noclip turns off behind the menu).</summary>
    public static void Hold(Behaviour behaviour)
    {
        if (instance == null || behaviour == null) return;
        if (!instance.held.Contains(behaviour)) instance.held.Add(behaviour);
        behaviour.enabled = false;
        instance.holding = true;
    }

    private static TestingGate instance;

    private TestingHub hub;
    private GameObject promptRoot;
    private GameObject chip;
    private TMP_InputField password;
    private TextMeshProUGUI promptStatus;
    private bool unlocked;
    private bool blocking;
    private bool holding;
    private bool heldBody;
    private readonly List<Behaviour> held = new List<Behaviour>();
    private EventSystem ownedEvents;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        TestingGate gate = FindAnyObjectByType<TestingGate>();
        if (gate == null)
        {
            GameObject go = new GameObject("TestingGate");
            DontDestroyOnLoad(go);
            gate = go.AddComponent<TestingGate>();
        }
        gate.ResetSession();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);

        Transform canvas = HoloPanel.CreateCanvas(transform, "Testing_Canvas", 32600);
        if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();

        hub = new TestingHub();
        hub.Build(canvas);
        BuildPrompt(canvas);
        BuildChip(canvas);
        CreateEventSystem();
        gameObject.AddComponent<TestingPointerLock>();

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        TestingOrders.Stop();
        if (instance == this) instance = null;
    }

    private void ResetSession()
    {
        unlocked = false;
        blocking = false;
        if (promptRoot != null) promptRoot.SetActive(false);
        if (password != null) password.text = "";
        if (promptStatus != null) promptStatus.text = "";
        hub?.SetOpen(false);
        if (chip != null) chip.SetActive(false);
        TestingCheats.Reset();
        TestingOrders.Listen();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TestingOrders.Listen();
        if (scene.name == MpConfig.MainMenuScene)
        {
            if (promptRoot != null) promptRoot.SetActive(false);
            hub?.SetOpen(false);
        }
    }

    private void Update()
    {
        // Planet and dungeon scenes have no EventSystem. Without one, the hub draws and every button ignores the mouse.
        EnsurePointer();
        TestingOrders.Listen();
        if (!unlocked && (promptRoot == null || !promptRoot.activeSelf) && !LoadingScreen.IsLoading && GameplayScene() && IsModUser())
            ShowPrompt();

        if (unlocked && promptRoot != null && !promptRoot.activeSelf && Input.GetKeyDown(KeyCode.F8))
            hub.SetOpen(!hub.IsOpen);

        blocking = (promptRoot != null && promptRoot.activeSelf) || (hub != null && hub.IsOpen);
        // This script runs before the player, so look never sees the mouse while the hub is up.
        if (blocking) FreezePlay();
        if (hub != null && hub.IsOpen) hub.Tick();
        if (chip != null) chip.SetActive(unlocked && !blocking && !PauseMenu.IsPaused);
    }

    private void LateUpdate()
    {
        // Anything that turned look back on this frame (spectate, a revive) is switched off again.
        if (blocking) FreezePlay();
        else if (holding) ReleasePlay();

        // Only the unlocked testing hub may touch speed, damage, or health. Other players keep their powerups.
        if (unlocked) TestingCheats.Apply();
    }

    private void FixedUpdate()
    {
        if (!blocking) return;
        Transform player = ShipCinematics.FindPlayer();
        FirstPersonController controller = player != null ? player.GetComponent<FirstPersonController>() : null;
        if (controller != null) controller.HoldStill();
        heldBody = true;
    }

    private void FreezePlay()
    {
        holding = true;
        Suppress<FirstPersonController>();
        Suppress<PlayerShooting>();
        // Spectate turns the camera with the mouse from its own Update. Stop that too.
        Suppress<MpSpectate>();
        Suppress<MpSpectateCamera>();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void ReleasePlay()
    {
        holding = false;
        bool paused = PauseMenu.IsPaused;
        for (int i = 0; i < held.Count; i++)
        {
            Behaviour behaviour = held[i];
            if (behaviour == null || paused) continue;
            behaviour.enabled = true;
        }
        held.Clear();

        if (heldBody && !paused && !MpDowned.IsDown && !MpSpectate.IsSpectating)
        {
            Transform player = ShipCinematics.FindPlayer();
            FirstPersonController controller = player != null ? player.GetComponent<FirstPersonController>() : null;
            if (controller != null) controller.ReleaseHold();
        }
        heldBody = false;

        if (!paused)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void Suppress<T>() where T : Behaviour
    {
        foreach (T behaviour in FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (behaviour == null || !behaviour.enabled) continue;
            if (!held.Contains(behaviour)) held.Add(behaviour);
            behaviour.enabled = false;
        }
    }

    private static bool GameplayScene()
    {
        string name = SceneManager.GetActiveScene().name;
        return !string.IsNullOrEmpty(name) && name != MpConfig.MainMenuScene;
    }

    private static bool IsModUser()
    {
        if (NameIs(PlayerPrefs.GetString("mp_name", ""))) return true;
        if (NameIs(MpSteam.PersonaName)) return true;
        MpPlayer me = MultiplayerSession.Local;
        return me != null && NameIs(me.Name);
    }

    private static bool NameIs(string name) =>
        string.Equals((name ?? "").Trim(), ModName, StringComparison.OrdinalIgnoreCase);

    private void ShowPrompt()
    {
        EnsurePointer();
        if (promptStatus != null) promptStatus.text = "";
        if (password != null) password.text = "";
        promptRoot.SetActive(true);
        if (password != null) password.ActivateInputField();
    }

    private void TryPassword(string text)
    {
        if (string.Equals((text ?? "").Trim(), Password, StringComparison.Ordinal))
        {
            unlocked = true;
            promptRoot.SetActive(false);
            hub.SetOpen(true);
            return;
        }
        if (password != null) password.text = "";
        if (promptStatus != null) promptStatus.text = "Wrong password.";
        if (password != null) password.ActivateInputField();
    }

    private void BuildPrompt(Transform canvas)
    {
        promptRoot = HoloPanel.NewRect("TestingPassword", canvas).gameObject;
        HoloPanel.Stretch((RectTransform)promptRoot.transform, 0f);
        MpUi.Blocker(promptRoot.transform, 0.78f);
        HoloPanel panel = MpUi.Panel(promptRoot.transform, "PasswordPanel", Vector2.zero, new Vector2(760f, 460f));
        Transform content = panel.Content;

        MpUi.Text(content, "TESTING HUB", 46f, HoloPanel.Orange, new Vector2(0f, 150f), new Vector2(680f, 60f));
        MpUi.Text(content, "Enter the password to open the debug hub.", 22f, HoloPanel.Bright,
            new Vector2(0f, 90f), new Vector2(640f, 40f));
        password = MpUi.Input(content, "Password", new Vector2(0f, 10f), new Vector2(640f, 54f), true, 24);
        password.onSubmit.AddListener(TryPassword);
        MpUi.Button(content, "ENTER", new Vector2(0f, -80f), new Vector2(280f, 54f), () => TryPassword(password.text), 28f);
        promptStatus = MpUi.Text(content, "", 22f, MpUi.Red, new Vector2(0f, -150f), new Vector2(640f, 36f));
        promptRoot.SetActive(false);
    }

    private void BuildChip(Transform canvas)
    {
        TextMeshProUGUI text = MpUi.Text(canvas, "F8  TESTING HUB", 18f, HoloPanel.Orange,
            new Vector2(760f, 500f), new Vector2(320f, 28f), TextAlignmentOptions.Right);
        chip = text.gameObject;
        chip.SetActive(false);
    }

    private void CreateEventSystem()
    {
        // Kept on this object so a scene change cannot delete the only thing that delivers button clicks.
        GameObject system = new GameObject("TestingEventSystem");
        system.SetActive(false);
        system.transform.SetParent(transform, false);
        ownedEvents = system.AddComponent<EventSystem>();
        system.AddComponent<StandaloneInputModule>();
    }

    private void EnsurePointer()
    {
        if (ownedEvents == null) return;

        bool sceneHasOne = false;
        foreach (EventSystem system in FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (system == null || system == ownedEvents) continue;
            sceneHasOne = true;
            if (system.GetComponent<BaseInputModule>() == null)
                system.gameObject.AddComponent<StandaloneInputModule>();
        }

        // A scene EventSystem (main menu, death, pause) already owns clicks. Two of them fight and neither hits the button.
        if (ownedEvents.gameObject.activeSelf == sceneHasOne)
            ownedEvents.gameObject.SetActive(!sceneHasOne);
    }
}

/// <summary>
/// Runs after gameplay scripts that lock the cursor. A locked cursor makes the UI ignore the mouse,
/// so the hub can be on screen while none of its buttons accept a click.
/// </summary>
[DefaultExecutionOrder(32000)]
public class TestingPointerLock : MonoBehaviour
{
    private void LateUpdate()
    {
        if (!TestingGate.Blocking) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
