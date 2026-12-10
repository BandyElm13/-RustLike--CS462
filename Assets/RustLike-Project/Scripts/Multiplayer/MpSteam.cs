using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
#if STEAMWORKS_NET
using System.Runtime.InteropServices;
using Steamworks;
#endif

/// <summary>A friend's RustLike game found through Steam, or an invite.</summary>
public sealed class MpSteamGame
{
    public ulong Lobby;
    public string FriendName = "";
    public string HostName = "";
    public int Players;
    public bool InLobby = true;
    public bool SameVersion = true;
    public bool IsInvite;
    public string SessionId = "";
    public string Label => (string.IsNullOrEmpty(HostName) ? FriendName : HostName) + "'s game";
}

/// <summary>
/// Steam join for multiplayer (optional, on top of IP / LAN). Needs the Steamworks.NET package, which
/// defines STEAMWORKS_NET; without it this file compiles to "Steam not installed" and IP / LAN work as before.
///   - Steam itself is started / pumped / shut down by SteamManager (Multiplayer/SteamManager.cs, auto-created).
///     If Steam isn't running, nothing breaks: the menus say Steam is unavailable and IP / LAN still work.
///   - Host: a friends-only Steam lobby (max 4) is made automatically with the game, plus a Steam P2P listen
///     socket. Friends connect through Steam Datagram Relay (works across the internet, no port forwarding).
///   - Friends join from the Join screen (friends' games), from an invite (Steam overlay / friends list:
///     "Join Game" / "Invite to game"), or when the game is started by an invite (+connect_lobby).
///   - Steam connections carry the same messages as TCP (MpLink), so lobby, chat, ready, launch, hub,
///     revive, shared enemies all work the same. No extra password for Steam friends in the lobby.
/// </summary>
[DefaultExecutionOrder(-300)]
public class MpSteam : MonoBehaviour
{
    public const int VirtualPort = 74; // Steam P2P "port" (any number; same in every build)
    public const string LobbyTag = "rustlike";

    public static MpSteam Instance { get; private set; }
    /// <summary>Steam is running, logged in and initialised.</summary>
    public static bool Available => Instance != null && Instance.ready;
    /// <summary>One line for the menus.</summary>
    public static string Status => Instance != null ? Instance.status : "Steam: not started";
    public static string PersonaName => Instance != null ? Instance.persona : "";
    /// <summary>We're in a Steam lobby (hosting or joined): Invite works.</summary>
    public static bool HasLobby => Instance != null && Instance.HasLobbyImpl();
    public static string LobbyNote => Instance != null ? Instance.lobbyNote : "";
    /// <summary>An invite accepted in Steam (or +connect_lobby) that hasn't been used yet.</summary>
    public static MpSteamGame PendingInvite { get; set; }
    public static IReadOnlyList<MpSteamGame> FriendGames => Instance != null ? (IReadOnlyList<MpSteamGame>)Instance.friendGames : Array.Empty<MpSteamGame>();
    public static event Action<MpSteamGame> InviteReceived;

    private bool tried, ready;
    private string status = "Steam: starting...";
    private string persona = "";
    private string lobbyNote = "";
    private readonly List<MpSteamGame> friendGames = new List<MpSteamGame>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Instance = null; PendingInvite = null; InviteReceived = null; }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
#if !STEAMWORKS_NET
        tried = true;
        status = "Steam: not installed in this build (Steamworks.NET). IP / LAN only.";
#endif
    }

    private static void RaiseInvite(MpSteamGame g)
    {
        PendingInvite = g;
        InviteReceived?.Invoke(g);
        if (FindAnyObjectByType<MpMainMenu>() == null)
            MpToast.Show("Steam invite from " + g.FriendName + ": go to the Main Menu and press Join.", HoloPanel.Orange, 8f, null, true);
    }

