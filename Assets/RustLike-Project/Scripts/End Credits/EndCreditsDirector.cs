// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The ending of RustLike. Starts by itself (no setup needed) and lives for the whole game.
///
///  - When the score (EnemyStats.currentScore, the TEAM score in multiplayer) reaches 'Score To Complete',
///    a hologram banner appears at the top of the screen: MISSION COMPLETE / return to the ship.
///    It stays on the planet, in the dungeon and in the Hub until someone boards. Nothing launches by itself.
///  - Board the planet rocket as usual (ReturnToShip). The ship takes off like always, but instead of the
///    flight back to orbit the end credits roll (EndCreditsSequence), then Thanks for Playing, then the Main Menu.
///  - Multiplayer: when a teammate boards after the score is reached, everyone else gets the ending too
///    (they watch the rocket leave if they are on that planet, otherwise the screen fades into the credits).
///
/// Change the score: add this component to any object in a scene (e.g. the Main Menu or the Hub) and set
/// 'Score To Complete'. The values of the last scene copy that loaded are used. With no copy, 5000 is used.
/// Everything lives in the EndCredits folder; no other script needs to change.
/// </summary>
[DisallowMultipleComponent]
public class EndCreditsDirector : MonoBehaviour
{
    [Header("Mission Complete")]
    [Tooltip("Score that completes the mission (in multiplayer this is the team score).")]
    [SerializeField, Min(1)] private int scoreToComplete = 5000;
    [Tooltip("Big line of the on-screen banner.")]
    [SerializeField] private string promptTitle = "MISSION COMPLETE";
    [Tooltip("Second line on a planet or in the dungeon.")]
    [SerializeField] private string promptReturn = "return to the ship";
    [Tooltip("Second line in the Hub (you are on the orbiting starship, so you have to land and board the surface rocket).")]
    [SerializeField] private string promptHub = "land on the planet and board the ship";
    [Tooltip("Show the score on the banner.")]
    [SerializeField] private bool showScoreOnPrompt = true;
    [Tooltip("Show how far away the ship is (only on the planet that has the rocket).")]
    [SerializeField] private bool showDistanceToShip = true;

    [Header("Scenes")]
    [Tooltip("Name of the Hub scene (same as ReturnToShip's Hub Scene Name).")]
    [SerializeField] private string hubSceneName = "Hub";
    [Tooltip("Scene loaded after Thanks for Playing (must be in Build Profiles > Scene List).")]
    [SerializeField] private string mainMenuScene = "Main Menu";

    [Header("Credits")]
    [Tooltip("Seconds each credits card (role) stays on screen.")]
    [SerializeField, Range(2.5f, 10f)] private float cardSeconds = 4.5f;
    [Tooltip("Seconds each photo stays on screen (at least).")]
    [SerializeField, Range(2f, 10f)] private float photoSeconds = 4f;
    [Tooltip("Seconds the Thanks for Playing card stays before the Main Menu loads.")]
    [SerializeField, Range(2f, 15f)] private float thanksSeconds = 6f;
    [Tooltip("Let the player skip to Thanks for Playing with any key or Esc.")]
    [SerializeField] private bool allowSkip = true;
    [Tooltip("Seconds before skipping is allowed (so a key held from gameplay doesn't skip at once).")]
    [SerializeField, Range(0f, 10f)] private float skipDelaySeconds = 2f;
    [Tooltip("Optional music for the credits. Empty = the game's own audio keeps playing.")]
    [SerializeField] private AudioClip creditsMusic;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.8f;

    [Header("Multiplayer")]
    [Tooltip("When a teammate boards the rocket after the score is reached, play the ending for everyone.")]
    [SerializeField] private bool endForWholeTeam = true;
    [Tooltip("If you are on the same planet, watch the rocket take off before the credits.")]
    [SerializeField] private bool watchTeammateRocket = true;

    // ------------------------------------------------------------------ settings read by EndCreditsSequence

