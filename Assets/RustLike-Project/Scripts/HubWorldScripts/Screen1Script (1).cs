// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SCREEN 1 (center monitor, "Main-Display"): ship status, planet select, mini map, fuel cost and travel.
/// Also runs the monitor view for all three screens.
///
/// Controls:
///   Look at any monitor + E      zoom the camera in on that monitor
///   Left / Right arrow (A / D)    switch monitors  (Screen 3 left, Screen 1 center, Screen 2 right)
///   Up / Down arrow (W / S)       choose a planet  (works on every monitor)
///   Enter (or Space)              travel to the chosen planet  (Screen 1 only)
///   E / Esc / Backspace           leave the monitor view
///
/// UI: assign a TextMeshPro text on a World Space canvas over the monitor (and optionally a RectTransform for
/// the mini map). If nothing is assigned, a simple canvas is created in front of the monitor automatically.
/// </summary>
[DefaultExecutionOrder(120)] // after the ship has been parked (PlanetaryInjectionTransition.Start)
public class Screen1Script : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The PlanetaryInjectionTransition on the Starship. Empty = found automatically.")]
    [SerializeField] private PlanetaryInjectionTransition shipController;
    [Tooltip("Right monitor (Secondary Display). Empty = found automatically.")]
    [SerializeField] private Screen2Script loreScreen;
    [Tooltip("Left monitor (Third-Display). Empty = found automatically.")]
    [SerializeField] private Screen3Script infoScreen;

    [Header("Display")]
    [Tooltip("Main text of this monitor. Empty = auto-create a canvas in front of the monitor.")]
    [SerializeField] private TMP_Text screenText;
    [Tooltip("Area where the mini map of the solar system is drawn. Empty = auto (only with the auto canvas).")]
    [SerializeField] private RectTransform miniMapArea;
    [Tooltip("Optional round sprite for the mini map dots. Empty = squares.")]
    [SerializeField] private Sprite dotSprite;
    [Tooltip("Optional font for auto-created text.")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private string shipName = "SS-PORT";
    [Tooltip("Seconds between screen refreshes.")]
    [SerializeField] private float refreshInterval = 0.1f;

    [Header("Monitor View")]
    [Tooltip("How far from the player's camera a monitor can be used (they're high above the window).")]
    [SerializeField] private float interactDistance = 8f;
    [Tooltip("Aim assist: a monitor also counts if it's within this many degrees of the crosshair. 0 = crosshair only.")]
    [SerializeField] private float aimAssistDegrees = 8f;
    [Tooltip("Print what the interaction ray hits to the Console when you press the key.")]
    [SerializeField] private bool debugInteraction = false;
    [Tooltip("Empty in front of THIS monitor, facing it, where the camera goes when zoomed in. Empty = automatic.")]
    [SerializeField] private Transform viewPoint;
    [Tooltip("Automatic view point: distance from the screen. 0 = back off just enough to fit the whole screen.")]
    [SerializeField] private float viewDistanceOverride = 0f;
    [Tooltip("Automatic view point: extra room around the screen when fitting it (1 = edge to edge).")]
    [SerializeField] private float viewMargin = 1.15f;
    [Tooltip("How fast the camera glides between views.")]
    [SerializeField] private float zoomSharpness = 6f;
    [Tooltip("Longest the camera glides back when leaving the monitor view before control returns anyway " +
             "(the ship keeps moving, so it may never land exactly on its home spot).")]
    [SerializeField] private float exitMaxSeconds = 0.6f;

    [Header("Auto Panel (only used when Screen Text is empty)")]
    [Tooltip("How much of the monitor face the auto panel covers (1 = all of it).")]
    [SerializeField, Range(0.3f, 1f)] private float panelFill = 0.92f;
    [Tooltip("How far (metres) the auto panel floats in front of the screen surface. Can be negative.")]
    [SerializeField] private float panelOffset = 0.003f;

    [Header("Colors")]
    [SerializeField] private Color accentColor = new Color(0.3f, 0.9f, 1f);
    [SerializeField] private Color selectedColor = new Color(1f, 0.5372549f, 0f);
    [SerializeField] private Color restrictedColor = new Color(1f, 0.27f, 0.27f);

    // ---- What the other screens read ----
    public PlanetOrbit SelectedPlanet => Planets.Count > 0 ? Planets[Mathf.Clamp(selectedIndex, 0, Planets.Count - 1)] : null;
    public PlanetaryInjectionTransition ShipController => shipController;
    public bool IsViewing => viewing;
    public Transform ViewPoint => viewPoint;
    public Color AccentColor => accentColor;
    public Color RestrictedColor => restrictedColor;
    /// <summary>Where the player stands in the ship (used to face auto-created monitor canvases toward them).</summary>
    public float PanelFill => panelFill;
    public float PanelOffset => panelOffset;
    public Vector3 ShipUp => shipController != null && shipController.Ship != null ? shipController.Ship.up : Vector3.up;

    /// <summary>The screen face of a monitor (worked out once from its mesh and cached).</summary>
    public MonitorUI.FaceAnchor FaceOf(Transform monitor) => MonitorUI.GetFace(monitor, PlayerStandPosition, ShipUp);

    public Vector3 PlayerStandPosition =>
        shipController != null && shipController.Player != null ? shipController.Player.position : transform.position - transform.forward;

    private IReadOnlyList<PlanetOrbit> Planets =>
        shipController != null ? shipController.Planets : (IReadOnlyList<PlanetOrbit>)System.Array.Empty<PlanetOrbit>();

    private int selectedIndex;
    private PlanetOrbit lastCurrentPlanet;
    private MonitorUI.Panel panel;
    private float refreshTimer;

    // Monitor view
    private readonly List<Transform> monitors = new List<Transform>();   // left -> right
    private readonly List<Transform> viewPoints = new List<Transform>();
    private int focusIndex;
    private bool viewing;
    private bool exiting;
    private float exitStartTime;
    private int enteredFrame;
    private ShipCinematics.FrozenPlayer frozen;
    private ShipCinematics.CameraHandle cam;

    // Mini map
    private RectTransform sunDot, shipDot;
    private readonly List<RectTransform> planetDots = new List<RectTransform>();
    private readonly List<TMP_Text> planetLabels = new List<TMP_Text>();
    private bool mapBuilt;

    private void Awake()
    {
        if (shipController == null) shipController = FindAnyObjectByType<PlanetaryInjectionTransition>();
        if (loreScreen == null) loreScreen = FindAnyObjectByType<Screen2Script>();
        if (infoScreen == null) infoScreen = FindAnyObjectByType<Screen3Script>();

        if (shipController == null)
            Debug.LogError("Screen1Script: no PlanetaryInjectionTransition found. Put one on the Starship.", this);
    }

    private void Start()
    {
        // Left (Screen 3), center (this, Screen 1), right (Screen 2).
        if (infoScreen != null) { monitors.Add(infoScreen.transform); viewPoints.Add(infoScreen.ViewPoint); }
        monitors.Add(transform); viewPoints.Add(viewPoint);
        if (loreScreen != null) { monitors.Add(loreScreen.transform); viewPoints.Add(loreScreen.ViewPoint); }
        foreach (Transform m in monitors) ShipCinematics.EnsureCollider(m);

        if (screenText == null)
        {
            panel = MonitorUI.CreatePanel(FaceOf(transform), name, font, panelFill, panelOffset);
            RectTransform root = panel != null ? panel.Root : null;
            if (panel != null) screenText = panel.Text;
            if (root != null && miniMapArea == null)
            {
                // Text on the left, map on the right.
                RectTransform textRect = screenText.rectTransform;
                textRect.anchorMax = new Vector2(0.58f, 1f);
                miniMapArea = MonitorUI.CreateArea(root, "MiniMap", new Vector2(0.6f, 0.06f), new Vector2(0.98f, 0.94f));
            }
        }

        // Start on the planet we're orbiting, so all 3 screens show it until the player picks another.
        SelectCurrentPlanet();

        BuildMiniMap();
        Refresh();
    }

    private void Update()
    {
        if (shipController == null || (!shipController.isActiveAndEnabled && !viewing)) return;

        // Arrived somewhere new (travel finished, or launched back from a planet): show that planet again.
        if (shipController.CurrentPlanet != lastCurrentPlanet) SelectCurrentPlanet();

        if (viewing) UpdateView();
        else UpdateLookPrompt();

        refreshTimer -= Time.deltaTime;
        if (refreshTimer <= 0f)
        {
            refreshTimer = refreshInterval;
            Refresh();
        }
    }

    // After the ship has moved this frame, keep the auto panel on the monitor.
    private void LateUpdate()
    {
        if (panel != null) panel.Follow();
    }

    private void OnDisable() => ShipCinematics.HidePrompt(this);

    // ------------------------------------------------------------------ Monitor view

    private void UpdateLookPrompt()
    {
        bool pressed = GameKeys.Down(GameAction.Interact);
        if (ShipCinematics.IsPlaying || shipController.IsBusy)
        {
            if (debugInteraction && pressed)
                Debug.Log($"Screen1Script: monitors ignored. cinematicPlaying={ShipCinematics.IsPlaying}, shipBusy={shipController.IsBusy}", this);
            ShipCinematics.HidePrompt(this);
            return;
        }

        // Pick the monitor closest to the crosshair (0 = ray hits it, otherwise aim-assist degrees).
        Camera playerCam = shipController.PlayerCamera;
        System.Text.StringBuilder log = debugInteraction && pressed ? new System.Text.StringBuilder("Screen1Script:\n") : null;
        int best = -1;
        float bestAim = float.MaxValue;
        for (int i = 0; i < monitors.Count; i++)
        {
            float aim = ShipCinematics.AimAt(monitors[i], playerCam, shipController.Player, shipController.Ship,
                                             interactDistance, aimAssistDegrees, log);
            if (aim >= 0f && aim < bestAim) { bestAim = aim; best = i; }
        }
        if (log != null) Debug.Log(log.Append(best >= 0 ? "=> using " + monitors[best].name : "=> no monitor").ToString(), this);

        if (best < 0)
        {
            ShipCinematics.HidePrompt(this);
            return;
        }
        ShipCinematics.ShowPrompt(this, $"[{GameKeys.KeyName(GameAction.Interact)}] Use {MonitorLabel(best)}");
        if (pressed) EnterView(best);
    }

    private void EnterView(int index)
    {
        Camera playerCam = shipController.PlayerCamera;
        if (playerCam == null) return;

        ShipCinematics.HidePrompt(this);
        ShipCinematics.Begin();
        frozen = ShipCinematics.FreezePlayer(shipController.Player, shipController.Ship, true);
        cam = ShipCinematics.TakeCamera(playerCam);
        focusIndex = index;
        viewing = true;
        exiting = false;
        enteredFrame = Time.frameCount;
    }

    private void UpdateView()
    {
        if (cam == null) { FinishView(); return; }

        if (!exiting && Time.frameCount != enteredFrame)
        {
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) focusIndex = Mathf.Max(0, focusIndex - 1);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) focusIndex = Mathf.Min(monitors.Count - 1, focusIndex + 1);
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) ChangeSelection(-1);
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) ChangeSelection(1);

            if (monitors[focusIndex] == transform &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)))
            {
                TryTravel();
                if (!viewing) return;
            }

            if (GameKeys.Down(GameAction.Interact) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace))
            {
                exiting = true;
                exitStartTime = Time.unscaledTime;
            }
        }

        if (exiting)
        {
            Pose home = cam.HomePose;
            cam.SetPose(home, zoomSharpness * 1.5f);
            Transform c = cam.Camera.transform;
            // The ship (and so the home spot) keeps moving, so the glide can trail it forever:
            // finish when close enough or after exitMaxSeconds; Release() snaps the camera home.
            bool close = Vector3.Distance(c.position, home.position) < 0.1f && Quaternion.Angle(c.rotation, home.rotation) < 3f;
            if (close || Time.unscaledTime - exitStartTime >= exitMaxSeconds)
                FinishView();
        }
        else
        {
            cam.SetPose(MonitorViewPose(focusIndex), zoomSharpness);
        }
    }

    private void FinishView()
    {
        if (cam != null) cam.Release();
        ShipCinematics.Unfreeze(frozen);
        cam = null;
        frozen = null;
        if (viewing) ShipCinematics.End();
        viewing = false;
        exiting = false;
    }

    private Pose MonitorViewPose(int index)
    {
        Transform vp = viewPoints[index];
        if (vp != null) return new Pose(vp.position, vp.rotation);

        // Automatic: square-on to the screen face, backed off until the whole screen fits.
        MonitorUI.FaceAnchor face = FaceOf(monitors[index]);
        if (face == null) return cam.HomePose;
        return MonitorUI.ViewPose(face, cam.Camera, cam.BaseFov, viewMargin, viewDistanceOverride);
    }

    private string MonitorLabel(int index)
    {
        Transform m = monitors[index];
        if (m == transform) return "Navigation (Screen 1)";
        if (loreScreen != null && m == loreScreen.transform) return "Archive (Screen 2)";
        return "Scanner (Screen 3)";
    }

    // ------------------------------------------------------------------ Selection / travel

    private void ChangeSelection(int delta)
    {
        if (Planets.Count == 0) return;
        selectedIndex = (selectedIndex + delta + Planets.Count) % Planets.Count;
        Refresh();
    }

    private void TryTravel()
    {
        PlanetOrbit target = SelectedPlanet;
        if (!shipController.CanTravelTo(target, out string reason))
        {
            ShipState.Flash(reason);
            Refresh();
            return;
        }

        // Snap out of the monitor view, then hand over to the travel cinematic.
        FinishView();
        shipController.TravelTo(target);
    }

    private int IndexOf(PlanetOrbit planet)
    {
        for (int i = 0; i < Planets.Count; i++) if (Planets[i] == planet) return i;
        return 0;
    }

    /// <summary>Select the planet the ship is orbiting (same list and index the screens use).</summary>
    private void SelectCurrentPlanet()
    {
        lastCurrentPlanet = shipController != null ? shipController.CurrentPlanet : null;
        if (lastCurrentPlanet != null) selectedIndex = IndexOf(lastCurrentPlanet);
        refreshTimer = 0f; // redraw right away
    }

    // ------------------------------------------------------------------ Drawing

    private void Refresh()
    {
        if (screenText != null) screenText.text = BuildText();
        UpdateMiniMap();
    }

    private string BuildText()
    {
        if (shipController == null) return shipName + "\nNO SHIP COMPUTER";

        string accent = "#" + ColorUtility.ToHtmlStringRGB(accentColor);
        string sel = "#" + ColorUtility.ToHtmlStringRGB(selectedColor);
        string red = "#" + ColorUtility.ToHtmlStringRGB(restrictedColor);

        StringBuilder sb = new StringBuilder();
        sb.Append("<b><color=").Append(accent).Append('>').Append(shipName).Append("</color></b>  <size=70%>// SHIP STATUS</size>\n");
        sb.Append("STATUS: ").Append(shipController.StatusText).Append('\n');

        float fuel = shipController.Fuel, max = Mathf.Max(1f, shipController.MaxFuel);
        int bars = Mathf.Clamp(Mathf.RoundToInt(fuel / max * 10f), 0, 10);
        sb.Append("SHIP FUEL: [").Append(new string('|', bars)).Append(new string('.', 10 - bars)).Append("] ")
          .Append(Mathf.FloorToInt(fuel)).Append(" / ").Append(Mathf.RoundToInt(max)).Append('\n');

        if (ShipState.HasMessage) sb.Append("<color=").Append(sel).Append('>').Append(ShipState.Message).Append("</color>\n");
        else sb.Append('\n');

        sb.Append("<size=80%>-----------------------------------</size>\n");
        sb.Append("<b>DESTINATION</b>\n");
        for (int i = 0; i < Planets.Count; i++)
        {
            PlanetOrbit p = Planets[i];
            if (p == null) continue;
            bool isSel = i == selectedIndex;
            bool here = p == shipController.CurrentPlanet;

            if (isSel) sb.Append("<color=").Append(sel).Append(">> ");
            else sb.Append("   ");
            sb.Append(p.PlanetName);
            if (here) sb.Append("  <size=75%>[IN ORBIT]</size>");
            if (!p.CanLand) sb.Append("  <size=70%><color=").Append(red).Append(">RESTRICTED</color></size>");
            if (isSel) sb.Append("</color>");
            sb.Append('\n');
        }

        sb.Append("<size=80%>-----------------------------------</size>\n");
        PlanetOrbit target = SelectedPlanet;
        if (target != null)
        {
            if (target == shipController.CurrentPlanet)
                sb.Append("IN ORBIT OF ").Append(target.PlanetName.ToUpper())
                  .Append("\n<size=75%>CHOOSE A DESTINATION WITH [W/S] TO SEE TRIP COST</size>\n");
            else
            {
                int cost = shipController.FuelCost(target);
                float after = shipController.Fuel - cost;
                sb.Append("TRIP COST: ").Append(cost).Append(" FUEL   (TANK AFTER: ")
                  .Append(after >= 0f ? Mathf.FloorToInt(after).ToString() : "--").Append(")\n");
                if (shipController.CanTravelTo(target, out string reason))
                    sb.Append("<color=").Append(accent).Append(">[ENTER] TRAVEL TO ").Append(target.PlanetName.ToUpper()).Append("</color>\n");
                else sb.Append("<color=").Append(red).Append('>').Append(reason).Append("</color>\n");
            }
        }

        if (viewing) sb.Append("<size=65%>[W/S] SELECT   [A/D] MONITORS   [E/ESC] EXIT</size>");
        else sb.Append("<size=65%>LOOK HERE + [").Append(GameKeys.KeyName(GameAction.Interact)).Append("] TO USE</size>");
        return sb.ToString();
    }

    private void BuildMiniMap()
    {
        if (miniMapArea == null || shipController == null || mapBuilt) return;
        mapBuilt = true;

        Transform sun = FindSun();
        float maxRadius = 1f;
        foreach (PlanetOrbit p in Planets) if (p != null) maxRadius = Mathf.Max(maxRadius, p.OrbitRadius);
        float half = Mathf.Min(miniMapArea.rect.width, miniMapArea.rect.height) * 0.45f;

        // Faint orbit rings (dotted).
        foreach (PlanetOrbit p in Planets)
        {
            if (p == null) continue;
            float r = p.OrbitRadius / maxRadius * half;
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                MonitorUI.CreateDot(miniMapArea, "Ring", new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, 3f,
                    new Color(accentColor.r, accentColor.g, accentColor.b, 0.25f), dotSprite);
            }
        }

        if (sun != null) sunDot = MonitorUI.CreateDot(miniMapArea, "Sun", Vector2.zero, 22f, new Color(1f, 0.85f, 0.3f), dotSprite);

        foreach (PlanetOrbit p in Planets)
        {
            planetDots.Add(MonitorUI.CreateDot(miniMapArea, p != null ? p.PlanetName : "Planet", Vector2.zero, 12f, Color.white, dotSprite));
            TMP_Text label = MonitorUI.CreateLabel(miniMapArea, p != null ? p.PlanetName : "", font);
            planetLabels.Add(label);
        }
        shipDot = MonitorUI.CreateDot(miniMapArea, "Ship", Vector2.zero, 7f, accentColor, dotSprite);
    }

    private void UpdateMiniMap()
    {
        if (!mapBuilt || miniMapArea == null) return;
        Transform sun = FindSun();
        Vector3 origin = sun != null ? sun.position : Vector3.zero;

        float maxRadius = 1f;
        foreach (PlanetOrbit p in Planets) if (p != null) maxRadius = Mathf.Max(maxRadius, p.OrbitRadius);
        float half = Mathf.Min(miniMapArea.rect.width, miniMapArea.rect.height) * 0.45f;
        float scale = half / maxRadius;

        for (int i = 0; i < Planets.Count && i < planetDots.Count; i++)
        {
            PlanetOrbit p = Planets[i];
            if (p == null || planetDots[i] == null) continue;
            Vector2 pos = MapPoint(p.transform.position - origin, scale);
            bool isSel = i == selectedIndex;
            bool here = p == shipController.CurrentPlanet;

            planetDots[i].anchoredPosition = pos;
            planetDots[i].sizeDelta = Vector2.one * (isSel ? 20f : 13f);
            Image img = planetDots[i].GetComponent<Image>();
            if (img != null) img.color = isSel ? selectedColor : (p.CanLand ? Color.white : restrictedColor);

            if (i < planetLabels.Count && planetLabels[i] != null)
            {
                planetLabels[i].rectTransform.anchoredPosition = pos + new Vector2(0f, 22f);
                planetLabels[i].text = here ? p.PlanetName + " *" : p.PlanetName;
                planetLabels[i].color = isSel ? selectedColor : Color.white;
            }
        }

        if (shipDot != null && shipController.Ship != null)
            shipDot.anchoredPosition = MapPoint(shipController.Ship.position - origin, scale);
        if (sunDot != null) sunDot.anchoredPosition = Vector2.zero;
    }

    private static Vector2 MapPoint(Vector3 offsetFromSun, float scale) => new Vector2(offsetFromSun.x, offsetFromSun.z) * scale;

    private Transform FindSun()
    {
        foreach (PlanetOrbit p in Planets) if (p != null && p.Sun != null) return p.Sun;
        return null;
    }
}

