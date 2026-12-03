using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Wave box at the bottom-right of the screen (just above the minimap), in the same style as
/// the Health/Energy/Time/Score HUD (dark rounded housing with a title tab, orange text).
/// Changes with the scene (same rules the project already uses):
///   Planet (a WaveManager is in the scene): title "Wave", e.g. "03   12 left", or "03   next in 4s" in the break.
///   Dungeon (DungeonPlayerSpawner in the scene, no waves): title "Enemies", e.g. "12 left" - the same count
///     DungeonExit uses for "Defeat all enemies to leave (12 left)".
///   Hub: hidden (HubNoCombat turns this component off, like Health / Energy / Time / Score).
/// </summary>
public class WaveCounterHUD : MonoBehaviour
{
    [Tooltip("Offset from the bottom-right corner of the screen (sits on top of the minimap by default).")]
    public Vector2 position = new Vector2(-12f, 219f);
    [Tooltip("Width of the housing (match the minimap width).")]
    public float width = 180f;
    [Tooltip("Height of the body under the title tab (Energy uses 21).")]
    public float bodyHeight = 21f;
    public string title = "Wave";
    [Tooltip("Dungeon only: show an 'enemies left' box (the dungeon exit needs every enemy dead).")]
    public bool showEnemiesInDungeon = true;
    public string dungeonTitle = "Enemies";
    public float waveFontSize = 22f;
    [Tooltip("Size of the 'enemies left' / 'next wave' part, relative to the wave number.")]
    [Range(0.3f, 1f)] public float detailScale = 0.65f;
    public Color orange = new Color32(255, 121, 0, 255);
    public Color housingColor = new Color32(25, 25, 27, 255);
    public TMP_FontAsset customFont;

    private WaveManager waveManager;
    private TextMeshProUGUI titleText;
    private float titleFontSize;
    private bool dungeonMode;
    private GameObject housingObject;
    private TextMeshProUGUI waveText;
    private float nextSearchTime;
    private int lastWave = -1, lastDetail = -1;
    private bool lastBreak;

    private void Start()
    {
        int w = Mathf.RoundToInt(width);
        int h = Mathf.RoundToInt(bodyHeight) + 38;
        float tabX = w - 40f; // title tab on the right, like Score

        Image housing = HealthHUD.CreateElement<Image>(transform, "Wave_Housing", Vector2.zero, new Vector2(w, h));
        RectTransform rect = housing.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = position;

        housing.color = new Color(housingColor.r, housingColor.g, housingColor.b, 0.9f);
        housing.sprite = HealthHUD.CreateSprite(w, h, (x, y) => Mathf.Min(
            HealthHUD.RoundedDistance(x, y, tabX, h - 14f, 40f, 14f, 6.75f),
            HealthHUD.RoundedDistance(x, y, w / 2f, (h - 19f) / 2f, w / 2f, (h - 23f) / 2f, 6.75f)));

        titleText = HealthHUD.CreateText(housing.transform, title, new Vector2(tabX - 40f, 0f), new Vector2(80f, 28f), orange, customFont);
        titleFontSize = titleText.fontSize;

        waveText = HealthHUD.CreateText(housing.transform, "Wave", new Vector2(0f, -21f), new Vector2(w, h - 23f), orange, customFont);
        waveText.fontSize = waveFontSize;

        housingObject = housing.gameObject;
        housingObject.SetActive(false); // shown once a WaveManager (or the dungeon) is found
    }

    private void OnEnable()
    {
        lastWave = -1; // redraw on the next Update
        if (housingObject != null) housingObject.SetActive(waveManager != null || dungeonMode);
    }

    private void OnDisable()
    {
        if (housingObject != null) housingObject.SetActive(false);
    }

    private void SetTitle(string text)
    {
        titleText.text = text;
        // "Enemies" is longer than "Wave": shrink it to fit the tab.
        titleText.fontSize = text.Length > 5 ? titleFontSize * 0.8f : titleFontSize;
        lastWave = -1;
    }

    // Dungeon: living enemies, counted like DungeonExit.AliveEnemies().
    private void ShowEnemiesLeft()
    {
        int alive = 0;
        System.Collections.Generic.IReadOnlyList<EnemyStats> enemies = EnemyStats.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
            if (enemies[i] != null && !enemies[i].IsDead) alive++;

        if (alive == lastDetail && lastWave == -2) return;
        lastDetail = alive; lastWave = -2;
        string size = "<size=" + Mathf.RoundToInt(detailScale * 100f) + "%>";
        waveText.text = "<mspace=0.6em>" + alive.ToString("D2") + "</mspace>   " + size + "left</size>";
    }

    private void Update()
    {
        if (waveText == null) return;

        if (waveManager == null)
        {
            if (Time.unscaledTime >= nextSearchTime)
            {
                nextSearchTime = Time.unscaledTime + 1f;
                waveManager = FindAnyObjectByType<WaveManager>();
                // No waves here: is this the dungeon? (same check GameSaveSystem uses)
                dungeonMode = waveManager == null && showEnemiesInDungeon &&
                              FindAnyObjectByType<DungeonPlayerSpawner>() != null;
                if (waveManager != null || dungeonMode) SetTitle(dungeonMode ? dungeonTitle : title);
            }

            if (dungeonMode)
            {
                if (!housingObject.activeSelf) housingObject.SetActive(true);
                ShowEnemiesLeft();
                return;
            }

            bool show = waveManager != null;
            if (housingObject.activeSelf != show) housingObject.SetActive(show);
            if (!show) return;
        }

        int wave = Mathf.Max(0, waveManager.CurrentWave);
        bool onBreak = waveManager.IsBetweenWaves;
        int detail = onBreak ? Mathf.CeilToInt(waveManager.TimeUntilNextWave) : waveManager.EnemiesRemaining;
        if (wave == lastWave && detail == lastDetail && onBreak == lastBreak) return;
        lastWave = wave; lastDetail = detail; lastBreak = onBreak;

        string size = "<size=" + Mathf.RoundToInt(detailScale * 100f) + "%>";
        string second = onBreak ? "next in " + detail + "s" : detail + " left";
        // Monospaced digits so the text doesn't wiggle as numbers change.
        waveText.text = "<mspace=0.6em>" + wave.ToString("D2") + "</mspace>   " + size + second + "</size>";
    }
}
