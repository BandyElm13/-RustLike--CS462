using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Minimap box at the bottom-right of the screen, in the same style as the Health/Energy/
/// Time/Score HUD (dark rounded housing with a title tab, orange text), with the map itself
/// drawn as a small pause-menu hologram panel (orange edges, corner brackets, scanlines).
///
/// Planet scenes: a small orthographic camera hovers above the player looking straight down at
/// the planet's center (GravityAttractor) and renders into a RenderTexture, sized so the whole
/// side of the planet you're on fits. You are the orange arrow in the middle; enemies are red
/// dots (enemies on the far side of the planet sit faded on the rim, in their direction).
/// Flat scenes (dungeon, world gravity): a local top-down map around the player instead, cut
/// just above the player's head so ceilings don't cover it. See "Flat Scenes".
/// Enemies come from EnemyStats.ActiveEnemies, so every spawner's enemies show up and dots
/// disappear as soon as an enemy dies.
/// </summary>
public class MinimapHUD : MonoBehaviour
{
    public enum FlatSceneMode { Hide, DungeonOnly, Always }

    [Tooltip("Offset from the bottom-right corner of the screen.")]
    public Vector2 position = new Vector2(-12f, 12f);
    [Tooltip("Width and height of the map screen inside the housing.")]
    public float mapSize = 164f;
    public string title = "Map";
    public Color orange = new Color32(255, 121, 0, 255);
    public Color housingColor = new Color32(25, 25, 27, 255);
    [Tooltip("Enemy dots (same red as the low-health warning).")]
    public Color enemyColor = new Color32(255, 40, 30, 255);
    [Tooltip("Tint over the rendered map. White = true colors.")]
    public Color mapTint = new Color(1f, 0.86f, 0.7f, 1f);
    [Tooltip("Color of space / empty areas behind the map.")]
    public Color backgroundColor = new Color(0.05f, 0.03f, 0.02f, 1f);
    public TMPro.TMP_FontAsset customFont;

    [Header("Hologram frame (same look as the pause menu)")]
    [Tooltip("Pause menu hologram orange, used for the frame edges and scanlines.")]
    public Color hologramTint = new Color(1f, 0.5372549f, 0f, 1f);
    [Tooltip("Corner bracket color (pause menu: warm bright orange).")]
    public Color bracketColor = new Color(1f, 0.82f, 0.5f, 1f);
    [Range(0f, 0.5f)] public float scanlineOpacity = 0.10f;
    [Range(2, 12)] public int scanlinePeriod = 4;
    [Tooltip("Scanline crawl speed in pixels per second (pause menu: 14).")]
    public float scanlineScroll = 14f;
    public float bracketLength = 14f;
    public float bracketThickness = 2.5f;

    [Header("Markers")]
    public float playerMarkerSize = 16f;
    public float enemyDotSize = 7f;
    [Tooltip("Opacity of enemies that are off the map (far side of the planet / out of range), pinned to the edge.")]
    [Range(0f, 1f)] public float offMapEnemyAlpha = 0.4f;

    [Header("Map Camera")]
    [Tooltip("Resolution of the map texture. 256 is plenty for a small HUD map.")]
    public int textureSize = 256;
    [Tooltip("1 = planet edge touches the map edge. Higher shows space around the planet, lower zooms in on the player.")]
    public float planetFill = 1.1f;
    [Tooltip("ON: the direction you face is always up on the map. OFF: the map stays fixed and the arrow turns.")]
    public bool rotateWithPlayer = true;
    [Tooltip("Layers drawn on the map. UI is excluded by default.")]
    public LayerMask mapLayers = ~(1 << 5);

    [Header("Flat Scenes (no planet)")]
    [Tooltip("Hide: map only on planets. DungeonOnly: also a local top-down map in the dungeon (found via DungeonPlayerSpawner, like GameSaveSystem does). Always: any flat scene. The Hub never shows the map: HubNoCombat turns this component off.")]
    public FlatSceneMode flatScenes = FlatSceneMode.DungeonOnly;
    [Tooltip("Half-width of the area shown around the player in flat scenes (world units).")]
    public float flatViewRadius = 30f;
    [Tooltip("The flat map camera sits this far above the player, so ceilings above that are not drawn.")]
    public float flatCeilingCut = 2.5f;

