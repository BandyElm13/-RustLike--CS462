// This file was written or refactored with the assistance of AI coding tools
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Spectate strip along the bottom of the screen, drawn like the Time / Score / Wave HUD:
/// dark rounded housing, orange title tab, orange digits. The body is the sketch's
/// "A [ name ] D": Move Left and Move Right (A and D unless rebound) switch teammates,
/// and the name is in that player's slot colour, same as the team panel.
/// </summary>
public class MpSpectateHud : MonoBehaviour
{
    private static readonly Color Orange = new Color32(255, 121, 0, 255);
    private static readonly Color HousingColor = new Color32(25, 25, 27, 255);
    private static readonly Color KeyColor = new Color(1f, 0.82f, 0.5f, 1f); // HoloPanel.Bright, same as other prompts

    private TextMeshProUGUI leftKey;
    private TextMeshProUGUI nameText;
    private TextMeshProUGUI rightKey;
    private string shownName = "";
    private string shownLeft = "";
    private string shownRight = "";

    private void Awake() => Build();

    public void Refresh()
    {
        if (nameText == null) return;

        string left = GameKeys.KeyName(GameAction.Left);
        string right = GameKeys.KeyName(GameAction.Right);
        MpPlayer watched = MpSpectate.Watched;
        string name = watched != null && !string.IsNullOrEmpty(watched.Name) ? watched.Name : "...";
        Color color = watched != null ? watched.Color : Orange;

        if (left != shownLeft) { shownLeft = left; leftKey.text = left; }
        if (right != shownRight) { shownRight = right; rightKey.text = right; }
        if (name != shownName) { shownName = name; nameText.text = name; }
        if (nameText.color != color) nameText.color = color;
    }

    private void Build()
    {
        const float width = 520f;
        const float bodyHeight = 36f;
        float w = width;
        float h = bodyHeight + 38f;
        float cx = w * 0.5f;

        Transform canvas = HoloPanel.CreateCanvas(transform, "MP_Spectate_Canvas", 80);

        Image housing = HealthHUD.CreateElement<Image>(canvas, "Spectate_Housing", Vector2.zero, new Vector2(w, h));
        RectTransform rect = housing.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 36f);

        housing.color = new Color(HousingColor.r, HousingColor.g, HousingColor.b, 0.9f);
        // Same shape as the Time HUD (title tab + body). The tab is wider so "Spectate" fits.
        int iw = Mathf.RoundToInt(w);
        int ih = Mathf.RoundToInt(h);
        housing.sprite = HealthHUD.CreateSprite(iw, ih, (x, y) => Mathf.Min(
            HealthHUD.RoundedDistance(x, y, cx, ih - 14f, 62f, 14f, 6.75f),
            HealthHUD.RoundedDistance(x, y, cx, (ih - 19f) * 0.5f, cx, (ih - 23f) * 0.5f, 6.75f)));

        HealthHUD.CreateText(housing.transform, "Spectate", new Vector2(cx - 60f, 0f), new Vector2(120f, 28f), Orange, MpUi.Font);

        float bodyY = -21f;
        float bodyH = h - 23f;
        leftKey = HealthHUD.CreateText(housing.transform, "A", new Vector2(8f, bodyY), new Vector2(96f, bodyH), KeyColor, MpUi.Font);
        nameText = HealthHUD.CreateText(housing.transform, "...", new Vector2(104f, bodyY), new Vector2(w - 208f, bodyH), Orange, MpUi.Font);
        rightKey = HealthHUD.CreateText(housing.transform, "D", new Vector2(w - 104f, bodyY), new Vector2(96f, bodyH), KeyColor, MpUi.Font);

        leftKey.fontSize = 24f;
        rightKey.fontSize = 24f;
        nameText.fontSize = 26f;
        nameText.overflowMode = TextOverflowModes.Ellipsis;
        nameText.richText = false;

        Refresh();
    }
}
