// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// OPTIONAL. Put this on any object in the Main Menu scene to add a "Continue" button that loads your newest save.
/// It copies the Main Menu's own Options button (same font, colors, hover brackets and hover sound), so it matches
/// by construction, and it only appears when at least one save exists. Nothing else in the Main Menu is changed.
/// </summary>
public class MainMenuContinue : MonoBehaviour
{
    [Tooltip("A button to copy the look from. Empty = the button named 'Options Button'.")]
    [SerializeField] private Button templateButton;
    [SerializeField] private string label = "Continue";
    [Tooltip("Where the new button goes, in canvas units. Only used if the menu has no Play button; normally Continue goes right under Play and the buttons below move down.")]
    [SerializeField] private Vector2 anchoredPosition = new Vector2(-729.1f, 500f);
    [Tooltip("SFX/Select.ogg (filled in automatically in the editor).")]
    [SerializeField] private AudioClip clickSound;

    private Button button;
    private AudioSource audioSource;
    private bool loading;

#if UNITY_EDITOR
    private void Reset()
    {
        if (clickSound == null) clickSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/RustLike-Project/SFX/Select.ogg");
    }
#endif

    private void Start()
    {
        if (!GameSaveSystem.AnySave()) return;

        if (templateButton == null) templateButton = FindByName("Options Button");
        if (templateButton == null)
        {
            Debug.LogWarning("MainMenuContinue: no template button found. Drag the Main Menu's Options Button into 'Template Button'.", this);
            return;
        }

        // Copy the template while it is switched off, so the copy's Awake (ButtonHover reads its label then) sees the new text.
        GameObject src = templateButton.gameObject;
        bool wasActive = src.activeSelf;
        src.SetActive(false);
        GameObject clone = Instantiate(src, src.transform.parent);
        src.SetActive(wasActive);

        clone.name = "Continue Button";
        TMP_Text text = clone.GetComponentInChildren<TMP_Text>(true);
        if (text != null) text.text = label;
        RectTransform rt = clone.GetComponent<RectTransform>();
        if (rt != null) rt.anchoredPosition = PlaceUnderPlay(clone.transform.parent, rt);

        // Strip the template's own actions (e.g. PressPlay / PressQuit if it was one of those).
        MonoBehaviour[] scripts = clone.GetComponents<MonoBehaviour>();
        for (int i = 0; i < scripts.Length; i++)
            if (scripts[i] is PressPlay || scripts[i] is PressQuit) DestroyImmediate(scripts[i]);

        button = clone.GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(OnContinue);
        button.interactable = true;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        clone.SetActive(true);
    }

    /// <summary>
    /// Continue goes in the slot right under Play, and every button below Play moves down one slot
    /// (Play / Continue / Options / Quit). Falls back to Anchored Position if there's no Play button.
    /// </summary>
    private Vector2 PlaceUnderPlay(Transform parent, RectTransform continueRect)
    {
        RectTransform play = null;
        var below = new System.Collections.Generic.List<RectTransform>();
        foreach (Transform child in parent)
        {
            if (child == continueRect.transform || child.GetComponent<Button>() == null) continue;
            if (child.GetComponent<PressPlay>() != null) play = (RectTransform)child;
        }
        if (play == null) return anchoredPosition;

        // Buttons in Play's column, under it.
        float spacing = float.MaxValue;
        foreach (Transform child in parent)
        {
            if (child == continueRect.transform || child == play || child.GetComponent<Button>() == null) continue;
            RectTransform r = (RectTransform)child;
            bool sameColumn = Mathf.Abs(r.anchoredPosition.x - play.anchoredPosition.x) < 1f;
            float gap = play.anchoredPosition.y - r.anchoredPosition.y;
            if (!sameColumn || gap <= 0f) continue;
            below.Add(r);
            spacing = Mathf.Min(spacing, gap); // distance to the next button = one slot
        }
        if (below.Count == 0) spacing = 100f;

        foreach (RectTransform r in below) r.anchoredPosition -= new Vector2(0f, spacing);
        return play.anchoredPosition - new Vector2(0f, spacing);
    }

    private static Button FindByName(string objectName)
    {
        Button[] all = FindObjectsByType<Button>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
            if (all[i].gameObject.name == objectName) return all[i];
        return null;
    }

    private void OnContinue()
    {
        if (!loading) StartCoroutine(ClickThenLoad());
    }

    private IEnumerator ClickThenLoad()
    {
        loading = true;
        button.interactable = false;
        if (clickSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(clickSound, GameAudioSettings.Sfx);
            yield return new WaitForSecondsRealtime(clickSound.length);
        }

        string error;
        int slot = GameSaveSystem.NewestSlot();
        if (slot == 0 || !GameSaveSystem.Load(slot, out error))
        {
            Debug.LogWarning("MainMenuContinue: could not load the newest save.");
            button.interactable = true;
            loading = false;
        }
    }
}