/// <summary>
/// Finds the screen face of a monitor model and builds a simple panel on it at runtime
/// (used when no canvas/text is assigned on a screen script). Works with Blender imports
/// (e.g. Rotation X -90, Scale 100) because everything is measured in world space.
/// </summary>
public static class MonitorUI
{
    private const float CanvasWidthPixels = 1000f;
    private static readonly Dictionary<Transform, FaceAnchor> faceCache = new Dictionary<Transform, FaceAnchor>();

    /// <summary>FindFace, but worked out once per monitor and shared by all the screen scripts.</summary>
    public static FaceAnchor GetFace(Transform monitor, Vector3 viewer, Vector3 shipUp)
    {
        if (monitor == null) return null;
        if (faceCache.TryGetValue(monitor, out FaceAnchor cached) && cached != null) return cached;

        // Drop monitors from scenes that have been unloaded.
        List<Transform> dead = null;
        foreach (Transform key in faceCache.Keys) if (key == null) (dead ??= new List<Transform>()).Add(key);
        if (dead != null) foreach (Transform key in dead) faceCache.Remove(key);

        FaceAnchor face = FindFace(monitor, viewer, shipUp);
        faceCache[monitor] = face;
        return face;
    }

    /// <summary>
    /// The flat "face" of a monitor that the player looks at, stored relative to the monitor so it
    /// moves with the ship. Rotation's forward points INTO the screen (the way a camera would look at it).
    /// </summary>
    public sealed class FaceAnchor
    {
        public Transform Monitor { get; }
        public float Width { get; }
        public float Height { get; }
        private readonly Vector3 localCenter;
        private readonly Quaternion localRotation;

