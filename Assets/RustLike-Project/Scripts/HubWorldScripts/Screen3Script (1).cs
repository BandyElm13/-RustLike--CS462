using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// SCREEN 3 (left monitor, "Third-Display"): scanner info about the planet chosen on Screen 1:
/// landing status, distance from the ship, orbit, day length, size, plus an optional description.
///
/// UI: assign a TextMeshPro text on a World Space canvas over the monitor, or leave it empty for an automatic one.
/// </summary>
[DefaultExecutionOrder(120)] // after the ship has been parked (PlanetaryInjectionTransition.Start)
public class Screen3Script : MonoBehaviour
{
    [System.Serializable]
    public class PlanetInfo
    {
        [Tooltip("Must match the planet's name on its PlanetOrbit (e.g. XP2-010).")]
        public string planetName;
        public string type = "Terrestrial";
        public string atmosphere = "Unknown";
        public string threatLevel = "Unknown";
        [TextArea(2, 6)] public string notes;
    }

    [Header("References")]
    [Tooltip("Screen 1 (center monitor). Empty = found automatically.")]
    [SerializeField] private Screen1Script mainScreen;

    [Header("Display")]
    [Tooltip("Text of this monitor. Empty = auto-create a canvas in front of the monitor.")]
    [SerializeField] private TMP_Text screenText;
    [SerializeField] private TMP_FontAsset font;
    [Tooltip("Empty in front of this monitor, facing it, where the camera goes when zoomed in. Empty = automatic.")]
    [SerializeField] private Transform viewPoint;
    [Tooltip("Label for distances (1 world unit = 1 of these).")]
    [SerializeField] private string distanceUnit = "Mm";
    [SerializeField] private float refreshInterval = 0.25f;

    [Header("Planet Info (optional)")]
    [SerializeField] private List<PlanetInfo> planetInfo = new List<PlanetInfo>();

    public Transform ViewPoint => viewPoint;

    private MonitorUI.Panel panel;

    private float timer;

    private void Awake()
    {
        if (mainScreen == null) mainScreen = FindAnyObjectByType<Screen1Script>();
    }

    private void Start()
    {
        if (screenText == null)
        {
            if (mainScreen == null) { Debug.LogWarning($"{GetType().Name}: no Screen1Script found, can't build the auto panel.", this); return; }
            panel = MonitorUI.CreatePanel(mainScreen.FaceOf(transform), name, font, mainScreen.PanelFill, mainScreen.PanelOffset);
            if (panel != null) screenText = panel.Text;
        }
    }

    private void Update()
    {
        // Distances change as everything orbits, so refresh on a timer.
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = refreshInterval;
        if (screenText != null) screenText.text = BuildText(mainScreen != null ? mainScreen.SelectedPlanet : null);
    }

    private string BuildText(PlanetOrbit planet)
    {
        string accent = mainScreen != null ? "#" + ColorUtility.ToHtmlStringRGB(mainScreen.AccentColor) : "#4CE6FF";
        string red = mainScreen != null ? "#" + ColorUtility.ToHtmlStringRGB(mainScreen.RestrictedColor) : "#FF4444";

        StringBuilder sb = new StringBuilder();
        sb.Append("<b><color=").Append(accent).Append(">SCANNER</color></b>  <size=70%>// PLANET DATA</size>\n\n");
        if (planet == null) return sb.Append("NO PLANET SELECTED").ToString();

        PlanetaryInjectionTransition ship = mainScreen != null ? mainScreen.ShipController : null;
        PlanetInfo info = InfoFor(planet);

        sb.Append("<b><size=120%>").Append(planet.PlanetName.ToUpper()).Append("</size></b>\n");
        sb.Append(planet.CanLand
            ? "<color=#66FF88>LANDING PERMITTED</color>\n\n"
            : $"<color={red}><b>RESTRICTED ACCESS</b></color>\n\n");

        if (ship != null && ship.Ship != null)
        {
            float fromShip = Vector3.Distance(ship.Ship.position, planet.transform.position);
            sb.Append("DISTANCE:<pos=42%>").Append(fromShip.ToString("0")).Append(' ').Append(distanceUnit).Append('\n');
        }
        sb.Append("ORBIT:<pos=42%>").Append(planet.OrbitRadius.ToString("0")).Append(' ').Append(distanceUnit).Append(" from Sun\n");
        if (planet.OrbitPeriodSeconds > 0f)
            sb.Append("YEAR:<pos=42%>").Append(RunTimer.Format(planet.OrbitPeriodSeconds)).Append('\n');

        PlanetAxisSpin spin = planet.GetComponent<PlanetAxisSpin>();
        if (spin == null) spin = planet.GetComponentInChildren<PlanetAxisSpin>();
        if (spin != null && spin.DayLengthSeconds > 0f)
            sb.Append("DAY:<pos=42%>").Append(RunTimer.Format(spin.DayLengthSeconds)).Append('\n');

        sb.Append("RADIUS:<pos=42%>").Append(planet.SurfaceRadius.ToString("0.0")).Append(' ').Append(distanceUnit).Append('\n');

        if (info != null)
        {
            sb.Append("TYPE:<pos=42%>").Append(info.type).Append('\n');
            sb.Append("ATMOSPHERE:<pos=42%>").Append(info.atmosphere).Append('\n');
            sb.Append("THREAT:<pos=42%>").Append(info.threatLevel).Append('\n');
            if (!string.IsNullOrWhiteSpace(info.notes)) sb.Append('\n').Append(info.notes);
        }
        return sb.ToString();
    }

    private PlanetInfo InfoFor(PlanetOrbit planet)
    {
        foreach (PlanetInfo entry in planetInfo)
            if (entry != null && string.Equals(entry.planetName?.Trim(), planet.PlanetName, System.StringComparison.OrdinalIgnoreCase))
                return entry;
        return null;
    }

    // After the ship has moved this frame, keep the auto panel on the monitor.
    private void LateUpdate()
    {
        if (panel != null) panel.Follow();
    }
}
