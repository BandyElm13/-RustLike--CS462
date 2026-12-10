// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One player in the session (host = id 0). Live fields come from their State messages.</summary>
public class MpPlayer
{
    public int Id;
    public string Name = "";
    public int Slot;
    public bool Ready;
    public bool IsHost;

    // live state
    public bool HasState;
    public string Scene = "";
    public bool ShipFrame;            // Position/Rotation are relative to the Hub's Starship
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.identity;
    public int Health = 100, MaxHealth = 100;
    public bool Downed, Dead;
    public float BleedOutLeft;
    public int Score;                 // this player's share of the team score
    public bool OwnsCombat;           // runs the shared enemies / waves in their scene (MpEnemySync)
    public bool Paused;               // has the pause menu open (enemies leave them alone; team panel says PAUSED)

    public Color Color => MpConfig.SlotColor(Slot);
    public string ColorHex => ColorUtility.ToHtmlStringRGB(Color);
    public string RichName => "<color=#" + ColorHex + ">" + Name + "</color>";
    public bool Alive => !Downed && !Dead;
}

public enum MpPhase { None, Connecting, Lobby, Game }
public enum MpHubKind { Travel = 0, Land = 1 }

/// <summary>
/// The multiplayer session (host-based / listen server, up to 4 players). Created automatically when the
/// game starts (no scene setup) and kept across scene loads. Everything else in Multiplayer/ talks to it.
///   Host:  Host(name, password, port)   Join: Join(name, address, port, password)
///   Lobby: SetReady, SendChat, LaunchMission (host, when everyone is ready), Leave
///   Game:  player states (15/s), hub travel/land commands, revives, shared score.
/// Solo play never touches any of this (IsActive stays false).
/// </summary>
[DefaultExecutionOrder(-200)]
public class MultiplayerSession : MonoBehaviour
{
    // ------------------------------------------------------------------ static API

    public static MultiplayerSession Instance { get; private set; }
    public static MpPhase Phase => Instance != null ? Instance.phase : MpPhase.None;
    /// <summary>True in a multiplayer lobby or game (saving is off, deaths become "downed").</summary>
    public static bool IsActive => Phase == MpPhase.Lobby || Phase == MpPhase.Game;
    public static bool InGame => Phase == MpPhase.Game;
    public static bool IsHost => IsActive && Instance.isHost;
    public static int LocalId => Instance != null ? Instance.localId : -1;
    public static IReadOnlyList<MpPlayer> Players => Instance != null ? (IReadOnlyList<MpPlayer>)Instance.players : Array.Empty<MpPlayer>();
    public static MpPlayer Local => Find(LocalId);
    public static string Status => Instance != null ? Instance.status : "";
    public static int HostPort => Instance != null ? Instance.port : MpConfig.Port;
    public static bool HostHasPassword => Instance != null && !string.IsNullOrEmpty(Instance.password);
    /// <summary>Random id for this host session. LAN beacons and the Steam lobby share it so Join lists the game once.</summary>
    public static string SessionId => Instance != null ? Instance.sessionId : "";

    public static event Action LobbyChanged;
    /// <summary>Ask the menus to refresh (e.g. the Steam lobby opened).</summary>
    public static void NotifyChanged() => LobbyChanged?.Invoke();
    public static event Action<string> ChatLine;
    public static event Action<string> SessionEnded;       // reason
    public static event Action<string> JoinFailed;         // reason
    public static event Action<MpHubKind, string, float, int> HubCommand; // kind, planet, fuel after, from id
    public static event Action<int> ReviveReceived;        // reviver id (sent to the downed player)
    public static event Action<int, bool> ReviveAnswered; // target id, accepted (sent back to the reviver)
    public static event Action AllDownReceived;
    public static event Action<MpPlayer, string> PlayerEvent; // "down", "up", "dead", "joined", "left"
    public static event Action<int, MpReader> CombatReceived; // (from player id, data) for MpEnemySync

    public static MpPlayer Find(int id)
    {
        if (Instance == null) return null;
        foreach (MpPlayer p in Instance.players) if (p.Id == id) return p;
        return null;
    }

    /// <summary>Lobby: can the host press Launch Mission? (Everyone, host included, is ready.)</summary>
    public static bool CanLaunch
    {
        get
        {
            if (!IsHost || Phase != MpPhase.Lobby) return false;
            foreach (MpPlayer p in Instance.players) if (!p.Ready) return false;
            return Instance.players.Count > 0;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        LobbyChanged = null; ChatLine = null; SessionEnded = null; JoinFailed = null; CombatReceived = null;
        HubCommand = null; ReviveReceived = null; ReviveAnswered = null; AllDownReceived = null; PlayerEvent = null;
    }

    // Created automatically: no scene setup needed.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("Multiplayer");
        DontDestroyOnLoad(go);
        go.AddComponent<MultiplayerSession>();
    }

    // ------------------------------------------------------------------ state

    private MpPhase phase = MpPhase.None;
    private bool isHost;
    private int localId = -1;
    private readonly List<MpPlayer> players = new List<MpPlayer>();
    private string status = "";
    private string password = "";
    private string sessionId = "";
    private int port;
    private int departedScore;   // score of players who left mid-game (stays in the team total)
    private int teamSpent;       // points paid at the hub revive station (taken off the team total)
    private int scoreEpoch;      // bumps every mission, so a leftover state packet can't re-charge the last run
    private readonly Dictionary<int, float> stationAliveUntil = new Dictionary<int, float>();
    private int lastShownScore;