    public int ScoreToComplete => Mathf.Max(1, scoreToComplete);
    public string MainMenuScene => mainMenuScene;
    public float CardSeconds => cardSeconds;
    public float PhotoSeconds => photoSeconds;
    public float ThanksSeconds => thanksSeconds;
    public bool AllowSkip => allowSkip;
    public float SkipDelaySeconds => skipDelaySeconds;
    public AudioClip CreditsMusic => creditsMusic;
    public float MusicVolume => musicVolume;

    /// <summary>The one running director (made automatically).</summary>
    public static EndCreditsDirector Instance => runner;
    /// <summary>True from the moment the ending starts until the Main Menu has loaded.</summary>
    public static bool EndingRunning => runner != null && runner.endingRunning;
    /// <summary>True when the score has reached the target (outside menu scenes).</summary>
    public static bool MissionComplete => runner != null && runner.ScoreMet;

    /// <summary>The menu font (LazenbyCompLiquid SDF), remembered once found so it stays loaded for the credits.</summary>
    public static TMP_FontAsset Font { get; private set; }

    // ------------------------------------------------------------------ state

    private static EndCreditsDirector runner;
    private static bool spawning;

    private bool isRunner;
    private bool announced;
    private bool endingPending;   // our own rocket is taking off with the score met
    private bool endingRunning;
    private int lastScore;
    private int ourBegins;        // ShipCinematics.Begin() calls we owe an End() for

    private string sceneName = "";
    private ReturnToShip rocketScript;
    private bool sceneIsHub;
    private readonly Dictionary<int, string> lastRemoteScene = new Dictionary<int, string>();
    private string boardedName;

    private EndCreditsSequence sequence;

    // banner
    private Transform bannerCanvas;
    private HoloPanel bannerPanel;
    private TextMeshProUGUI bannerTitle, bannerSub;
    private string bannerTitleText, bannerSubText;

    private bool ScoreMet => EnemyStats.currentScore >= ScoreToComplete;

    // ------------------------------------------------------------------ boot

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        runner = null;
        spawning = false;
        Font = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() => EnsureRunner();

    private static void EnsureRunner()
    {
        if (runner != null) return;
        spawning = true;
        GameObject go = new GameObject("End Credits Director");
        DontDestroyOnLoad(go);
        go.AddComponent<EndCreditsDirector>();
        spawning = false;
    }

    private void Awake()
    {
        if (spawning)
        {
            runner = this;
            isRunner = true;
            return;
        }

        // A copy you added in a scene: its Inspector values drive the (always running) director, then it rests.
        EnsureRunner();
        runner.CopySettings(this);
        enabled = false;
    }

    private void OnValidate()
    {
        // Tweaking the scene copy during Play mode updates the running director.
        if (Application.isPlaying && !isRunner && runner != null && runner != this) runner.CopySettings(this);
    }

    private void CopySettings(EndCreditsDirector from)
    {
        if (from == null || from == this) return;
        scoreToComplete = from.scoreToComplete;
        promptTitle = from.promptTitle;
        promptReturn = from.promptReturn;
        promptHub = from.promptHub;
        showScoreOnPrompt = from.showScoreOnPrompt;
        showDistanceToShip = from.showDistanceToShip;
        hubSceneName = from.hubSceneName;
        mainMenuScene = from.mainMenuScene;
        cardSeconds = from.cardSeconds;
        photoSeconds = from.photoSeconds;
        thanksSeconds = from.thanksSeconds;
        allowSkip = from.allowSkip;
        skipDelaySeconds = from.skipDelaySeconds;
        creditsMusic = from.creditsMusic;
        musicVolume = from.musicVolume;
        endForWholeTeam = from.endForWholeTeam;
        watchTeammateRocket = from.watchTeammateRocket;
        bannerTitleText = bannerSubText = null; // redraw the banner with the new text
    }

    private void OnEnable()
    {
        if (!isRunner) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        if (isRunner) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (runner == this) runner = null;
    }

    /// <summary>Forget this run (new game, back at the Main Menu).</summary>
    private void ResetRun()
    {
        announced = false;
        endingPending = false;
        boardedName = null;
        lastRemoteScene.Clear();
    }

    // ------------------------------------------------------------------ scene loads

