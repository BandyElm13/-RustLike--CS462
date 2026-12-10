// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Created automatically in every game scene while a multiplayer mission runs (not in solo).
///  - Shows the other players who are in the SAME scene as you (MpRemoteAvatar).
///  - Feeds their astronaut icons to the minimap (MinimapHUD.ExtraMarkers); downed ones blink.
///  - Revive: stand next to a downed teammate and HOLD T (prompt + progress bar).
///  - Pings: "NAME IS DOWN", "NAME is back up", "NAME died", joins/leaves, with their colour + icon.
///  - Adds the team panel (MpTeamHud) and the Hub travel/land sync (MpHubSync).
/// Removes itself (and the avatars) when the session ends, so the game simply continues solo.
/// </summary>
[DefaultExecutionOrder(-50)] // LateUpdate before MinimapHUD, so the map gets this frame's markers
public class MpGameScene : MonoBehaviour
{
    private readonly Dictionary<int, MpRemoteAvatar> avatars = new Dictionary<int, MpRemoteAvatar>();
    private readonly HashSet<int> avatarSeen = new HashSet<int>();
    private readonly List<int> avatarGone = new List<int>();
    private PlanetaryInjectionTransition hub;
    private string sceneName;
    private Transform localPlayer;
    private float nextFind;

    // revive prompt
    private Transform canvas;
    private HoloPanel revivePanel;
    private TextMeshProUGUI reviveText;
    private Image reviveFill;
    private float holdTime;
    private int holdTarget = -1;
    private float reviveCooldown;

    // finder markers for downed teammates (on screen, clamped to the edges)
    private readonly Dictionary<int, (Image icon, Image ring, TextMeshProUGUI dist)> finders = new Dictionary<int, (Image, Image, TextMeshProUGUI)>();
    private readonly HashSet<int> finderSeen = new HashSet<int>();
    private readonly List<int> finderGone = new List<int>();

    public IReadOnlyDictionary<int, MpRemoteAvatar> Avatars => avatars;
    public static MpGameScene Instance { get; private set; }
    private void Awake() { Instance = this; }

    /// <summary>The local player's camera (falls back to Camera.main).</summary>
    public static Camera ViewCamera
    {
        get
        {
            if (viewCam != null && viewCam.isActiveAndEnabled) return viewCam;
            Transform p = ShipCinematics.FindPlayer();
            FirstPersonController fpc = p != null ? p.GetComponent<FirstPersonController>() : null;
            viewCam = fpc != null ? fpc.Camera : null;
            return viewCam != null ? viewCam : Camera.main;
        }
    }
    private static Camera viewCam;