        public FaceAnchor(Transform monitor, Vector3 worldCenter, Quaternion worldRotation, float width, float height)
        {
            Monitor = monitor;
            Width = width;
            Height = height;
            localCenter = monitor.InverseTransformPoint(worldCenter);
            localRotation = Quaternion.Inverse(monitor.rotation) * worldRotation;
        }

        /// <summary>Middle of the screen surface (front-most point of the face).</summary>
        public Vector3 Center => Monitor != null ? Monitor.TransformPoint(localCenter) : Vector3.zero;
        public Quaternion Rotation => Monitor != null ? Monitor.rotation * localRotation : Quaternion.identity;
        /// <summary>Points out of the screen, toward the player.</summary>
        public Vector3 Normal => Rotation * Vector3.back;
        public Vector3 Up => Rotation * Vector3.up;
    }

    /// <summary>A runtime panel that sits flat on a monitor face and follows it.</summary>
    public sealed class Panel
    {
        public RectTransform Root { get; }
        public TMP_Text Text { get; }
        private readonly FaceAnchor face;
        private readonly float offset;

        public Panel(RectTransform root, TMP_Text text, FaceAnchor face, float offset)
        {
            Root = root;
            Text = text;
            this.face = face;
            this.offset = offset;
            Follow();
        }

        /// <summary>Call every LateUpdate so the panel rides along with the ship.</summary>
        public void Follow()
        {
            if (Root == null || face == null || face.Monitor == null) return;
            Root.SetPositionAndRotation(face.Center + face.Normal * offset, face.Rotation);
        }
    }

