// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Team panel under the Health / Energy bars (top-left): every OTHER player's astronaut icon, name and
/// health in their slot colour, in the same dark housing + orange segment style as HealthHUD.
/// Shows DOWN (with bleed-out seconds), DEAD, or where they are if they're in another scene.
/// </summary>
public class MpTeamHud : MonoBehaviour
{
    [Tooltip("Top-left corner of the panel, in 1920x1080 units. The HUD bars use 1440x810 units (x1.33): Energy (y -100, 59 tall) ends at about y -212 here.")]
    public Vector2 position = new Vector2(16f, -228f);
    public float rowHeight = 46f;
    private const int Segments = 10;

    private class Row
    {
        public GameObject root;
        public Image icon;
        public TextMeshProUGUI name, status;
        public Image[] segs;
    }

    private Transform canvas;
    private readonly List<Row> rows = new List<Row>();

    private void Start()
    {
        canvas = HoloPanel.CreateCanvas(transform, "MP_TeamHud", 5);
    }

    private void Update()
    {
        if (canvas == null) return;
        int used = 0;
        float blink = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (p.Id == MultiplayerSession.LocalId) continue;
            Row r = GetRow(used);
            Vector2 top = position + new Vector2(0f, -used * (rowHeight + 6f));
            ((RectTransform)r.root.transform).anchoredPosition = top;
            used++;

            r.icon.sprite = MpIcons.For(p.Slot, true);
            r.icon.color = MpIcons.IconTint(p.Slot);
            r.name.text = p.Name;
            r.name.color = p.Color;

            float frac = p.MaxHealth > 0 ? Mathf.Clamp01(p.Health / (float)p.MaxHealth) : 0f;
            int lit = p.Downed || p.Dead ? 0 : Mathf.CeilToInt(frac * Segments);
            bool low = frac <= 0.25f;
            for (int i = 0; i < Segments; i++)
                r.segs[i].color = i < lit ? (low ? MpUi.Red : MpUi.HudOrange) : new Color32(60, 26, 6, 170);

            string status;
            if (!p.HasState) status = "";
            else if (p.Dead) status = "<color=#FF4A3A>DEAD</color>";
            else if (p.Downed)
            {
                Color c = Color.Lerp(MpUi.Red, Color.white, blink);
                status = "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">DOWN" +
                         (p.BleedOutLeft > 0f ? " " + Mathf.CeilToInt(p.BleedOutLeft) + "s" : "") + "</color>";
            }
            else if (p.Paused) status = "<color=#FFD180>PAUSED</color>";
            else status = MpGameScene.Pretty(p.Scene);
            r.status.text = status;
        }
        for (int i = used; i < rows.Count; i++) if (rows[i].root.activeSelf) rows[i].root.SetActive(false);
    }

    private Row GetRow(int index)
    {
        while (rows.Count <= index)
        {
            var r = new Row();
            RectTransform root = HoloPanel.NewRect("Teammate", canvas);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(256f, rowHeight);
            r.root = root.gameObject;

            Image housing = HoloPanel.NewImage("Housing", root, MpUi.Housing, HoloPanel.RoundedSprite());
            housing.type = Image.Type.Sliced;
            HoloPanel.Stretch(housing.rectTransform, 0f);

            r.icon = HoloPanel.NewImage("Icon", root, Color.white, MpIcons.Astronaut());
            r.icon.preserveAspect = true;
            Corner(r.icon.rectTransform, new Vector2(4f, -4f), new Vector2(38f, 38f));

            r.name = HoloPanel.NewText(root, "Name", "", 18f, Color.white, MpUi.Font);
            r.name.alignment = TextAlignmentOptions.Left;
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            Corner(r.name.rectTransform, new Vector2(46f, -2f), new Vector2(120f, 22f));

            r.status = HoloPanel.NewText(root, "Status", "", 16f, HoloPanel.Bright, MpUi.Font);
            r.status.alignment = TextAlignmentOptions.Right;
            Corner(r.status.rectTransform, new Vector2(166f, -2f), new Vector2(84f, 22f));

            r.segs = new Image[Segments];
            float w = 200f / Segments;
            for (int i = 0; i < Segments; i++)
            {
                r.segs[i] = HoloPanel.NewImage("Seg" + i, root, MpUi.HudOrange, HoloPanel.RoundedSprite());
                r.segs[i].type = Image.Type.Sliced;
                Corner(r.segs[i].rectTransform, new Vector2(48f + i * w, -26f), new Vector2(w * 0.78f, 14f));
            }
            rows.Add(r);
        }
        if (!rows[index].root.activeSelf) rows[index].root.SetActive(true);
        return rows[index];
    }

    private static void Corner(RectTransform r, Vector2 topLeft, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.sizeDelta = size;
        r.anchoredPosition = topLeft;
    }
}
