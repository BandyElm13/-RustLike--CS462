// This file was written or refactored with the assistance of AI coding tools
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Main Menu settings screen. Lives on its own always-active object ("SettingsMenu") in Main Menu:
///   Options button → hides the main menu canvas and shows SettingsCanvas.
///   Back button (or Esc) → returns to the main menu.
/// On first open it builds the content inside SettingsCanvas, centered on the CRT screen:
/// Master / Music / SFX volume sliders (saved via GameAudioSettings) and the controls: click an action's key,
/// then press the new key (GameKeys; Esc cancels, Reset restores the defaults). Mouse buttons and 1-0 are fixed.
/// Text style (font, color, material) is copied from Label Template (SettingsText1).
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    [Header("Screens")]
    [SerializeField] private GameObject mainMenuCanvas;
    [SerializeField] private GameObject settingsCanvas;
    [SerializeField] private Button openButton;   // "Options"
    [SerializeField] private Button backButton;   // "Back" inside SettingsCanvas

    [Header("Look")]
    [Tooltip("Existing text whose font/color/material the generated text copies (hidden at runtime).")]
    [SerializeField] private TMP_Text labelTemplate;
    [SerializeField] private TMP_FontAsset fallbackFont;
    [SerializeField] private Color orange = new Color(1f, 0.5372549f, 0f, 1f);
    [SerializeField] private Color dimOrange = new Color(1f, 0.5372549f, 0f, 0.35f);
    [SerializeField] private Color trackColor = new Color32(25, 25, 27, 230);
    [Tooltip("Center of the content area (the big CRT screen in mainmenubase.png sits ~200px right of center).")]
    [SerializeField] private Vector2 contentCenter = new Vector2(200f, 0f);

    [Header("Sound")]
    [SerializeField] private AudioClip clickSound;
    [Tooltip("CRT power-on sound: played when the Main Menu loads and when switching menu <-> settings.")]
    [SerializeField] private AudioClip tvOnSound;
    [SerializeField, Range(0f, 1f)] private float tvOnVolume = 0.8f;
    [SerializeField] private AudioSource audioSource;

    // Fixed (not rebindable) controls, listed after the GameKeys actions.
    private static readonly string[,] FixedControls =
    {
        { "Shoot",       "Left Click" },
        { "Aim",         "Right Click" },
        { "Hotbar",      "1-0 / Wheel" },
    };

    private bool built;
    private Sprite roundedSprite;
    private readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<GameAction, TextMeshProUGUI>> keyLabels =
        new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<GameAction, TextMeshProUGUI>>();

    private void Awake()
    {
        if (openButton != null) openButton.onClick.AddListener(Open);
        if (backButton != null) backButton.onClick.AddListener(Close);
        if (settingsCanvas != null) settingsCanvas.SetActive(false);
    }

    private void Start()
    {
        TvOn(); // Main Menu screen "turns on"
    }

    private void Update()
    {
        // Rebinding: the next key press is the new binding (Esc cancels it instead of closing the screen).
        if (GameKeys.Capturing != null)
        {
            if (GameKeys.UpdateCapture()) RefreshKeys();
            return;
        }

        if (settingsCanvas != null && settingsCanvas.activeSelf && Input.GetKeyDown(KeyCode.Escape))
            Close();
    }

    public void Open()
    {
        if (settingsCanvas == null) return;
        if (!built) Build();
        Click();
        TvOn();
        settingsCanvas.SetActive(true);
        if (mainMenuCanvas != null) mainMenuCanvas.SetActive(false);
    }

    public void Close()
    {
        GameKeys.CancelCapture();
        Click();
        TvOn();
        if (settingsCanvas != null) settingsCanvas.SetActive(false);
        if (mainMenuCanvas != null) mainMenuCanvas.SetActive(true);
    }

    private void TvOn()
    {
        if (tvOnSound != null && audioSource != null)
            audioSource.PlayOneShot(tvOnSound, tvOnVolume * GameAudioSettings.Sfx);
    }

    private void Click()
    {
        if (clickSound != null && audioSource != null)
            audioSource.PlayOneShot(clickSound, GameAudioSettings.Sfx);
    }

    // ---------------------------------------------------------------- building

    private void Build()
    {
        built = true;
        roundedSprite = HoloPanel.RoundedSprite(); // shared 9-sliced rounded square

        RectTransform root = new GameObject("Settings_Content", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(settingsCanvas.transform, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(1200f, 900f);
        root.anchoredPosition = contentCenter;

        if (labelTemplate != null) labelTemplate.gameObject.SetActive(false);

        const float left = -520f;
        float y = 360f;

        Text(root, "Audio", new Vector2(left, y), new Vector2(600f, 60f), 52f, TextAlignmentOptions.Left, orange);
        y -= 80f;
        SliderRow(root, "Master Volume", GameAudioSettings.Master, GameAudioSettings.SetMaster, left, y); y -= 70f;
        SliderRow(root, "Music Volume", GameAudioSettings.Music, GameAudioSettings.SetMusic, left, y); y -= 70f;
        SliderRow(root, "SFX Volume", GameAudioSettings.Sfx, GameAudioSettings.SetSfx, left, y); y -= 90f;

        Text(root, "Controls", new Vector2(left, y), new Vector2(400f, 60f), 52f, TextAlignmentOptions.Left, orange);
        KeyButton(root, "Reset", new Vector2(left + 890f, y), () => { GameKeys.ResetAll(); RefreshKeys(); }); // top right of the list
        y -= 70f;
        SliderRow(root, "Look Sensitivity", GameKeys.Sensitivity, GameKeys.SetSensitivity, left, y, 2f); y -= 60f;

        // Two columns: every rebindable action (click its key, then press a new one), then the fixed ones.
        Color dim = new Color(orange.r, orange.g, orange.b, 0.8f);
        int total = GameKeys.Count + FixedControls.GetLength(0);
        int rows = (total + 1) / 2;
        keyLabels.Clear();
        for (int i = 0; i < total; i++)
        {
            float x = i < rows ? left : left + 590f;
            float rowY = y - (i % rows) * 46f;
            if (i < GameKeys.Count)
            {
                GameAction action = (GameAction)i;
                Text(root, GameKeys.ActionName(action), new Vector2(x, rowY), new Vector2(300f, 46f), 30f, TextAlignmentOptions.Left, orange);
                TextMeshProUGUI key = KeyButton(root, "", new Vector2(x + 310f, rowY), () => { GameKeys.BeginCapture(action); RefreshKeys(); });
                keyLabels.Add(new System.Collections.Generic.KeyValuePair<GameAction, TextMeshProUGUI>(action, key));
            }
            else
            {
                int f = i - GameKeys.Count;
                Text(root, FixedControls[f, 0], new Vector2(x, rowY), new Vector2(300f, 46f), 30f, TextAlignmentOptions.Left, dim);
                Text(root, FixedControls[f, 1], new Vector2(x + 310f, rowY), new Vector2(220f, 46f), 28f, TextAlignmentOptions.Center, dim);
            }
        }
        RefreshKeys();
    }

    private void RefreshKeys()
    {
        foreach (var kv in keyLabels)
            if (kv.Value != null)
                kv.Value.text = GameKeys.Capturing == kv.Key ? "<color=#FFFFFF>press a key...</color>" : GameKeys.KeyName(kv.Key);
    }

    // Small rounded button (orange edge, dark fill) with centered text; returns the text so it can be changed.
    private TextMeshProUGUI KeyButton(RectTransform parent, string label, Vector2 leftCenter, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = Rect(parent, "KeyButton", leftCenter, new Vector2(220f, 42f), new Vector2(0f, 0.5f));
        Image border = rect.gameObject.AddComponent<Image>();
        border.sprite = roundedSprite; border.type = Image.Type.Sliced; border.color = dimOrange;
        Image fill = Stretch(rect, "Fill", 2f).gameObject.AddComponent<Image>();
        fill.sprite = roundedSprite; fill.type = Image.Type.Sliced; fill.color = trackColor; fill.raycastTarget = false;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = border;
        ColorBlock colors = button.colors;
        // tint x multiplier: normal = the dim edge as is, hover/press = brighter, more solid edge
        colors.colorMultiplier = 2f;
        colors.normalColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        colors.selectedColor = colors.normalColor;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(1f, 1f, 1f, 1f);
        button.colors = colors;
        Navigation nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
        button.onClick.AddListener(() => { Click(); onClick(); });

        TextMeshProUGUI text = Text(rect, label, new Vector2(-110f, 0f), new Vector2(220f, 42f), 28f, TextAlignmentOptions.Center, orange);
        text.enableAutoSizing = true; text.fontSizeMin = 16f; text.fontSizeMax = 28f;
        return text;
    }

    private void SliderRow(RectTransform parent, string label, float value, System.Action<float> onChange, float left, float y, float max = 1f)
    {
        Text(parent, label, new Vector2(left, y), new Vector2(380f, 50f), 36f, TextAlignmentOptions.Left, orange);
        TextMeshProUGUI percent = Text(parent, "", new Vector2(left + 960f, y), new Vector2(140f, 50f), 36f, TextAlignmentOptions.Right, orange);

        Slider slider = CreateSlider(parent, new Vector2(left + 400f, y), new Vector2(520f, 26f));
        if (max > 1f) { slider.minValue = 0.1f; slider.maxValue = max; } // sensitivity: 100% = normal
        slider.SetValueWithoutNotify(value);
        percent.text = Mathf.RoundToInt(value * 100f) + "%";
        slider.onValueChanged.AddListener(v =>
        {
            onChange(v);
            percent.text = Mathf.RoundToInt(v * 100f) + "%";
        });
    }

    private TextMeshProUGUI Text(RectTransform parent, string content, Vector2 leftCenter, Vector2 size, float fontSize,
                                 TextAlignmentOptions align, Color color)
    {
        RectTransform rect = Rect(parent, "Text_" + content, leftCenter, size, new Vector2(0f, 0.5f));
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (labelTemplate != null)
        {
            text.font = labelTemplate.font;
            text.fontSharedMaterial = labelTemplate.fontSharedMaterial;
        }
        else if (fallbackFont != null) text.font = fallbackFont;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = align;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    private Slider CreateSlider(RectTransform parent, Vector2 leftCenter, Vector2 size)
    {
        RectTransform root = Rect(parent, "Slider", leftCenter, size, new Vector2(0f, 0.5f));
        Slider slider = root.gameObject.AddComponent<Slider>();

        // Track: dark housing like the HUD, with a dim orange edge.
        Image border = Stretch(root, "Border", -3f).gameObject.AddComponent<Image>();
        border.sprite = roundedSprite; border.type = Image.Type.Sliced; border.color = dimOrange;
        Image track = Stretch(root, "Background", 0f).gameObject.AddComponent<Image>();
        track.sprite = roundedSprite; track.type = Image.Type.Sliced; track.color = trackColor;

        RectTransform fillArea = Stretch(root, "Fill Area", -5f);
        RectTransform fill = Stretch(fillArea, "Fill", 0f);
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.sprite = roundedSprite; fillImage.type = Image.Type.Sliced; fillImage.color = orange;

        RectTransform handleArea = Stretch(root, "Handle Slide Area", 0f);
        handleArea.offsetMin = new Vector2(10f, 0f); handleArea.offsetMax = new Vector2(-10f, 0f);
        RectTransform handle = Stretch(handleArea, "Handle", 0f);
        handle.sizeDelta = new Vector2(20f, 18f); // width; height = track + 18
        Image handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.sprite = roundedSprite; handleImage.type = Image.Type.Sliced; handleImage.color = Color.white;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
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

    private static RectTransform Rect(RectTransform parent, string name, Vector2 position, Vector2 size, Vector2 pivot)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    // Child filling its parent, inset by 'inset' (negative = grows outward).
    private static RectTransform Stretch(RectTransform parent, string name, float inset)
    {
        RectTransform rect = HoloPanel.NewRect(name, parent);
        HoloPanel.Stretch(rect, inset);
        return rect;
    }

}
