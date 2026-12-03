// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

public class HealthHUD : MonoBehaviour
{
    [FormerlySerializedAs("maximumHealth")] public float maximum = 100f;
    public Vector2 position = new Vector2(12f, -12f);
    public float segmentHeight = 42f;
    public float initialBootDelay = 0.2f;
    public float segmentBootDelay = 0.1f;
    [Tooltip("Played once when the bar boots at scene load (leave empty on all but one bar).")]
    public AudioClip bootSound;
    [Range(0f, 1f)] public float bootVolume = 0.8f;
    [Tooltip("Played each time a bar refills (health regen / energy recharge). Silent during the start-up fill.")]
    public AudioClip rechargeSound;
    [Range(0f, 1f)] public float rechargeVolume = 0.5f;
    public Color orange = new Color32(255, 121, 0, 255);
    [Tooltip("Empty bars. Dark so it's obvious how much is left.")]
    public Color inactiveOrange = new Color32(60, 26, 6, 170);
    public Color housingColor = new Color32(25, 25, 27, 255);
    public TMP_FontAsset customFont;

    [Header("Low warning")]
    [Tooltip("At or below this fraction the lit bars turn red and pulse.")]
    [Range(0f, 1f)] public float lowFraction = 0.25f;
    public Color lowColor = new Color32(255, 40, 30, 255);
    [Tooltip("Pulses per second while low.")]
    public float lowPulseSpeed = 2.5f;
    [Tooltip("Overcharge above max (Health/Ammo powerups, up to 200%) re-lights the bars in this color.")]
    public Color overchargeColor = new Color32(255, 225, 120, 255);

    protected virtual int SegmentCount => 12;
    private Image[] segmentImages;
    private Image housingImage;
    private float lastFill = -1f;
    private AudioSource audioSource;
    private bool booted;
    private int lastFullBars = -1;
    private float nextRechargeSound;

    protected virtual string Title => "Health";
    protected virtual float Value => PlayerStats.currentPlayerHealth;
    // The player's real maximum; 'maximum' is only the fallback before the player exists.
    protected virtual float Maximum => PlayerStats.maxPlayerHealth > 0 ? PlayerStats.maxPlayerHealth : maximum;
    // Health: whole bars on/off so it's easy to read. Energy overrides this to fill gradually.
    protected virtual bool GradualFill => false;

    private void Start()
    {
        int height = Mathf.RoundToInt(segmentHeight) + 38;
        Image housing = CreateElement<Image>(transform, "Housing", position, new Vector2(256f, height));
        housing.color = new Color(housingColor.r, housingColor.g, housingColor.b, 0.9f);
        housingImage = housing;
        housing.sprite = CreateSprite(256, height, (x, y) => Mathf.Min(
            RoundedDistance(x, y, 40f, height - 14f, 40f, 14f, 6.75f),
            RoundedDistance(x, y, 128f, (height - 19f) / 2f, 128f, (height - 23f) / 2f, 6.75f)));

        CreateText(transform, Title, position, new Vector2(80f, 28f), orange, customFont);

        int spriteHeight = Mathf.RoundToInt(segmentHeight * 4f);
        Sprite sprite = CreateSprite(60, spriteHeight, (x, y) => RoundedDistance(x, y, 30f, spriteHeight / 2f, 30f, spriteHeight / 2f, 22f));
        float spacing = 240f / SegmentCount;
        segmentImages = new Image[SegmentCount];
        for (int i = 0; i < SegmentCount; i++)
        {
            segmentImages[i] = CreateElement<Image>(transform, Title + "_Segment_" + (i + 1), position + new Vector2(10f + i * spacing, -28f), new Vector2(spacing * 0.75f, segmentHeight));
            segmentImages[i].sprite = sprite;
            segmentImages[i].gameObject.SetActive(false);
        }

        StartCoroutine(BootUp());
    }

