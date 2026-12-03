// This file was written or refactored with the assistance of AI coding tools
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small amber hologram panel in the style of Bandy's PauseMenu (dark fill, scrolling scanlines,
/// noise, soft edge glow, thin frame with bright corner brackets, flicker and the odd glitch).
/// Used by the powerup prompts and the hotbar. Build one with HoloPanel.Create(...).
/// </summary>
public class HoloPanel : MonoBehaviour
{
    public static readonly Color Orange = new Color(1f, 0.5372549f, 0f, 1f);
    public static readonly Color DimOrange = new Color(1f, 0.5372549f, 0f, 0.35f);
    public static readonly Color Bright = new Color(1f, 0.82f, 0.5f, 1f);

    [Range(0f, 1f)] public float panelOpacity = 0.6f;
    [Range(0f, 0.5f)] public float scanlineOpacity = 0.10f;
    [Range(0f, 0.3f)] public float noiseOpacity = 0.05f;
    [Range(0f, 0.6f)] public float flicker = 0.12f;
    [Range(0f, 1f)] public float edgeGlow = 0.25f;
    public Vector2 glitchInterval = new Vector2(3f, 8f);
    public float glitchPixels = 4f;

    /// <summary>Put text and other content in here (it jitters during glitches).</summary>
    public RectTransform Content { get; private set; }
    public Vector2 Size { get; private set; }

    private CanvasGroup group;
    private Image glow, fill;
    private RawImage scan, noise;
    private float scanScroll, nextNoise, nextGlitch, glitchUntil, nextGlitchStep;
    private float flickerSeed; // so panels don't flicker in sync

    private const int ScanPeriod = 4;
    private static Sprite glowSprite, roundedSprite;
    private static Texture2D scanTex, noiseTex;

    // ------------------------------------------------------------------ building

    public static HoloPanel Create(Transform parent, string name, Vector2 size)
    {
        RectTransform root = NewRect(name, parent);
        Center(root, Vector2.zero, size);
        HoloPanel p = root.gameObject.AddComponent<HoloPanel>();
        p.Build(size);
        return p;
    }

    private void Build(Vector2 size)
    {
        Size = size;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        glow = NewImage("EdgeGlow", transform, new Color(1f, 1f, 1f, 0f), GlowSprite());
        glow.type = Image.Type.Sliced;
        Stretch(glow.rectTransform, -18f);

        RectTransform mask = NewRect("Mask", transform);
        Stretch(mask, 0f);
        mask.gameObject.AddComponent<RectMask2D>();

        fill = NewImage("Fill", mask, new Color(0.05f, 0.03f, 0.02f, panelOpacity), null);
        Stretch(fill.rectTransform, 0f);
        scan = NewRaw("Scanlines", mask, ScanTexture());
        noise = NewRaw("Noise", mask, NoiseTexture());

        Content = NewRect("Content", mask);
        Stretch(Content, 0f);

        // frame + corner brackets
        Color line = new Color(Orange.r, Orange.g, Orange.b, 0.85f);
        float w = size.x, h = size.y;
        Edge("Top", new Vector2(0f, h * 0.5f), new Vector2(w, 2f), line);
        Edge("Bottom", new Vector2(0f, -h * 0.5f), new Vector2(w, 2f), line);
        Edge("Left", new Vector2(-w * 0.5f, 0f), new Vector2(2f, h), line);
        Edge("Right", new Vector2(w * 0.5f, 0f), new Vector2(2f, h), line);
        float len = Mathf.Min(24f, Mathf.Min(w, h) * 0.3f), th = 4f;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sy = -1; sy <= 1; sy += 2)
        {
            Vector2 c = new Vector2(sx * w * 0.5f, sy * h * 0.5f);
            Edge("CornerH", c - new Vector2(sx * len * 0.5f, 0f), new Vector2(len, th), Bright);
            Edge("CornerV", c - new Vector2(0f, sy * len * 0.5f), new Vector2(th, len), Bright);
        }