    private Transform player;
    private GravityAttractor planet;
    private bool flatMode;
    private float planetRadius = -1f;
    private float nextSearchTime;

    private GameObject housingObject;
    private RectTransform mapRect;
    private RawImage mapImage;
    private Image playerMarker;
    private Sprite dotSprite;
    private readonly List<Image> enemyDots = new List<Image>();

    private readonly List<Image> teammateIcons = new List<Image>();
    private readonly List<Image> teammateRings = new List<Image>();
    private Sprite ringSprite;
    private RawImage scanlines;
    private float scanScroll;

    private Camera mapCamera;
    private RenderTexture mapTexture;
    private bool savedFog;

    [Tooltip("Multiplayer: size of teammate icons (their astronaut in their colour).")]
    public float teammateIconSize = 18f;

        // ---- Multiplayer hook (empty in solo, so the map looks exactly as before) ----
/// <summary>A teammate on the map. Filled every frame by Multiplayer/MpGameScene.</summary>
public struct ExtraMarker
{
    public Vector3 position;
    public Color color;
    public Sprite icon;
    public bool highlight;   // downed: blinks with a pulsing ring so it's easy to find
}
public static readonly List<ExtraMarker> ExtraMarkers = new List<ExtraMarker>();
/// <summary>Multiplayer: your own arrow in your slot colour. null = normal HUD orange.</summary>
public static Color? LocalMarkerColor;

[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
private static void ResetExtraMarkers() { ExtraMarkers.Clear(); LocalMarkerColor = null; }



    private void Start()
    {
        int w = Mathf.RoundToInt(mapSize) + 16;
        int h = Mathf.RoundToInt(mapSize) + 35;
        float tabX = w - 40f; // title tab on the right, like Score

        Image housing = HealthHUD.CreateElement<Image>(transform, "Minimap_Housing", Vector2.zero, new Vector2(w, h));
        RectTransform rect = housing.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = position;
        housing.color = new Color(housingColor.r, housingColor.g, housingColor.b, 0.9f);
        housing.sprite = HealthHUD.CreateSprite(w, h, (x, y) => Mathf.Min(
            HealthHUD.RoundedDistance(x, y, tabX, h - 14f, 40f, 14f, 6.75f),
            HealthHUD.RoundedDistance(x, y, w / 2f, (h - 19f) / 2f, w / 2f, (h - 23f) / 2f, 6.75f)));
        housingObject = housing.gameObject;

        HealthHUD.CreateText(housing.transform, title, new Vector2(tabX - 40f, 0f), new Vector2(80f, 28f), orange, customFont);

        // Map screen: a small hologram panel like the pause menu's (square, clipped with a
        // RectMask2D, dark orange-tinted fill, scrolling scanlines, thin orange edges and
        // bright corner brackets).
        int m = Mathf.RoundToInt(mapSize);
        Image screen = HealthHUD.CreateElement<Image>(housing.transform, "Minimap_Screen", new Vector2(8f, -27f), new Vector2(m, m));
        screen.color = backgroundColor;
        screen.gameObject.AddComponent<RectMask2D>();
        mapRect = screen.rectTransform;

        mapImage = HealthHUD.CreateElement<RawImage>(mapRect, "Minimap_Render", Vector2.zero, Vector2.zero);
        Stretch(mapImage.rectTransform);
        mapImage.color = mapTint;
        mapImage.enabled = false;

        if (scanlineOpacity > 0f)
        {
            scanlines = HealthHUD.CreateElement<RawImage>(mapRect, "Minimap_Scanlines", Vector2.zero, Vector2.zero);
            Stretch(scanlines.rectTransform);
            scanlines.texture = CreateScanTexture(Mathf.Max(2, scanlinePeriod));
            scanlines.color = new Color(hologramTint.r, hologramTint.g, hologramTint.b, scanlineOpacity);
        }

        BuildFrame(housing.transform, new Vector2(8f, -27f), m);

        dotSprite = CreateMarkerSprite(false);
        playerMarker = HealthHUD.CreateElement<Image>(mapRect, "Minimap_Player", Vector2.zero, new Vector2(playerMarkerSize, playerMarkerSize));
        Center(playerMarker.rectTransform);
        playerMarker.sprite = CreateMarkerSprite(true);
        playerMarker.color = orange;

        housingObject.SetActive(false); // shown once a player (and planet or dungeon) is found
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        // Turned off (e.g. by HubNoCombat): hide the box and stop the map camera.
        if (housingObject != null) housingObject.SetActive(false);
        if (mapCamera != null) mapCamera.enabled = false;
    }

    private void OnDestroy()
    {
        if (mapCamera != null) Destroy(mapCamera.gameObject);
        if (mapTexture != null)
        {
            mapTexture.Release();
            Destroy(mapTexture);
        }
    }

    private void LateUpdate()
    {
        if (housingObject == null) return;

        bool ready = FindWorld();
        if (housingObject.activeSelf != ready) housingObject.SetActive(ready);
        if (mapCamera != null) mapCamera.enabled = ready;
        if (!ready) return;

        if (mapCamera == null) CreateMapCamera();

        if (scanlines != null)
        {
            // Same crawl as the pause menu (unscaled, so it keeps moving while paused).
            scanScroll = Mathf.Repeat(scanScroll + Time.unscaledDeltaTime * scanlineScroll / Mathf.Max(1, scanlinePeriod), 1f);
            scanlines.uvRect = new Rect(0f, scanScroll, 1f, mapSize / Mathf.Max(1, scanlinePeriod));
        }

        // --- place the map camera
        Vector3 up, mapUp, center = Vector3.zero;
        Vector3 facing;
        if (flatMode)
        {
            up = Vector3.up;
            facing = Vector3.ProjectOnPlane(player.forward, up);
            mapUp = rotateWithPlayer ? facing : Vector3.forward;
            if (mapUp.sqrMagnitude < 0.0001f) mapUp = Vector3.forward;
            mapUp.Normalize();

            float above = Mathf.Max(0.5f, flatCeilingCut);
            mapCamera.transform.SetPositionAndRotation(player.position + up * above, Quaternion.LookRotation(-up, mapUp));
            mapCamera.orthographicSize = Mathf.Max(1f, flatViewRadius);
            mapCamera.nearClipPlane = 0.05f;
            mapCamera.farClipPlane = above + 50f;
        }
        else
        {
            center = planet.Center;
            up = player.position - center;
            if (up.sqrMagnitude < 0.0001f) return;
            up.Normalize();

            facing = Vector3.ProjectOnPlane(player.forward, up);
            mapUp = rotateWithPlayer ? facing : Vector3.ProjectOnPlane(planet.transform.forward, up);
            if (mapUp.sqrMagnitude < 0.0001f) mapUp = Vector3.ProjectOnPlane(planet.transform.up, up);
            if (mapUp.sqrMagnitude < 0.0001f) mapUp = Vector3.ProjectOnPlane(Vector3.forward, up);
            mapUp.Normalize();

            float distance = planetRadius * 3f;
            mapCamera.transform.SetPositionAndRotation(center + up * distance, Quaternion.LookRotation(-up, mapUp));
            mapCamera.orthographicSize = planetRadius * Mathf.Max(0.05f, planetFill);
            mapCamera.nearClipPlane = 0.3f;
            mapCamera.farClipPlane = distance + planetRadius; // nothing needed past the far side
        }
        mapCamera.cullingMask = mapLayers;
        mapCamera.backgroundColor = backgroundColor;
        mapImage.color = mapTint;

        // --- player arrow (always in the middle)
        float angle = 0f;
        if (!rotateWithPlayer && facing.sqrMagnitude > 0.0001f)
            angle = -Vector3.SignedAngle(mapUp, facing, up); // world clockwise -> UI counter-clockwise
        playerMarker.rectTransform.localEulerAngles = new Vector3(0f, 0f, angle);
        playerMarker.color = LocalMarkerColor ?? orange;

        UpdateEnemyDots(center, up);
        UpdateTeammates(center, up);
    }



    // ---------------------------------------------------------------- teammates (multiplayer)

private void UpdateTeammates(Vector3 center, Vector3 up)
{
    Vector2 half = mapRect.rect.size * 0.5f;
    int used = 0;
    float blink = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);

    for (int i = 0; i < ExtraMarkers.Count; i++)
    {
        ExtraMarker mk = ExtraMarkers[i];
        Vector3 pos = mk.position;
        bool offMap = false;

        if (!flatMode && Vector3.Dot(pos - center, up) < 0f)
        {
            Vector3 dir = Vector3.ProjectOnPlane(pos - center, up);
            if (dir.sqrMagnitude < 0.0001f) continue;
            pos = center + dir.normalized * planetRadius;
            offMap = true;
        }

        Vector3 vp = mapCamera.WorldToViewportPoint(pos);
        Vector2 p = new Vector2((vp.x - 0.5f) * 2f * half.x, (vp.y - 0.5f) * 2f * half.y);
        float edgeX = half.x - teammateIconSize * 0.5f, edgeY = half.y - teammateIconSize * 0.5f;
        if (Mathf.Abs(p.x) > edgeX || Mathf.Abs(p.y) > edgeY)
        {
            float s = Mathf.Min(edgeX / Mathf.Max(0.001f, Mathf.Abs(p.x)), edgeY / Mathf.Max(0.001f, Mathf.Abs(p.y)));
            p *= s;
            offMap = true;
        }

        Image icon = GetTeammate(used, teammateIcons, "Minimap_Teammate", mk.icon != null ? mk.icon : dotSprite, teammateIconSize);
        Image ring = GetTeammate(used, teammateRings, "Minimap_TeammateRing", ringSprite, teammateIconSize * 2f);
        used++;

        icon.sprite = mk.icon != null ? mk.icon : dotSprite;
        icon.rectTransform.anchoredPosition = p;
        Color c = mk.highlight ? Color.Lerp(mk.color, Color.white, blink) : mk.color;
        c.a = offMap ? 0.6f : 1f;
        icon.color = c;

        ring.gameObject.SetActive(mk.highlight);
        if (mk.highlight)
        {
            float t = Mathf.Repeat(Time.unscaledTime * 1.2f, 1f);
            ring.rectTransform.anchoredPosition = p;
            ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.3f, t);
            Color rc = mk.color;
            rc.a = 1f - t;
            ring.color = rc;
        }
    }