    // Runs after the new scene's Awake but BEFORE its Start, so LandLaunchScript.Start never sees ArrivingFromSurface.
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!isRunner || mode != LoadSceneMode.Single) return;

        sceneName = scene.name;
        rocketScript = FindAnyObjectByType<ReturnToShip>();
        sceneIsHub = scene.name == hubSceneName || FindAnyObjectByType<LandLaunchScript>() != null;
        if (Font == null) Font = HoloPanel.FindFont();
        bannerTitleText = bannerSubText = null;

        if (scene.name == mainMenuScene)
        {
            if (!endingRunning) ResetRun(); // (at the end of the credits the sequence finishes up itself)
            return;
        }

        if (endingRunning)
        {
            // Credits are already rolling (e.g. a teammate boarded and then our own scene changed): keep them up.
            ShipState.ArrivingFromSurface = false;
            HoldPlayer();
            return;
        }
        if (GameSaveSystem.IsBlockedScene(scene.name)) return;

        if (endingPending || (ScoreMet && ShipState.ArrivingFromSurface))
        {
            ShipState.ArrivingFromSurface = false; // no climb back to orbit: the credits take over
            StartEnding(fadeFromScene: false, watchRocket: null);
            return;
        }

        if (ScoreMet && sceneIsHub)
            ShipState.Flash(Plain(promptTitle).ToUpperInvariant() + " - " + Plain(promptHub).ToUpperInvariant(), 5f);
    }

    // ------------------------------------------------------------------ every frame

    private void Update()
    {
        if (!isRunner) return;

        string scene = SceneManager.GetActiveScene().name;
        if (scene != sceneName)
        {
            sceneName = scene;
            rocketScript = FindAnyObjectByType<ReturnToShip>();
            sceneIsHub = scene == hubSceneName || FindAnyObjectByType<LandLaunchScript>() != null;
        }
        if (Font == null && Time.frameCount % 30 == 0) Font = HoloPanel.FindFont();

        int score = EnemyStats.currentScore;
        if (score <= 0 && lastScore > 0 && !endingRunning) ResetRun(); // new run (Solo Play / MP launch)
        lastScore = score;

        bool teammateBoarded = TrackTeammates();

        if (endingRunning)
        {
            HideBanner();
            // Scene loads reset ShipCinematics; keep it "playing" so the pause menu stays shut and nobody gets hurt.
            if (!ShipCinematics.IsPlaying && scene != mainMenuScene) { ShipCinematics.Begin(); ourBegins++; }
            return;
        }

        if (scene == mainMenuScene || GameSaveSystem.IsBlockedScene(scene) || !ScoreMet)
        {
            HideBanner();
            return;
        }

        if (!announced)
        {
            announced = true;
            Debug.Log($"EndCredits: mission complete (score {score} / {ScoreToComplete}). Board the ship to roll the credits.");
            if (sceneIsHub) ShipState.Flash(Plain(promptTitle).ToUpperInvariant() + " - " + Plain(promptHub).ToUpperInvariant(), 5f);
        }

        // Our own take-off: ReturnToShip is launching while the score is met. Its Hub load starts the credits.
        if (rocketScript != null && ShipCinematics.IsPlaying && GetField(rocketScript, "launching", true))
            endingPending = true;

        if (teammateBoarded && endForWholeTeam && !endingPending)
        {
            ReturnToShip watch = watchTeammateRocket && rocketScript != null && rocketScript.isActiveAndEnabled ? rocketScript : null;
            StartEnding(fadeFromScene: true, watchRocket: watch);
            return;
        }

        UpdateBanner();
    }

    // Multiplayer: a teammate whose scene changes to the Hub (from a planet) just boarded the rocket.
    private bool TrackTeammates()
    {
        if (!MultiplayerSession.InGame)
        {
            if (lastRemoteScene.Count > 0) lastRemoteScene.Clear();
            return false;
        }

        bool boarded = false;
        int me = MultiplayerSession.LocalId;
        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (p == null || p.Id == me || !p.HasState) continue;
            string now = p.Scene ?? "";
            if (lastRemoteScene.TryGetValue(p.Id, out string before) && before != now &&
                now == hubSceneName && !string.IsNullOrEmpty(before) && before != hubSceneName &&
                before != mainMenuScene && !GameSaveSystem.IsBlockedScene(before))
            {
                boarded = true;
                boardedName = p.Name;
            }
            lastRemoteScene[p.Id] = now;
        }
        return boarded && ScoreMet;
    }

    // ------------------------------------------------------------------ the ending

    private void StartEnding(bool fadeFromScene, ReturnToShip watchRocket)
    {
        if (endingRunning) return;
        endingRunning = true;
        endingPending = false;
        HideBanner();

        // Nothing may pause or hurt us from here on.
        PauseMenu pause = FindAnyObjectByType<PauseMenu>();
        if (pause != null && PauseMenu.IsPaused) pause.Close();
        if (Time.timeScale <= 0f) Time.timeScale = 1f;
        ShipCinematics.Begin();
        ourBegins++;
        HoldPlayer();

        bool team = MultiplayerSession.InGame;
        string intro = !string.IsNullOrEmpty(boardedName) && fadeFromScene ? boardedName + " is aboard" : null;
        Debug.Log("EndCredits: rolling the credits" + (intro != null ? $" ({intro})" : "") + ".");

        if (watchRocket != null)
        {
            StartCoroutine(WatchTeammateLaunch(watchRocket, team, intro));
            return;
        }
        sequence = EndCreditsSequence.Play(this, fadeFromScene, 0f, EnemyStats.currentScore, team, intro);
    }

    // Freeze whoever is the player in the current scene (input, gun, physics) and lock the cursor.
    private static void HoldPlayer()
    {
        Transform player = ShipCinematics.FindPlayer();
        if (player != null) ShipCinematics.FreezePlayer(player, null, true);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // Same shot as ReturnToShip (rocket accelerates up, camera follows it) but without loading the Hub.
    private IEnumerator WatchTeammateLaunch(ReturnToShip rts, bool team, string intro)
    {
        Transform rocket = GetField<Transform>(rts, "rocket", null);
        if (rocket == null) rocket = rts.transform;
        float seconds = Mathf.Max(1.5f, GetField(rts, "takeOffSeconds", 4f));
        float height = GetField(rts, "takeOffHeight", 120f);
        rts.enabled = false; // its countdown must not launch us into the Hub

        Transform player = ShipCinematics.FindPlayer();
        Camera cam = ShipCinematics.FindPlayerCamera(player);
        ShipCinematics.CameraHandle handle = ShipCinematics.TakeCamera(cam);

        Vector3 up = PlanetUp(rocket.position);
        Vector3 start = rocket.position;
        Vector3 watchFrom = handle != null && handle.Camera != null ? handle.Camera.transform.position : start;

        sequence = EndCreditsSequence.Play(this, true, Mathf.Max(0f, seconds - 1.25f), EnemyStats.currentScore, team, intro);

        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            if (rocket == null) yield break;
            float u = t / seconds;
            rocket.position = start + up * (height * u * u);
            if (handle != null && handle.Camera != null)
            {
                Vector3 look = rocket.position - watchFrom;
                if (look.sqrMagnitude > 0.001f)
                    handle.SetPose(new Pose(watchFrom, Quaternion.LookRotation(look, up)), 8f);
            }
            yield return null;
        }
        // The camera stays put under the credits; the Main Menu load cleans everything up.
    }

    /// <summary>Called by EndCreditsSequence right before it loads the Main Menu.</summary>
    public void PrepareLeave()
    {
        for (; ourBegins > 0; ourBegins--) ShipCinematics.End();
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>Called by EndCreditsSequence once the Main Menu is showing.</summary>
    public void EndingFinished()
    {
        endingRunning = false;
        sequence = null;
        for (; ourBegins > 0; ourBegins--) ShipCinematics.End();
        ResetRun();
    }

    // ------------------------------------------------------------------ banner

    private void UpdateBanner()
    {
        bool hide = ShipCinematics.IsPlaying || PauseMenu.IsPaused ||
                    (rocketScript != null && rocketScript.isActiveAndEnabled && GetField(rocketScript, "timer", 0f) > 0f); // boarding countdown is showing
        if (hide) { HideBanner(); return; }

        string sub = sceneIsHub ? promptHub : promptReturn;
        if (showDistanceToShip && rocketScript != null && !sceneIsHub)
        {
            Transform player = ShipCinematics.FindPlayer();
            Transform rocket = GetField<Transform>(rocketScript, "rocket", null);
            if (rocket == null) rocket = rocketScript.transform;
            if (player != null) sub += $"  <color=#FFD180>{Mathf.RoundToInt(Vector3.Distance(player.position, rocket.position))}m</color>";
        }
        if (showScoreOnPrompt)
            sub += $"   <alpha=#80>|</alpha>   <size=80%>{(MultiplayerSession.InGame ? "TEAM SCORE" : "SCORE")} {EnemyStats.currentScore:N0}</size>";

        ShowBanner(promptTitle, sub);
    }

    private void ShowBanner(string title, string sub)
    {
        if (bannerCanvas == null)
        {
            bannerCanvas = HoloPanel.CreateCanvas(transform, "EndCredits_Banner", 250); // below toasts, prompts and the pause menu
            bannerPanel = null;
        }
        if (bannerPanel == null)
        {
            bannerPanel = HoloPanel.Create(bannerCanvas, "MissionComplete", new Vector2(900f, 100f));
            RectTransform r = bannerPanel.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, -120f); // below the run timer (top center)
            bannerPanel.edgeGlow = 0.45f;

            bannerTitle = HoloPanel.NewText(bannerPanel.Content, "Title", "", 40f, HoloPanel.Orange, Font);
            bannerTitle.characterSpacing = 12f;
            Place(bannerTitle.rectTransform, new Vector2(0f, 17f), new Vector2(860f, 50f));
            bannerSub = HoloPanel.NewText(bannerPanel.Content, "Sub", "", 24f, HoloPanel.Bright, Font);
            Place(bannerSub.rectTransform, new Vector2(0f, -24f), new Vector2(860f, 34f));
            bannerSub.enableAutoSizing = true;
            bannerSub.fontSizeMin = 14f;
            bannerSub.fontSizeMax = 24f;
            bannerTitleText = bannerSubText = null;
        }

        if (Font != null && bannerTitle.font != Font) { bannerTitle.font = Font; bannerSub.font = Font; }

        bool fresh = !bannerPanel.gameObject.activeSelf;
        bannerPanel.gameObject.SetActive(true);
        if (title != bannerTitleText) { bannerTitleText = title; bannerTitle.text = title; fresh = true; }
        if (sub != bannerSubText) { bannerSubText = sub; bannerSub.text = sub; }
        if (fresh) bannerPanel.Glitch();

        // slow "attention" pulse on the title
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
        bannerTitle.color = new Color(HoloPanel.Orange.r, HoloPanel.Orange.g, HoloPanel.Orange.b, pulse);
    }

    private void HideBanner()
    {
        if (bannerPanel != null && bannerPanel.gameObject.activeSelf) bannerPanel.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ helpers

    private static void Place(RectTransform r, Vector2 pos, Vector2 size)
    {
        HoloPanel.Center(r, pos, size);
    }

    private static string Plain(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]*>", "");

    // On a round planet "up" points away from the GravityAttractor; on a flat map it's world up (as ReturnToShip).
    private static Vector3 PlanetUp(Vector3 at)
    {
        GravityAttractor attractor = GravityAttractor.Main != null ? GravityAttractor.Main : FindAnyObjectByType<GravityAttractor>();
        if (attractor == null) return Vector3.up;
        Vector3 up = at - attractor.Center;
        return up.sqrMagnitude > 0.0001f ? up.normalized : Vector3.up;
    }

    // Reads a private field of ReturnToShip (launching, timer, rocket...) without changing that script.
    private static T GetField<T>(object target, string field, T fallback)
    {
        if (target == null) return fallback;
        FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) return fallback;
        object value = f.GetValue(target);
        if (value is Object uo && uo == null) return fallback; // destroyed / unassigned Unity object
        return value is T typed ? typed : fallback;
    }
}
