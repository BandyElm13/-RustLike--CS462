// This file was written or refactored with the assistance of AI coding tools
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "ACTIVE POWERUPS" list in Bandy's hologram style. It slides in from the right edge while any
/// powerup is equipped and shows each one's live status from PowerupEffects
/// (Recharging..., 85m left, 3 jumps left, 12.4s left, ACTIVE). Added automatically by PowerupEffects.
/// </summary>
public class ActivePowerupsPanel : MonoBehaviour
{
    [Tooltip("Rows shown (matches PowerupInventory's Max Equipped).")]
    [SerializeField] private int rows = 3;
    [SerializeField] private float width = 440f;
    [Tooltip("Panel center height on screen (canvas units, 0 = middle).")]
    [SerializeField] private float centerY = 140f;

    private PowerupEffects effects;
    private PowerupInventory inventory;
    private PlayerStats stats;

    private RectTransform panel;
    private TextMeshProUGUI[] rowTexts;
    private float shown;       // 0 = off-screen right, 1 = in place
    private float onX, offX;

    private void Start()
    {
        effects = GetComponent<PowerupEffects>();
        inventory = GetComponent<PowerupInventory>();
        stats = GetComponent<PlayerStats>();
        if (inventory != null) rows = Mathf.Max(rows, inventory.MaxEquipped);
        Build();
    }

    private void Update()
    {
        if (effects == null || panel == null) return;

        bool blocked = PauseMenu.IsPaused || (stats != null && stats.isDead);
        int count = effects.Active.Count;
        bool visible = !blocked && count > 0;

        for (int i = 0; i < rowTexts.Length; i++)
        {
            if (i < count)
            {
                PowerupEffects.ActiveEffect e = effects.Active[i];
                string color = ColorUtility.ToHtmlStringRGB(Powerup.ColorOf(e.Type));
                rowTexts[i].text = "<color=#" + color + ">" + Powerup.DisplayName(e.Type) + "</color>  -  " + e.Status;
            }
            else rowTexts[i].text = "";
        }

        shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        float k = 1f - Mathf.Pow(1f - shown, 3f); // ease out
        panel.anchoredPosition = new Vector2(Mathf.Lerp(offX, onX, k), centerY);
        panel.gameObject.SetActive(shown > 0f);
    }

    private void Build()
    {
        TMP_FontAsset font = inventory != null ? inventory.Font : null;

        Transform canvas = HoloPanel.CreateCanvas(transform, "ActivePowerups_Canvas", 50); // above the HUD, below the pause menu

        const float header = 56f, rowHeight = 40f, pad = 16f;
        float height = header + rows * rowHeight + pad;
        HoloPanel holo = HoloPanel.Create(canvas, "ActivePowerups", new Vector2(width, height));
        panel = holo.GetComponent<RectTransform>();

        // anchored to the right edge of the screen
        panel.anchorMin = panel.anchorMax = new Vector2(1f, 0.5f);
        onX = -width * 0.5f - 24f;
        offX = width * 0.5f + 40f;
        panel.anchoredPosition = new Vector2(offX, centerY);

        TextMeshProUGUI title = HoloPanel.NewText(holo.Content, "Title", "ACTIVE POWERUPS:", 30f, HoloPanel.Orange, font);
        title.alignment = TextAlignmentOptions.Left;
        HoloPanel.Center(title.rectTransform, new Vector2(0f, height * 0.5f - header * 0.5f), new Vector2(width - 40f, header));

        Image divider = HoloPanel.NewImage("Divider", holo.Content, new Color(HoloPanel.Orange.r, HoloPanel.Orange.g, HoloPanel.Orange.b, 0.5f), null);
        HoloPanel.Center(divider.rectTransform, new Vector2(0f, height * 0.5f - header), new Vector2(width - 40f, 2f));

        rowTexts = new TextMeshProUGUI[rows];
        for (int i = 0; i < rows; i++)
        {
            float y = height * 0.5f - header - rowHeight * (i + 0.5f) - 4f;
            TextMeshProUGUI row = HoloPanel.NewText(holo.Content, "Row" + (i + 1), "", 24f, HoloPanel.Orange, font);
            row.alignment = TextAlignmentOptions.Left;
            row.enableAutoSizing = true; row.fontSizeMin = 16f; row.fontSizeMax = 24f; // long statuses ("x3  9 shots left") shrink instead of spilling out
            HoloPanel.Center(row.rectTransform, new Vector2(0f, y), new Vector2(width - 40f, rowHeight));
            rowTexts[i] = row;
        }

        panel.gameObject.SetActive(false);
    }
}
