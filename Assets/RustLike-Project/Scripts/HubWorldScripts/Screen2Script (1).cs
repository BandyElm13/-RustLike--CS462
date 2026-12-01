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

        if (ship != null && planet == ship.HomePlanet)
            return $"{n}: our homeworld. The last place in the system the machines have not reached. " +
                   "SS-Port was built in its shipyards to take the fight back to them.\n\n" +
                   "Landing is locked while the fleet is away. Orders are clear: don't come home until the job is done.";
        if (planet.CanLand)
            return $"{n}: once a factory world, now ruled by the rogue robots that built themselves out of its cities. " +
                   "Scans show a working teleporter network leading to underground complexes.\n\n" +
                   "The only world on the route cleared for landing. Expect resistance.";

        // Restricted worlds: alternate between two stories so they don't all read the same.
        int index = 0;
        if (ship != null)
            for (int i = 0, r = 0; i < ship.Planets.Count; i++)
            {
                PlanetOrbit p = ship.Planets[i];
                if (p == null || p.CanLand || p == ship.HomePlanet) continue;
                if (p == planet) { index = r; break; }
                r++;
            }
        return index % 2 == 0
            ? $"{n}: a frozen world wrapped in an old military quarantine. Every probe sent below the cloud layer has gone silent.\n\n" +
              "Command has sealed it. RESTRICTED ACCESS until further notice."
            : $"{n}: a molten world on the edge of the system. Something down there answers our signals in our own voice.\n\n" +
              "Landing permission denied. RESTRICTED ACCESS.";
    }

    // After the ship has moved this frame, keep the auto panel on the monitor.
    private void LateUpdate()
    {
        if (panel != null) panel.Follow();
    }
}