    for (int i = used; i < teammateIcons.Count; i++)
    {
        if (teammateIcons[i].gameObject.activeSelf) teammateIcons[i].gameObject.SetActive(false);
        if (teammateRings[i].gameObject.activeSelf) teammateRings[i].gameObject.SetActive(false);
    }
    playerMarker.rectTransform.SetAsLastSibling(); // your own arrow stays on top
}

private Image GetTeammate(int index, List<Image> pool, string name, Sprite sprite, float size)
{
    while (pool.Count <= index)
    {
        Image d = HealthHUD.CreateElement<Image>(mapRect, name, Vector2.zero, new Vector2(size, size));
        Center(d.rectTransform);
        d.sprite = sprite;
        d.preserveAspect = true;
        pool.Add(d);
    }
    Image img = pool[index];
    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
    return img;
}

    // ---------------------------------------------------------------- enemies

    private void UpdateEnemyDots(Vector3 center, Vector3 up)
    {
        IReadOnlyList<EnemyStats> enemies = EnemyStats.ActiveEnemies;
        Vector2 half = mapRect.rect.size * 0.5f;
        int used = 0;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyStats enemy = enemies[i];
            if (enemy == null || enemy.IsDead) continue;

            Vector3 pos = enemy.transform.position;
            bool offMap = false;

            if (!flatMode && Vector3.Dot(pos - center, up) < 0f)
            {
                // Far side of the planet: pin to the rim in the enemy's direction.
                Vector3 dir = Vector3.ProjectOnPlane(pos - center, up);
                if (dir.sqrMagnitude < 0.0001f) continue;
                pos = center + dir.normalized * planetRadius;
                offMap = true;
            }

            Vector3 vp = mapCamera.WorldToViewportPoint(pos);
            Vector2 p = new Vector2((vp.x - 0.5f) * 2f * half.x, (vp.y - 0.5f) * 2f * half.y);

            // Out of the map area (flat scenes / zoomed in): pin to the edge.
            float edgeX = half.x - enemyDotSize * 0.5f, edgeY = half.y - enemyDotSize * 0.5f;
            if (Mathf.Abs(p.x) > edgeX || Mathf.Abs(p.y) > edgeY)
            {
                float s = Mathf.Min(edgeX / Mathf.Max(0.001f, Mathf.Abs(p.x)), edgeY / Mathf.Max(0.001f, Mathf.Abs(p.y)));
                p *= s;
                offMap = true;
            }

            Image dot = GetDot(used++);
            dot.rectTransform.anchoredPosition = p;
            Color c = enemyColor;
            c.a = offMap ? offMapEnemyAlpha : 1f;
            dot.color = c;
        }

        for (int i = used; i < enemyDots.Count; i++)
            if (enemyDots[i].gameObject.activeSelf) enemyDots[i].gameObject.SetActive(false);

    }

    private Image GetDot(int index)
    {
        while (enemyDots.Count <= index)
        {
            Image d = HealthHUD.CreateElement<Image>(mapRect, "Minimap_Enemy", Vector2.zero, new Vector2(enemyDotSize, enemyDotSize));
            Center(d.rectTransform);
            d.sprite = dotSprite;
            enemyDots.Add(d);
            playerMarker.rectTransform.SetAsLastSibling(); // keep the arrow on top of the dots
        }
        Image dot = enemyDots[index];
        if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
        return dot;
    }

    // ---------------------------------------------------------------- world lookup

    private bool FindWorld()
    {
        if (player != null && (flatMode || (planet != null && planetRadius > 0f))) return true;
        if (Time.unscaledTime < nextSearchTime) return false;
        nextSearchTime = Time.unscaledTime + 0.5f;

        if (player == null)
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null) player = tagged.transform;
        }
        if (player == null) return false;

        // Same rule as WaveManager: the player's gravity decides planet vs flat.
        GravityBody body = player.GetComponentInParent<GravityBody>();
        planet = body != null ? (body.useWorldGravity ? null : body.ActiveAttractor) : GravityAttractor.Main;

        if (planet != null)
        {
            flatMode = false;
            planetRadius = MeasurePlanetRadius();
            return planetRadius > 0f;
        }

        flatMode = flatScenes == FlatSceneMode.Always ||
                   (flatScenes == FlatSceneMode.DungeonOnly && FindAnyObjectByType<DungeonPlayerSpawner>() != null);
        return flatMode;
    }

    private float MeasurePlanetRadius()
    {
        float standing = Vector3.Distance(player.position, planet.Center);
        Collider col = planet.GetComponent<Collider>();
        if (col != null)
        {
            Bounds b = col.bounds;
            float r = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
            // Trust the collider only if it's roughly the ground the player stands on.
            if (standing <= 0.01f || (r > standing * 0.5f && r < standing * 2f)) return r;
        }
        return standing;
    }

    // ---------------------------------------------------------------- setup helpers

    private void CreateMapCamera()
    {
        int size = Mathf.Clamp(textureSize, 64, 1024);
        mapTexture = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32) { name = "Minimap_RT" };
        mapTexture.Create();

        GameObject camGO = new GameObject("Minimap_Camera");
        mapCamera = camGO.AddComponent<Camera>();
        mapCamera.orthographic = true;
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.backgroundColor = backgroundColor;
        mapCamera.cullingMask = mapLayers;
        mapCamera.targetTexture = mapTexture;
        mapCamera.depth = -10f;
        mapCamera.allowHDR = false;
        mapCamera.allowMSAA = false;
        mapCamera.useOcclusionCulling = false;

        mapImage.texture = mapTexture;
        mapImage.enabled = true;
    }

    // Pause-menu frame: 2px orange edges at 85% plus bright corner brackets, drawn over the map screen.
    private void BuildFrame(Transform parent, Vector2 topLeft, float size)
    {
        Color line = new Color(hologramTint.r, hologramTint.g, hologramTint.b, 0.85f);
        float t = 2f;
        FrameBar(parent, "Minimap_Edge_Top", topLeft, new Vector2(size, t), line);
        FrameBar(parent, "Minimap_Edge_Bottom", topLeft + new Vector2(0f, -size + t), new Vector2(size, t), line);
        FrameBar(parent, "Minimap_Edge_Left", topLeft, new Vector2(t, size), line);
        FrameBar(parent, "Minimap_Edge_Right", topLeft + new Vector2(size - t, 0f), new Vector2(t, size), line);

        float len = bracketLength, th = bracketThickness;
        for (int sx = 0; sx <= 1; sx++)
            for (int sy = 0; sy <= 1; sy++)
            {
                Vector2 corner = topLeft + new Vector2(sx * size, -sy * size);
                // horizontal arm runs inward from the corner, vertical arm runs inward too
                Vector2 hPos = corner + new Vector2(sx == 0 ? 0f : -len, sy == 0 ? 0f : th);
                Vector2 vPos = corner + new Vector2(sx == 0 ? 0f : -th, sy == 0 ? 0f : len);
                FrameBar(parent, "Minimap_Corner", hPos, new Vector2(len, th), bracketColor);
                FrameBar(parent, "Minimap_Corner", vPos, new Vector2(th, len), bracketColor);
            }
    }

    private static void FrameBar(Transform parent, string name, Vector2 topLeft, Vector2 size, Color color)
    {
        Image bar = HealthHUD.CreateElement<Image>(parent, name, topLeft, size);
        bar.color = color;
    }

    // 1-pixel line every 'period' pixels, repeated vertically (same texture as the pause menu).
    private static Texture2D CreateScanTexture(int period)
    {
        Texture2D t = new Texture2D(2, period, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Point
        };
        for (int y = 0; y < period; y++)
            for (int x = 0; x < 2; x++)
                t.SetPixel(x, y, new Color(1f, 1f, 1f, y == 0 ? 1f : 0f));
        t.Apply();
        return t;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    private static void Center(RectTransform r)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
    }

    // White shape (tinted by the Image color) with a dark outline so it reads on any terrain.
    // arrow = player marker pointing up; otherwise a round dot for enemies.



