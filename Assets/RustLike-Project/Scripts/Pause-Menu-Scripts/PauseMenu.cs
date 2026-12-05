// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Player pause menu in the Main Menu's style, drawn as an amber hologram.
///
///   Esc toggles it. While open: Time.timeScale = 0, AudioListener.pause = true, the cursor is free, and the
///   player's look / shoot input (and the Hub's E-key interactions) is switched off. Resume puts it all back.
///   Buttons: Resume, Save Game (3 slots), Load Game (3 slots), Settings (volume), Main Menu (confirm), Quit (confirm).
///   Save and Load screens have a Delete button on any slot that has a save (confirm first).
///
/// It builds its own Canvas at runtime and needs no scene setup: drop the PauseMenu prefab (or this component on
/// an empty GameObject) into each playable scene. Fonts, sounds and sprites are the Main Menu's, assigned in the
/// inspector (they are filled in automatically when you add the component in the editor).
/// Everything animates on unscaled time, so the hologram keeps flickering while the game is frozen.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    // ------------------------------------------------------------------ settings

    [Header("Main Menu look (auto-filled in the editor)")]
    [Tooltip("Main Menu font: TextMesh Pro/Fonts/LazenbyCompLiquid SDF. Empty = found at runtime if loaded, else the TMP default.")]
    public TMP_FontAsset font;
    public Color orange = new Color(1f, 0.5372549f, 0f, 1f);
    public Color dimOrange = new Color(1f, 0.5372549f, 0f, 0.35f);
    public Color trackColor = new Color32(25, 25, 27, 230);
    [Tooltip("UI/rustlike.png - shown as a faint hologram logo beside the panel.")]
    public Sprite logoSprite;
    [Tooltip("UI/mainmenubase.png - only used when Show Menu Background is on.")]
    public Sprite backgroundSprite;
    public bool showMenuBackground = false;

    [Header("Sounds (Main Menu: Nav / Select / TvOnSound)")]
    public AudioClip hoverSound;
    public AudioClip clickSound;
    [Tooltip("CRT power-on sound, played as the hologram boots.")]
    public AudioClip bootSound;
    [Range(0f, 1f)] public float bootVolume = 0.8f;

    [Header("Pause")]
    public KeyCode pauseKey = KeyCode.Escape;
    [Tooltip("Scene the Main Menu button loads (must be in the Build Profile scene list).")]
    public string mainMenuScene = "Main Menu";
    public bool showSettings = true;
    public bool showQuit = true;
    [Tooltip("Ignore the pause key for this long after a ship cinematic / monitor view ends (that Esc belongs to it).")]
    public float cinematicGraceSeconds = 0.3f;
    public int sortingOrder = 4000;

    [Header("Hologram - layout")]
    public Vector2 panelSize = new Vector2(820f, 940f);
    [Tooltip("Panel centre in canvas units (1920 x 1080). Negative X = left of centre, like the Main Menu button column.")]
    public Vector2 panelOffset = new Vector2(-330f, 0f);
    [Range(0f, 1f)] public float dimScreen = 0.55f;
    public bool showLogo = true;
    [Tooltip("Faint doubled copies of the title behind it (chromatic glitch look). Off = title drawn once, easier to read.")]
    public bool titleGhosts = false;
    [Range(0f, 1f)] public float logoOpacity = 0.3f;

    [Header("Hologram - tuning")]
    public Color hologramTint = new Color(1f, 0.5372549f, 0f, 1f);
    [Range(0f, 1f)] public float panelOpacity = 0.6f;
    [Range(0f, 0.5f)] public float scanlineOpacity = 0.10f;
    [Range(2, 12)] public int scanlinePeriod = 4;
    [Tooltip("Scanline crawl speed in pixels per second.")]
    public float scanlineScroll = 14f;
    [Range(0f, 0.3f)] public float noiseOpacity = 0.05f;
    [Range(0f, 0.6f)] public float flicker = 0.12f;
    [Tooltip("Seconds between random glitches (min, max).")]
    public Vector2 glitchInterval = new Vector2(3f, 8f);
    public float glitchDuration = 0.14f;
    [Tooltip("How far (canvas pixels) the content jumps during a glitch.")]
    public float glitchPixels = 10f;
    [Range(0.1f, 2f)] public float openDuration = 0.5f;
    [Range(0f, 1f)] public float sweepOpacity = 0.30f;
    public float sweepInterval = 4.5f;
    [Range(0f, 1f)] public float edgeGlow = 0.25f;
    [Tooltip("Steady shake of the highlighted button, in pixels (it also shakes harder for a moment when you hover it).")]
    public float buttonJitter = 1.5f;

    // ------------------------------------------------------------------ state

    /// <summary>True while the pause menu is open (other scripts may read this).</summary>
    public static bool IsPaused { get; private set; }
    /// <summary>Paused in a multiplayer game: time keeps running, but this player can't be hurt or targeted.</summary>
    public static bool MpPaused => IsPaused && MultiplayerSession.InGame;
    // Some scenes have two PauseMenus (scene + Player prefab): only one may act on each Esc press.
    private static int pauseKeyFrame = -1;

    // Domain reload may be off in the editor.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPaused = false;
    }

    private enum View { Main, Save, Load, Settings, Controls, Confirm }

    private bool built;
    private bool isOpen;
    private bool closing;
    private float openTime, closeTime;
    private float lastBusyTime = -10f;
    private View current = View.Main;
    private View confirmBack = View.Main;
    private UnityAction confirmYes;

    // game state to restore
    private float prevTimeScale = 1f;
    private bool prevAudioPause;
    private CursorLockMode prevLock = CursorLockMode.Locked;
    private bool prevCursorVisible;
    private readonly List<Behaviour> disabledBehaviours = new List<Behaviour>();
    private readonly List<Behaviour> waitingForMouseUp = new List<Behaviour>();

    // ui
    private GameObject canvasRoot;
    private CanvasGroup masterGroup, holoGroup;
    private RectTransform holo, content, sweep;
    private Image glowImg, fillImg, dimImg, logoImg, sweepImg;
    private RawImage scanRaw, noiseRaw;
    private Texture2D scanTex, noiseTex, sweepTex;
    private Sprite roundedSprite, glowSprite;
    private TMP_Text title, titleGhostA, titleGhostB, subtitle, toast, confirmText;
    private RectTransform viewMain, viewSlots, viewSettings, viewControls, viewConfirm;
    private readonly List<KeyValuePair<GameAction, PauseMenuButton>> keyButtons = new List<KeyValuePair<GameAction, PauseMenuButton>>();
    private readonly Dictionary<View, List<PauseMenuButton>> navLists = new Dictionary<View, List<PauseMenuButton>>();
    private readonly PauseMenuButton[] slotButtons = new PauseMenuButton[GameSaveSystem.SlotCount + 1];
    private readonly PauseMenuButton[] deleteButtons = new PauseMenuButton[GameSaveSystem.SlotCount + 1];
    private PauseMenuButton confirmYesButton;
    private AudioSource audioSrc;

    // animation
    private float scanScroll;
    private float nextNoise;
    private float nextGlitch;
    private float glitchUntil;
    private float nextGlitchStep;
    private float nextSweep;
    private float sweepStart = -100f;
    private float sweepDuration = 1.4f;
    private float toastUntil;

    // ------------------------------------------------------------------ editor auto-fill