#if STEAMWORKS_NET
    // ================================================================== Steam build

    private Callback<SteamNetConnectionStatusChangedCallback_t> cbConn;
    private Callback<GameLobbyJoinRequested_t> cbJoinRequested;
    private CallResult<LobbyCreated_t> crLobbyCreated;
    private CallResult<LobbyEnter_t> crLobbyEnter;

    // host
    private MpServer hostServer;
    private HSteamListenSocket listen = HSteamListenSocket.Invalid;
    private CSteamID hostLobby = CSteamID.Nil;
    private string lastPlayers = "", lastState = "";
    private float nextLobbyUpdate;
    // client
    private CSteamID joinLobby = CSteamID.Nil, joinOwner = CSteamID.Nil, joinedLobby = CSteamID.Nil;
    private HSteamNetConnection clientConn = HSteamNetConnection.Invalid;
    private ConcurrentQueue<MpEvent> joinInbox;
    private MpSteamLink connectedLink;
    private string joinError;
    // both
    private readonly Dictionary<HSteamNetConnection, MpSteamLink> links = new Dictionary<HSteamNetConnection, MpSteamLink>();
    private readonly IntPtr[] msgBuffer = new IntPtr[64];
    private readonly List<HSteamNetConnection> deadLinks = new List<HSteamNetConnection>();

    private void Update()
    {
        if (!tried) { tried = true; TryInit(); }
        if (!ready) return;

        if (!SteamManager.Initialized) { ready = false; status = "Steam stopped. IP / LAN still work."; return; }

        foreach (MpSteamLink l in links.Values) l.Poll(msgBuffer);
        if (links.Count > 0)
        {
            deadLinks.Clear();
            foreach (var kv in links) if (kv.Value.IsClosed) deadLinks.Add(kv.Key);
            foreach (HSteamNetConnection c in deadLinks) links.Remove(c);
        }

        if (hostLobby.IsValid() && Time.unscaledTime >= nextLobbyUpdate)
        {
            nextLobbyUpdate = Time.unscaledTime + 1f;
            UpdateHostLobby();
        }
    }

    private void TryInit()
    {
        // SteamManager (Multiplayer/SteamManager.cs) starts Steam once, runs its callbacks and shuts it down.
        SteamManager.EnsureExists();
        ready = SteamManager.Initialized;
        if (!ready)
        {
            status = "Steam unavailable: " + SteamManager.FailReason + " IP / LAN still work.";
            return;
        }

        try
        {
            persona = SteamFriends.GetPersonaName();
            SteamNetworkingUtils.InitRelayNetworkAccess(); // Steam Datagram Relay: connect across the internet
            cbConn = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnConnectionStatus);
            cbJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            crLobbyCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            crLobbyEnter = CallResult<LobbyEnter_t>.Create(OnLobbyEnter);
            status = "Steam: signed in as " + persona;
            ReadCommandLineInvite();
        }
        catch (Exception e)
        {
            ready = false;
            status = "Steam unavailable (" + e.Message + "). IP / LAN still work.";
        }
    }

    // Started from a Steam invite while the game wasn't running: "+connect_lobby <id>"
    private void ReadCommandLineInvite()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id) && id != 0)
                RaiseInvite(new MpSteamGame { Lobby = id, FriendName = "a friend", IsInvite = true });
    }

    private void OnApplicationQuit() => Shutdown();
    private void OnDestroy() { if (Instance == this) { Shutdown(); Instance = null; } }

    private void Shutdown()
    {
        if (!ready) return;
        if (SteamManager.Initialized) { try { CloseSessionImpl(); } catch { } } // before SteamManager shuts Steam down
        ready = false;
    }

    private bool HasLobbyImpl() => ready && (hostLobby.IsValid() || joinedLobby.IsValid());

    // ------------------------------------------------------------------ host

    private void HostStartedImpl(MpServer server)
    {
        if (!ready) return;
        CloseSessionImpl();
        hostServer = server;
        listen = SteamNetworkingSockets.CreateListenSocketP2P(VirtualPort, 0, null);
        crLobbyCreated.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, MpConfig.MaxPlayers));
        lobbyNote = "Opening a Steam lobby...";
    }

    private void OnLobbyCreated(LobbyCreated_t r, bool ioFailure)
    {
        var id = new CSteamID(r.m_ulSteamIDLobby);
        if (hostServer == null) { if (id.IsValid()) SteamMatchmaking.LeaveLobby(id); return; } // stopped hosting meanwhile
        if (ioFailure || r.m_eResult != EResult.k_EResultOK)
        {
            lobbyNote = "Steam lobby failed (" + r.m_eResult + "). Friends can still use your IP.";
            return;
        }
        hostLobby = id;
        lastPlayers = lastState = "";
        SteamMatchmaking.SetLobbyData(hostLobby, LobbyTag, "1");
        SteamMatchmaking.SetLobbyData(hostLobby, "ver", MpConfig.ProtocolVersion.ToString());
        SteamMatchmaking.SetLobbyData(hostLobby, "sid", MultiplayerSession.SessionId);
        MpPlayer me = MultiplayerSession.Local;
        SteamMatchmaking.SetLobbyData(hostLobby, "host", me != null ? me.Name : persona);
        UpdateHostLobby();
        lobbyNote = "Steam lobby open: press INVITE STEAM FRIENDS, or friends pick your game in Join.";
        MultiplayerSession.NotifyChanged();
    }

    private void UpdateHostLobby()
    {
        string players = MultiplayerSession.Players.Count.ToString();
        string state = MultiplayerSession.Phase == MpPhase.Lobby ? "lobby" : "mission";
        if (players == lastPlayers && state == lastState) return;
        lastPlayers = players; lastState = state;
        SteamMatchmaking.SetLobbyData(hostLobby, "players", players);
        SteamMatchmaking.SetLobbyData(hostLobby, "state", state);
        SteamMatchmaking.SetLobbyJoinable(hostLobby, state == "lobby" && MultiplayerSession.Players.Count < MpConfig.MaxPlayers);
    }

    private bool IsLobbyMemberImpl(ulong steamId)
    {
        if (!ready || !hostLobby.IsValid()) return false; // no Steam lobby: Steam links still need the password
        int n = SteamMatchmaking.GetNumLobbyMembers(hostLobby);
        for (int i = 0; i < n; i++)
            if (SteamMatchmaking.GetLobbyMemberByIndex(hostLobby, i).m_SteamID == steamId) return true;
        // The lobby member list can lag the P2P connect by a moment; the lobby is friends-only anyway.
        return SteamFriends.HasFriend(new CSteamID(steamId), EFriendFlags.k_EFriendFlagImmediate);
    }

    // ------------------------------------------------------------------ join

    private bool BeginJoinImpl(ulong lobby, ConcurrentQueue<MpEvent> inbox, out string error)
    {
        error = null;
        if (!ready) { error = "Steam is not available. Start Steam, log in and restart the game."; return false; }
        CloseSessionImpl();
        joinInbox = inbox;
        joinLobby = new CSteamID(lobby);
        joinError = null;
        connectedLink = null;
        crLobbyEnter.Set(SteamMatchmaking.JoinLobby(joinLobby));
        return true;
    }

    private void OnLobbyEnter(LobbyEnter_t r, bool ioFailure)
    {
        if (r.m_ulSteamIDLobby != joinLobby.m_SteamID) return;
        if (ioFailure || r.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
        {
            joinError = "Could not join that Steam lobby (it closed, is full, or the mission already launched).";
            return;
        }
        joinedLobby = joinLobby;
        string tag = SteamMatchmaking.GetLobbyData(joinedLobby, LobbyTag);
        string ver = SteamMatchmaking.GetLobbyData(joinedLobby, "ver");
        string state = SteamMatchmaking.GetLobbyData(joinedLobby, "state");
        if (tag != "1") { joinError = "That Steam lobby isn't a RustLike game."; return; }
        if (ver != MpConfig.ProtocolVersion.ToString()) { joinError = "Different game version. Everyone needs the same build."; return; }
        if (state == "mission") { joinError = "The mission already launched. Wait for the next lobby."; return; }

        joinOwner = SteamMatchmaking.GetLobbyOwner(joinedLobby);
        if (joinOwner == SteamUser.GetSteamID()) { joinError = "That's your own lobby."; return; }
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID(joinOwner);
        clientConn = SteamNetworkingSockets.ConnectP2P(ref identity, VirtualPort, 0, null);
        if (clientConn == HSteamNetConnection.Invalid) joinError = "Steam could not start the connection.";
    }

    // ------------------------------------------------------------------ connections (both sides)

    private void OnConnectionStatus(SteamNetConnectionStatusChangedCallback_t cb)
    {
        HSteamNetConnection conn = cb.m_hConn;
        SteamNetConnectionInfo_t info = cb.m_info;
        switch (info.m_eState)
        {
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
                if (hostServer != null && listen != HSteamListenSocket.Invalid && info.m_hListenSocket == listen)
                {
                    if (SteamNetworkingSockets.AcceptConnection(conn) != EResult.k_EResultOK)
                    {
                        SteamNetworkingSockets.CloseConnection(conn, 0, "accept failed", false);
                        break;
                    }
                    var link = new MpSteamLink(hostServer.AllocateId(), conn, info.m_identityRemote.GetSteamID(), hostServer.Inbox);
                    links[conn] = link;
                    hostServer.NewConnections.Enqueue(link); // the session treats it like a TCP join (Hello etc.)
                }
                break;

            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                if (conn == clientConn && connectedLink == null && joinInbox != null)
                {
                    var link = new MpSteamLink(0, conn, joinOwner, joinInbox);
                    links[conn] = link;
                    connectedLink = link;
                }
                break;

            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                if (links.TryGetValue(conn, out MpSteamLink closed))
                {
                    closed.PeerClosed();
                    links.Remove(conn);
                }
                else if (conn == clientConn)
                    joinError = "Steam could not reach the host (" + info.m_szEndDebug + ").";
                if (conn == clientConn) clientConn = HSteamNetConnection.Invalid;
                SteamNetworkingSockets.CloseConnection(conn, 0, null, false);
                break;
        }
    }

    private void OnJoinRequested(GameLobbyJoinRequested_t r)
    {
        RaiseInvite(new MpSteamGame
        {
            Lobby = r.m_steamIDLobby.m_SteamID,
            FriendName = SteamFriends.GetFriendPersonaName(r.m_steamIDFriend),
            IsInvite = true,
        });
    }

    private void CloseSessionImpl()
    {
        foreach (MpSteamLink l in new List<MpSteamLink>(links.Values)) l.Close();
        links.Clear();
        if (clientConn != HSteamNetConnection.Invalid) { SteamNetworkingSockets.CloseConnection(clientConn, 0, "left", false); clientConn = HSteamNetConnection.Invalid; }
        if (listen != HSteamListenSocket.Invalid) { SteamNetworkingSockets.CloseListenSocket(listen); listen = HSteamListenSocket.Invalid; }
        if (hostLobby.IsValid())
        {
            SteamMatchmaking.SetLobbyData(hostLobby, "state", "closed");
            SteamMatchmaking.SetLobbyJoinable(hostLobby, false);
            SteamMatchmaking.LeaveLobby(hostLobby);
        }
        if (joinedLobby.IsValid()) SteamMatchmaking.LeaveLobby(joinedLobby);
        hostLobby = joinedLobby = joinLobby = joinOwner = CSteamID.Nil;
        hostServer = null;
        joinInbox = null;
        connectedLink = null;
        joinError = null;
        lobbyNote = "";
    }

    private MpLink TakeConnectedLinkImpl() { MpLink l = connectedLink; connectedLink = null; return l; }
    private string TakeJoinErrorImpl() { string e = joinError; joinError = null; return e; }

    private bool OpenInviteImpl()
    {
        CSteamID lobby = hostLobby.IsValid() ? hostLobby : joinedLobby;
        if (!ready || !lobby.IsValid()) return false;
        if (!SteamUtils.IsOverlayEnabled()) return false;
        SteamFriends.ActivateGameOverlayInviteDialog(lobby);
        return true;
    }

    private void RefreshFriendsImpl()
    {
        friendGames.Clear();
        if (!ready) return;
        AppId_t app = SteamUtils.GetAppID();
        int n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
        for (int i = 0; i < n && friendGames.Count < 8; i++)
        {
            CSteamID friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
            if (!SteamFriends.GetFriendGamePlayed(friend, out FriendGameInfo_t game)) continue;
            if (game.m_gameID.AppID() != app || !game.m_steamIDLobby.IsValid()) continue;
            CSteamID lobby = game.m_steamIDLobby;
            SteamMatchmaking.RequestLobbyData(lobby); // arrives in the background: shows on the next refresh
            if (SteamMatchmaking.GetLobbyData(lobby, LobbyTag) != "1") continue; // not (yet) known as a RustLike lobby
            if (friendGames.Exists(g => g.Lobby == lobby.m_SteamID)) continue;
            int.TryParse(SteamMatchmaking.GetLobbyData(lobby, "players"), out int players);
            string state = SteamMatchmaking.GetLobbyData(lobby, "state");
            if (state == "closed") continue;
            friendGames.Add(new MpSteamGame
            {
                Lobby = lobby.m_SteamID,
                FriendName = SteamFriends.GetFriendPersonaName(friend),
                HostName = SteamMatchmaking.GetLobbyData(lobby, "host"),
                Players = players,
                InLobby = state != "mission",
                SameVersion = SteamMatchmaking.GetLobbyData(lobby, "ver") == MpConfig.ProtocolVersion.ToString(),
                SessionId = SteamMatchmaking.GetLobbyData(lobby, "sid"),
            });
        }
    }

#else
    // ================================================================== no Steamworks.NET: IP / LAN only
    private bool HasLobbyImpl() => false;
    private void HostStartedImpl(MpServer server) { }
    private void CloseSessionImpl() { }
    private bool IsLobbyMemberImpl(ulong steamId) => false;
    private bool BeginJoinImpl(ulong lobby, ConcurrentQueue<MpEvent> inbox, out string error)
    {
        error = "This build has no Steam support (install Steamworks.NET).";
        return false;
    }
    private MpLink TakeConnectedLinkImpl() => null;
    private string TakeJoinErrorImpl() => null;
    private bool OpenInviteImpl() => false;
    private void RefreshFriendsImpl() { friendGames.Clear(); }
#endif

    // ------------------------------------------------------------------ static API used by the session / menus

    public static void HostStarted(MpServer server) => Instance?.HostStartedImpl(server);
    public static void SessionClosed() => Instance?.CloseSessionImpl();
    public static bool IsLobbyMember(ulong steamId) => Instance != null && Instance.IsLobbyMemberImpl(steamId);
    public static bool BeginJoin(ulong lobby, ConcurrentQueue<MpEvent> inbox, out string error)
    {
        error = "Steam is not available.";
        return Instance != null && Instance.BeginJoinImpl(lobby, inbox, out error);
    }
    public static MpLink TakeConnectedLink() => Instance?.TakeConnectedLinkImpl();
    public static string TakeJoinError() => Instance?.TakeJoinErrorImpl();
    /// <summary>Opens the Steam overlay's invite list. False if there's no lobby or the overlay isn't available.</summary>
    public static bool OpenInviteDialog() => Instance != null && Instance.OpenInviteImpl();
    public static void RefreshFriendGames() => Instance?.RefreshFriendsImpl();
}