    // ------------------------------------------------------------------ Face detection

    /// <summary>
    /// Works out which side of the monitor is the screen (the side facing 'viewer'), its exact
    /// angle, size and position. Uses the mesh triangles when the mesh is readable, otherwise
    /// samples the monitor's colliders with a grid of rays, otherwise falls back to the bounds.
    /// </summary>
    public static FaceAnchor FindFace(Transform monitor, Vector3 viewer, Vector3 shipUp)
    {
        if (monitor == null) return null;
        if (shipUp.sqrMagnitude < 0.0001f) shipUp = Vector3.up;

        List<Vector3> points = new List<Vector3>();
        List<Vector3> depthPoints = new List<Vector3>();
        Vector3 normal;
        if (!FaceFromMesh(monitor, viewer, points, depthPoints, out normal) && !FaceFromColliders(monitor, viewer, shipUp, points, out normal))
            return FaceFromBounds(monitor, viewer, shipUp);

        Quaternion rot = FaceRotation(normal, shipUp);
        Vector3 right = rot * Vector3.right, up = rot * Vector3.up;

        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, maxZ = float.MinValue;
        Vector3 origin = points[0];
        foreach (Vector3 p in points)
        {
            Vector3 d = p - origin;
            float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up), z = Vector3.Dot(d, normal);
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
        }
        // Front-most point of the whole model, so the panel is never behind the glass
        // (even if the mesh's normals are flipped and the back surface was picked).
        foreach (Vector3 p in depthPoints)
        {
            float z = Vector3.Dot(p - origin, normal);
            if (z > maxZ) maxZ = z;
        }