#if UNITY_EDITOR
    private void Reset()
    {
        AutoFill();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying) AutoFill();
    }

    private void AutoFill()
    {
        if (font == null) font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/LazenbyCompLiquid SDF.asset");
        if (hoverSound == null) hoverSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/RustLike-Project/SFX/Nav.ogg");
        if (clickSound == null) clickSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/RustLike-Project/SFX/Select.ogg");
        if (bootSound == null) bootSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/RustLike-Project/SFX/TvOnSound.mp3");
        if (logoSprite == null) logoSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/RustLike-Project/UI/rustlike.png");
        if (backgroundSprite == null) backgroundSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/RustLike-Project/UI/mainmenubase.png");
    }
#endif

    // ------------------------------------------------------------------ lifecycle

    private void Start()
    {
        // Build now (hidden) so opening never hitches.
        BuildUI();
        canvasRoot.SetActive(false);
    }

    private void OnDisable()
    {
        if (isOpen) CloseImmediate();
    }

    private void OnDestroy()
    {
        if (isOpen) CloseImmediate();
        DestroyIf(scanTex); DestroyIf(noiseTex); DestroyIf(sweepTex);
        if (roundedSprite != null) { DestroyIf(roundedSprite.texture); DestroyIf(roundedSprite); }
        if (glowSprite != null) { DestroyIf(glowSprite.texture); DestroyIf(glowSprite); }
    }

    private static void DestroyIf(Object o)
    {
        if (o != null) Destroy(o);
    }

    private void Update()
    {
        if (ShipCinematics.IsPlaying) lastBusyTime = Time.unscaledTime;

        // Re-enable the gun only after the mouse button that clicked "Resume" is released.
        if (waitingForMouseUp.Count > 0 && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
        {
            for (int i = 0; i < waitingForMouseUp.Count; i++)
                if (waitingForMouseUp[i] != null) waitingForMouseUp[i].enabled = true;
            waitingForMouseUp.Clear();
        }

        // Rebinding a key: the next key press is the new binding (Esc cancels), so nothing else may read it.
        if (isOpen && GameKeys.Capturing != null)
        {
            if (GameKeys.UpdateCapture()) RefreshKeyButtons();
            if (built && canvasRoot != null && canvasRoot.activeSelf) AnimateHologram();
            return;
        }

        if (Input.GetKeyDown(pauseKey) && Time.frameCount != pauseKeyFrame)
        {
            if (isOpen && !closing) { pauseKeyFrame = Time.frameCount; HandleBack(); }
            else if (!isOpen && CanPause(out _)) { pauseKeyFrame = Time.frameCount; Open(); }
        }

        if (isOpen) HandleKeyboardNavigation();
        if (built && canvasRoot != null && canvasRoot.activeSelf) AnimateHologram();
    }

    // ------------------------------------------------------------------ open / close

    public bool CanPause(out string reason)
    {
        reason = null;
        if (isOpen || IsPaused) { reason = "already open"; return false; }
        if (GameSaveSystem.IsBlockedScene(SceneManager.GetActiveScene().name)) { reason = "menu scene"; return false; }
        if (Time.timeScale == 0f) { reason = "game already paused"; return false; }
        if (Time.unscaledTime - lastBusyTime < cinematicGraceSeconds) { reason = "cinematic just ended"; return false; }
        if (ShipCinematics.IsPlaying) { reason = "ship cinematic"; return false; }

        PlanetaryInjectionTransition pit = FindAnyObjectByType<PlanetaryInjectionTransition>();
        if (pit != null && pit.isActiveAndEnabled && (pit.IsTravelling || pit.IsBusy)) { reason = "ship travelling"; return false; }
        LandLaunchScript landLaunch = FindAnyObjectByType<LandLaunchScript>();
        if (landLaunch != null && landLaunch.isActiveAndEnabled && landLaunch.IsBusy) { reason = "landing/launch"; return false; }

        PlayerStats stats = FindAnyObjectByType<PlayerStats>();
        // Fully dead and spectating: pause still opens, so you can quit. Downed / dying otherwise: no pause.
        if (stats != null && stats.isDead && !MpSpectate.IsSpectating) { reason = "player dead"; return false; }
        return true;
    }

    public void Open()
    {
        if (isOpen) return;
        BuildUI();
        isOpen = true;
        closing = false;
        IsPaused = true;

        prevTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        prevAudioPause = AudioListener.pause;
        prevLock = Cursor.lockState;
        prevCursorVisible = Cursor.visible;

        // Multiplayer: the world keeps running for everyone else (enemies don't freeze); only your input stops,
        // and you can't be hurt or targeted while the menu is open (see MpPaused).
        if (!MultiplayerSession.InGame)
        {
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        DisableGameInput();
        PlantPlayers();
        EnsureEventSystem();

        openTime = Time.unscaledTime;
        nextGlitch = Time.unscaledTime + Random.Range(glitchInterval.x, glitchInterval.y);
        nextSweep = Time.unscaledTime + 0.25f;
        scanScroll = 0f;
        canvasRoot.SetActive(true);
        Show(View.Main);
        Glitch(0.3f);
        PlaySound(bootSound, bootVolume);
    }

    public void Close()
    {
        if (!isOpen || closing) return;
        closing = true;
        closeTime = Time.unscaledTime;
        RestoreGameState();   // the game resumes at once; the hologram collapses in the next 0.16 s
    }

    private void CloseImmediate()
    {
        if (!isOpen) return;
        RestoreGameState();
        if (canvasRoot != null) canvasRoot.SetActive(false);
        closing = false;
    }

    private void RestoreGameState()
    {
        GameKeys.CancelCapture();
        isOpen = false;
        IsPaused = false;
        Time.timeScale = prevTimeScale;
        AudioListener.pause = prevAudioPause;
        Cursor.lockState = prevLock == CursorLockMode.None ? CursorLockMode.Locked : prevLock; // gameplay always locks it
        Cursor.visible = prevLock == CursorLockMode.None ? false : prevCursorVisible;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

        // Downed and spectating keep the body planted themselves. Anyone else can move again.
        if (!MpDowned.IsDown && !MpSpectate.IsSpectating)
        {
            for (int i = 0; i < disabledBehaviours.Count; i++)
                if (disabledBehaviours[i] is FirstPersonController held) held.ReleaseHold();
        }

        for (int i = 0; i < disabledBehaviours.Count; i++)
        {
            Behaviour b = disabledBehaviours[i];
            if (b == null) continue;
            if (b is PlayerShooting) waitingForMouseUp.Add(b); // not until the click is over
            else b.enabled = true;
        }
        disabledBehaviours.Clear();
    }

    // Look, shoot and the Hub's E-key interactions would all keep reading input while Time.timeScale is 0.
    private void FixedUpdate()
    {
        // Solo freezes time, so nothing can shove you. Multiplayer keeps simulating: hold the body still.
        if (!isOpen || !MultiplayerSession.InGame) return;
        PlantPlayers();
    }

    private void PlantPlayers()
    {
        for (int i = 0; i < disabledBehaviours.Count; i++)
            if (disabledBehaviours[i] is FirstPersonController held) held.HoldStill();
    }

    private void DisableGameInput()
    {
        disabledBehaviours.Clear();
        DisableAll(FindObjectsByType<FirstPersonController>());
        DisableAll(FindObjectsByType<PlayerShooting>());
        DisableAll(FindObjectsByType<LandLaunchScript>());
        DisableAll(FindObjectsByType<Screen1Script>());
    }

    private void DisableAll<T>(T[] list) where T : Behaviour
    {
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] == null || !list[i].enabled) continue;
            list[i].enabled = false;
            disabledBehaviours.Add(list[i]);
        }
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        GameObject es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        es.transform.SetParent(transform, false); // child of the menu, so it goes away with it
    }

    // ------------------------------------------------------------------ navigation

    private void HandleBack()
    {
        if (current == View.Main) Close();
        else if (current == View.Controls) Show(View.Settings);
        else Show(View.Main);
    }

    private void HandleKeyboardNavigation()
    {
        if (closing) return;
        List<PauseMenuButton> list;
        if (!navLists.TryGetValue(current, out list) || list.Count == 0) return;

        int step = 0;
        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) step = 1;
        else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) step = -1;

        if (step != 0 && EventSystem.current != null)
        {
            int index = -1;
            GameObject sel = EventSystem.current.currentSelectedGameObject;
            for (int i = 0; i < list.Count; i++) if (list[i].gameObject == sel) index = i;

            for (int tries = 0; tries < list.Count; tries++)
            {
                index = index < 0 ? (step > 0 ? 0 : list.Count - 1) : (index + step + list.Count) % list.Count;
                if (IsNavigable(list[index])) break;
            }
            if (IsNavigable(list[index])) EventSystem.current.SetSelectedGameObject(list[index].gameObject);
        }

        if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && EventSystem.current != null)
        {
            GameObject sel = EventSystem.current.currentSelectedGameObject;
            if (sel != null)
            {
                Button b = sel.GetComponent<Button>();
                if (b != null && b.interactable) b.onClick.Invoke();
            }
        }
    }

    private static bool IsNavigable(PauseMenuButton b)
    {
        return b != null && b.gameObject.activeInHierarchy && b.button != null && b.button.interactable;
    }

    private void Show(View view)
    {
        current = view;
        viewMain.gameObject.SetActive(view == View.Main);
        viewSlots.gameObject.SetActive(view == View.Save || view == View.Load);
        viewSettings.gameObject.SetActive(view == View.Settings);
        viewControls.gameObject.SetActive(view == View.Controls);
        viewConfirm.gameObject.SetActive(view == View.Confirm);

        switch (view)
        {
            case View.Main: SetHeader("PAUSED", ""); break;
            case View.Save: SetHeader("SAVE GAME", ""); RefreshSlots(); break;
            case View.Load: SetHeader("LOAD GAME", ""); RefreshSlots(); break;
            case View.Settings: SetHeader("SETTINGS", ""); break;
            case View.Controls: SetHeader("CONTROLS", ""); RefreshKeyButtons(); break;
            case View.Confirm: SetHeader("CONFIRM", ""); break;
        }
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        Glitch(0.12f);
    }

    private void SetHeader(string text, string sub)
    {
        title.text = text;
        titleGhostA.text = text;
        titleGhostB.text = text;
        subtitle.text = sub;
    }

    private void Ask(string message, View back, UnityAction onYes)
    {
        confirmText.text = message;
        confirmYes = onYes;
        confirmBack = back;
        Show(View.Confirm);
    }

    // ------------------------------------------------------------------ actions

    private void DoSave(int slot)
    {
        RustLikeSaveData existing;
        if (GameSaveSystem.TryRead(slot, out existing))
        {
            Ask("Overwrite slot " + slot + "?\n<size=60%><alpha=#99>" + existing.location + "  " + existing.savedAt, View.Save, () => SaveNow(slot));
            return;
        }
        SaveNow(slot);
    }

    private void SaveNow(int slot)
    {
        string error;
        if (GameSaveSystem.Save(slot, out error)) ShowToast("GAME SAVED  -  SLOT " + slot);
        else ShowToast(string.IsNullOrEmpty(error) ? "SAVE FAILED" : error.ToUpper());
        Show(View.Save);
    }

    private void DoLoad(int slot)
    {
        Ask("Load slot " + slot + "?\n<size=60%><alpha=#99>Progress since your last save is lost.", View.Load, () => LoadNow(slot));
    }

    private void LoadNow(int slot)
    {
        string error;
        // Load() resets time/audio itself and starts the scene change; the saved state is restored after the scene opens.
        isOpen = false; IsPaused = false;
        disabledBehaviours.Clear();
        if (GameSaveSystem.Load(slot, out error))
        {
            canvasRoot.SetActive(false);
            return;
        }
        // Failed: stay paused.
        isOpen = true; IsPaused = true;
        ShowToast(string.IsNullOrEmpty(error) ? "LOAD FAILED" : error.ToUpper());
        Show(View.Load);
    }

    private void GoMainMenu()
    {
        if (!Application.CanStreamedLevelBeLoaded(mainMenuScene))
        {
            Debug.LogError("PauseMenu: scene '" + mainMenuScene + "' can't be loaded. Add it to File > Build Profiles > Scene List.", this);
            ShowToast("MAIN MENU SCENE NOT IN BUILD LIST");
            Show(View.Main);
            return;
        }
        isOpen = false; IsPaused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        disabledBehaviours.Clear();
        canvasRoot.SetActive(false);
        LoadingScreen.Load(mainMenuScene);
    }

    private void QuitGame()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ShowToast(string text)
    {
        toast.text = text;
        toastUntil = Time.unscaledTime + 2.4f;
        Glitch(0.1f);
    }

    private void Glitch(float seconds)
    {
        glitchUntil = Mathf.Max(glitchUntil, Time.unscaledTime + seconds);
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null || audioSrc == null) return;
        audioSrc.PlayOneShot(clip, volume * GameAudioSettings.Sfx);
    }

    private void OnButtonHover(PauseMenuButton b)
    {
        PlaySound(hoverSound, 1f);
    }

    // ------------------------------------------------------------------ slots

    private void RefreshSlots()
    {
        bool saving = current == View.Save;
        for (int i = 1; i <= GameSaveSystem.SlotCount; i++)
        {
            RustLikeSaveData d;
            bool has = GameSaveSystem.TryRead(i, out d);
            string text;
            // "(XP2-010) - 00:04:27 - Score 1200"
            string place = !string.IsNullOrEmpty(d?.shipPlanet) ? d.shipPlanet : d?.scene;
            text = has ? "(" + place + ") - " + RunTimer.Format(d.runTime) + " - Score " + d.score : "Empty";
            slotButtons[i].SetLabel(text);
            slotButtons[i].button.interactable = saving || has;
            // Delete only shows when this slot actually has a save. No Inspector fields involved.
            if (deleteButtons[i] != null)
            {
                deleteButtons[i].gameObject.SetActive(has);
                deleteButtons[i].button.interactable = has;
            }
        }
    }

    private void OnSlotClicked(int slot)
    {
        if (current == View.Save) DoSave(slot);
        else if (current == View.Load) DoLoad(slot);
    }

    private void DoDelete(int slot)
    {
        RustLikeSaveData existing;
        string detail = GameSaveSystem.TryRead(slot, out existing)
            ? "\n<size=60%><alpha=#99>" + existing.location + "  " + existing.savedAt
            : "";
        View back = current;   // Save or Load, so Yes/No return to the same list
        Ask("Delete save slot " + slot + "?" + detail, back, () => DeleteNow(slot, back));
    }

    private void DeleteNow(int slot, View back)
    {
        GameSaveSystem.Delete(slot);
        Show(back);     // refreshes the slot list
        ShowToast("SAVE DELETED  -  SLOT " + slot);
    }

    // ------------------------------------------------------------------ hologram animation

    private static float Smooth(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.00001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }

    private void AnimateHologram()
    {
        float now = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;
        Color tint = hologramTint;

        // open: a line expands sideways, then opens up, flickering while it boots
        float openK = Mathf.Clamp01((now - openTime) / Mathf.Max(0.05f, openDuration));
        float sx = Mathf.Lerp(0.05f, 1f, Smooth(0f, 0.35f, openK));
        float sy = Mathf.Lerp(0.012f, 1f, 1f - Mathf.Pow(1f - Smooth(0.3f, 1f, openK), 3f));
        float alpha = 1f;
        if (openK < 1f)
        {
            float strobe = Mathf.PerlinNoise(now * 60f, 2.1f) > 0.35f ? 1f : 0.25f;
            alpha = strobe * Smooth(0f, 0.5f, openK);
        }

        if (closing)
        {
            float ck = Mathf.Clamp01((now - closeTime) / 0.16f);
            sy = Mathf.Min(sy, Mathf.Lerp(1f, 0.012f, Smooth(0f, 1f, ck)));
            sx = Mathf.Min(sx, Mathf.Lerp(1f, 0.4f, Smooth(0.5f, 1f, ck)));
            alpha *= 1f - ck;
            if (ck >= 1f)
            {
                canvasRoot.SetActive(false);
                closing = false;
                return;
            }
        }
        holo.localScale = new Vector3(sx, sy, 1f);
        masterGroup.alpha = closing ? Mathf.Clamp01(alpha) : 1f;

        // steady flicker (+ rare brown-outs)
        float fl = 1f - flicker * Mathf.PerlinNoise(now * 22f, 0.5f);
        if (Mathf.PerlinNoise(now * 3.1f, 7.7f) > 0.93f) fl *= 0.55f;
        holoGroup.alpha = Mathf.Clamp01(fl * (closing ? 1f : alpha));

        // glitches
        if (now >= nextGlitch)
        {
            Glitch(glitchDuration);
            nextGlitch = now + Random.Range(glitchInterval.x, glitchInterval.y);
        }
        bool glitching = now < glitchUntil;
        if (glitching && now >= nextGlitchStep)
        {
            nextGlitchStep = now + 0.03f;
            float px = glitchPixels;
            content.anchoredPosition = new Vector2(Random.Range(-px, px), Random.Range(-px, px) * 0.2f);
            titleGhostA.rectTransform.anchoredPosition = new Vector2(Random.Range(-1.5f, 0f) * px, 0f);
            titleGhostB.rectTransform.anchoredPosition = new Vector2(Random.Range(0f, 1.5f) * px, 0f);
        }
        else if (!glitching)
        {
            content.anchoredPosition = Vector2.zero;
            // the ghost copies of the title sit almost on top of it, with a tiny constant offset
            titleGhostA.rectTransform.anchoredPosition = new Vector2(-2f, 0f);
            titleGhostB.rectTransform.anchoredPosition = new Vector2(2f, 0f);
        }
        float ghostAlpha = glitching ? 0.55f : 0.16f;
        titleGhostA.color = new Color(1f, 0.25f, 0.1f, ghostAlpha);
        titleGhostB.color = new Color(1f, 0.9f, 0.55f, ghostAlpha);

        // edge glow, frame colour, scanlines, noise
        float pulse = 0.8f + 0.2f * Mathf.Sin(now * 2.5f);
        glowImg.color = new Color(tint.r, tint.g, tint.b, edgeGlow * pulse * (glitching ? 1.4f : 1f));
        fillImg.color = new Color(Mathf.Lerp(0.02f, tint.r, 0.10f), Mathf.Lerp(0.02f, tint.g, 0.10f), Mathf.Lerp(0.02f, tint.b, 0.10f), panelOpacity);

        scanScroll = Mathf.Repeat(scanScroll + dt * scanlineScroll / Mathf.Max(1, scanlinePeriod), 1f);
        scanRaw.uvRect = new Rect(0f, scanScroll, 1f, panelSize.y / Mathf.Max(1, scanlinePeriod));
        scanRaw.color = new Color(tint.r, tint.g, tint.b, scanlineOpacity);

        if (now >= nextNoise)
        {
            nextNoise = now + 0.06f;
            noiseRaw.uvRect = new Rect(Random.value, Random.value, panelSize.x / 128f, panelSize.y / 128f);
        }
        noiseRaw.color = new Color(tint.r, tint.g, tint.b, noiseOpacity * (glitching ? 3f : 1f));

        // scan sweep: once while booting, then now and then
        if (now >= nextSweep)
        {
            sweepStart = now;
            sweepDuration = Random.Range(1.1f, 1.8f);
            nextSweep = now + sweepInterval + sweepDuration;
        }
        float sk = (now - sweepStart) / Mathf.Max(0.1f, sweepDuration);
        if (sk >= 0f && sk <= 1f)
        {
            float top = panelSize.y * 0.5f + 90f, bottom = -panelSize.y * 0.5f - 90f;
            sweep.anchoredPosition = new Vector2(0f, Mathf.Lerp(top, bottom, sk));
            sweepImg.color = new Color(tint.r, tint.g, tint.b, sweepOpacity);
        }
        else sweepImg.color = new Color(tint.r, tint.g, tint.b, 0f);

        if (logoImg != null)
        {
            float lg = logoOpacity * (0.7f + 0.3f * Mathf.PerlinNoise(now * 9f, 4.2f)) * (glitching ? 0.5f : 1f);
            logoImg.color = new Color(1f, 1f, 1f, lg * Smooth(0.2f, 1f, openK) * (closing ? 0f : 1f));
        }

        // toast
        if (toast != null)
        {
            float remain = toastUntil - now;
            float a = Mathf.Clamp01(remain / 0.6f);
            toast.color = new Color(orange.r, orange.g, orange.b, a);
        }
    }

    // ------------------------------------------------------------------ building the UI

    private void BuildUI()
    {
        if (built) return;
        built = true;

        if (font == null) font = FindFont();
        roundedSprite = MakeRoundedSprite(32, 9f);
        glowSprite = MakeGlowSprite();
        scanTex = MakeScanTexture(Mathf.Max(2, scanlinePeriod));
        noiseTex = MakeNoiseTexture(128);
        sweepTex = MakeSweepTexture();

        // canvas (same scaler as the Main Menu: 1920 x 1080, match 0.5)
        canvasRoot = new GameObject("PauseMenu_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        canvasRoot.transform.SetParent(transform, false);
        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        masterGroup = canvasRoot.GetComponent<CanvasGroup>();

        audioSrc = canvasRoot.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0f;
        audioSrc.ignoreListenerPause = true;   // UI sounds still play while the game's audio is paused

        RectTransform root = (RectTransform)canvasRoot.transform;

        // dim the game behind the menu (also swallows clicks)
        dimImg = NewImage("Dim", root, new Color(0f, 0f, 0f, dimScreen), null, true);
        Stretch(dimImg.rectTransform, 0f);
        if (showMenuBackground && backgroundSprite != null)
        {
            Image bg = NewImage("Background", root, new Color(1f, 1f, 1f, 0.9f), backgroundSprite, false);
            Center(bg.rectTransform, Vector2.zero, new Vector2(1920f, 1080f));
        }
        if (showLogo && logoSprite != null)
        {
            logoImg = NewImage("Logo", root, new Color(1f, 1f, 1f, 0f), logoSprite, false);
            Center(logoImg.rectTransform, new Vector2(560f, 0f), new Vector2(640f, 640f));
            logoImg.preserveAspect = true;
        }

        // the hologram panel
        holo = NewRect("Hologram", root);
        Center(holo, panelOffset, panelSize);
        holoGroup = holo.gameObject.AddComponent<CanvasGroup>();

        glowImg = NewImage("EdgeGlow", holo, new Color(1f, 1f, 1f, 0f), glowSprite, false);
        glowImg.type = Image.Type.Sliced;
        Stretch(glowImg.rectTransform, -38f);

        RectTransform mask = NewRect("Mask", holo);
        Stretch(mask, 0f);
        mask.gameObject.AddComponent<RectMask2D>();

        fillImg = NewImage("Fill", mask, new Color(0.05f, 0.03f, 0.02f, panelOpacity), null, true);
        Stretch(fillImg.rectTransform, 0f);

        scanRaw = NewRaw("Scanlines", mask, scanTex);
        noiseRaw = NewRaw("Noise", mask, noiseTex);

        RectTransform contentRoot = NewRect("Content", mask);
        Stretch(contentRoot, 0f);
        content = contentRoot;

        sweepImg = NewImage("Sweep", mask, new Color(1f, 1f, 1f, 0f), null, false);
        sweepImg.sprite = Sprite.Create(sweepTex, new Rect(0, 0, sweepTex.width, sweepTex.height), new Vector2(0.5f, 0.5f), 100f);
        sweep = sweepImg.rectTransform;
        sweep.anchorMin = new Vector2(0f, 0.5f);
        sweep.anchorMax = new Vector2(1f, 0.5f);
        sweep.pivot = new Vector2(0.5f, 0.5f);
        sweep.sizeDelta = new Vector2(0f, 180f);

        BuildFrame(holo);
        BuildHeader(content);
        BuildMainView(content);
        BuildSlotsView(content);
        BuildSettingsView(content);
        BuildControlsView(content);
        BuildConfirmView(content);

        // toast
        toast = NewText(content, "Toast", "", 38f, TextAlignmentOptions.Center, new Color(orange.r, orange.g, orange.b, 0f));
        Center(toast.rectTransform, new Vector2(0f, -392f), new Vector2(760f, 50f));
    }

    private void BuildFrame(RectTransform parent)
    {
        Color line = new Color(hologramTint.r, hologramTint.g, hologramTint.b, 0.85f);
        Color bright = new Color(1f, 0.82f, 0.5f, 1f);
        float w = panelSize.x, h = panelSize.y;

        Edge(parent, "Top", new Vector2(0f, h * 0.5f), new Vector2(w, 2f), line);
        Edge(parent, "Bottom", new Vector2(0f, -h * 0.5f), new Vector2(w, 2f), line);
        Edge(parent, "Left", new Vector2(-w * 0.5f, 0f), new Vector2(2f, h), line);
        Edge(parent, "Right", new Vector2(w * 0.5f, 0f), new Vector2(2f, h), line);

        // corner brackets
        float len = 56f, th = 6f;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                Vector2 c = new Vector2(sx * w * 0.5f, sy * h * 0.5f);
                Edge(parent, "CornerH", c - new Vector2(sx * len * 0.5f, 0f), new Vector2(len, th), bright);
                Edge(parent, "CornerV", c - new Vector2(0f, sy * len * 0.5f), new Vector2(th, len), bright);
            }
        }
    }

    private void Edge(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        Image img = NewImage(name, parent, color, null, false);
        Center(img.rectTransform, pos, size);
    }

    private void BuildHeader(RectTransform parent)
    {
        titleGhostA = NewText(parent, "TitleGhostA", "PAUSED", 84f, TextAlignmentOptions.Center, new Color(1f, 0.25f, 0.1f, 0.16f));
        titleGhostB = NewText(parent, "TitleGhostB", "PAUSED", 84f, TextAlignmentOptions.Center, new Color(1f, 0.9f, 0.55f, 0.16f));
        title = NewText(parent, "Title", "PAUSED", 84f, TextAlignmentOptions.Center, orange);
        subtitle = NewText(parent, "Subtitle", "", 26f, TextAlignmentOptions.Center, dimOrange);
        Vector2 pos = new Vector2(0f, 380f), size = new Vector2(760f, 110f);
        Center(titleGhostA.rectTransform, pos, size);
        Center(titleGhostB.rectTransform, pos, size);
        Center(title.rectTransform, pos, size);
        // Kept (the animation still moves them) but hidden unless Title Ghosts is on.
        titleGhostA.gameObject.SetActive(titleGhosts);
        titleGhostB.gameObject.SetActive(titleGhosts);
        Center(subtitle.rectTransform, new Vector2(0f, 318f), new Vector2(760f, 34f));
        Edge(parent, "Divider", new Vector2(0f, 290f), new Vector2(640f, 2f), new Color(orange.r, orange.g, orange.b, 0.5f));
    }

    private RectTransform NewView(RectTransform parent, string name)
    {
        RectTransform v = NewRect(name, parent);
        Stretch(v, 0f);
        return v;
    }

    private void BuildMainView(RectTransform parent)
    {
        viewMain = NewView(parent, "View_Main");
        List<PauseMenuButton> list = new List<PauseMenuButton>();
        navLists[View.Main] = list;

        float y = 200f;
        list.Add(MakeButton(viewMain, "Resume", new Vector2(0f, y), Close)); y -= 100f;
        list.Add(MakeButton(viewMain, "Save Game", new Vector2(0f, y), () => Show(View.Save))); y -= 100f;
        list.Add(MakeButton(viewMain, "Load Game", new Vector2(0f, y), () => Show(View.Load))); y -= 100f;
        if (showSettings) { list.Add(MakeButton(viewMain, "Settings", new Vector2(0f, y), () => Show(View.Settings))); y -= 100f; }
        list.Add(MakeButton(viewMain, "Main Menu", new Vector2(0f, y), () => Ask("Return to the Main Menu?\n<size=60%><alpha=#99>Unsaved progress is lost.", View.Main, GoMainMenu))); y -= 100f;
        if (showQuit) list.Add(MakeButton(viewMain, "Quit", new Vector2(0f, y), () => Ask("Quit the game?\n<size=60%><alpha=#99>Unsaved progress is lost.", View.Main, QuitGame)));
    }

    private void BuildSlotsView(RectTransform parent)
    {
        viewSlots = NewView(parent, "View_Slots");
        List<PauseMenuButton> list = new List<PauseMenuButton>();
        navLists[View.Save] = list;
        navLists[View.Load] = list;

        float y = 170f;
        for (int i = 1; i <= GameSaveSystem.SlotCount; i++)
        {
            int slot = i;
            // Slot on the left, Delete on the right. Delete is hidden later if the slot is empty.
            PauseMenuButton b = MakeButton(viewSlots, "Slot " + i, new Vector2(-80f, y), () => OnSlotClicked(slot), 40f, new Vector2(560f, 120f), false);
            if (b.label != null) { b.label.enableAutoSizing = true; b.label.fontSizeMin = 18f; b.label.fontSizeMax = 36f; b.label.textWrappingMode = TextWrappingModes.NoWrap; }
            slotButtons[i] = b;
            list.Add(b);
            PauseMenuButton del = MakeButton(viewSlots, "Delete", new Vector2(290f, y), () => DoDelete(slot), 36f, new Vector2(180f, 80f), true);
            deleteButtons[i] = del;
            list.Add(del);
            y -= 135f;
        }
        list.Add(MakeButton(viewSlots, "Back", new Vector2(0f, -270f), () => Show(View.Main)));
    }

    private void BuildSettingsView(RectTransform parent)
    {
        viewSettings = NewView(parent, "View_Settings");
        List<PauseMenuButton> list = new List<PauseMenuButton>();
        navLists[View.Settings] = list;

        SliderRow(viewSettings, "Master Volume", GameAudioSettings.Master, GameAudioSettings.SetMaster, 170f);
        SliderRow(viewSettings, "Music Volume", GameAudioSettings.Music, GameAudioSettings.SetMusic, 50f);
        SliderRow(viewSettings, "SFX Volume", GameAudioSettings.Sfx, GameAudioSettings.SetSfx, -70f);
        list.Add(MakeButton(viewSettings, "Controls", new Vector2(0f, -160f), () => Show(View.Controls)));
        list.Add(MakeButton(viewSettings, "Back", new Vector2(0f, -250f), () => Show(View.Main)));
    }

    // Rebindable keys (GameKeys): two columns of "Action  Key" buttons; click one, then press the new key.
    private void BuildControlsView(RectTransform parent)
    {
        viewControls = NewView(parent, "View_Controls");
        List<PauseMenuButton> list = new List<PauseMenuButton>();
        navLists[View.Controls] = list;
        keyButtons.Clear();

        int rows = (GameKeys.Count + 1) / 2;
        for (int i = 0; i < GameKeys.Count; i++)
        {
            GameAction action = (GameAction)i;
            Vector2 pos = new Vector2(i < rows ? -195f : 195f, 215f - (i % rows) * 66f);
            PauseMenuButton b = MakeButton(viewControls, "Key_" + action, pos, () => { GameKeys.BeginCapture(action); RefreshKeyButtons(); },
                                           30f, new Vector2(370f, 64f), false);
            if (b.label != null) { b.label.enableAutoSizing = true; b.label.fontSizeMin = 18f; b.label.fontSizeMax = 30f; } // long key names shrink
            keyButtons.Add(new KeyValuePair<GameAction, PauseMenuButton>(action, b));
            list.Add(b);
        }
        SliderRow(viewControls, "Look Sensitivity", GameKeys.Sensitivity, GameKeys.SetSensitivity, -190f, 2f);
        list.Add(MakeButton(viewControls, "Reset Keys", new Vector2(-195f, -265f), () => { GameKeys.ResetAll(); RefreshKeyButtons(); }, 36f, new Vector2(370f, 64f), true));
        list.Add(MakeButton(viewControls, "Back", new Vector2(195f, -265f), () => Show(View.Settings), 36f, new Vector2(370f, 64f), true));
        RefreshKeyButtons();
    }

    private void RefreshKeyButtons()
    {
        foreach (var kv in keyButtons)
        {
            if (kv.Value == null) continue;
            string key = GameKeys.Capturing == kv.Key ? "<color=#FFFFFF>press a key...</color>" : GameKeys.KeyName(kv.Key);
            kv.Value.SetLabel(GameKeys.ActionName(kv.Key) + "   <color=#FFD180>" + key + "</color>");
        }
    }

    private void BuildConfirmView(RectTransform parent)
    {
        viewConfirm = NewView(parent, "View_Confirm");
        List<PauseMenuButton> list = new List<PauseMenuButton>();
        navLists[View.Confirm] = list;

        confirmText = NewText(viewConfirm, "Message", "", 46f, TextAlignmentOptions.Center, orange);
        confirmText.textWrappingMode = TextWrappingModes.Normal;
        Center(confirmText.rectTransform, new Vector2(0f, 140f), new Vector2(720f, 220f));

        confirmYesButton = MakeButton(viewConfirm, "Yes", new Vector2(0f, -60f), () => { if (confirmYes != null) confirmYes(); });
        list.Add(confirmYesButton);
        list.Add(MakeButton(viewConfirm, "No", new Vector2(0f, -160f), () => Show(confirmBack)));
    }

    // Label (left) | slider | percent (right), side by side without overlapping. max > 1 for sensitivity (100% = normal).
    private void SliderRow(RectTransform parent, string label, float value, System.Action<float> onChange, float y, float max = 1f)
    {
        TMP_Text name = NewText(parent, "Label_" + label, label, 34f, TextAlignmentOptions.Left, orange);
        Place(name.rectTransform, new Vector2(-370f, y), new Vector2(270f, 50f), new Vector2(0f, 0.5f));
        name.enableAutoSizing = true; name.fontSizeMin = 18f; name.fontSizeMax = 34f;
        TMP_Text percent = NewText(parent, "Percent_" + label, Mathf.RoundToInt(value * 100f) + "%", 34f, TextAlignmentOptions.Right, orange);
        Place(percent.rectTransform, new Vector2(370f, y), new Vector2(110f, 50f), new Vector2(1f, 0.5f));

        Slider slider = MakeSlider(parent, new Vector2(60f, y), new Vector2(290f, 26f)); // spans -85..205
        if (max > 1f) { slider.minValue = 0.1f; slider.maxValue = max; }
        slider.SetValueWithoutNotify(value);
        slider.onValueChanged.AddListener(v =>
        {
            onChange(v);
            percent.text = Mathf.RoundToInt(v * 100f) + "%";
        });
    }

    private Slider MakeSlider(RectTransform parent, Vector2 pos, Vector2 size)
    {
        RectTransform root = NewRect("Slider", parent);
        Center(root, pos, size);
        Slider slider = root.gameObject.AddComponent<Slider>();

        Image border = NewImage("Border", root, dimOrange, roundedSprite, false);
        border.type = Image.Type.Sliced; Stretch(border.rectTransform, -3f);
        Image track = NewImage("Background", root, trackColor, roundedSprite, true);
        track.type = Image.Type.Sliced; Stretch(track.rectTransform, 0f);

        RectTransform fillArea = NewRect("Fill Area", root); Stretch(fillArea, -5f);
        Image fill = NewImage("Fill", fillArea, orange, roundedSprite, false);
        fill.type = Image.Type.Sliced; Stretch(fill.rectTransform, 0f);

        RectTransform handleArea = NewRect("Handle Slide Area", root); Stretch(handleArea, 0f);
        handleArea.offsetMin = new Vector2(10f, 0f); handleArea.offsetMax = new Vector2(-10f, 0f);
        Image handle = NewImage("Handle", handleArea, Color.white, roundedSprite, true);
        handle.type = Image.Type.Sliced; Stretch(handle.rectTransform, 0f);
        handle.rectTransform.sizeDelta = new Vector2(20f, 18f);

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f; slider.maxValue = 1f;

        ColorBlock colors = slider.colors;
        colors.normalColor = orange;
        colors.highlightedColor = Color.Lerp(orange, Color.white, 0.35f);
        colors.pressedColor = Color.Lerp(orange, Color.white, 0.6f);
        colors.selectedColor = Color.Lerp(orange, Color.white, 0.2f);
        colors.colorMultiplier = 1f;
        slider.colors = colors;
        Navigation nav = slider.navigation; nav.mode = Navigation.Mode.None; slider.navigation = nav;
        return slider;
    }

    private PauseMenuButton MakeButton(RectTransform parent, string label, Vector2 pos, UnityAction onClick)
    {
        return MakeButton(parent, label, pos, onClick, 48f, new Vector2(640f, 76f), true);
    }

    // Text-only button like the Main Menu's: orange 48pt text, tinted by the button's colour block, "[ Label ]" on hover.
    private PauseMenuButton MakeButton(RectTransform parent, string label, Vector2 pos, UnityAction onClick, float fontSize, Vector2 size, bool brackets)
    {
        RectTransform rt = NewRect(label, parent);
        Center(rt, pos, size);
        Image hit = rt.gameObject.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0f);   // invisible but clickable
        hit.raycastTarget = true;

        Image glow = NewImage("Glow", rt, new Color(1f, 0.5372549f, 0f, 0f), null, false);
        Stretch(glow.rectTransform, 0f);
        Image accent = NewImage("Accent", rt, new Color(1f, 0.5372549f, 0f, 0f), null, false);
        accent.rectTransform.anchorMin = new Vector2(0f, 0f);
        accent.rectTransform.anchorMax = new Vector2(0f, 1f);
        accent.rectTransform.pivot = new Vector2(0f, 0.5f);
        accent.rectTransform.sizeDelta = new Vector2(5f, 0f);
        accent.rectTransform.anchoredPosition = Vector2.zero;

        TMP_Text text = NewText(rt, "Text (TMP)", label, fontSize, TextAlignmentOptions.Center, orange);
        Stretch(text.rectTransform, 0f);

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = text;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock c = button.colors;           // same colour block as the Main Menu buttons
        c.normalColor = new Color(1f, 0.7977248f, 0.6179246f, 1f);
        c.highlightedColor = Color.white;
        c.pressedColor = new Color(1f, 0.94862485f, 0.8820755f, 1f);
        c.selectedColor = new Color(0.9607843f, 0.9607843f, 0.9607843f, 1f);
        c.disabledColor = new Color(0.78431374f, 0.78431374f, 0.78431374f, 0.5019608f);
        c.colorMultiplier = 1f;
        c.fadeDuration = 0.1f;
        button.colors = c;
        Navigation nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
        button.onClick.AddListener(() => PlaySound(clickSound, 1f));
        button.onClick.AddListener(onClick);

        PauseMenuButton pm = rt.gameObject.AddComponent<PauseMenuButton>();
        pm.label = text;
        pm.glow = glow;
        pm.accent = accent;
        pm.button = button;
        pm.usePrefix = brackets;
        pm.glowColor = new Color(hologramTint.r, hologramTint.g, hologramTint.b, 0.20f);
        pm.jitterPixels = buttonJitter;
        pm.Hovered = OnButtonHover;
        pm.SetLabel(label);
        return pm;
    }

    // ------------------------------------------------------------------ ui helpers

    private static RectTransform NewRect(string name, Transform parent)
    {
        RectTransform r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        return r;
    }

    private static void Center(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size;
        r.anchoredPosition = pos;
    }

    private static void Place(RectTransform r, Vector2 pos, Vector2 size, Vector2 pivot)
    {
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = pivot;
        r.sizeDelta = size;
        r.anchoredPosition = pos;
    }

    // Fill the parent, inset by 'inset' (negative grows outward).
    private static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }

    private static Image NewImage(string name, Transform parent, Color color, Sprite sprite, bool raycast)
    {
        RectTransform r = NewRect(name, parent);
        Image img = r.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    private static RawImage NewRaw(string name, Transform parent, Texture tex)
    {
        RectTransform r = NewRect(name, parent);
        Stretch(r, 0f);
        RawImage raw = r.gameObject.AddComponent<RawImage>();
        raw.texture = tex;
        raw.raycastTarget = false;
        return raw;
    }

    private TMP_Text NewText(Transform parent, string name, string content, float size, TextAlignmentOptions align, Color color)
    {
        RectTransform r = NewRect(name, parent);
        TextMeshProUGUI t = r.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.raycastTarget = false;
        return t;
    }

    private static TMP_FontAsset FindFont()
    {
        TMP_FontAsset[] all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].name.Contains("Lazenby")) return all[i];
        return null; // TMP default
    }

    // ------------------------------------------------------------------ generated art (no assets needed)

    private static Sprite MakeRoundedSprite(int size, float radius)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
            }
        }
        tex.Apply();
        float border = radius + 1f;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }

    // Soft glow that is brightest at the inner border and fades outward (9-sliced, so it fits any panel size).
    private static Sprite MakeGlowSprite()
    {
        const int size = 64;
        const float border = 24f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                float a = edge < border ? Mathf.Pow(edge / border, 2.2f) : 0.6f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }

    private static Texture2D MakeScanTexture(int period)
    {
        Texture2D t = new Texture2D(2, period, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Point;
        for (int y = 0; y < period; y++)
            for (int x = 0; x < 2; x++)
                t.SetPixel(x, y, new Color(1f, 1f, 1f, y == 0 ? 1f : 0f));
        t.Apply();
        return t;
    }

    private static Texture2D MakeNoiseTexture(int size)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Point;
        Color32[] px = new Color32[size * size];
        System.Random rng = new System.Random(77);
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)rng.Next(0, 256));
        t.SetPixels32(px);
        t.Apply();
        return t;
    }

    private static Texture2D MakeSweepTexture()
    {
        const int h = 64;
        Texture2D t = new Texture2D(2, h, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < h; y++)
        {
            float s = Mathf.Sin(Mathf.PI * (y + 0.5f) / h);
            float a = s * s * s;
            for (int x = 0; x < 2; x++) t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        t.Apply();
        return t;
    }
}
