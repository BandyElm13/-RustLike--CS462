using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Runtime UI building blocks for the multiplayer screens, in the HUD / pause-menu style (HoloPanel).</summary>
public static class MpUi
{
    private static TMP_FontAsset font;
    private static bool fontSearched;

    /// <summary>The Main Menu font (LazenbyCompLiquid SDF) if loaded, else TMP's default.</summary>
    public static TMP_FontAsset Font
    {
        get
        {
            if (font == null && !fontSearched) { font = HoloPanel.FindFont(); fontSearched = font != null; }
            return font;
        }
    }

    public static readonly Color Dark = new Color(0.05f, 0.03f, 0.02f, 0.88f);
    public static readonly Color Housing = new Color32(25, 25, 27, 230); // same as HealthHUD housing
    public static readonly Color HudOrange = new Color32(255, 121, 0, 255); // same as HealthHUD bars
    public static readonly Color Red = new Color32(255, 40, 30, 255);

    /// <summary>Hologram panel that can be clicked through to its buttons (HoloPanel ignores clicks by default).</summary>
    public static HoloPanel Panel(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        HoloPanel p = HoloPanel.Create(parent, name, size);
        p.GetComponent<RectTransform>().anchoredPosition = pos;
        CanvasGroup g = p.GetComponent<CanvasGroup>();
        if (g != null) { g.blocksRaycasts = true; g.interactable = true; }
        return p;
    }

    public static TextMeshProUGUI Text(Transform parent, string content, float size, Color color, Vector2 pos, Vector2 box,
                                       TextAlignmentOptions align = TextAlignmentOptions.Center, bool wrap = false)
    {
        TextMeshProUGUI t = HoloPanel.NewText(parent, "Text", content, size, color, Font);
        HoloPanel.Center(t.rectTransform, pos, box);
        t.alignment = align;
        if (wrap) t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    public static Image Image(Transform parent, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        Image img = HoloPanel.NewImage("Image", parent, color, sprite);
        HoloPanel.Center(img.rectTransform, pos, size);
        return img;
    }

    /// <summary>Button in the menu's style: dim orange plate, bright label, "[ label ]" on hover (ButtonHover).</summary>
    public static Button Button(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick, float fontSize = 30f, bool hoverBrackets = true)
    {
        RectTransform r = HoloPanel.NewRect(label + " Button", parent);
        r.gameObject.SetActive(false);
        HoloPanel.Center(r, pos, size);

        Image plate = r.gameObject.AddComponent<Image>();
        plate.sprite = HoloPanel.RoundedSprite();
        plate.type = UnityEngine.UI.Image.Type.Sliced;
        plate.color = new Color(1f, 0.537f, 0f, 0.32f);
        plate.raycastTarget = true;

        Button b = r.gameObject.AddComponent<Button>();
        ColorBlock cb = b.colors;
        cb.normalColor = new Color(1f, 1f, 1f, 0.6f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 1f);
        cb.selectedColor = new Color(1f, 1f, 1f, 0.8f);
        cb.pressedColor = new Color(1f, 0.85f, 0.6f, 1f);
        cb.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.35f);
        b.colors = cb;
        b.targetGraphic = plate;
        if (onClick != null) b.onClick.AddListener(() => onClick());

        TextMeshProUGUI t = HoloPanel.NewText(r, "Label", label, fontSize, HoloPanel.Bright, Font);
        HoloPanel.Stretch(t.rectTransform, 0f);

        // "[ label ]" while hovered, like the main menu (only for fixed labels: ButtonHover remembers the text)
        if (hoverBrackets) r.gameObject.AddComponent<ButtonHover>();
        r.gameObject.SetActive(true);
        return b;
    }

    public static void SetLabel(Button b, string label)
    {
        if (b == null) return;
        TMP_Text t = b.GetComponentInChildren<TMP_Text>(true);
        if (t != null && t.text != label && t.text != "[ " + label + " ]") t.text = label;
    }

    /// <summary>Single-line text box (TMP_InputField) built in code.</summary>
    public static TMP_InputField Input(Transform parent, string placeholder, Vector2 pos, Vector2 size, bool password = false, int limit = 32)
    {
        RectTransform r = HoloPanel.NewRect("Input " + placeholder, parent);
        r.gameObject.SetActive(false);
        HoloPanel.Center(r, pos, size);

        Image bg = r.gameObject.AddComponent<Image>();
        bg.sprite = HoloPanel.RoundedSprite();
        bg.type = UnityEngine.UI.Image.Type.Sliced;
        bg.color = Dark;
        bg.raycastTarget = true;

        // thin orange frame
        Image frame = HoloPanel.NewImage("Frame", r, new Color(1f, 0.537f, 0f, 0.55f), HoloPanel.RoundedSprite());
        frame.type = UnityEngine.UI.Image.Type.Sliced;
        frame.fillCenter = false;
        HoloPanel.Stretch(frame.rectTransform, 0f);

        RectTransform area = HoloPanel.NewRect("Text Area", r);
        HoloPanel.Stretch(area, 0f);
        area.offsetMin = new Vector2(14f, 4f);
        area.offsetMax = new Vector2(-14f, -4f);
        area.gameObject.AddComponent<RectMask2D>();

        float fs = Mathf.Min(28f, size.y * 0.55f);
        TextMeshProUGUI ph = HoloPanel.NewText(area, "Placeholder", placeholder, fs, new Color(1f, 0.82f, 0.5f, 0.35f), Font);
        HoloPanel.Stretch(ph.rectTransform, 0f);
        ph.alignment = TextAlignmentOptions.Left;
        ph.fontStyle = FontStyles.Italic;

        TextMeshProUGUI txt = HoloPanel.NewText(area, "Text", "", fs, HoloPanel.Bright, Font);
        HoloPanel.Stretch(txt.rectTransform, 0f);
        txt.alignment = TextAlignmentOptions.Left;
        txt.richText = false;

        TMP_InputField input = r.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = txt;
        input.placeholder = ph;
        input.characterLimit = limit;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        input.customCaretColor = true;
        input.caretColor = HoloPanel.Orange;
        input.selectionColor = new Color(1f, 0.537f, 0f, 0.35f);
        input.targetGraphic = bg;
        input.richText = false;

        r.gameObject.SetActive(true);
        return input;
    }

    /// <summary>Full-screen dark layer that also stops clicks reaching the menu behind it.</summary>
    public static Image Blocker(Transform parent, float alpha = 0.78f)
    {
        Image img = HoloPanel.NewImage("Blocker", parent, new Color(0f, 0f, 0f, alpha), null);
        HoloPanel.Stretch(img.rectTransform, 0f);
        img.raycastTarget = true;
        return img;
    }
}