    private void Update()
    {
        float raw = Mathf.Max(0f, Value / Mathf.Max(0.0001f, Maximum)) * SegmentCount;
        float fill = Mathf.Min(raw, SegmentCount);
        float over = Mathf.Clamp(raw - SegmentCount, 0f, SegmentCount); // overcharge, drawn over the lit bars

        // Whole bars: lit or empty. Rounded up so any health left shows at least one bar.
        if (!GradualFill) { fill = Mathf.Ceil(fill - 0.0001f); over = Mathf.Ceil(over - 0.0001f); }

        // Beep when a bar becomes full again (regen / recharge), never during start-up.
        int fullBars = Mathf.FloorToInt(fill + 0.0001f);
        if (booted && lastFullBars >= 0 && fullBars > lastFullBars) PlayRecharge();
        lastFullBars = fullBars;

        bool low = fill <= SegmentCount * lowFraction + 0.0001f;
        if (!low && Mathf.Abs(fill + over - lastFill) < 0.001f) return; // nothing changed (low keeps pulsing)
        lastFill = fill + over;

        // Low: lit bars turn red and pulse; completely empty: the housing flashes red too.
        float pulse = low ? 0.55f + 0.45f * Mathf.Sin(Time.time * lowPulseSpeed * Mathf.PI * 2f) : 1f;
        Color lit = low ? Color.Lerp(lowColor * 0.6f, lowColor, pulse) : orange;
        lit.a = 1f;

        // Gradual mode: the segment currently filling brightens smoothly (energy recharge).
        for (int i = 0; i < SegmentCount; i++)
            segmentImages[i].color = Color.Lerp(Color.Lerp(inactiveOrange, lit, Mathf.Clamp01(fill - i)), overchargeColor, Mathf.Clamp01(over - i));

        if (housingImage != null)
        {
            bool empty = fill <= 0.0001f;
            Color h = empty ? Color.Lerp(housingColor, lowColor * 0.45f, pulse) : housingColor;
            housingImage.color = new Color(h.r, h.g, h.b, 0.9f);
        }
    }

    private void PlayRecharge()
    {
        if (rechargeSound == null || audioSource == null || Time.time < nextRechargeSound) return;
        nextRechargeSound = Time.time + 0.08f; // fast refills (powerups) don't machine-gun the sound
        audioSource.PlayOneShot(rechargeSound, rechargeVolume * GameAudioSettings.Sfx);
    }

    // Start-up: the boot sound plays once, then the bars appear one by one silently.
    private IEnumerator BootUp()
    {
        // Own source per bar (Health and Energy share a GameObject).
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        if (bootSound != null) audioSource.PlayOneShot(bootSound, bootVolume * GameAudioSettings.Sfx);

        yield return new WaitForSeconds(initialBootDelay);

        foreach (Image segment in segmentImages)
        {
            segment.gameObject.SetActive(true);
            yield return new WaitForSeconds(segmentBootDelay);
        }

        booted = true;
    }

    public static T CreateElement<T>(Transform parent, string name, Vector2 position, Vector2 size) where T : Graphic
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(T));
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        T graphic = obj.GetComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    public static TextMeshProUGUI CreateText(Transform parent, string content, Vector2 position, Vector2 size, Color color, TMP_FontAsset font)
    {
        TextMeshProUGUI text = CreateElement<TextMeshProUGUI>(parent, content + "_Text", position, size);
        if (font != null) text.font = font;
        text.text = content;
        text.color = color;
        text.fontSize = 18f;
        text.alignment = TextAlignmentOptions.Center;
        return text;
    }

    public static Sprite CreateSprite(int width, int height, Func<float, float, float> distance)
    {
        Texture2D texture = new Texture2D(width, height) { wrapMode = TextureWrapMode.Clamp };
        Color[] pixels = new Color[width * height];

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = new Color(1, 1, 1, Mathf.Clamp01(0.5f - distance(x + 0.5f, y + 0.5f)));

        texture.SetPixels(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 1);
    }

    public static float RoundedDistance(float x, float y, float centerX, float centerY, float halfWidth, float halfHeight, float radius)
    {
        float qx = Mathf.Abs(x - centerX) - (halfWidth - radius);
        float qy = Mathf.Abs(y - centerY) - (halfHeight - radius);
        float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude;
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
    }
}
