using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// SCREEN 2 (right monitor, "Secondary Display"): lore about the planet chosen on Screen 1.
///
/// Write the lore in the Inspector (Lore Entries: one per planet, the name must match the planet's
/// PlanetOrbit name). Planets without an entry show the built-in placeholder text below.
/// UI: assign a TextMeshPro text on a World Space canvas over the monitor, or leave it empty for an automatic one.
/// </summary>
[DefaultExecutionOrder(120)] // after the ship has been parked (PlanetaryInjectionTransition.Start)
public class Screen2Script : MonoBehaviour
{
    [System.Serializable]
    public class PlanetLore
    {
        [Tooltip("Must match the planet's name on its PlanetOrbit (e.g. XP2-010).")]
        public string planetName;
        [TextArea(4, 12)] public string lore;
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

    [Header("Lore")]
    [SerializeField] private List<PlanetLore> loreEntries = new List<PlanetLore>();

    public Transform ViewPoint => viewPoint;

    private MonitorUI.Panel panel;

    private PlanetOrbit shown;
    private bool needsRefresh = true;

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
        PlanetOrbit selected = mainScreen != null ? mainScreen.SelectedPlanet : null;
        if (selected == shown && !needsRefresh) return;
        shown = selected;
        needsRefresh = false;
        if (screenText != null) screenText.text = BuildText(selected);
    }

    private string BuildText(PlanetOrbit planet)
    {
        string accent = mainScreen != null ? "#" + ColorUtility.ToHtmlStringRGB(mainScreen.AccentColor) : "#4CE6FF";
        string red = mainScreen != null ? "#" + ColorUtility.ToHtmlStringRGB(mainScreen.RestrictedColor) : "#FF4444";

        string header = $"<b><color={accent}>ARCHIVE</color></b>  <size=70%>// PLANETARY LORE</size>\n";
        if (planet == null) return header + "\nNO PLANET SELECTED";

        string access = planet.CanLand ? "" : $"\n<color={red}><b>RESTRICTED ACCESS</b></color>\n";
        return header + $"\n<b><size=120%>{planet.PlanetName.ToUpper()}</size></b>\n{access}\n{LoreFor(planet)}";
    }

    /// <summary>The lore text for a planet (Inspector entry first, then the placeholder).</summary>
    public string LoreFor(PlanetOrbit planet)
    {
        foreach (PlanetLore entry in loreEntries)
            if (entry != null && !string.IsNullOrWhiteSpace(entry.lore) &&
                string.Equals(entry.planetName?.Trim(), planet.PlanetName, System.StringComparison.OrdinalIgnoreCase))
                return entry.lore;
        return DefaultLore(planet);
    }

    // Placeholder lore so the screen isn't empty before the team writes the real story.
    // Picked by the planet's role (home / landable / restricted), so it works whatever the planets are named.

private string DefaultLore(PlanetOrbit planet)
{
    PlanetaryInjectionTransition ship = mainScreen != null ? mainScreen.ShipController : null;
    string n = planet.PlanetName;

  int index = -1;
if (ship != null)
    for (int i = 0; i < ship.Planets.Count; i++)
        if (ship.Planets[i] == planet) { index = i; break; }

    switch (index)
    {
        case 0: // Planet 1
            return $"{n}: A molten hellscape. Surface temperatures exceed survivable limits, and the atmosphere is toxic to all known life.\n\n" +
                   "Survey Status: Abandoned\n" +
                   "Danger Level: EXTREME\n" +
                   "RESTRICTED ACCESS. Landing permission denied.";

        case 1: // Planet 2
            return $"{n}: A robot manufacturing and testing site for experimental technologies.\n\n" +
                   "Last Operational: UNKNOWN\n" +
                   "Danger Level: Medium\n" +
                   "Landing clearance granted. Proceed with caution.";

        case 2: // Planet 3
            return $"{n}: A world teeming with diverse life. Strange creatures inhabit every biome, and none have been catalogued.\n\n" +
                   "Biohazard Status: Unconfirmed\n" +
                   "Danger Level: Unknown\n" +
                   "RESTRICTED ACCESS. Planet access barred until further notice.";

        case 3: // Planet 4
            return $"{n}: An icy world shrouded in ammonia-rich oceans. Long-range scans detect movement beneath the ice.\n\n" +
                   "Surface Conditions: Lethal\n" +
                   "Danger Level: High\n" +
                   "RESTRICTED ACCESS. Landing permission denied.";

        default:
            return $"{n}: No data available.\n\n" +
                   "Danger Level: Unknown\n" +
                   "RESTRICTED ACCESS.";
    }
}

    // After the ship has moved this frame, keep the auto panel on the monitor.
    private void LateUpdate()
    {
        if (panel != null) panel.Follow();
    }
}