    // host
    private MpServer server;
    private readonly Dictionary<int, MpLink> clients = new Dictionary<int, MpLink>(); // by player id
    private readonly Dictionary<int, MpLink> pending = new Dictionary<int, MpLink>(); // not yet said Hello
    private readonly MpLanDiscovery beacon = new MpLanDiscovery();
    private float nextBeacon, nextAllDownCheck, allDownCooldown;

    // client
    private MpLink hostConn;
    private bool viaSteam; // joining through a Steam lobby instead of TCP
    // Replaced on every Join. A previous connection can still enqueue its close event after Leave drains the old queue.
    private ConcurrentQueue<MpEvent> clientInbox = new ConcurrentQueue<MpEvent>();
    private TcpClient connectResult;
    private string connectError;
    private volatile bool connectDone;
    private float connectDeadline;
    private string joinName, joinPassword;

    private float nextSend;
    private PlanetaryInjectionTransition hubCache;
    private string hubCacheScene;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        gameObject.AddComponent<MpToast>();
        gameObject.AddComponent<MpSteam>(); // optional Steam lobby / invites (does nothing without Steamworks.NET)
    }

    private void Start() => OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (Instance == this) { ShutdownNetwork(); Instance = null; }
    }

    private void OnApplicationQuit() => Leave();

    // ------------------------------------------------------------------ scenes

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        if (scene.name == MpConfig.MainMenuScene)
        {
            // Back at the main menu from a game (quit from pause, or after the death screen): leave the session.
            if (phase == MpPhase.Game) Leave();
            if (FindAnyObjectByType<MpMainMenu>() == null)
                new GameObject("Multiplayer Menu").AddComponent<MpMainMenu>();
            return;
        }

        if (phase == MpPhase.Game && scene.name != MpConfig.DeathScene)
        {
            GameObject go = new GameObject("Multiplayer (this scene)");
            go.AddComponent<MpGameScene>();
            go.AddComponent<MpPowerupSync>(); // same powerups for everyone in the scene
            MpEnemySync.AttachIfShared(go); // before WaveManager.Start, so only one player runs the waves
        }
    }

    // ------------------------------------------------------------------ host / join / leave

    public static bool Host(string userName, string pass, int tcpPort, out string error)
    {
        error = null;
        var s = Instance;
        if (s == null) { error = "Multiplayer not ready"; return false; }
        s.Leave();
        s.server = new MpServer();
        bool ipOk = s.server.Start(tcpPort, out string ipError);
        if (!ipOk && !MpSteam.Available) { error = ipError; s.server = null; return false; }
        // IP port busy but Steam is up: host for Steam friends only (the server object just collects Steam links).

        Application.runInBackground = true; // keep the game running for everyone when the host alt-tabs
        s.isHost = true;
        s.port = tcpPort;
        s.password = pass ?? "";
        s.sessionId = Guid.NewGuid().ToString("N");
        s.localId = 0;
        s.players.Clear();
        s.players.Add(new MpPlayer { Id = 0, Name = CleanName(userName), Slot = 0, IsHost = true });
        s.phase = MpPhase.Lobby;
        s.status = ipOk ? "Hosting on port " + tcpPort : "Hosting through Steam only (IP port " + tcpPort + " busy: " + ipError + ")";
        s.departedScore = 0;
        MpSteam.HostStarted(s.server); // opens a friends-only Steam lobby when Steam is running
        LobbyChanged?.Invoke();
        if (ipOk) ChatLine?.Invoke(Sys("Lobby open. Friends press Join and pick your game (same network) or type your IP."));
        if (MpSteam.Available) ChatLine?.Invoke(Sys("Steam: press INVITE STEAM FRIENDS, or friends pick your game under Join > Steam."));
        return true;
    }

    public static void Join(string userName, string address, int tcpPort, string pass)
    {
        var s = Instance;
        if (s == null) return;
        s.Leave();
        s.clientInbox = new ConcurrentQueue<MpEvent>();
        Application.runInBackground = true;
        s.isHost = false;
        s.port = tcpPort;
        s.joinName = CleanName(userName);
        s.joinPassword = pass ?? "";
        s.phase = MpPhase.Connecting;
        s.status = "Connecting to " + address + ":" + tcpPort + " ...";
        s.connectDone = false;
        s.connectResult = null;
        s.connectError = null;
        s.connectDeadline = Time.realtimeSinceStartup + 12f;

        string host = address.Trim();
        var t = new Thread(() =>
        {
            TcpClient c = new TcpClient();
            try
            {
                IAsyncResult ar = c.BeginConnect(host, tcpPort, null, null);
                if (ar.AsyncWaitHandle.WaitOne(6000)) { c.EndConnect(ar); s.connectResult = c; }
                else { c.Close(); s.connectError = "No answer from " + host + ":" + tcpPort + ". Check the IP, that the host is in the lobby, and the host's firewall."; }
            }
            catch (Exception e) { try { c.Close(); } catch { } s.connectError = "Could not connect: " + e.Message; }
            s.connectDone = true;
        }) { IsBackground = true, Name = "MpConnect" };
        t.Start();
        LobbyChanged?.Invoke();
    }

    /// <summary>Join a friend's game through Steam (lobby id from an invite or the friends list).</summary>
    public static void JoinSteam(string userName, ulong lobbyId, string label)
    {
        var s = Instance;
        if (s == null) return;
        s.Leave();
        s.clientInbox = new ConcurrentQueue<MpEvent>();
        Application.runInBackground = true;
        s.isHost = false;
        s.viaSteam = true;
        s.joinName = CleanName(userName);
        s.joinPassword = ""; // Steam lobby members don't need the password
        s.phase = MpPhase.Connecting;
        s.status = "Joining " + (string.IsNullOrEmpty(label) ? "the game" : label) + " through Steam...";
        s.connectDeadline = Time.realtimeSinceStartup + 25f;
        LobbyChanged?.Invoke();
        if (!MpSteam.BeginJoin(lobbyId, s.clientInbox, out string err)) s.FailJoin(err);
    }

    /// <summary>Leave the lobby/game (host: closes it for everyone).</summary>
    public static void LeaveSession() => Instance?.Leave();

    private void Leave()
    {
        if (phase == MpPhase.None) return;
        if (isHost) Broadcast(new MpWriter(MpMsg.Ended).Str("The host closed the game.").ToArray());
        ShutdownNetwork();
        ResetSession();
        LobbyChanged?.Invoke();
    }

    private void ShutdownNetwork()
    {
        foreach (var c in clients.Values) c.Close();
        foreach (var c in pending.Values) c.Close();
        clients.Clear();
        pending.Clear();
        server?.Stop();
        server = null;
        beacon.Stop();
        hostConn?.Close();
        hostConn = null;
        MpSteam.SessionClosed();
        if (connectResult != null) { try { connectResult.Close(); } catch { } connectResult = null; }
    }

    private void ResetSession()
    {
        phase = MpPhase.None;
        isHost = false;
        localId = -1;
        players.Clear();
        password = "";
        sessionId = "";
        status = "";
        viaSteam = false;
        teamSpent = 0;
        scoreEpoch = 0;
        stationAliveUntil.Clear();
        while (clientInbox.TryDequeue(out _)) { }
    }

    private void EndFromHost(string reason)
    {
        bool wasGame = phase == MpPhase.Game;
        ShutdownNetwork();
        ResetSession();
        LobbyChanged?.Invoke();
        SessionEnded?.Invoke(reason);
        MpToast.Show(wasGame ? reason + " You're playing solo now." : reason, HoloPanel.Orange, 6f);
    }

    // ------------------------------------------------------------------ lobby actions

    public static void SetReady(bool ready)
    {
        var s = Instance;
        if (s == null || s.phase != MpPhase.Lobby) return;
        if (s.isHost)
        {
            MpPlayer me = Local;
            if (me != null) me.Ready = ready;
            s.BroadcastLobby();
        }
        else s.hostConn?.Send(new MpWriter(MpMsg.Ready).Bool(ready).ToArray());
    }

    public static void SendChat(string text)
    {
        var s = Instance;
        if (s == null || !IsActive || string.IsNullOrWhiteSpace(text)) return;
        text = text.Trim();
        if (text.Length > 120) text = text.Substring(0, 120);
        if (s.isHost) s.HostChat(Local, text);
        else s.hostConn?.Send(new MpWriter(MpMsg.Chat).Str(text).ToArray());
    }

    public static void LaunchMission()
    {
        var s = Instance;
        if (!CanLaunch) return;
        int seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        string scene = MpConfig.StartScene;
        s.Broadcast(new MpWriter(MpMsg.Launch).Int(seed).Str(scene).ToArray());
        s.StartMission(seed, scene);
    }

    // Same reset as the Play button (PressPlay), plus the shared dungeon seed.
    private void StartMission(int seed, string scene)
    {
        phase = MpPhase.Game;
        foreach (MpPlayer p in players) { p.Score = 0; p.Downed = false; p.Dead = false; p.HasState = false; }
        departedScore = 0;
        teamSpent = 0;
        scoreEpoch++;
        stationAliveUntil.Clear();
        lastShownScore = 0;

        RunTimer.ResetRun();
        EnemyStats.currentScore = 0;
        ShipState.ResetRun();
        ProceduralDungeons.DungeonRunState.ResetRun();
        PowerupInventory.ResetRun();
        WaveManager.ResetRun(); // new run: start again from wave 1
        SetDungeonSeed(seed); // same dungeon layout for everyone (each player still enters on their own)

        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError("Multiplayer: start scene '" + scene + "' is not in Build Profiles > Scene List.");
            return;
        }
        LoadingScreen.Load(scene);
    }

    /// <summary>
    /// One line per player still in the session, slot order, including players who have died:
    /// "Player 1 : Name  1,200". Dying or being revived does not drop the line.
    /// Read this before ReturnToLobby, which clears the scores.
    /// </summary>
    public static string[] ContributionLines()
    {
        var s = Instance;
        if (s == null || s.players.Count == 0) return System.Array.Empty<string>();
        var copy = new List<MpPlayer>(s.players);
        copy.Sort((a, b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Id.CompareTo(b.Id));
        var lines = new string[copy.Count];
        for (int i = 0; i < copy.Count; i++)
        {
            string name = string.IsNullOrEmpty(copy[i].Name) ? "Player " + (i + 1) : copy[i].Name;
            lines[i] = "Player " + (i + 1) + " : " + name + "  " + copy[i].Score.ToString("N0");
        }
        return lines;
    }

    /// <summary>
    /// Death screen or credits finished. Stay connected, drop back to the lobby, and open the main menu.
    /// Does nothing in solo (the caller loads the menu itself).
    /// </summary>
    public static void ReturnToLobby()
    {
        var s = Instance;
        if (s == null || s.phase != MpPhase.Game) return;

        // Set this before the load. Arriving at the main menu while still in Game would drop the session.
        s.phase = MpPhase.Lobby;
        foreach (MpPlayer p in s.players)
        {
            p.Ready = false;
            p.Score = 0;
            p.Downed = false;
            p.Dead = false;
            p.HasState = false;
            p.Paused = false;
        }
        s.departedScore = 0;
        s.teamSpent = 0;
        s.scoreEpoch++;
        s.stationAliveUntil.Clear();
        s.lastShownScore = 0;

        RunTimer.ResetRun();
        EnemyStats.currentScore = 0;
        ShipState.ResetRun();
        ProceduralDungeons.DungeonRunState.ResetRun();
        PowerupInventory.ResetRun();
        WaveManager.ResetRun();

        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (s.isHost) s.BroadcastLobby();
        LobbyChanged?.Invoke();

        if (Application.CanStreamedLevelBeLoaded(MpConfig.MainMenuScene))
            LoadingScreen.Load(MpConfig.MainMenuScene);
    }

    private static void SetDungeonSeed(int seed)
    {
        try
        {
            Type t = typeof(ProceduralDungeons.DungeonRunState);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            t.GetField("dungeonSeed", f)?.SetValue(null, seed);
            t.GetField("hasSeed", f)?.SetValue(null, true);
        }
        catch (Exception e) { Debug.LogWarning("Multiplayer: couldn't share the dungeon seed (" + e.Message + "). Dungeons may differ per player."); }
    }

    // ------------------------------------------------------------------ in-game actions

    public static void SendHubCommand(MpHubKind kind, string planet, float fuelAfter)
    {
        var s = Instance;
        if (!InGame) return;
        byte[] msg = new MpWriter(MpMsg.HubCmd).Int(LocalId).Int((int)kind).Str(planet).Float(fuelAfter).ToArray();
        if (s.isHost) s.Broadcast(msg);
        else s.hostConn?.Send(msg);
    }

    public static void SendRevive(int targetId)
    {
        var s = Instance;
        if (!InGame) return;
        if (s.isHost) s.HostRevive(LocalId, targetId);
        else s.hostConn?.Send(new MpWriter(MpMsg.Revive).Int(LocalId).Int(targetId).ToArray());
    }

    /// <summary>Shared-enemy message. to = player id, or -1 for everyone else. Build with CombatWriter.</summary>
    public static MpWriter CombatWriter(int to) => new MpWriter(MpMsg.Combat).Int(LocalId).Int(to);

    // Each listener (MpEnemySync, MpGameScene shots) gets its own reader, so one can't skip past another's data.
    private static void RaiseCombat(int from, MpReader r)
    {
        if (CombatReceived == null) return;
        foreach (Action<int, MpReader> h in CombatReceived.GetInvocationList())
        {
            try { h(from, r.Fork()); }
            catch (Exception ex) { Debug.LogWarning("Multiplayer: combat listener failed: " + ex.Message); }
        }
    }

    public static void SendCombat(int to, MpWriter w)
    {
        var s = Instance;
        if (!InGame || w == null) return;
        byte[] msg = w.ToArray();
        if (!s.isHost) { s.hostConn?.Send(msg); return; }
        if (to == -1) s.Broadcast(msg);
        else if (to != s.localId && s.clients.TryGetValue(to, out MpLink c)) c.Send(msg);
    }

    private void HostRevive(int reviverId, int targetId)
    {
        MpPlayer target = Find(targetId);
        bool accept = target != null && targetId != reviverId && target.Downed && !target.Dead;
        if (accept) RouteRevive(reviverId, targetId);
        ReplyRevive(reviverId, targetId, accept);
    }

    private void ReplyRevive(int reviverId, int targetId, bool accept)
    {
        if (reviverId == localId) { ReviveAnswered?.Invoke(targetId, accept); return; }
        if (clients.TryGetValue(reviverId, out MpLink c))
            c.Send(new MpWriter(MpMsg.ReviveReply).Bool(accept).Int(targetId).ToArray());
    }

    private void RouteRevive(int reviverId, int targetId)
    {
        if (targetId == localId) { ReviveReceived?.Invoke(reviverId); return; }
        if (clients.TryGetValue(targetId, out MpLink c))
            c.Send(new MpWriter(MpMsg.Revive).Int(reviverId).Int(targetId).ToArray());
    }

    // ------------------------------------------------------------------ main loop

    private void Update()
    {
        if (phase == MpPhase.Connecting) TickConnecting();

        if (isHost && server != null)
        {
            while (server.NewConnections.TryDequeue(out MpLink c)) pending[c.Id] = c;
            while (server.Inbox.TryDequeue(out MpEvent e)) HostReceive(e);

            if (Time.unscaledTime >= nextBeacon && server.Listening) // no LAN beacon when hosting Steam-only
            {
                nextBeacon = Time.unscaledTime + 1f;
                MpPlayer me = Local;
                beacon.Broadcast(port, me != null ? me.Name : "Host", players.Count, HostHasPassword, phase == MpPhase.Lobby, sessionId);
            }
        }
        else
        {
            while (clientInbox.TryDequeue(out MpEvent e))
            {
                if (e.Data == null) { if (phase != MpPhase.None) EndFromHost("Lost connection to the host."); break; }
                ClientReceive(new MpReader(e.Data));
                if (phase == MpPhase.None) break;
            }
        }

        if (phase == MpPhase.Game)
        {
            UpdateTeamScore();
            if (Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + 1f / MpConfig.SendRate;
                SendLocalState();
            }
            if (isHost && Time.unscaledTime >= nextAllDownCheck) { nextAllDownCheck = Time.unscaledTime + 0.5f; CheckAllDown(); }
        }
    }

    private void TickConnecting()
    {
        if (viaSteam)
        {
            if (hostConn == null)
            {
                MpLink link = MpSteam.TakeConnectedLink();
                if (link != null)
                {
                    hostConn = link;
                    hostConn.Send(new MpWriter(MpMsg.Hello).Int(MpConfig.ProtocolVersion).Str(joinName).Str(joinPassword).ToArray());
                    status = "Connected through Steam. Waiting for the host...";
                    LobbyChanged?.Invoke();
                    return;
                }
                string err = MpSteam.TakeJoinError();
                if (err != null) { FailJoin(err); return; }
            }
            if (Time.realtimeSinceStartup > connectDeadline)
                FailJoin("Steam connection timed out. Make sure both players are logged into Steam, then try again (or use the IP).");
            return;
        }
        if (connectDone)
        {
            connectDone = false;
            if (connectResult != null)
            {
                hostConn = new MpConnection(0, connectResult, clientInbox);
                connectResult = null;
                hostConn.Send(new MpWriter(MpMsg.Hello).Int(MpConfig.ProtocolVersion).Str(joinName).Str(joinPassword).ToArray());
                status = "Connected. Waiting for the host...";
                LobbyChanged?.Invoke();
            }
            else FailJoin(connectError ?? "Could not connect.");
        }
        else if (Time.realtimeSinceStartup > connectDeadline) FailJoin("Timed out. Check the IP / port and the host's firewall.");
    }

    private void FailJoin(string reason)
    {
        ShutdownNetwork();
        ResetSession();
        LobbyChanged?.Invoke();
        JoinFailed?.Invoke(reason);
    }

    // ------------------------------------------------------------------ host receive

    private void HostReceive(MpEvent e)
    {
        if (e.Data == null) { HostDisconnected(e.ConnId); return; }
        MpReader r;
        try { r = new MpReader(e.Data); } catch { return; }

        if (pending.TryGetValue(e.ConnId, out MpLink pc))
        {
            if (r.Type == MpMsg.Hello) HostHello(pc, r);
            return; // nothing else allowed before Hello
        }
        if (!clients.ContainsKey(e.ConnId)) return;
        MpPlayer from = Find(e.ConnId);
        if (from == null) return;

        try
        {
            switch (r.Type)
            {
                case MpMsg.Ready:
                    from.Ready = r.Bool();
                    BroadcastLobby();
                    break;
                case MpMsg.Chat:
                    HostChat(from, r.Str());
                    break;
                case MpMsg.State:
                    ReadState(from, r);
                    BroadcastExcept(e.ConnId, WriteState(from));
                    break;
                case MpMsg.HubCmd:
                {
                    r.Int(); // claimed id: use the real one
                    MpHubKind kind = (MpHubKind)r.Int();
                    string planet = r.Str();
                    float fuel = r.Float();
                    BroadcastExcept(e.ConnId, new MpWriter(MpMsg.HubCmd).Int(from.Id).Int((int)kind).Str(planet).Float(fuel).ToArray());
                    HubCommand?.Invoke(kind, planet, fuel, from.Id);
                    break;
                }
                case MpMsg.Revive:
                    r.Int();
                    HostRevive(from.Id, r.Int());
                    break;
                case MpMsg.StationRevive:
                    HostStationRevive(from.Id, r.Int());
                    break;
                case MpMsg.Combat:
                {
                    if (r.Int() != from.Id) break; // must be from the sender itself
                    int to = r.Int();
                    if (to == -1) { BroadcastExcept(e.ConnId, e.Data); RaiseCombat(from.Id, r); }
                    else if (to == localId) RaiseCombat(from.Id, r);
                    else if (clients.TryGetValue(to, out MpLink tc)) tc.Send(e.Data);
                    break;
                }
                case MpMsg.Score:
                {
                    int id = r.Int();
                    int score = r.Int();
                    ApplyScore(id, score);
                    MpPlayer scored = Find(id);
                    BroadcastExcept(e.ConnId, new MpWriter(MpMsg.Score).Int(id).Int(scored != null ? scored.Score : score).ToArray());
                    break;
                }
            }
        }
        catch (Exception ex) { Debug.LogWarning("Multiplayer: bad message from " + from.Name + ": " + ex.Message); }
    }

    private void HostHello(MpLink c, MpReader r)
    {
        pending.Remove(c.Id);
        string reason = null;
        int version = 0; string name = "", pass = "";
        try { version = r.Int(); name = r.Str(); pass = r.Str(); } catch { reason = "Bad hello"; }

        if (reason == null && version != MpConfig.ProtocolVersion) reason = "Different game version. Use the same build as the host.";
        else if (reason == null && phase != MpPhase.Lobby) reason = "The mission already launched. Wait for the next lobby.";
        else if (reason == null && players.Count >= MpConfig.MaxPlayers) reason = "The lobby is full (" + MpConfig.MaxPlayers + " players).";
        else if (reason == null && !string.IsNullOrEmpty(password) && pass != password
                 && !(c.IsSteam && MpSteam.IsLobbyMember(c.SteamId))) reason = "Wrong password."; // Steam friends in the lobby skip it

        if (reason != null)
        {
            c.Send(new MpWriter(MpMsg.Reject).Str(reason).ToArray());
            c.Close();
            return;
        }

        var p = new MpPlayer { Id = c.Id, Name = UniqueName(CleanName(name)), Slot = FreeSlot() };
        players.Add(p);
        players.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        clients[c.Id] = c;
        c.Send(new MpWriter(MpMsg.Welcome).Int(c.Id).ToArray());
        BroadcastLobby();
        HostSystemChat(p.RichName + " joined.");
        PlayerEvent?.Invoke(p, "joined");
    }

    private void HostDisconnected(int connId)
    {
        if (pending.Remove(connId)) return;
        if (!clients.Remove(connId)) return;
        MpPlayer p = Find(connId);
        if (p == null) return;
        players.Remove(p);
        departedScore += p.Score;
        BroadcastLobby();
        HostSystemChat(p.RichName + " left.");
        PlayerEvent?.Invoke(p, "left");
    }

    private void HostChat(MpPlayer from, string text)
    {
        if (from == null) return;
        text = (text ?? "").Replace("</noparse>", "");
        if (text.Length > 120) text = text.Substring(0, 120);
        string line = from.RichName + ": <noparse>" + text + "</noparse>";
        Broadcast(new MpWriter(MpMsg.Chat).Str(line).ToArray());
        ChatLine?.Invoke(line);
    }

    private void HostSystemChat(string text)
    {
        string line = Sys(text);
        Broadcast(new MpWriter(MpMsg.Chat).Str(line).ToArray());
        ChatLine?.Invoke(line);
    }

    private void BroadcastLobby()
    {
        var w = new MpWriter(MpMsg.Lobby).Int(players.Count).Int(departedScore);
        foreach (MpPlayer p in players) w.Int(p.Id).Str(p.Name).Int(p.Slot).Bool(p.Ready).Bool(p.IsHost);
        Broadcast(w.ToArray());
        LobbyChanged?.Invoke();
    }

    private void Broadcast(byte[] msg)
    {
        foreach (var c in clients.Values) c.Send(msg);
    }

    private void BroadcastExcept(int id, byte[] msg)
    {
        foreach (var kv in clients) if (kv.Key != id) kv.Value.Send(msg);
    }

    // Nobody left standing (down, dead, or spectating): death screen for the whole team.
    // A dungeon wipe used to do nothing once the last player had already left the bleed state.
    private void CheckAllDown()
    {
        if (Time.unscaledTime < allDownCooldown || players.Count == 0) return;
        foreach (MpPlayer p in players)
        {
            bool spectating = p.Id == localId && (MpSpectate.IsSpectating || MpSpectate.WaitingForDeathScreen);
            bool down = (p.Id == localId ? MpDowned.IsDown : p.Downed) && !spectating;
            bool dead = p.Id == localId
                ? SceneManager.GetActiveScene().name == MpConfig.DeathScene || spectating
                : p.Dead;
            if (!down && !dead) return; // someone can still revive
        }
        allDownCooldown = Time.unscaledTime + 3f;
        Broadcast(new MpWriter(MpMsg.AllDown).ToArray());
        AllDownReceived?.Invoke();
    }

    // ------------------------------------------------------------------ client receive

    private void ClientReceive(MpReader r)
    {
        try
        {
            switch (r.Type)
            {
                case MpMsg.Welcome:
                    localId = r.Int();
                    phase = MpPhase.Lobby;
                    status = "In lobby";
                    LobbyChanged?.Invoke();
                    break;
                case MpMsg.Reject:
                {
                    string reason = r.Str();
                    FailJoin(reason);
                    break;
                }
                case MpMsg.Lobby:
                    ReadLobby(r);
                    break;
                case MpMsg.Chat:
                    ChatLine?.Invoke(r.Str());
                    break;
                case MpMsg.Launch:
                {
                    int seed = r.Int();
                    string scene = r.Str();
                    StartMission(seed, scene);
                    break;
                }
                case MpMsg.State:
                {
                    int id = r.Int();
                    MpPlayer p = Find(id);
                    if (p != null && id != localId) ReadState(p, r);
                    break;
                }
                case MpMsg.HubCmd:
                {
                    int from = r.Int();
                    MpHubKind kind = (MpHubKind)r.Int();
                    string planet = r.Str();
                    float fuel = r.Float();
                    if (from != localId) HubCommand?.Invoke(kind, planet, fuel, from);
                    break;
                }
                case MpMsg.Revive:
                {
                    int reviver = r.Int();
                    int target = r.Int();
                    if (target == localId) ReviveReceived?.Invoke(reviver);
                    break;
                }
                case MpMsg.ReviveReply:
                {
                    bool accept = r.Bool();
                    int target = r.Int();
                    ReviveAnswered?.Invoke(target, accept);
                    break;
                }
                case MpMsg.StationRevive:
                {
                    int reviver = r.Int();
                    int target = r.Int();
                    int epoch = r.Int();
                    int spent = r.Int();
                    ApplyStationRevive(reviver, target, epoch, spent);
                    break;
                }
                case MpMsg.AllDown:
                    AllDownReceived?.Invoke();
                    break;
                case MpMsg.Combat:
                {
                    int from = r.Int();
                    r.Int(); // to: the host only sends us what's for us or everyone
                    if (from != localId) RaiseCombat(from, r);
                    break;
                }
                case MpMsg.Ended:
                    EndFromHost(r.Str());
                    break;
                case MpMsg.Score:
                    ApplyScore(r.Int(), r.Int());
                    break;
            }
        }
        catch (Exception ex) { Debug.LogWarning("Multiplayer: bad message from host: " + ex.Message); }
    }

    private void ReadLobby(MpReader r)
    {
        int count = r.Int();
        departedScore = r.Int();
        var old = new List<MpPlayer>(players);
        players.Clear();
        for (int i = 0; i < count; i++)
        {
            int id = r.Int();
            MpPlayer p = old.Find(x => x.Id == id) ?? new MpPlayer { Id = id };
            p.Name = r.Str();
            p.Slot = r.Int();
            p.Ready = r.Bool();
            p.IsHost = r.Bool();
            players.Add(p);
        }
        foreach (MpPlayer o in old)
            if (!players.Exists(x => x.Id == o.Id)) PlayerEvent?.Invoke(o, "left");
        LobbyChanged?.Invoke();
    }

    // ------------------------------------------------------------------ player state

    private PlanetaryInjectionTransition Hub()
    {
        string scene = SceneManager.GetActiveScene().name;
        if (hubCacheScene != scene) { hubCacheScene = scene; hubCache = FindAnyObjectByType<PlanetaryInjectionTransition>(); }
        return hubCache;
    }

    private void SendLocalState()
    {
        MpPlayer me = Local;
        if (me == null) return;

        string scene = SceneManager.GetActiveScene().name;
        me.Scene = scene;
        me.Dead = scene == MpConfig.DeathScene || MpSpectate.IsSpectating || MpSpectate.WaitingForDeathScreen;
        me.Downed = MpDowned.IsDown && !me.Dead;
        me.BleedOutLeft = MpDowned.BleedOutLeft;
        me.Health = Mathf.Max(0, PlayerStats.currentPlayerHealth);
        me.MaxHealth = Mathf.Max(1, PlayerStats.maxPlayerHealth);
        if (me.Dead) me.Health = 0;

        Transform player = me.Dead ? null : ShipCinematics.FindPlayer();
        if (player != null)
        {
            PlanetaryInjectionTransition hub = Hub();
            me.ShipFrame = hub != null && hub.Ship != null;
            me.Position = me.ShipFrame ? hub.Ship.InverseTransformPoint(player.position) : player.position;
            me.Rotation = me.ShipFrame ? Quaternion.Inverse(hub.Ship.rotation) * player.rotation : player.rotation;
        }
        me.HasState = true;
        me.OwnsCombat = MpEnemySync.IsAuthority;
        me.Paused = PauseMenu.IsPaused;

        byte[] msg = WriteState(me);
        if (isHost) Broadcast(msg);
        else hostConn?.Send(msg);
    }

    private static byte[] WriteState(MpPlayer p)
    {
        int spent = Instance != null ? Instance.teamSpent : 0;
        int epoch = Instance != null ? Instance.scoreEpoch : 0;
        return new MpWriter(MpMsg.State).Int(p.Id).Str(p.Scene).Bool(p.ShipFrame).Vec(p.Position).Rot(p.Rotation)
            .Int(p.Health).Int(p.MaxHealth).Bool(p.Downed).Bool(p.Dead).Float(p.BleedOutLeft).Int(p.Score).Bool(p.OwnsCombat).Bool(p.Paused)
            .Int(epoch).Int(spent).ToArray();
    }

    // Host reads straight from the client (no id first); clients read after the id.
    private void ReadState(MpPlayer p, MpReader r)
    {
        if (isHost) r.Int(); // claimed id (ignored: the connection says who it is)
        bool wasDown = p.Downed, wasDead = p.Dead, had = p.HasState;
        p.Scene = r.Str();
        p.ShipFrame = r.Bool();
        p.Position = r.Vec();
        p.Rotation = r.Rot();
        p.Health = r.Int();
        p.MaxHealth = r.Int();
        p.Downed = r.Bool();
        p.Dead = r.Bool();
        p.BleedOutLeft = r.Float();
        // A packet already in flight can carry the score from before a kill was awarded. Never
        // let that replace a higher total, or a death and revive moves one player's points onto another.
        int reportedScore = r.Int();
        if (reportedScore > p.Score) p.Score = reportedScore;
        p.OwnsCombat = r.Bool();
        p.Paused = r.Bool();
        int epoch = r.Int();
        int spent = r.Int();
        if (epoch > scoreEpoch) { scoreEpoch = epoch; teamSpent = spent; }
        else if (epoch == scoreEpoch && spent > teamSpent) teamSpent = spent;
        // A state packet already in flight can say "dead" after the station just brought them back.
        if (p.Dead && stationAliveUntil.TryGetValue(p.Id, out float aliveUntil))
        {
            if (Time.unscaledTime < aliveUntil) p.Dead = false;
            else stationAliveUntil.Remove(p.Id);
        }
        p.HasState = true;

        if (!had) return;
        if (p.Downed && !wasDown) PlayerEvent?.Invoke(p, "down");
        else if (!p.Downed && wasDown && !p.Dead) PlayerEvent?.Invoke(p, "up");
        if (p.Dead && !wasDead) PlayerEvent?.Invoke(p, "dead");
    }

    // Team score: every kill anyone makes adds up. Each player keeps their own share.
    // A falling total (the revive station, or another player's packet) must not take points
    // off this player. Only a kill recorded on this machine, outside the shared-enemy credit, is added.
    private void UpdateTeamScore()
    {
        MpPlayer me = Local;
        if (me == null) return;
        int gain = EnemyStats.currentScore - lastShownScore;
        if (gain > 0) me.Score += gain;
        int total = departedScore - teamSpent;
        foreach (MpPlayer p in players) total += p.Score;
        if (total < 0) total = 0;
        EnemyStats.currentScore = total;
        lastShownScore = total;
    }

    /// <summary>
    /// The enemy runner awards a kill to the player who landed the hit, then tells everyone the new total.
    /// The points stay on that player after they die or get revived. They are not given to whoever
    /// took over the enemies.
    /// </summary>
    public static void PublishScore(int playerId, int score)
    {
        var s = Instance;
        if (s == null || !InGame || playerId < 0) return;
        s.ApplyScore(playerId, score);
        MpPlayer p = Find(playerId);
        int sent = p != null ? p.Score : score;
        byte[] msg = new MpWriter(MpMsg.Score).Int(playerId).Int(sent).ToArray();
        if (s.isHost) s.Broadcast(msg);
        else s.hostConn?.Send(msg);
    }

    private void ApplyScore(int playerId, int score)
    {
        MpPlayer p = Find(playerId);
        if (p != null && score > p.Score) p.Score = score;
    }

    /// <summary>Team score after revive-station payments. Same sum UpdateTeamScore shows.</summary>
    public static int TeamScore
    {
        get
        {
            if (Instance == null) return Mathf.Max(0, EnemyStats.currentScore);
            int total = Instance.departedScore - Instance.teamSpent;
            foreach (MpPlayer p in Instance.players) total += p.Score;
            return Mathf.Max(0, total);
        }
    }

    /// <summary>Living player paid at the hub revive station. Host checks the score and that the target is actually dead.</summary>
    public static void SendStationRevive(int targetId)
    {
        var s = Instance;
        if (s == null || !InGame) return;
        if (s.isHost) s.HostStationRevive(LocalId, targetId);
        else s.hostConn?.Send(new MpWriter(MpMsg.StationRevive).Int(targetId).ToArray());
    }

    private void HostStationRevive(int reviverId, int targetId)
    {
        if (targetId == reviverId) return;
        MpPlayer target = Find(targetId);
        if (target == null || !target.Dead) return;
        if (TeamScore < MpConfig.StationReviveCost) return;

        teamSpent += MpConfig.StationReviveCost;
        Broadcast(new MpWriter(MpMsg.StationRevive).Int(reviverId).Int(targetId).Int(scoreEpoch).Int(teamSpent).ToArray());
        ApplyStationRevive(reviverId, targetId, scoreEpoch, teamSpent);
    }

    private void ApplyStationRevive(int reviverId, int targetId, int epoch, int spent)
    {
        if (epoch < scoreEpoch) return;
        if (epoch > scoreEpoch) { scoreEpoch = epoch; teamSpent = 0; }
        if (spent > teamSpent) teamSpent = spent;
        MpPlayer target = Find(targetId);
        MpPlayer by = Find(reviverId);
        if (target != null) target.Dead = false;
        stationAliveUntil[targetId] = Time.unscaledTime + 2.5f;
        if (targetId == localId) MpSpectate.ReviveFromStation();
        string who = target != null ? target.RichName : "A teammate";
        MpToast.Show(who + " was revived at the station", HoloPanel.Bright, 4f, target != null ? target.Color : by?.Color);
    }

    // ------------------------------------------------------------------ helpers

    public static string Sys(string text) => "<color=#9A8C7A>" + text + "</color>";

    private static string CleanName(string n)
    {
        n = (n ?? "").Replace("<", "").Replace(">", "").Replace("|", "").Trim();
        if (n.Length > 16) n = n.Substring(0, 16);
        return n.Length == 0 ? "Player" : n;
    }

    private string UniqueName(string n)
    {
        string result = n;
        for (int i = 2; players.Exists(p => string.Equals(p.Name, result, StringComparison.OrdinalIgnoreCase)); i++)
            result = n + " " + i;
        return result;
    }

    private int FreeSlot()
    {
        for (int s = 0; s < MpConfig.MaxPlayers; s++)
            if (!players.Exists(p => p.Slot == s)) return s;
        return players.Count;
    }
}

