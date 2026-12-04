// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The loading screen (the LoadingScreen canvas in Main Menu). It survives scene loads, and every scene change goes
/// through LoadingScreen.Load: fade in, load the scene, wait a few frames so the new scene can
/// build itself (dungeon rooms, spawns), then fade out. The text cycles "loading." / "loading.." / "loading...".
/// If the game was started in another scene (editor testing) it uses Resources/LoadingScreen if there is one,
/// otherwise the scene just loads without the screen.
/// </summary>
[RequireComponent(typeof(Canvas))]
public class LoadingScreen : MonoBehaviour
{
    [SerializeField] private TMP_Text loadingText;
    [Tooltip("Seconds to fade the screen in before loading, and out after.")]
    [SerializeField] private float fadeSeconds = 0.4f;
    [Tooltip("Seconds between each dot of 'loading...'.")]
    [SerializeField] private float dotSeconds = 0.35f;
    [Tooltip("Frames to wait after the scene loads before fading out (lets Start() code build the scene).")]
    [SerializeField] private int settleFrames = 3;

    private static LoadingScreen instance;
    private CanvasGroup group;
    private string baseText = "loading";

    /// <summary>True from the moment a load starts until the screen has faded out again.</summary>
    public static bool IsLoading { get; private set; }

    private void Awake()
    {
        if (instance != null) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);

        GetComponent<Canvas>().sortingOrder = 32500; // above every HUD / menu canvas and the ship fade (32000)
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        if (loadingText == null) loadingText = GetComponentInChildren<TMP_Text>(true);
        if (loadingText != null) baseText = loadingText.text.TrimEnd('.', ' ');

        // The game opens on this screen: fade it away to reveal the menu.
        IsLoading = true;
        StartCoroutine(FadeOut());
    }

    private void OnDestroy()
    {
        if (instance == this) { instance = null; IsLoading = false; }
    }

    private void Update()
    {
        if (loadingText == null || group.alpha <= 0f) return;
        int dots = 1 + (int)(Time.unscaledTime / dotSeconds) % 3;
        loadingText.text = baseText + new string('.', dots);
    }

    /// <summary>Load a scene (by name or path) behind the loading screen. Ignored while another load is running.</summary>
    public static void Load(string scene)
    {
        if (IsLoading) return;
        if (instance == null)
        {
            GameObject prefab = Resources.Load<GameObject>("LoadingScreen");
            if (prefab != null) Instantiate(prefab);
            if (instance != null) instance.StopAllCoroutines(); // skip its opening fade; LoadRoutine takes over
        }
        if (instance == null) { SceneManager.LoadScene(scene); return; }
        instance.StartCoroutine(instance.LoadRoutine(scene));
    }

    /// <summary>Load a scene by its Build Profile index behind the loading screen.</summary>
    public static void Load(int buildIndex) => Load(SceneUtility.GetScenePathByBuildIndex(buildIndex));

    private IEnumerator LoadRoutine(string scene)
    {
        IsLoading = true;
        group.blocksRaycasts = true;
        yield return Fade(group.alpha, 1f);

        // A normal (not async) load: LoadSceneAsync crashed the editor inside the GPU Resident Drawer.
        // The scene swaps at the end of this frame, so the next frame is already the new scene.
        SceneManager.LoadScene(scene);
        yield return null;

        yield return FadeOut();
    }

    private IEnumerator FadeOut()
    {
        group.alpha = 1f;
        group.blocksRaycasts = true;
        for (int i = 0; i < settleFrames; i++) yield return null;
        yield return Fade(1f, 0f);
        group.blocksRaycasts = false;
        IsLoading = false;
    }

    private IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, t / fadeSeconds);
            yield return null;
        }
        group.alpha = to;
    }
}