#if STEAMWORKS_NET
/// <summary>One Steam P2P connection (SteamNetworkingSockets, reliable messages = one MpMsg each).</summary>
public sealed class MpSteamLink : MpLink
{
    private readonly HSteamNetConnection conn;
    private readonly CSteamID remote;
    private readonly ConcurrentQueue<MpEvent> inbox;
    private bool closed, reported;

    public override bool IsSteam => true;
    public override ulong SteamId => remote.m_SteamID;
    public bool IsClosed => closed;

    public MpSteamLink(int id, HSteamNetConnection conn, CSteamID remote, ConcurrentQueue<MpEvent> inbox) : base(id)
    {
        this.conn = conn;
        this.remote = remote;
        this.inbox = inbox;
        string name = "";
        try { name = SteamFriends.GetFriendPersonaName(remote); } catch { }
        Address = "Steam" + (string.IsNullOrEmpty(name) ? "" : ": " + name);
    }

    public override bool Send(byte[] payload)
    {
        if (closed || payload == null || payload.Length == 0) return false;
        GCHandle h = GCHandle.Alloc(payload, GCHandleType.Pinned);
        try
        {
            EResult r = SteamNetworkingSockets.SendMessageToConnection(conn, h.AddrOfPinnedObject(), (uint)payload.Length,
                Constants.k_nSteamNetworkingSend_Reliable, out long _);
            return r == EResult.k_EResultOK;
        }
        catch { return false; }
        finally { h.Free(); }
    }

    /// <summary>Main thread, every frame: move received messages into the inbox.</summary>
    public void Poll(IntPtr[] buffer)
    {
        if (closed) return;
        int n;
        while ((n = SteamNetworkingSockets.ReceiveMessagesOnConnection(conn, buffer, buffer.Length)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                SteamNetworkingMessage_t msg = Marshal.PtrToStructure<SteamNetworkingMessage_t>(buffer[i]);
                if (msg.m_cbSize > 0)
                {
                    byte[] data = new byte[msg.m_cbSize];
                    Marshal.Copy(msg.m_pData, data, 0, msg.m_cbSize);
                    inbox.Enqueue(new MpEvent(Id, data));
                }
                SteamNetworkingMessage_t.Release(buffer[i]);
            }
            if (n < buffer.Length) break;
        }
    }

    /// <summary>The other side went away.</summary>
    public void PeerClosed()
    {
        closed = true;
        Report();
    }

    public override void Close()
    {
        if (closed) { Report(); return; }
        closed = true;
        try { SteamNetworkingSockets.CloseConnection(conn, 0, "closed", true); } catch { }
        Report();
    }

    private void Report()
    {
        if (reported) return;
        reported = true;
        inbox.Enqueue(new MpEvent(Id, null));
    }
}
#endif
