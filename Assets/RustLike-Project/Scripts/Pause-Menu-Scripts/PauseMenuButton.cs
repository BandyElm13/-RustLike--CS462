using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One hologram button of the pause menu. Behaves like the Main Menu's ButtonHover ("[ Label ]" with a hover sound)
/// and adds a soft glow bar and a small hologram jitter on hover. Everything runs on unscaled time, because the
/// pause menu runs with Time.timeScale = 0. Created and configured by PauseMenu.
/// </summary>
public class PauseMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    public TMP_Text label;
    public Image glow;          // soft bar behind the text
    public Image accent;        // thin bar on the left edge
    public Button button;

    public string prefix = "[ ";
    public string suffix = " ]";
    public bool usePrefix = true;

    public Color glowColor = new Color(1f, 0.5372549f, 0f, 0.20f);
    public float jitterPixels = 1.5f;     // steady tiny shake while highlighted
    public float burstPixels = 6f;        // shake right when it gets highlighted
    public float glowSpeed = 14f;

    public System.Action<PauseMenuButton> Hovered; // PauseMenu plays the hover sound

    private string baseText = "";
    private bool highlighted;
    private float burstUntil;
    private float nextJitter;
    private float glowAmount;
    private Vector2 labelRest;
    private bool restKnown;

    public bool Highlighted { get { return highlighted; } }

    private void Awake()
    {
        CacheRest();
    }

    private void CacheRest()
    {
        if (restKnown || label == null) return;
        labelRest = label.rectTransform.anchoredPosition;
        restKnown = true;
    }

    /// <summary>Set the text (plain or rich). The hover brackets are added around it.</summary>
    public void SetLabel(string text)
    {
        baseText = text ?? "";
        ApplyText();
    }

    private void ApplyText()
    {
        if (label == null) return;
        label.text = (highlighted && usePrefix) ? prefix + baseText + suffix : baseText;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button != null && !button.interactable) return;
        // One highlighted button at a time: the hovered one also becomes the selected one.
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        Highlight();
    }
    public void OnPointerExit(PointerEventData eventData)
    {
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
            EventSystem.current.SetSelectedGameObject(null);
        Unhighlight();
    }
    public void OnSelect(BaseEventData eventData) { if (button == null || button.interactable) Highlight(); }
    public void OnDeselect(BaseEventData eventData) { Unhighlight(); }

    private void OnEnable()
    {
        glowAmount = 0f;
        if (glow != null) glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        if (accent != null) accent.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        highlighted = false;
        ApplyText();
    }

    private void OnDisable()
    {
        Unhighlight();
        if (label != null && restKnown) label.rectTransform.anchoredPosition = labelRest;
    }

    private void Highlight()
    {
        if (highlighted) return;
        highlighted = true;
        burstUntil = Time.unscaledTime + 0.14f;
        ApplyText();
        if (Hovered != null) Hovered(this);
    }

    private void Unhighlight()
    {
        if (!highlighted) return;
        highlighted = false;
        ApplyText();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float target = highlighted ? 1f : 0f;
        glowAmount = Mathf.MoveTowards(glowAmount, target, dt * glowSpeed);

        if (glow != null)
        {
            float flick = highlighted ? 0.85f + 0.15f * Mathf.PerlinNoise(Time.unscaledTime * 25f, 1.3f) : 1f;
            glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * glowAmount * flick);
        }
        if (accent != null)
            accent.color = new Color(glowColor.r, glowColor.g, glowColor.b, Mathf.Clamp01(glowAmount) * 0.95f);

        if (label == null) return;
        CacheRest();
        if (highlighted && Time.unscaledTime >= nextJitter)
        {
            nextJitter = Time.unscaledTime + 0.04f;
            float amp = Time.unscaledTime < burstUntil ? burstPixels : jitterPixels * (Random.value < 0.25f ? 1f : 0.2f);
            label.rectTransform.anchoredPosition = labelRest + new Vector2(Random.Range(-amp, amp), Random.Range(-amp, amp) * 0.25f);
        }
        else if (!highlighted)
        {
            label.rectTransform.anchoredPosition = Vector2.Lerp(label.rectTransform.anchoredPosition, labelRest, 0.5f);
        }
    }
}
