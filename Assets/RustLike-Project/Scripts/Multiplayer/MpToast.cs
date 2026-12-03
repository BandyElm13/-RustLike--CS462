using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// On-screen notices for multiplayer (top of the screen, pause-menu hologram style), e.g.
/// "BANDY IS DOWN - hold T next to them to revive". Lives on the Multiplayer object, so it works in every scene.
/// </summary>
public class MpToast : MonoBehaviour
{
    private class Line { public HoloPanel panel; public TextMeshProUGUI text; public Image icon; public float until; }

    private static MpToast instance;
    private Transform canvas;
    private readonly List<Line> lines = new List<Line>();
    private AudioSource audioSource;

    private void Awake()
    {
        instance = this;
        canvas = HoloPanel.CreateCanvas(transform, "MP_Toasts", 300);
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    /// <summary>Show a notice. iconColor (optional) adds the player's astronaut icon; ping plays the alert sound.</summary>
    public static void Show(string message, Color textColor, float seconds = 4f, Color? iconColor = null, bool ping = false)
    {
        if (instance == null) return;
        instance.Add(message, textColor, seconds, iconColor);
        if (ping && instance.audioSource != null)
            instance.audioSource.PlayOneShot(MpIcons.PingSound(), 0.8f * GameAudioSettings.Sfx);
    }

    private void Add(string message, Color textColor, float seconds, Color? iconColor)
    {
        if (lines.Count >= 4) { Destroy(lines[0].panel.gameObject); lines.RemoveAt(0); }

        HoloPanel panel = HoloPanel.Create(canvas, "Toast", new Vector2(820f, 64f));
        TextMeshProUGUI t = HoloPanel.NewText(panel.Content, "Text", message, 28f, textColor, MpUi.Font);
        HoloPanel.Stretch(t.rectTransform, 0f);
        t.rectTransform.offsetMin = new Vector2(iconColor.HasValue ? 70f : 16f, 0f);
        Image icon = null;
        if (iconColor.HasValue)
        {
            // the player's picture icon if their colour is a slot colour (pings name a player), else the tinted astronaut
            int slot = System.Array.IndexOf(MpConfig.SlotColors, iconColor.Value);
            icon = slot >= 0
                ? HoloPanel.NewImage("Icon", panel.Content, MpIcons.IconTint(slot), MpIcons.For(slot, true))
                : HoloPanel.NewImage("Icon", panel.Content, iconColor.Value, MpIcons.Astronaut());
            icon.preserveAspect = true;
            HoloPanel.Center(icon.rectTransform, new Vector2(-410f + 38f, 0f), new Vector2(52f, 52f));
        }
        panel.Glitch();
        lines.Add(new Line { panel = panel, text = t, icon = icon, until = Time.unscaledTime + seconds });
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        for (int i = lines.Count - 1; i >= 0; i--)
            if (now > lines[i].until || lines[i].panel == null)
            {
                if (lines[i].panel != null) Destroy(lines[i].panel.gameObject);
                lines.RemoveAt(i);
            }
        for (int i = 0; i < lines.Count; i++)
        {
            var rt = lines[i].panel.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -150f - i * 74f);
            if (lines[i].icon != null && lines[i].until - now > 0.5f)
            {
                Color c = lines[i].icon.color;
                c.a = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(now * 5f)); // gentle blink
                lines[i].icon.color = c;
            }
        }
    }
}