        float width = maxX - minX, height = maxY - minY;
        if (width < 0.01f || height < 0.01f) return FaceFromBounds(monitor, viewer, shipUp);

        // Center of the face in its own plane, pushed out to its front-most point
        // (on a curved screen that's the edges, so the flat panel never sinks into it).
        Vector3 center = origin + right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f) + normal * maxZ;
        return new FaceAnchor(monitor, center, rot, width, height);
    }

    // Area-weighted average normal of the triangles facing the viewer, then only the ones close to that
    // average (the screen itself, not the frame's sides).
    private static bool FaceFromMesh(Transform monitor, Vector3 viewer, List<Vector3> points, List<Vector3> allVertices, out Vector3 normal)
    {
        normal = Vector3.zero;
        List<Vector3> triNormals = new List<Vector3>();
        List<float> triAreas = new List<float>();
        List<Vector3> triCorners = new List<Vector3>();

        foreach (MeshFilter mf in monitor.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue; // tick Read/Write on the model to use this path
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts.Length == 0 || tris.Length < 3) continue;

            Matrix4x4 m = mf.transform.localToWorldMatrix;
            bool mirrored = m.determinant < 0f; // negative scale flips the winding
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
            allVertices.AddRange(verts);

            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                if (mirrored) cross = -cross;
                float area = cross.magnitude * 0.5f;
                if (area < 1e-9f) continue;
                Vector3 n = cross / (area * 2f);
                Vector3 toViewer = viewer - (a + b + c) / 3f;
                if (Vector3.Dot(n, toViewer.normalized) < 0.25f) continue; // faces away from the player

                triNormals.Add(n);
                triAreas.Add(area);
                triCorners.Add(a); triCorners.Add(b); triCorners.Add(c);
            }
        }
        if (triNormals.Count == 0) { allVertices.Clear(); return false; }

        Vector3 avg = Vector3.zero;
        for (int i = 0; i < triNormals.Count; i++) avg += triNormals[i] * triAreas[i];
        if (avg.sqrMagnitude < 1e-12f) return false;
        avg.Normalize();

        Vector3 refined = Vector3.zero;
        for (int i = 0; i < triNormals.Count; i++)
        {
            if (Vector3.Dot(triNormals[i], avg) < 0.8f) continue;
            refined += triNormals[i] * triAreas[i];
            points.Add(triCorners[i * 3]); points.Add(triCorners[i * 3 + 1]); points.Add(triCorners[i * 3 + 2]);
        }
        if (points.Count == 0 || refined.sqrMagnitude < 1e-12f) return false;
        normal = refined.normalized;
        return true;
    }

    // Mesh not readable: shoot a grid of rays at the monitor's own colliders and read the hit normals.
    private static bool FaceFromColliders(Transform monitor, Vector3 viewer, Vector3 shipUp, List<Vector3> points, out Vector3 normal)
    {
        normal = Vector3.zero;
        Collider[] colliders = monitor.GetComponentsInChildren<Collider>();
        if (colliders.Length == 0) return false;
        Physics.SyncTransforms(); // the ship may have just been moved this frame

        Bounds b = BoundsOf(monitor);
        Vector3 n0 = viewer - b.center;
        if (n0.sqrMagnitude < 0.0001f) n0 = -monitor.forward;
        n0.Normalize();

        // First guess from a ray straight from the player to the middle of the monitor.
        if (RaycastAll(colliders, new Ray(viewer, (b.center - viewer).normalized), Vector3.Distance(viewer, b.center) * 2f, out RaycastHit first)
            && Vector3.Dot(first.normal, n0) > 0f)
            n0 = first.normal;

        List<Vector3> hitNormals = new List<Vector3>();
        List<Vector3> hitPoints = new List<Vector3>();
        for (int pass = 0; pass < 2; pass++)
        {
            hitNormals.Clear();
            hitPoints.Clear();
            Quaternion rot = FaceRotation(n0, shipUp);
            Vector3 right = rot * Vector3.right, up = rot * Vector3.up;
            float halfW = Extent(b, right) * 1.1f, halfH = Extent(b, up) * 1.1f;
            float back = Extent(b, n0) * 2f + 1f;
            const int grid = 15;
            for (int ix = 0; ix < grid; ix++)
            for (int iy = 0; iy < grid; iy++)
            {
                float fx = Mathf.Lerp(-halfW, halfW, ix / (grid - 1f));
                float fy = Mathf.Lerp(-halfH, halfH, iy / (grid - 1f));
                Vector3 start = b.center + right * fx + up * fy + n0 * back;
                if (!RaycastAll(colliders, new Ray(start, -n0), back * 2f, out RaycastHit hit)) continue;
                if (Vector3.Dot(hit.normal, n0) < 0.2f) continue;
                hitNormals.Add(hit.normal);
                hitPoints.Add(hit.point);
            }
            if (hitNormals.Count == 0) return false;

            Vector3 avg = Vector3.zero;
            foreach (Vector3 hn in hitNormals) avg += hn;
            avg.Normalize();
            n0 = avg; // second pass re-aims the grid square-on to the face
        }

        Vector3 refined = Vector3.zero;
        for (int i = 0; i < hitNormals.Count; i++)
        {
            if (Vector3.Dot(hitNormals[i], n0) < 0.8f) continue;
            refined += hitNormals[i];
            points.Add(hitPoints[i]);
        }
        if (points.Count < 4) return false;
        normal = refined.normalized;
        return true;
    }

    private static bool RaycastAll(Collider[] colliders, Ray ray, float distance, out RaycastHit closest)
    {
        closest = default;
        bool any = false;
        foreach (Collider c in colliders)
        {
            if (c == null || !c.enabled) continue;
            if (c.Raycast(ray, out RaycastHit hit, distance) && (!any || hit.distance < closest.distance))
            {
                closest = hit;
                any = true;
            }
        }
        return any;
    }

    // Last resort: face the player, sized from the bounds.
    private static FaceAnchor FaceFromBounds(Transform monitor, Vector3 viewer, Vector3 shipUp)
    {
        Bounds b = BoundsOf(monitor);
        Vector3 n = Vector3.ProjectOnPlane(viewer - b.center, shipUp);
        if (n.sqrMagnitude < 0.0001f) n = -monitor.forward;
        n.Normalize();
        Quaternion rot = FaceRotation(n, shipUp);
        float w = 2f * Extent(b, rot * Vector3.right), h = 2f * Extent(b, rot * Vector3.up);
        if (w < 0.05f || h < 0.05f) { w = 1.6f; h = 0.9f; }
        return new FaceAnchor(monitor, b.center + n * Extent(b, n), rot, w, h);
    }

    /// <summary>Rotation looking INTO a face whose outward normal is 'normal', kept upright to the ship.</summary>
    public static Quaternion FaceRotation(Vector3 normal, Vector3 shipUp)
    {
        Vector3 up = Vector3.ProjectOnPlane(shipUp, normal);
        if (up.sqrMagnitude < 0.0001f) up = Vector3.ProjectOnPlane(Vector3.forward, normal); // screen facing straight up/down
        return Quaternion.LookRotation(-normal, up.normalized);
    }

    /// <summary>World bounds of everything drawn under a monitor (or a small box at its position).</summary>
    public static Bounds BoundsOf(Transform monitor)
    {
        Renderer[] renderers = monitor.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(monitor.position, Vector3.one * 0.5f);
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return b;
    }

    // ------------------------------------------------------------------ Panel

    /// <summary>
    /// Creates a world-space canvas lying flat on the monitor face ('fill' = how much of the face it covers,
    /// 'offset' = metres in front of the surface), with a dark background and one auto-sizing text.
    /// The canvas is NOT parented to the (scaled, rotated) monitor, so it can't be skewed; call Follow() each LateUpdate.
    /// </summary>
    public static Panel CreatePanel(FaceAnchor face, string name, TMP_FontAsset font, float fill, float offset)
    {
        if (face == null) return null;
        fill = Mathf.Clamp(fill, 0.1f, 1f);
        float width = face.Width * fill, height = face.Height * fill;

        GameObject go = new GameObject(name + " Canvas");
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform root = (RectTransform)go.transform;
        root.sizeDelta = new Vector2(CanvasWidthPixels, CanvasWidthPixels * height / width);
        root.localScale = Vector3.one * (width / CanvasWidthPixels);

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.05f, 0.08f, 0.85f);
        bg.raycastTarget = false;

        GameObject textGo = new GameObject("Text");
        textGo.transform.SetParent(root, false);
        TextMeshProUGUI tmp = textGo.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 10f;
        tmp.fontSizeMax = 40f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.raycastTarget = false;
        RectTransform tr = tmp.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(30f, 20f);
        tr.offsetMax = new Vector2(-30f, -20f);

        return new Panel(root, tmp, face, offset);
    }

    /// <summary>
    /// Camera pose looking square-on at a face, far enough back that the whole screen fits
    /// (times 'margin'). distanceOverride > 0 uses that distance instead.
    /// </summary>
    public static Pose ViewPose(FaceAnchor face, Camera cam, float fov, float margin, float distanceOverride)
    {
        float distance = distanceOverride;
        if (distance <= 0f)
        {
            float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 16f / 9f;
            float vHalf = Mathf.Max(1f, fov) * 0.5f * Mathf.Deg2Rad;
            float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * aspect);
            distance = Mathf.Max(face.Height * 0.5f / Mathf.Tan(vHalf), face.Width * 0.5f / Mathf.Tan(hHalf)) * Mathf.Max(1f, margin);
        }
        return new Pose(face.Center + face.Normal * distance, face.Rotation);
    }

    public static RectTransform CreateArea(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    public static RectTransform CreateDot(RectTransform parent, string name, Vector2 pos, float size, Color color, Sprite sprite)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.one * size;
        rt.anchoredPosition = pos;
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    public static TMP_Text CreateLabel(RectTransform parent, string text, TMP_FontAsset font)
    {
        GameObject go = new GameObject("Label " + text, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(200f, 30f);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize = 18f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        tmp.text = text;
        return tmp;
    }

    private static float Extent(Bounds b, Vector3 axis) =>
        Mathf.Abs(b.extents.x * axis.x) + Mathf.Abs(b.extents.y * axis.y) + Mathf.Abs(b.extents.z * axis.z);
}
