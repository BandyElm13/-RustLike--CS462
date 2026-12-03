using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Main Menu part of multiplayer. Created automatically in the Main Menu scene (no scene edits):
///  - Adds "Join" and "Host" buttons under Play / Continue (copies of the menu's own Options button, so they
///    look the same), giving Play / Continue / Join / Host / Options / Quit.
///  - Host screen: username + password (+ port); also opens a Steam lobby when Steam is running.
///    Join screen: username, friends' games on Steam (and Steam invites), games found on your network,
///    or the host's IP, + password.
///  - Lobby: left = crew list (Player 1-4) + Leave, middle = group chat, right = the 4 player slots
///    (yellow / red / blue / green). Ready up; when everyone is ready the host's LAUNCH MISSION starts the game.
/// Solo Play / Continue are untouched.
/// </summary>
public class MpMainMenu : MonoBehaviour
{
    private enum View { None, Host, Join, Lobby }

    private Transform root;
    private GameObject hostView, joinView, lobbyView;
    private View view = View.None;

    // host
    private TMP_InputField hostName, hostPass, hostPort;
    private TextMeshProUGUI hostStatus, hostSteam;
    // join
    private TMP_InputField joinName, joinAddress, joinPass;
    private TextMeshProUGUI joinStatus, foundHeader;
    private readonly List<Button> foundButtons = new List<Button>();
    private readonly List<MpFoundGame> found = new List<MpFoundGame>();
    private MpLanDiscovery discovery;
    private float nextFoundRefresh;
    // join: Steam
    private TextMeshProUGUI steamHeader;
    private readonly List<Button> steamButtons = new List<Button>();
    private readonly List<MpSteamGame> steamGames = new List<MpSteamGame>();
    private float nextSteamRefresh;
    // lobby
    private TextMeshProUGUI lobbyTitle, lobbyInfo, lobbySteam, chatLog, lobbyHint;
    private Button inviteButton;
    private readonly List<string> chatLines = new List<string>();
    private TMP_InputField chatInput;
    private Button readyButton, launchButton;
    private readonly List<(Image frame, Image icon, TextMeshProUGUI title, TextMeshProUGUI name, TextMeshProUGUI state)> slots =
        new List<(Image, Image, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();
    private readonly List<(Image icon, TextMeshProUGUI text)> crewRows = new List<(Image, TextMeshProUGUI)>();

    private IEnumerator Start()
    {
        // Let the menu's own scripts (MainMenuContinue adds Continue in its Start) finish first.
        yield return null;
        yield return null;

        AddMenuButtons();
        BuildUI();

        MultiplayerSession.LobbyChanged += OnLobbyChanged;
        MultiplayerSession.ChatLine += OnChat;
        MultiplayerSession.JoinFailed += OnJoinFailed;
        MultiplayerSession.SessionEnded += OnSessionEnded;
        MpSteam.InviteReceived += OnSteamInvite;

        Show(MultiplayerSession.IsActive ? View.Lobby : View.None);

        // Accepted a Steam invite before the menu was up (or the game was started by one): join now.
        if (MpSteam.PendingInvite != null) OnSteamInvite(MpSteam.PendingInvite);
    }

    private void OnDestroy()
    {
        MultiplayerSession.LobbyChanged -= OnLobbyChanged;
        MultiplayerSession.ChatLine -= OnChat;
        MultiplayerSession.JoinFailed -= OnJoinFailed;
        MultiplayerSession.SessionEnded -= OnSessionEnded;
        MpSteam.InviteReceived -= OnSteamInvite;
        discovery?.Stop();
    }

    // ------------------------------------------------------------------ menu buttons

    private void AddMenuButtons()
    {
        Button template = FindButton("Options Button");
        if (template == null)
        {
            Debug.LogWarning("Multiplayer: no 'Options Button' in the Main Menu to copy, so Join/Host buttons use the hologram style.");
            Transform c = HoloPanel.CreateCanvas(transform, "MP_MenuButtons", 10);
            MakeClickable(c);
            MpUi.Button(c, "Join", new Vector2(-729f, 0f), new Vector2(220f, 50f), () => Show(View.Join));
            MpUi.Button(c, "Host", new Vector2(-729f, -70f), new Vector2(220f, 50f), () => Show(View.Host));
            return;
        }

        RectTransform opt = (RectTransform)template.transform;
        Transform parent = opt.parent;

        // spacing = distance from Options to the next button below it in the same column (100 in the scene)
        float spacing = 100f;
        float best = float.MaxValue;
        foreach (Transform child in parent)
        {
            if (child == opt || child.GetComponent<Button>() == null) continue;
            RectTransform r = (RectTransform)child;
            float gap = opt.anchoredPosition.y - r.anchoredPosition.y;
            if (Mathf.Abs(r.anchoredPosition.x - opt.anchoredPosition.x) < 1f && gap > 1f && gap < best) best = gap;
        }
        if (best < float.MaxValue) spacing = best;

        Vector2 slot = opt.anchoredPosition; // Join takes Options' place, Host under it, the rest move down 2 slots
        foreach (Transform child in parent)
        {
            if (child.GetComponent<Button>() == null) continue;
            RectTransform r = (RectTransform)child;
            if (Mathf.Abs(r.anchoredPosition.x - slot.x) < 1f && r.anchoredPosition.y <= slot.y + 0.5f)
                r.anchoredPosition -= new Vector2(0f, spacing * 2f);
        }

        Clone(template, "Join", slot, () => Show(View.Join));
        Clone(template, "Host", slot - new Vector2(0f, spacing), () => Show(View.Host));
    }

    private void Clone(Button template, string label, Vector2 pos, System.Action onClick)
    {
        GameObject src = template.gameObject;
        bool wasActive = src.activeSelf;
        src.SetActive(false); // so the copy's ButtonHover reads the new label in Awake
        GameObject clone = Instantiate(src, src.transform.parent);
        src.SetActive(wasActive);

        clone.name = label + " Button";
        TMP_Text t = clone.GetComponentInChildren<TMP_Text>(true);
        if (t != null) t.text = label;
        ((RectTransform)clone.transform).anchoredPosition = pos;
        foreach (MonoBehaviour mb in clone.GetComponents<MonoBehaviour>())
            if (mb is PressPlay || mb is PressQuit || mb is MainMenuContinue) DestroyImmediate(mb);
        Button b = clone.GetComponent<Button>();
        b.onClick.RemoveAllListeners();
        b.onClick.AddListener(() => onClick());
        b.interactable = true;
        clone.SetActive(true);
    }

    private static Button FindButton(string objectName)
    {
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include))
            if (b.gameObject.name == objectName) return b;
        return null;
    }

    // ------------------------------------------------------------------ screens

    private void BuildUI()
    {
        root = HoloPanel.CreateCanvas(transform, "MP_Menu_Canvas", 500);
        MakeClickable(root);
        hostView = BuildHost();
        joinView = BuildJoin();
        lobbyView = BuildLobby();
    }

    // HoloPanel.CreateCanvas makes no GraphicRaycaster, so without this clicks go through to the menu behind.
    private static void MakeClickable(Transform canvas)
    {
        if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
    }

    private static string DefaultName()
    {
        string n = PlayerPrefs.GetString("mp_name", "");
        return n.Length > 0 ? n : MpSteam.PersonaName;
    }

    private GameObject BuildHost()
    {
        GameObject v = HoloPanel.NewRect("HostView", root).gameObject;
        HoloPanel.Stretch((RectTransform)v.transform, 0f);
        MpUi.Blocker(v.transform);
        HoloPanel p = MpUi.Panel(v.transform, "HostPanel", Vector2.zero, new Vector2(760f, 680f));
        Transform c = p.Content;

        MpUi.Text(c, "HOST A GAME", 46f, HoloPanel.Orange, new Vector2(0f, 250f), new Vector2(700f, 60f));
        MpUi.Text(c, "Friends connect to you. You're Player 1.", 22f, HoloPanel.Bright, new Vector2(0f, 205f), new Vector2(700f, 30f));

        MpUi.Text(c, "USERNAME", 22f, HoloPanel.Orange, new Vector2(-170f, 150f), new Vector2(300f, 30f), TextAlignmentOptions.Left);
        hostName = MpUi.Input(c, "Your name", new Vector2(0f, 110f), new Vector2(640f, 54f), false, 16);
        hostName.text = DefaultName();

        MpUi.Text(c, "PASSWORD  <size=70%><alpha=#99>(for IP / network joins; Steam friends don't need it)", 22f, HoloPanel.Orange,
            new Vector2(0f, 50f), new Vector2(640f, 30f), TextAlignmentOptions.Left);
        hostPass = MpUi.Input(c, "Password", new Vector2(0f, 10f), new Vector2(640f, 54f), true, 24);

        MpUi.Text(c, "PORT  <size=70%><alpha=#99>(leave 7777 unless you know you need another)", 22f, HoloPanel.Orange,
            new Vector2(0f, -50f), new Vector2(640f, 30f), TextAlignmentOptions.Left);
        hostPort = MpUi.Input(c, "7777", new Vector2(-220f, -90f), new Vector2(200f, 54f), false, 5);
        hostPort.contentType = TMP_InputField.ContentType.IntegerNumber;
        hostPort.text = MpConfig.Port.ToString();

        hostSteam = MpUi.Text(c, "", 20f, HoloPanel.Bright, new Vector2(0f, -140f), new Vector2(680f, 30f), TextAlignmentOptions.Center, true);
        hostStatus = MpUi.Text(c, "", 22f, MpUi.Red, new Vector2(0f, -190f), new Vector2(680f, 60f), TextAlignmentOptions.Center, true);

        MpUi.Button(c, "Start Hosting", new Vector2(-150f, -270f), new Vector2(260f, 60f), DoHost);
        MpUi.Button(c, "Back", new Vector2(150f, -270f), new Vector2(200f, 60f), () => Show(View.None));
        return v;
    }

    private GameObject BuildJoin()
    {
        GameObject v = HoloPanel.NewRect("JoinView", root).gameObject;
        HoloPanel.Stretch((RectTransform)v.transform, 0f);
        MpUi.Blocker(v.transform);
        HoloPanel p = MpUi.Panel(v.transform, "JoinPanel", Vector2.zero, new Vector2(900f, 1000f));
        Transform c = p.Content;

        MpUi.Text(c, "JOIN A GAME", 46f, HoloPanel.Orange, new Vector2(0f, 440f), new Vector2(800f, 60f));
        MpUi.Text(c, "You connect to a friend who pressed Host.", 22f, HoloPanel.Bright, new Vector2(0f, 398f), new Vector2(800f, 30f));

        MpUi.Text(c, "USERNAME", 22f, HoloPanel.Orange, new Vector2(-250f, 355f), new Vector2(300f, 30f), TextAlignmentOptions.Left);
        joinName = MpUi.Input(c, "Your name", new Vector2(0f, 315f), new Vector2(800f, 54f), false, 16);
        joinName.text = DefaultName();

        // Steam: friends' open games + a pending invite (no IP or password needed)
        steamHeader = MpUi.Text(c, "STEAM", 22f, HoloPanel.Orange, new Vector2(0f, 262f), new Vector2(800f, 30f), TextAlignmentOptions.Left);
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            Button b = MpUi.Button(c, "-", new Vector2(0f, 214f - i * 52f), new Vector2(800f, 44f), () => PickSteam(index), 24f, false);
            b.gameObject.SetActive(false);
            steamButtons.Add(b);
        }

        foundHeader = MpUi.Text(c, "GAMES ON YOUR NETWORK", 22f, HoloPanel.Orange, new Vector2(0f, 52f), new Vector2(800f, 30f), TextAlignmentOptions.Left);
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            Button b = MpUi.Button(c, "-", new Vector2(0f, 4f - i * 52f), new Vector2(800f, 44f), () => PickFound(index), 24f, false);
            b.gameObject.SetActive(false);
            foundButtons.Add(b);
        }

        MpUi.Text(c, "OR TYPE THE HOST'S IP  <size=70%><alpha=#99>(e.g. 192.168.1.20, or 192.168.1.20:7777)", 22f, HoloPanel.Orange,
            new Vector2(0f, -160f), new Vector2(800f, 30f), TextAlignmentOptions.Left);
        joinAddress = MpUi.Input(c, "Host IP", new Vector2(0f, -200f), new Vector2(800f, 54f), false, 64);
        joinAddress.text = PlayerPrefs.GetString("mp_last_ip", "");

        MpUi.Text(c, "PASSWORD", 22f, HoloPanel.Orange, new Vector2(-250f, -255f), new Vector2(300f, 30f), TextAlignmentOptions.Left);
        joinPass = MpUi.Input(c, "Password (if the host set one)", new Vector2(0f, -295f), new Vector2(800f, 54f), true, 24);

        joinStatus = MpUi.Text(c, "", 22f, MpUi.Red, new Vector2(0f, -355f), new Vector2(820f, 50f), TextAlignmentOptions.Center, true);

        MpUi.Button(c, "Join", new Vector2(-150f, -425f), new Vector2(220f, 60f), DoJoin);
        MpUi.Button(c, "Back", new Vector2(150f, -425f), new Vector2(200f, 60f), () => { MultiplayerSession.LeaveSession(); Show(View.None); });
        return v;
    }

    private GameObject BuildLobby()
    {
        GameObject v = HoloPanel.NewRect("LobbyView", root).gameObject;
        HoloPanel.Stretch((RectTransform)v.transform, 0f);
        MpUi.Blocker(v.transform, 0.85f);

        lobbyTitle = MpUi.Text(v.transform, "LOBBY", 54f, HoloPanel.Orange, new Vector2(0f, 470f), new Vector2(1600f, 70f));
        lobbyInfo = MpUi.Text(v.transform, "", 24f, HoloPanel.Bright, new Vector2(0f, 420f), new Vector2(1700f, 34f));
        lobbySteam = MpUi.Text(v.transform, "", 20f, HoloPanel.Orange, new Vector2(0f, 388f), new Vector2(1700f, 28f));

        // left: crew list + Leave
        HoloPanel left = MpUi.Panel(v.transform, "Crew", new Vector2(-640f, 20f), new Vector2(440f, 700f));
        MpUi.Text(left.Content, "CREW", 34f, HoloPanel.Orange, new Vector2(0f, 310f), new Vector2(400f, 44f));
        for (int i = 0; i < MpConfig.MaxPlayers; i++)
        {
            Image icon = MpUi.Image(left.Content, MpIcons.For(i, true), MpIcons.IconTint(i), new Vector2(-170f, 220f - i * 90f), new Vector2(56f, 56f));
            icon.preserveAspect = true;
            TextMeshProUGUI t = MpUi.Text(left.Content, "", 26f, HoloPanel.Bright, new Vector2(30f, 220f - i * 90f), new Vector2(330f, 70f), TextAlignmentOptions.Left, true);
            crewRows.Add((icon, t));
        }
        MpUi.Button(left.Content, "Leave", new Vector2(0f, -300f), new Vector2(240f, 56f), () => { MultiplayerSession.LeaveSession(); Show(View.None); });

        // middle: group chat
        HoloPanel mid = MpUi.Panel(v.transform, "Chat", new Vector2(0f, 20f), new Vector2(680f, 700f));
        MpUi.Text(mid.Content, "COMMS", 34f, HoloPanel.Orange, new Vector2(0f, 310f), new Vector2(600f, 44f));
        chatLog = MpUi.Text(mid.Content, "", 22f, HoloPanel.Bright, new Vector2(0f, 20f), new Vector2(620f, 520f), TextAlignmentOptions.BottomLeft, true);
        chatLog.overflowMode = TextOverflowModes.Overflow; // old lines run off the top and are clipped by the panel
        chatInput = MpUi.Input(mid.Content, "Type a message, Enter to send", new Vector2(-75f, -300f), new Vector2(480f, 52f), false, 120);
        chatInput.onSubmit.AddListener(_ => SendChat());
        MpUi.Button(mid.Content, "Send", new Vector2(250f, -300f), new Vector2(130f, 52f), SendChat, 26f);

        // right: player slots
        HoloPanel right = MpUi.Panel(v.transform, "Slots", new Vector2(640f, 20f), new Vector2(440f, 700f));
        for (int i = 0; i < MpConfig.MaxPlayers; i++)
        {
            float y = 255f - i * 165f;
            Image frame = MpUi.Image(right.Content, HoloPanel.RoundedSprite(), new Color(1f, 1f, 1f, 0.12f), new Vector2(0f, y), new Vector2(400f, 150f));
            frame.type = Image.Type.Sliced;
            Image icon = MpUi.Image(right.Content, MpIcons.For(i, false), MpIcons.IconTint(i), new Vector2(-130f, y), new Vector2(120f, 120f));
            icon.preserveAspect = true;
            TextMeshProUGUI title = MpUi.Text(right.Content, "PLAYER " + (i + 1) + "  <size=70%>" + MpConfig.SlotColorNames[i].ToUpper(), 22f,
                MpConfig.SlotColor(i), new Vector2(60f, y + 45f), new Vector2(250f, 30f), TextAlignmentOptions.Left);
            TextMeshProUGUI name = MpUi.Text(right.Content, "", 30f, HoloPanel.Bright, new Vector2(60f, y + 5f), new Vector2(250f, 40f), TextAlignmentOptions.Left);
            TextMeshProUGUI state = MpUi.Text(right.Content, "", 22f, HoloPanel.Orange, new Vector2(60f, y - 40f), new Vector2(250f, 30f), TextAlignmentOptions.Left);
            slots.Add((frame, icon, title, name, state));
        }

        // bottom: ready + launch
        readyButton = MpUi.Button(v.transform, "Ready Up", new Vector2(-200f, -400f), new Vector2(320f, 66f), ToggleReady, 32f, false);
        launchButton = MpUi.Button(v.transform, "Launch Mission", new Vector2(200f, -400f), new Vector2(360f, 66f), MultiplayerSession.LaunchMission, 32f, false);
        inviteButton = MpUi.Button(v.transform, "Invite Steam Friends", new Vector2(-640f, -400f), new Vector2(340f, 66f), InviteFriends, 28f, false);
        inviteButton.gameObject.SetActive(false);
        lobbyHint = MpUi.Text(v.transform, "", 22f, HoloPanel.Bright, new Vector2(0f, -465f), new Vector2(1400f, 32f));
        return v;
    }

    private void Show(View v)
    {
        view = v;
        if (hostView == null) return;
        hostView.SetActive(v == View.Host);
        joinView.SetActive(v == View.Join);
        lobbyView.SetActive(v == View.Lobby);

        if (v == View.Join)
        {
            if (discovery == null) discovery = new MpLanDiscovery();
            discovery.StartListening();
            joinStatus.text = "";
            nextSteamRefresh = 0f;
            if (joinName.text.Trim().Length == 0) joinName.text = DefaultName();
        }
        else if (discovery != null) { discovery.Stop(); discovery = null; found.Clear(); }

        if (v == View.Host)
        {
            hostStatus.text = "";
            hostSteam.text = MpSteam.Available ? "Steam is running: a friends-only Steam lobby opens too, so friends anywhere can join by invite."
                                               : "<alpha=#99>" + MpSteam.Status;
            if (hostName.text.Trim().Length == 0) hostName.text = DefaultName();
        }
        if (v == View.Lobby) RefreshLobby();
        if (v == View.None) chatLines.Clear();
    }

    // ------------------------------------------------------------------ actions

    private void DoHost()
    {
        string name = hostName.text.Trim();
        if (name.Length == 0) { hostStatus.text = "Enter a username."; return; }
        if (!int.TryParse(hostPort.text, out int port) || port < 1024 || port > 65535) { hostStatus.text = "Port must be 1024-65535."; return; }
        PlayerPrefs.SetString("mp_name", name);
        chatLines.Clear();
        if (MultiplayerSession.Host(name, hostPass.text, port, out string error)) Show(View.Lobby);
        else hostStatus.text = error;
    }

    private void DoJoin()
    {
        string name = joinName.text.Trim();
        if (name.Length == 0) { joinStatus.text = "Enter a username."; return; }
        string address = joinAddress.text.Trim();
        if (address.Length == 0) { joinStatus.text = "Pick a game above or type the host's IP."; return; }

        int port = MpConfig.Port;
        int colon = address.LastIndexOf(':');
        if (colon > 0 && address.IndexOf(':') == colon && int.TryParse(address.Substring(colon + 1), out int p)) { port = p; address = address.Substring(0, colon); }

        PlayerPrefs.SetString("mp_name", name);
        PlayerPrefs.SetString("mp_last_ip", joinAddress.text.Trim());
        chatLines.Clear();
        joinStatus.color = HoloPanel.Bright;
        joinStatus.text = "Connecting to " + address + ":" + port + " ...";
        MultiplayerSession.Join(name, address, port, joinPass.text);
    }

    private void PickFound(int index)
    {
        if (index >= found.Count) return;
        MpFoundGame g = found[index];
        joinAddress.text = g.Port == MpConfig.Port ? g.Address : g.Address + ":" + g.Port;
        if (!g.HasPassword) DoJoin();
        else { joinStatus.color = HoloPanel.Bright; joinStatus.text = "This game has a password: type it below, then press Join."; joinPass.ActivateInputField(); }
    }

    private void PickSteam(int index)
    {
        if (index < steamGames.Count) DoSteamJoin(steamGames[index]);
    }

    private void DoSteamJoin(MpSteamGame g)
    {
        if (g == null) return;
        if (MpSteam.PendingInvite != null && MpSteam.PendingInvite.Lobby == g.Lobby) MpSteam.PendingInvite = null;
        if (view != View.Join) Show(View.Join);
        string name = joinName.text.Trim();
        if (name.Length == 0) name = DefaultName().Trim();
        if (name.Length == 0) { joinStatus.color = MpUi.Red; joinStatus.text = "Enter a username, then pick the Steam game again."; return; }
        PlayerPrefs.SetString("mp_name", name);
        joinName.text = name;
        chatLines.Clear();
        joinStatus.color = HoloPanel.Bright;
        joinStatus.text = "Joining " + g.Label + " through Steam...";
        MultiplayerSession.JoinSteam(name, g.Lobby, g.Label);
    }

    private void OnSteamInvite(MpSteamGame g)
    {
        if (g == null || hostView == null) return;
        if (MultiplayerSession.Phase != MpPhase.None)
        {
            MpToast.Show("Steam invite from " + g.FriendName + ": leave this lobby first, then open Join.", HoloPanel.Orange, 6f);
            return;
        }
        DoSteamJoin(g);
    }

    private void InviteFriends()
    {
        if (!MpSteam.OpenInviteDialog())
            OnChat("<color=#FFA040>[Steam]</color> The Steam overlay isn't available. Open Steam > Friends, right-click a friend > Invite to Game (or Shift+Tab must be enabled in Steam settings).");
    }

    private void ToggleReady()
    {
        MpPlayer me = MultiplayerSession.Local;
        if (me != null) MultiplayerSession.SetReady(!me.Ready);
    }

    private void SendChat()
    {
        if (chatInput == null) return;
        string t = chatInput.text;
        chatInput.text = "";
        MultiplayerSession.SendChat(t);
        chatInput.ActivateInputField();
    }

    // ------------------------------------------------------------------ events

    private void OnLobbyChanged()
    {
        if (MultiplayerSession.Phase == MpPhase.Lobby && view != View.Lobby) Show(View.Lobby);
        else if (view == View.Lobby && !MultiplayerSession.IsActive) Show(View.None);
        else if (view == View.Lobby) RefreshLobby();
    }

    private void OnChat(string line)
    {
        chatLines.Add(line);
        while (chatLines.Count > 30) chatLines.RemoveAt(0);
        if (chatLog != null) chatLog.text = string.Join("\n", chatLines);
    }

    private void OnJoinFailed(string reason)
    {
        Show(View.Join);
        joinStatus.color = MpUi.Red;
        joinStatus.text = reason;
    }

    private void OnSessionEnded(string reason)
    {
        Show(View.Join);
        joinStatus.color = MpUi.Red;
        joinStatus.text = reason;
    }

    // ------------------------------------------------------------------ refresh

    private void Update()
    {
        if (view == View.Join && discovery != null && Time.unscaledTime >= nextFoundRefresh)
        {
            nextFoundRefresh = Time.unscaledTime + 0.5f;
            discovery.Poll(found);
            foundHeader.text = found.Count > 0 ? "GAMES ON YOUR NETWORK  <size=70%><alpha=#99>(click one)" :
                "GAMES ON YOUR NETWORK  <size=70%><alpha=#99>(searching... none yet: type the IP below)";
            for (int i = 0; i < foundButtons.Count; i++)
            {
                bool show = i < found.Count;
                if (foundButtons[i].gameObject.activeSelf != show) foundButtons[i].gameObject.SetActive(show);
                if (!show) continue;
                MpFoundGame g = found[i];
                MpUi.SetLabel(foundButtons[i], g.HostName + "'s game   " + g.Players + "/" + MpConfig.MaxPlayers +
                    (g.HasPassword ? "   [password]" : "") + (g.InLobby ? "" : "   (in mission)") + "   <size=70%><alpha=#99>" + g.Address);
                foundButtons[i].interactable = g.InLobby && g.Players < MpConfig.MaxPlayers;
            }
        }

        if (view == View.Join && Time.unscaledTime >= nextSteamRefresh)
        {
            nextSteamRefresh = Time.unscaledTime + 3f;
            RefreshSteamList();
        }

        if (view == View.Join && MultiplayerSession.Phase == MpPhase.Connecting)
        {
            joinStatus.color = HoloPanel.Bright;
            joinStatus.text = MultiplayerSession.Status;
        }

        if (view == View.Lobby)
        {
            MpPlayer me = MultiplayerSession.Local;
            MpUi.SetLabel(readyButton, me != null && me.Ready ? "Ready  [x]" : "Ready Up  [ ]");
            bool host = MultiplayerSession.IsHost;
            launchButton.gameObject.SetActive(host);
            launchButton.interactable = MultiplayerSession.CanLaunch;
            bool canInvite = MpSteam.HasLobby && MultiplayerSession.Phase == MpPhase.Lobby;
            if (inviteButton.gameObject.activeSelf != canInvite) inviteButton.gameObject.SetActive(canInvite);
            lobbySteam.text = MultiplayerSession.IsHost ? MpSteam.LobbyNote : (MpSteam.HasLobby ? "Connected through Steam." : "");

            int ready = 0, total = MultiplayerSession.Players.Count;
            foreach (MpPlayer p in MultiplayerSession.Players) if (p.Ready) ready++;
            lobbyHint.text = host
                ? (MultiplayerSession.CanLaunch ? "Everyone is ready: press LAUNCH MISSION." : "Waiting for the crew to ready up (" + ready + "/" + total + " ready).")
                : (me != null && me.Ready ? "Waiting for the host to launch (" + ready + "/" + total + " ready)." : "Press READY UP when you're set.");

            if (Input.GetKeyDown(KeyCode.Return) && chatInput != null && !chatInput.isFocused) chatInput.ActivateInputField();
        }

        if (Input.GetKeyDown(KeyCode.Escape) && (view == View.Host || (view == View.Join && MultiplayerSession.Phase != MpPhase.Connecting)))
            Show(View.None);
    }

    private void RefreshSteamList()
    {
        steamGames.Clear();
        if (MpSteam.Available)
        {
            MpSteam.RefreshFriendGames();
            if (MpSteam.PendingInvite != null) steamGames.Add(MpSteam.PendingInvite);
            foreach (MpSteamGame g in MpSteam.FriendGames)
                if (steamGames.Count < steamButtons.Count && (MpSteam.PendingInvite == null || g.Lobby != MpSteam.PendingInvite.Lobby)) steamGames.Add(g);
            steamHeader.text = steamGames.Count > 0 ? "FRIENDS' GAMES ON STEAM  <size=70%><alpha=#99>(click one: no IP or password needed)"
                : "FRIENDS' GAMES ON STEAM  <size=70%><alpha=#99>(none open yet: your friend presses Host, or sends you a Steam invite)";
        }
        else steamHeader.text = "STEAM  <size=70%><alpha=#99>" + MpSteam.Status;

        for (int i = 0; i < steamButtons.Count; i++)
        {
            bool show = i < steamGames.Count;
            if (steamButtons[i].gameObject.activeSelf != show) steamButtons[i].gameObject.SetActive(show);
            if (!show) continue;
            MpSteamGame g = steamGames[i];
            string label = g.IsInvite
                ? "Steam invite from " + g.FriendName + "   <size=70%><alpha=#99>(click to join)"
                : g.Label + "   " + g.Players + "/" + MpConfig.MaxPlayers + (g.InLobby ? "" : "   (in mission)") +
                  (g.SameVersion ? "" : "   (different version)") + "   <size=70%><alpha=#99>Steam: " + g.FriendName;
            MpUi.SetLabel(steamButtons[i], label);
            steamButtons[i].interactable = g.IsInvite || (g.InLobby && g.SameVersion && g.Players < MpConfig.MaxPlayers);
        }
    }

    private void RefreshLobby()
    {
        if (lobbyTitle == null) return;
        IReadOnlyList<MpPlayer> players = MultiplayerSession.Players;
        MpPlayer host = null;
        foreach (MpPlayer p in players) if (p.IsHost) host = p;
        lobbyTitle.text = "LOBBY  <size=60%>" + (host != null ? host.RichName + "'s game" : "");

        if (MultiplayerSession.IsHost)
        {
            List<string> ips = MpLanDiscovery.LocalAddresses();
            lobbyInfo.text = "Friends on your network: Join (your game is listed) or type  <color=#FFFFFF>" +
                (ips.Count > 0 ? string.Join("  /  ", ips) : "your IP") + "</color>" +
                (MultiplayerSession.HostPort != 7777 ? "  port " + MultiplayerSession.HostPort : "") +
                "   Password: " + (MultiplayerSession.HostHasPassword ? "set" : "none");
        }
        else lobbyInfo.text = "Connected. Ready up and chat while the crew gathers.";

        for (int i = 0; i < MpConfig.MaxPlayers; i++)
        {
            MpPlayer p = null;
            foreach (MpPlayer q in players) if (q.Slot == i) p = q;
            var s = slots[i];
            bool me = p != null && p.Id == MultiplayerSession.LocalId;
            s.name.text = p != null ? p.Name + (me ? " <size=70%>(you)" : "") : "<alpha=#66>Open slot";
            s.state.text = p == null ? "" : (p.IsHost ? "HOST  " : "") + (p.Ready ? "<color=#7CFF6B>READY</color>" : "NOT READY");
            s.icon.color = p != null ? MpIcons.IconTint(i) : new Color(1f, 1f, 1f, 0.15f);
            s.frame.color = p != null ? new Color(MpConfig.SlotColor(i).r, MpConfig.SlotColor(i).g, MpConfig.SlotColor(i).b, me ? 0.28f : 0.14f) : new Color(1f, 1f, 1f, 0.06f);

            var row = crewRows[i];
            row.icon.color = p != null ? MpIcons.IconTint(i) : new Color(1f, 1f, 1f, 0.15f);
            row.text.text = (i + 1) + ".  " + (p != null ? p.RichName + (p.IsHost ? " <size=70%>HOST" : "") : "<alpha=#55>empty");
        }
    }
}
