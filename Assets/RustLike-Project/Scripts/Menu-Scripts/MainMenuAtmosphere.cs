// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Main Menu look only. A CRT haze over the existing screen: TV static, scanlines, a soft vignette,
/// a little flicker, and the odd horizontal tear. Nothing here is clickable and no button, scene
/// load, or setting is touched.
/// </summary>
public class MainMenuAtmosphere : MonoBehaviour
{
    private static MainMenuAtmosphere instance;

    private RawImage noise;
    private RawImage scan;
    private RawImage tear;
    private CanvasGroup group;
    private Texture2D[] frames;
    private float nextBurst;
    private float burstUntil;
    private float scanScroll;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name != MpConfig.MainMenuScene)
        {
            instance = null; // the scene object is gone with the menu
            return;
        }
        if (instance != null) return;
        GameObject go = new GameObject("Main Menu Atmosphere");
        instance = go.AddComponent<MainMenuAtmosphere>();
    }

    private void Awake()
    {
        frames = new Texture2D[4];
        for (int i = 0; i < frames.Length; i++) frames[i] = NoiseFrame(128, i * 17 + 3);

        Transform canvas = HoloPanel.CreateCanvas(transform, "MenuStatic", 30);

        noise = NewFull(canvas, "Static", frames[0], new Color(1f, 1f, 1f, 0.07f));
        scan = NewFull(canvas, "Scanlines", Scanlines(), new Color(0f, 0f, 0f, 0.16f));
        scan.uvRect = new Rect(0f, 0f, 1f, 48f);

        Image vignette = HoloPanel.NewImage("Vignette", canvas, new Color(0f, 0f, 0f, 0.45f), null);
        HoloPanel.Stretch(vignette.rectTransform, 0f);
        vignette.sprite = VignetteSprite();
        vignette.type = Image.Type.Simple;

        tear = NewFull(canvas, "Tear", frames[1], new Color(0.75f, 0.85f, 1f, 0f));
        tear.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        tear.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        tear.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tear.rectTransform.sizeDelta = new Vector2(0f, 14f);

        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        nextBurst = Time.unscaledTime + Random.Range(2.5f, 6f);
    }

    private void Update()
    {
        if (frames == null || noise == null) return;

        int frame = (int)(Time.unscaledTime * 18f) % frames.Length;
        if (frame < 0) frame = 0;
        noise.texture = frames[frame];
        noise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);

        scanScroll = Mathf.Repeat(scanScroll + Time.unscaledDeltaTime * 0.15f, 1f);
        scan.uvRect = new Rect(0f, scanScroll, 1f, 48f);

        float flicker = 0.94f + 0.06f * Mathf.Sin(Time.unscaledTime * 47f);
        bool bursting = Time.unscaledTime < burstUntil;
        if (!bursting && Time.unscaledTime >= nextBurst)
        {
            burstUntil = Time.unscaledTime + Random.Range(0.04f, 0.09f);
            nextBurst = Time.unscaledTime + Random.Range(3.5f, 8f);
            bursting = true;
            Tear();
        }

        group.alpha = bursting ? 1f : flicker;
        Color nc = noise.color;
        nc.a = bursting ? 0.2f : 0.065f;
        noise.color = nc;

        if (!bursting && tear != null)
        {
            Color tc = tear.color;
            tc.a = Mathf.MoveTowards(tc.a, 0f, Time.unscaledDeltaTime * 2.5f);
            tear.color = tc;
        }
    }

    private void Tear()
    {
        if (tear == null) return;
        tear.rectTransform.anchoredPosition = new Vector2(Random.Range(-30f, 30f), Random.Range(-480f, 480f));
        tear.color = new Color(0.8f, 0.9f, 1f, 0.35f);
        tear.uvRect = new Rect(Random.value, Random.value, 1f, 0.15f);
    }

    private static RawImage NewFull(Transform parent, string name, Texture tex, Color color)
    {
        RawImage raw = HoloPanel.NewRect(name, parent).gameObject.AddComponent<RawImage>();
        HoloPanel.Stretch(raw.rectTransform, 0f);
        raw.texture = tex;
        raw.color = color;
        raw.raycastTarget = false;
        return raw;
    }

    private static Texture2D NoiseFrame(int size, int seed)
    {
        Random.State old = Random.state;
        Random.InitState(seed);
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Point;
        Color[] px = new Color[size * size];
        for (int i = 0; i < px.Length; i++)
        {
            float n = Random.value;
            // A little warm, so the snow sits in the menu's amber CRT instead of reading as grey TV.
            px[i] = new Color(n, n * 0.92f, n * 0.78f, 1f);
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        Random.state = old;
        return tex;
    }

    private static Texture2D Scanlines()
    {
        Texture2D tex = new Texture2D(2, 4, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Point;
        tex.SetPixels(new[]
        {
            new Color(1f, 1f, 1f, 0.0f), new Color(1f, 1f, 1f, 0.0f),
            new Color(0f, 0f, 0f, 0.55f), new Color(0f, 0f, 0f, 0.55f),
            new Color(1f, 1f, 1f, 0.0f), new Color(1f, 1f, 1f, 0.0f),
            new Color(0f, 0f, 0f, 0.25f), new Color(0f, 0f, 0f, 0.25f),
        });
        tex.Apply(false, true);
        return tex;
    }

    private static Sprite VignetteSprite()
    {
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] px = new Color[size * size];
        Vector2 mid = new Vector2(0.5f, 0.5f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x / (size - 1f), y / (size - 1f));
            float d = Vector2.Distance(p, mid) / 0.72f;
            float a = Mathf.Clamp01(Mathf.InverseLerp(0.45f, 1f, d));
            a = a * a;
            px[y * size + x] = new Color(0f, 0f, 0f, a);
        }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