// Thin circle (the pulse around a downed teammate).
private static Sprite CreateRingSprite()
{
    const int size = 32;
    Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
    for (int y = 0; y < size; y++)
    for (int x = 0; x < size; x++)
    {
        float d = Mathf.Abs(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16f, 16f)) - 13.5f) - 1.5f;
        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
    }
    tex.Apply();
    return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
}


    private static Sprite CreateMarkerSprite(bool arrow)
    {
        const int res = 32;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] pixels = new Color[res * res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float d = arrow ? ArrowDistance(x + 0.5f, y + 0.5f) : Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16f, 16f)) - 11f;
                float fill = Mathf.Clamp01(0.5f - d);             // anti-aliased shape
                float ring = Mathf.Clamp01(0.5f - (d - 3f)) * 0.8f; // dark outline
                pixels[y * res + x] = Color.Lerp(new Color(0f, 0f, 0f, ring), Color.white, fill);
            }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), 1);
    }

    // Signed distance (approx.) to an up-pointing arrowhead with a notch at the back:
    // the union of two triangles (left half and right half of the arrow).
    private static float ArrowDistance(float x, float y)
    {
        Vector2 p = new Vector2(x, y);
        Vector2 tip = new Vector2(16f, 29f), left = new Vector2(5f, 4f), right = new Vector2(27f, 4f), notch = new Vector2(16f, 11f);
        return Mathf.Min(TriangleDistance(p, tip, left, notch), TriangleDistance(p, tip, notch, right));
    }

    // Approx. signed distance to a triangle: negative inside, positive outside (either winding).
    private static float TriangleDistance(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float winding = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
        return Mathf.Max(EdgeDistance(p, a, b, winding), Mathf.Max(EdgeDistance(p, b, c, winding), EdgeDistance(p, c, a, winding)));
    }

    private static float EdgeDistance(Vector2 p, Vector2 a, Vector2 b, float winding)
    {
        Vector2 e = b - a;
        Vector2 outward = new Vector2(e.y, -e.x).normalized * winding; // right normal is outward for counter-clockwise
        return Vector2.Dot(p - a, outward);
    }

    // ---------------------------------------------------------------- fog
    // Planet scenes use fog; turn it off only while the map camera renders so the planet
    // isn't washed out from high above.

    private void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (mapCamera == null || cam != mapCamera) return;
        savedFog = RenderSettings.fog;
        RenderSettings.fog = false;
    }

    private void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (mapCamera == null || cam != mapCamera) return;
        RenderSettings.fog = savedFog;
    }
}
