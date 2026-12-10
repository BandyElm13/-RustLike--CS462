using UnityEngine;

/// <summary>
/// Hub rule: when ONE player lands or switches orbit, EVERY player does the same.
/// Added automatically in the Hub during a multiplayer mission. It watches the ship (no changes to the Hub
/// scripts): when your ship starts travelling (Screen1 -> TravelTo) or landing (red button), it tells everyone;
/// when someone else does it, it presses the same thing here (waiting until your ship isn't busy).
/// Players who are NOT in the Hub at that moment (on a planet / in a dungeon) just get the new orbit + fuel,
/// so they arrive at the right planet when they come back. Landing only pulls in players who are in the Hub.
/// Entering a dungeon is never shared: each player does that on their own.
/// </summary>
public class MpHubSync : MonoBehaviour
{
    private PlanetaryInjectionTransition hub;
    private LandLaunchScript land;
    private bool wasTravelling, wasLanding;
    private bool suppressTravel, suppressLand;

    // a command from another player waiting for our ship to be free
    private bool hasPending;
    private MpHubKind pendingKind;
    private string pendingPlanet;
    private float pendingFuel;
    private float pendingUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void HookOffline()
    {
        // Commands that arrive while you're not in the Hub (no MpHubSync exists): remember the new orbit.
        MultiplayerSession.HubCommand -= OfflineCommand;
        MultiplayerSession.HubCommand += OfflineCommand;
    }

    private static void OfflineCommand(MpHubKind kind, string planet, float fuel, int from)
    {
        if (FindAnyObjectByType<MpHubSync>() != null) return; // the Hub handles it
        if (kind == MpHubKind.Travel)
        {
            ShipState.CurrentPlanetName = planet;
            ShipState.SetFuel(fuel);
            MpPlayer p = MultiplayerSession.Find(from);
            MpToast.Show((p != null ? p.RichName : "A teammate") + " moved the ship to " + planet.ToUpper(), HoloPanel.Orange, 4f, p?.Color);
        }
    }

    private void Start()
    {
        hub = FindAnyObjectByType<PlanetaryInjectionTransition>();
        land = FindAnyObjectByType<LandLaunchScript>();
        MultiplayerSession.HubCommand += OnCommand;
    }

    private void OnDestroy() => MultiplayerSession.HubCommand -= OnCommand;

    private bool Landing => land != null && land.IsBusy && hub != null && hub.StatusOverride != null && hub.StatusOverride.StartsWith("LANDING");

    private void Update()
    {
        if (hub == null || !MultiplayerSession.InGame) return;

        // --- something started here: tell everyone (unless we're the ones copying someone else)
        bool travelling = hub.IsTravelling;
        if (travelling && !wasTravelling)
        {
            if (suppressTravel) suppressTravel = false;
            else if (hub.TravelTarget != null) MultiplayerSession.SendHubCommand(MpHubKind.Travel, hub.TravelTarget.PlanetName, ShipState.Fuel);
        }
        wasTravelling = travelling;

        bool landing = Landing;
        if (landing && !wasLanding)
        {
            if (suppressLand) suppressLand = false;
            else if (hub.CurrentPlanet != null) MultiplayerSession.SendHubCommand(MpHubKind.Land, hub.CurrentPlanet.PlanetName, ShipState.Fuel);
        }
        wasLanding = landing;

        // --- copy someone else's command once our ship is free
        if (hasPending)
        {
            if (Time.unscaledTime > pendingUntil) { hasPending = false; return; }
            // A downed or spectating player stays where they are. The land waits until they are up.
            if (pendingKind == MpHubKind.Land && (MpDowned.IsDown || MpSpectate.IsSpectating)) return;
            bool busy = hub.IsBusy || (land != null && land.IsBusy);
            if (busy) return;

            PlanetOrbit target = hub.FindPlanet(pendingPlanet);
            if (target == null) { hasPending = false; return; }

            if (pendingKind == MpHubKind.Travel)
            {
                hasPending = false;
                if (hub.CurrentPlanet == target) return;
                // Same fuel as the player who flew: top up to exactly what the trip costs, so it ends equal.
                ShipState.SetFuel(pendingFuel + hub.FuelCost(target));
                suppressTravel = true;
                if (!hub.TravelTo(target)) suppressTravel = false;
            }
            else
            {
                if (hub.CurrentPlanet != target)
                {
                    // Our ship is still in another orbit: fly there first (free), then land.
                    ShipState.SetFuel(pendingFuel + hub.FuelCost(target));
                    suppressTravel = true;
                    if (!hub.TravelTo(target)) { suppressTravel = false; hasPending = false; }
                    return;
                }
                hasPending = false;
                if (land != null) { suppressLand = true; land.Press(); }
            }
        }
    }

    private void OnCommand(MpHubKind kind, string planet, float fuel, int from)
    {
        MpPlayer p = MultiplayerSession.Find(from);
        string who = p != null ? p.RichName : "A teammate";
        MpToast.Show(kind == MpHubKind.Travel ? who + " set course for " + planet.ToUpper() : who + " is landing on " + planet.ToUpper(),
                     HoloPanel.Orange, 4f, p?.Color);
        hasPending = true;
        pendingKind = kind;
        pendingPlanet = planet;
        pendingFuel = fuel;
        pendingUntil = Time.unscaledTime + 40f;
    }
}