/// <summary>Multiplayer settings (edit the defaults here).</summary>
public static class MpConfig
{
    public const int MaxPlayers = 4;
    public const int ProtocolVersion = 5; // 5: a kill's points are sent to the player who landed the hit

    public static int Port = 7777;
    public static int DiscoveryPort = 47777;
    public static float SendRate = 15f;
    public static string MainMenuScene = "Main Menu";
    public static string StartScene = "Hub";
    public static string DeathScene = "DeathScene";
    public static KeyCode ReviveKey => GameKeys.Get(GameAction.Revive); // rebindable (Settings > Controls)
    public static float ReviveRange = 1f;
    public static float ReviveHoldSeconds = 3f;
    public static int ReviveHealthPercent = 50;
    public static int StationReviveCost = 1000;
    public static float StationReviveHoldSeconds = 3f;
    public static float StationReviveRange = 1.5f;
    public static float BleedOutSeconds = 90f;
    /// <summary>Scenes where every player keeps their own enemies (not shared). The Hub has no combat.</summary>
    public static string[] PerPlayerScenes = { }; // the Dungeon is shared too now (same seed = same enemies on every PC)
    /// <summary>Shared enemy updates per second (sent by whoever runs the enemies in that scene).</summary>
    public static float EnemySyncRate = 10f;

    /// <summary>Slot colours, matching the astronaut concepts: yellow, red, blue, green.</summary>
    public static readonly Color[] SlotColors =
    {
        new Color(0.94f, 0.80f, 0.13f), // 1 yellow / gold trim from the concept art
        new Color(0.82f, 0.12f, 0.14f), // 2 red glow from the concept art
        new Color(0.07f, 0.48f, 0.95f), // 3 blue glow from the concept art
        new Color(0.39f, 0.86f, 0.41f), // 4 green glow from the concept art
    };
    public static readonly string[] SlotColorNames = { "Yellow", "Red", "Blue", "Green" };

    public static Color SlotColor(int slot) => SlotColors[Mathf.Clamp(slot, 0, SlotColors.Length - 1)];
}