    private void Start()
    {
        sceneName = SceneManager.GetActiveScene().name;
        hub = FindAnyObjectByType<PlanetaryInjectionTransition>();
        gameObject.AddComponent<MpTeamHud>();
        if (sceneName == MpConfig.StartScene) gameObject.AddComponent<MpReviveStation>();
        if (hub != null) gameObject.AddComponent<MpHubSync>();
        MultiplayerSession.PlayerEvent += OnPlayerEvent;
        MultiplayerSession.CombatReceived += OnCombat;
        MultiplayerSession.ReviveAnswered += OnReviveAnswered;
        PowerupEffects.LaserFired += OnLaserFired;

        canvas = HoloPanel.CreateCanvas(transform, "MP_Game_Canvas", 60);
        revivePanel = HoloPanel.Create(canvas, "RevivePrompt", new Vector2(520f, 84f));
        // Own row, below the grab / ship prompts (-150, -225) and above the hotbar's "Use" prompt.
        revivePanel.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -302f);
        reviveText = HoloPanel.NewText(revivePanel.Content, "Text", "", 28f, HoloPanel.Orange, MpUi.Font);
        HoloPanel.Center(reviveText.rectTransform, new Vector2(0f, 12f), new Vector2(500f, 40f));
        Image back = HoloPanel.NewImage("Bar", revivePanel.Content, new Color(1f, 0.537f, 0f, 0.25f), MpIcons.White());
        HoloPanel.Center(back.rectTransform, new Vector2(0f, -22f), new Vector2(440f, 12f));
        reviveFill = HoloPanel.NewImage("Fill", back.transform, HoloPanel.Bright, MpIcons.White());
        reviveFill.rectTransform.anchorMin = new Vector2(0f, 0f);
        reviveFill.rectTransform.anchorMax = new Vector2(0f, 1f);
        reviveFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        reviveFill.rectTransform.anchoredPosition = Vector2.zero;
        reviveFill.rectTransform.sizeDelta = new Vector2(0f, 0f);
        revivePanel.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        MultiplayerSession.PlayerEvent -= OnPlayerEvent;
        MultiplayerSession.CombatReceived -= OnCombat;
        MultiplayerSession.ReviveAnswered -= OnReviveAnswered;
        PowerupEffects.LaserFired -= OnLaserFired;
        if (shooting != null) shooting.Fired -= OnFired;
        if (Instance == this) Instance = null;
        MinimapHUD.ExtraMarkers.Clear();
        MinimapHUD.LocalMarkerColor = null;
    }

    private void Update()
    {
        if (MpSpectate.PendingStationRevive && !LoadingScreen.IsLoading && sceneName != MpConfig.StartScene)
        {
            ShipState.ArrivingFromSurface = false;
            LoadingScreen.Load(MpConfig.StartScene);
        }

        if (!MultiplayerSession.InGame)
        {
            // Session over: back to normal solo play.
            foreach (var a in avatars.Values) if (a != null) Destroy(a.gameObject);
            avatars.Clear();
            Destroy(gameObject);
            return;
        }

        if (localPlayer == null && Time.unscaledTime >= nextFind)
        {
            nextFind = Time.unscaledTime + 0.5f;
            localPlayer = ShipCinematics.FindPlayer();
            if (localPlayer != null && shooting == null)
            {
                shooting = localPlayer.GetComponent<PlayerShooting>();
                if (shooting != null) shooting.Fired += OnFired;
            }
        }

        UpdateAvatars();
        UpdateRevive();
    }

    private void LateUpdate()
    {
        if (!MultiplayerSession.InGame) return;
        // minimap: teammates in this scene, in their colours
        MinimapHUD.ExtraMarkers.Clear();
        MpPlayer me = MultiplayerSession.Local;
        MinimapHUD.LocalMarkerColor = me != null ? me.Color : (Color?)null;
        foreach (var kv in avatars)
        {
            MpPlayer p = MultiplayerSession.Find(kv.Key);
            if (p == null || kv.Value == null) continue;
            MinimapHUD.ExtraMarkers.Add(new MinimapHUD.ExtraMarker
            {
                position = kv.Value.Position,
                // picture icons keep their own colours; downed ones blink red/white (+ the pulsing ring)
                color = p.Downed && MpIcons.HasPicture(p.Slot) ? new Color(1f, 0.3f, 0.25f) : MpIcons.IconTint(p.Slot),
                icon = MpIcons.For(p.Slot, true),
                highlight = p.Downed,
            });
        }
        UpdateFinders();
    }

    // ------------------------------------------------------------------ avatars

    private void UpdateAvatars()
    {
        avatarSeen.Clear();
        Vector3 scale = localPlayer != null ? localPlayer.lossyScale : Vector3.one;

        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (p.Id == MultiplayerSession.LocalId || !p.HasState || p.Dead || p.Scene != sceneName) continue;
            if (p.ShipFrame && (hub == null || hub.Ship == null)) continue;

            Vector3 pos = p.ShipFrame ? hub.Ship.TransformPoint(p.Position) : p.Position;
            Quaternion rot = p.ShipFrame ? hub.Ship.rotation * p.Rotation : p.Rotation;

            if (!avatars.TryGetValue(p.Id, out MpRemoteAvatar a) || a == null)
            {
                a = MpRemoteAvatar.Create(p, scale);
                avatars[p.Id] = a;
            }
            a.SetTarget(pos, rot, p.Downed, p.Health, p.MaxHealth);
            avatarSeen.Add(p.Id);
        }

        avatarGone.Clear();
        foreach (var kv in avatars) if (!avatarSeen.Contains(kv.Key)) avatarGone.Add(kv.Key);
        foreach (int id in avatarGone)
        {
            if (avatars[id] != null) Destroy(avatars[id].gameObject);
            avatars.Remove(id);
        }
    }

    // ------------------------------------------------------------------ revive (hold T)

    private void UpdateRevive()
    {
        PlayerStats stats = localPlayer != null ? localPlayer.GetComponent<PlayerStats>() : null;
        bool canHelp = stats != null && !stats.isDead && !PauseMenu.IsPaused && Time.unscaledTime >= reviveCooldown;

        MpRemoteAvatar target = null;
        float best = MpConfig.ReviveRange * MpConfig.ReviveRange;
        if (canHelp)
            foreach (var a in avatars.Values)
            {
                if (a == null || !a.Downed) continue;
                float d = (a.Position - localPlayer.position).sqrMagnitude;
                if (d <= best) { best = d; target = a; }
            }

        if (target == null)
        {
            holdTime = 0f;
            holdTarget = -1;
            if (revivePanel.gameObject.activeSelf) revivePanel.gameObject.SetActive(false);
            return;
        }

        if (holdTarget != target.PlayerId) { holdTarget = target.PlayerId; holdTime = 0f; }
        MpPlayer p = MultiplayerSession.Find(target.PlayerId);
        if (!revivePanel.gameObject.activeSelf) { revivePanel.gameObject.SetActive(true); revivePanel.Glitch(); }

        if (Input.GetKey(MpConfig.ReviveKey)) holdTime += Time.deltaTime;
        else holdTime = 0f;

        float k = Mathf.Clamp01(holdTime / MpConfig.ReviveHoldSeconds);
        reviveText.text = (k > 0f ? "Reviving " : "Hold <color=#FFD180>" + MpConfig.ReviveKey + "</color> to revive ") + (p != null ? p.RichName : "teammate");
        reviveFill.rectTransform.sizeDelta = new Vector2(440f * k, 0f);

        if (k >= 1f)
        {
            MultiplayerSession.SendRevive(target.PlayerId);
            holdTime = 0f;
            reviveCooldown = Time.unscaledTime + 1.5f;
        }
    }

    private void OnReviveAnswered(int targetId, bool accept)
    {
        if (!accept) return;
        MpPlayer p = MultiplayerSession.Find(targetId);
        MpToast.Show("You revived " + (p != null ? p.RichName : "a teammate"), HoloPanel.Bright, 3f, p?.Color);
    }

    // ------------------------------------------------------------------ finder markers (downed teammates)

    private void UpdateFinders()
    {
        Camera cam = ViewCamera;
        finderSeen.Clear();
        if (cam != null)
        {
            foreach (var kv in avatars)
            {
                MpRemoteAvatar a = kv.Value;
                if (a == null || !a.Downed) continue;
                MpPlayer p = MultiplayerSession.Find(kv.Key);
                if (p == null) continue;
                finderSeen.Add(kv.Key);

                if (!finders.TryGetValue(kv.Key, out var f))
                {
                    Image ring = HoloPanel.NewImage("FinderRing", canvas, p.Color, MpIcons.Ring());
                    HoloPanel.Center(ring.rectTransform, Vector2.zero, new Vector2(70f, 70f));
                    Image icon = HoloPanel.NewImage("Finder", canvas, MpIcons.IconTint(p.Slot), MpIcons.For(p.Slot, true));
                    HoloPanel.Center(icon.rectTransform, Vector2.zero, new Vector2(44f, 44f));
                    TextMeshProUGUI dist = HoloPanel.NewText(canvas, "Dist", "", 22f, p.Color, MpUi.Font);
                    HoloPanel.Center(dist.rectTransform, Vector2.zero, new Vector2(240f, 28f));
                    f = (icon, ring, dist);
                    finders[kv.Key] = f;
                }

                // screen position, clamped to the screen edge when off screen / behind you
                Vector3 world = a.Position + a.transform.up * 0.5f;
                Vector3 sp = cam.WorldToScreenPoint(world);
                Vector2 screen = new Vector2(Screen.width, Screen.height);
                Vector2 c = screen * 0.5f;
                Vector2 v = new Vector2(sp.x, sp.y) - c;
                if (sp.z < 0f) v = -v;
                Vector2 lim = c - new Vector2(60f, 60f);
                bool off = sp.z < 0f || Mathf.Abs(v.x) > lim.x || Mathf.Abs(v.y) > lim.y;
                if (off && v.sqrMagnitude > 0.01f)
                {
                    float s = Mathf.Min(lim.x / Mathf.Max(0.01f, Mathf.Abs(v.x)), lim.y / Mathf.Max(0.01f, Mathf.Abs(v.y)));
                    v *= s;
                }
                Canvas cv = canvas.GetComponent<Canvas>();
                float scale = cv != null ? cv.scaleFactor : 1f;
                Vector2 ui = v / Mathf.Max(0.01f, scale);

                float t = Mathf.Repeat(Time.unscaledTime * 1.2f, 1f);
                f.icon.rectTransform.anchoredPosition = ui;
                f.ring.rectTransform.anchoredPosition = ui;
                f.ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.4f, t);
                Color rc = p.Color; rc.a = 1f - t; f.ring.color = rc;
                float meters = localPlayer != null ? Vector3.Distance(localPlayer.position, a.Position) : 0f;
                f.dist.text = p.Name + "  " + Mathf.RoundToInt(meters) + "m";
                f.dist.rectTransform.anchoredPosition = ui + new Vector2(0f, -40f);
            }
        }

        finderGone.Clear();
        foreach (var kv in finders) if (!finderSeen.Contains(kv.Key)) finderGone.Add(kv.Key);
        foreach (int id in finderGone)
        {
            var f = finders[id];
            if (f.icon != null) Destroy(f.icon.gameObject);
            if (f.ring != null) Destroy(f.ring.gameObject);
            if (f.dist != null) Destroy(f.dist.gameObject);
            finders.Remove(id);
        }
    }

    // ------------------------------------------------------------------ shots (teammates see each other's tracers / Mega Laser)

    private const int SubShot = 10; // Combat sub-message; MpEnemySync uses 1-5 and ignores this one
    private const int ShotNormal = 0, ShotDamage = 1, ShotLaser = 2;
    private static readonly Color DamageTracer = new Color(1f, 0.15f, 0.1f, 1f); // matches PlayerShooting's default
    private PlayerShooting shooting;
    private BulletTracer tracerPrefab;

    private void OnFired(Ray ray, Vector3 muzzle) =>
        SendShot(shooting != null && shooting.DamageMultiplier > 1.01f ? ShotDamage : ShotNormal, muzzle, ray.direction);

    private void OnLaserFired(Vector3 muzzle, Vector3 direction) => SendShot(ShotLaser, muzzle, direction);

    private void SendShot(int kind, Vector3 muzzle, Vector3 direction)
    {
        if (!MultiplayerSession.InGame) return;
        MultiplayerSession.SendCombat(-1, MultiplayerSession.CombatWriter(-1)
            .Int(SubShot).Str(sceneName).Int(kind).Vec(muzzle).Vec(direction));
    }

    private void OnCombat(int from, MpReader r)
    {
        if (r.Int() != SubShot || r.Str() != sceneName) return;
        int kind = r.Int();
        Vector3 muzzle = r.Vec(), dir = r.Vec().normalized;

        if (kind == ShotLaser)
        {
            PowerupEffects fx = localPlayer != null ? localPlayer.GetComponent<PowerupEffects>() : null;
            if (fx != null && fx.isActiveAndEnabled) fx.ShowRemoteLaser(muzzle, dir);
            return;
        }

        if (tracerPrefab == null) tracerPrefab = Resources.Load<BulletTracer>("Tracer");
        if (tracerPrefab == null) return;
        // where it lands on this PC (start a little ahead so it doesn't hit the shooter's own avatar)
        Vector3 start = muzzle + dir * 0.5f;
        Vector3 end = Physics.Raycast(start, dir, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : start + dir * 100f;
        BulletTracer t = Instantiate(tracerPrefab);
        if (kind == ShotDamage) { t.coreColor = Color.Lerp(DamageTracer, Color.white, 0.55f); t.tailColor = DamageTracer; }
        t.Fire(muzzle, end);
    }

    // ------------------------------------------------------------------ pings

    private void OnPlayerEvent(MpPlayer p, string kind)
    {
        if (p == null || p.Id == MultiplayerSession.LocalId) return;
        string where = p.Scene == sceneName ? "" : "  <size=75%><alpha=#AA>(" + Pretty(p.Scene) + ")</size>";
        switch (kind)
        {
            case "down":
                MpToast.Show(p.RichName + " IS DOWN - hold " + MpConfig.ReviveKey + " next to them" + where, MpUi.Red, 6f, p.Color, true);
                break;
            case "up":
                MpToast.Show(p.RichName + " is back up", HoloPanel.Bright, 3f, p.Color);
                break;
            case "dead":
                MpToast.Show(p.RichName + " DIED", MpUi.Red, 5f, p.Color, true);
                break;
            case "left":
                MpToast.Show(p.RichName + " left the game", HoloPanel.Orange, 4f, p.Color);
                break;
        }
    }

    public static string Pretty(string scene)
    {
        if (string.IsNullOrEmpty(scene)) return "?";
        if (scene == MpConfig.DeathScene) return "dead";
        if (scene.StartsWith("Planet")) return "Planet";
        return scene;
    }
}