        nextGlitch = Time.unscaledTime + Random.Range(glitchInterval.x, glitchInterval.y);
        flickerSeed = Random.Range(0f, 100f);
    }

    private void Edge(string name, Vector2 pos, Vector2 size, Color color)
    {
        Image img = NewImage(name, transform, color, null);
        Center(img.rectTransform, pos, size);
    }

    // ------------------------------------------------------------------ animation (unscaled time)

    private void Update()
    {
        float now = Time.unscaledTime;

        group.alpha = Mathf.Clamp01(1f - flicker * Mathf.PerlinNoise(now * 22f, flickerSeed));

        float pulse = 0.8f + 0.2f * Mathf.Sin(now * 2.5f);
        glow.color = new Color(Orange.r, Orange.g, Orange.b, edgeGlow * pulse);
        fill.color = new Color(Mathf.Lerp(0.02f, Orange.r, 0.10f), Mathf.Lerp(0.02f, Orange.g, 0.10f), Mathf.Lerp(0.02f, Orange.b, 0.10f), panelOpacity);

        scanScroll = Mathf.Repeat(scanScroll + Time.unscaledDeltaTime * 14f / ScanPeriod, 1f);
        scan.uvRect = new Rect(0f, scanScroll, 1f, Size.y / ScanPeriod);
        scan.color = new Color(Orange.r, Orange.g, Orange.b, scanlineOpacity);

        bool glitching = now < glitchUntil;
        if (now >= nextNoise)
        {
            nextNoise = now + 0.06f;
            noise.uvRect = new Rect(Random.value, Random.value, Size.x / 128f, Size.y / 128f);
        }
        noise.color = new Color(Orange.r, Orange.g, Orange.b, noiseOpacity * (glitching ? 3f : 1f));

        if (now >= nextGlitch)
        {
            glitchUntil = now + 0.14f;
            nextGlitch = now + Random.Range(glitchInterval.x, glitchInterval.y);
        }
        if (glitching && now >= nextGlitchStep)
        {
            nextGlitchStep = now + 0.03f;
            Content.anchoredPosition = new Vector2(Random.Range(-glitchPixels, glitchPixels), 0f);
        }
        else if (!glitching) Content.anchoredPosition = Vector2.zero;
    }

    /// <summary>Trigger a short glitch (e.g. when the text changes).</summary>
    public void Glitch() => glitchUntil = Time.unscaledTime + 0.14f;

    // ------------------------------------------------------------------ shared helpers

    /// <summary>Screen-space overlay canvas scaled like the Main Menu (1920 x 1080, match 0.5).</summary>
    public static Transform CreateCanvas(Transform parent, string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        if (parent != null) go.transform.SetParent(parent, false);
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return go.transform;
    }

    /// <summary>The Main Menu font (LazenbyCompLiquid SDF) if it's loaded, else null (TMP default).</summary>
    public static TMP_FontAsset FindFont()
    {
        foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (f != null && f.name.Contains("Lazenby")) return f;
        return null;
    }

    public static RectTransform NewRect(string name, Transform parent)
    {
        RectTransform r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        return r;
    }

    public static void Center(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size;
        r.anchoredPosition = pos;
    }

    public static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }

    public static Image NewImage(string name, Transform parent, Color color, Sprite sprite)
    {
        Image img = NewRect(name, parent).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static RawImage NewRaw(string name, Transform parent, Texture tex)
    {
        RawImage raw = NewRect(name, parent).gameObject.AddComponent<RawImage>();
        Stretch(raw.rectTransform, 0f);
        raw.texture = tex;
        raw.raycastTarget = false;
        return raw;
    }

    public static TextMeshProUGUI NewText(Transform parent, string name, string content, float size, Color color, TMP_FontAsset font)
    {
        TextMeshProUGUI t = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.raycastTarget = false;
        return t;
    }

    // ------------------------------------------------------------------ generated art (same as PauseMenu)

    public static Sprite RoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;
        const int size = 32; const float radius = 9f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
            float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
            float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
            float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
        }
        tex.Apply();
        float border = radius + 1f;
        roundedSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                      SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        return roundedSprite;
    }

    private static Sprite GlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int size = 64; const float border = 24f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
            float a = edge < border ? Mathf.Pow(edge / border, 2.2f) : 0.6f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                   SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        return glowSprite;
    }

    private static Texture2D ScanTexture()
    {
        if (scanTex != null) return scanTex;
        scanTex = new Texture2D(2, ScanPeriod, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        for (int y = 0; y < ScanPeriod; y++)
        for (int x = 0; x < 2; x++)
            scanTex.SetPixel(x, y, new Color(1f, 1f, 1f, y == 0 ? 1f : 0f));
        scanTex.Apply();
        return scanTex;
    }

    private static Texture2D NoiseTexture()
    {
        if (noiseTex != null) return noiseTex;
        const int size = 128;
        noiseTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        Color32[] px = new Color32[size * size];
        System.Random rng = new System.Random(77);
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)rng.Next(0, 256));
        noiseTex.SetPixels32(px);
        noiseTex.Apply();
        return noiseTex;
    }
}
