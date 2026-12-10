// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

// Small TCP + UDP layer for RustLike multiplayer (plain .NET sockets: works in the Editor and in
// standalone Windows/Mac/Linux builds, no packages or online services needed).
//   TCP  (MpConfig.Port, default 7777):  lobby, chat, player positions, events. Host = listen server.
//   UDP  (MpConfig.DiscoveryPort, 47777): the host shouts "I'm hosting" on the LAN once a second so the
//                                         Join screen can list it. Joining by typed IP works without it.
// Network threads only move bytes; everything else runs on Unity's main thread.

public enum MpMsg : byte
{
    Hello = 1,   // client -> host: version, username, password
    Welcome,     // host -> client: your id
    Reject,      // host -> client: reason
    Lobby,       // host -> all: player list
    Ready,       // client -> host: ready flag
    Chat,        // both ways: text
    Launch,      // host -> all: dungeon seed, scene
    State,       // both ways: live player state (relayed by host)
    HubCmd,      // both ways: travel / land (relayed by host)
    Revive,      // both ways: reviver -> host -> downed player
    AllDown,     // host -> all: everyone is down, normal death screen
    Ended,       // host -> all: session closed
    Combat,      // both ways: shared enemies (from, to [-1 = everyone], then MpEnemySync data; relayed by host)
    StationRevive, // reviver -> host -> all: pay the team score and bring a dead player back at the hub station
    ReviveReply,   // host -> reviver: bool accepted, target id
    Score,         // runner -> host -> all: player id, their score after a kill (absolute, only goes up)
}

public sealed class MpWriter
{
    private readonly MemoryStream ms = new MemoryStream(64);
    private readonly BinaryWriter w;
    public MpWriter(MpMsg type) { w = new BinaryWriter(ms, Encoding.UTF8); w.Write((byte)type); }
    public MpWriter Int(int v) { w.Write(v); return this; }
    public MpWriter Float(float v) { w.Write(v); return this; }
    public MpWriter Bool(bool v) { w.Write(v); return this; }
    public MpWriter Str(string v) { w.Write(v ?? ""); return this; }
    public MpWriter Vec(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); return this; }
    public MpWriter Rot(Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); return this; }
    public byte[] ToArray() { w.Flush(); return ms.ToArray(); }
}

public sealed class MpReader
{
    private readonly BinaryReader r;
    private readonly byte[] data;
    public readonly MpMsg Type;
    public MpReader(byte[] data) { this.data = data; r = new BinaryReader(new MemoryStream(data), Encoding.UTF8); Type = (MpMsg)r.ReadByte(); }
    private MpReader(byte[] data, long position)
    {
        this.data = data;
        var ms = new MemoryStream(data) { Position = position };
        r = new BinaryReader(ms, Encoding.UTF8);
        Type = (MpMsg)data[0];
    }
    /// <summary>A second reader at the same spot (so several listeners can each read the same message).</summary>
    public MpReader Fork() => new MpReader(data, r.BaseStream.Position);
    public int Int() => r.ReadInt32();
    public float Float() => r.ReadSingle();
    public bool Bool() => r.ReadBoolean();
    public string Str() => r.ReadString();
    public Vector3 Vec() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    public Quaternion Rot() => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
}

/// <summary>Something that arrived from a connection. Data == null means the connection closed.</summary>
public struct MpEvent
{
    public int ConnId;
    public byte[] Data;
    public MpEvent(int id, byte[] data) { ConnId = id; Data = data; }
}

/// <summary>
/// One connection to another player, whatever carries it: TCP (MpConnection, IP / LAN) or Steam
/// (MpSteamLink in MpSteam.cs, Steam Datagram Relay). Messages arrive in an inbox as MpEvents
/// (Data == null = closed), so MultiplayerSession treats both the same.
/// </summary>
public abstract class MpLink
{
    public readonly int Id;
    public string Address { get; protected set; } = "?";
    protected MpLink(int id) { Id = id; }
    /// <summary>Steam connection (the friend is identified by Steam, so no IP password is needed).</summary>
    public virtual bool IsSteam => false;
    public virtual ulong SteamId => 0;
    public abstract bool Send(byte[] payload);
    public abstract void Close();
}

/// <summary>One TCP connection: length-prefixed messages, a background reader thread and a background writer thread.</summary>
public sealed class MpConnection : MpLink
{
    private readonly TcpClient client;
    private readonly NetworkStream stream;
    private readonly ConcurrentQueue<MpEvent> inbox;
    private readonly ConcurrentQueue<byte[]> outbound = new ConcurrentQueue<byte[]>();
    private readonly AutoResetEvent outboundReady = new AutoResetEvent(false);
    private int closed;
    private int reported;

    public MpConnection(int id, TcpClient client, ConcurrentQueue<MpEvent> inbox) : base(id)
    {
        this.client = client;
        this.inbox = inbox;
        client.NoDelay = true;
        client.SendTimeout = 3000;
        stream = client.GetStream();
        try { Address = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString(); } catch { Address = "?"; }
        var t = new Thread(ReadLoop) { IsBackground = true, Name = "MpConnection " + id };
        t.Start();
        var w = new Thread(WriteLoop) { IsBackground = true, Name = "MpConnection send " + id };
        w.Start();
    }

    private void ReadLoop()
    {
        try
        {
            byte[] header = new byte[4];
            while (closed == 0)
            {
                if (!ReadExact(header, 4)) break;
                int len = BitConverter.ToInt32(header, 0);
                if (len <= 0 || len > (1 << 20)) break; // garbage / not our game
                byte[] data = new byte[len];
                if (!ReadExact(data, len)) break;
                inbox.Enqueue(new MpEvent(Id, data));
            }
        }
        catch { }
        finally
        {
            Close();
            if (Interlocked.Exchange(ref reported, 1) == 0) inbox.Enqueue(new MpEvent(Id, null));
        }
    }

    private bool ReadExact(byte[] buffer, int count)
    {
        int got = 0;
        while (got < count)
        {
            int n = stream.Read(buffer, got, count - got);
            if (n <= 0) return false;
            got += n;
        }
        return true;
    }

    public override bool Send(byte[] payload)
    {
        if (closed != 0 || payload == null) return false;
        outbound.Enqueue(payload);
        outboundReady.Set();
        return true;
    }

    // A slow client blocks this thread, not Unity. Messages stay length-prefixed (4 byte count, then payload).
    private void WriteLoop()
    {
        try
        {
            while (closed == 0)
            {
                if (!outbound.TryDequeue(out byte[] payload))
                {
                    outboundReady.WaitOne(100);
                    continue;
                }
                byte[] len = BitConverter.GetBytes(payload.Length);
                stream.Write(len, 0, 4);
                stream.Write(payload, 0, payload.Length);
            }
        }
        catch { }
        finally { Close(); }
    }

    public override void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        try { stream.Close(); } catch { }
        try { client.Close(); } catch { }
    }
}

/// <summary>Host side: accepts TCP connections on a background thread.</summary>
public sealed class MpServer
{
    public readonly ConcurrentQueue<MpEvent> Inbox = new ConcurrentQueue<MpEvent>();
    public readonly ConcurrentQueue<MpLink> NewConnections = new ConcurrentQueue<MpLink>();
    private TcpListener listener;
    private int nextId = 0; // host player is id 0, clients 1, 2, 3...
    private volatile bool running;

    /// <summary>True while TCP (IP / LAN) joins are accepted.</summary>
    public bool Listening => running;
    /// <summary>A new player id (also used for Steam connections).</summary>
    public int AllocateId() => Interlocked.Increment(ref nextId);

    public bool Start(int port, out string error)
    {
        error = null;
        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            running = true;
            var t = new Thread(AcceptLoop) { IsBackground = true, Name = "MpServer accept" };
            t.Start();
            return true;
        }
        catch (Exception e)
        {
            error = "Could not open port " + port + " (" + e.Message + "). Is another game already hosting on this computer?";
            return false;
        }
    }

    private void AcceptLoop()
    {
        while (running)
        {
            try
            {
                TcpClient c = listener.AcceptTcpClient();
                NewConnections.Enqueue(new MpConnection(AllocateId(), c, Inbox));
            }
            catch { if (!running) break; Thread.Sleep(50); }
        }
    }

    public void Stop()
    {
        running = false;
        try { listener?.Stop(); } catch { }
    }
}

/// <summary>A game found on the LAN.</summary>
public sealed class MpFoundGame
{
    public string Address;
    public int Port;
    public string HostName;
    public int Players;
    public bool HasPassword;
    public bool InLobby;
    public string SessionId;
    public float LastSeen; // Time.realtimeSinceStartup when last heard (set on main thread)
    public string Key => Address + ":" + Port;
}

/// <summary>LAN discovery: the host broadcasts, the Join screen listens.</summary>
public sealed class MpLanDiscovery
{
    private const string Tag = "RUSTLIKE_MP";
    private UdpClient udp;
    private volatile bool listening;
    private readonly ConcurrentQueue<MpFoundGame> heard = new ConcurrentQueue<MpFoundGame>();
    private List<IPAddress> subnetBroadcasts = new List<IPAddress>();
    private float nextSubnetScan;

    // Virtual adapters friends are never on (VPN tools like Hamachi / ZeroTier / Tailscale are kept).
    private static bool IsVirtualAdapter(System.Net.NetworkInformation.NetworkInterface ni)
    {
        string d = ((ni.Description ?? "") + " " + (ni.Name ?? "")).ToLowerInvariant();
        return d.Contains("virtualbox") || d.Contains("vmware") || d.Contains("hyper-v") || d.Contains("vethernet")
            || d.Contains("host-only") || d.Contains("wsl") || d.Contains("docker") || d.Contains("loopback");
    }

    private static List<IPAddress> SubnetBroadcasts()
    {
        var list = new List<IPAddress>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up || IsVirtualAdapter(ni)) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                    byte[] ip = ua.Address.GetAddressBytes(), mask = ua.IPv4Mask.GetAddressBytes();
                    if (ip.Length != 4 || mask.Length != 4) continue;
                    byte[] b = new byte[4];
                    for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                    var addr = new IPAddress(b);
                    if (!list.Exists(x => x.Equals(addr))) list.Add(addr);
                }
            }
        }
        catch { }
        return list;
    }

    // ---- host
    public void Broadcast(int tcpPort, string hostName, int players, bool hasPassword, bool inLobby, string sessionId)
    {
        try
        {
            if (udp == null) { udp = new UdpClient(); udp.EnableBroadcast = true; }
            string msg = string.Join("|", Tag, MpConfig.ProtocolVersion.ToString(), tcpPort.ToString(),
                (hostName ?? "").Replace("|", "/"), players.ToString(), hasPassword ? "1" : "0", inLobby ? "1" : "0",
                (sessionId ?? "").Replace("|", ""));
            byte[] bytes = Encoding.UTF8.GetBytes(msg);
            udp.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, MpConfig.DiscoveryPort));
            // also each network's own broadcast address: Windows sends 255.255.255.255 out of ONE adapter only,
            // which may be a VirtualBox / VMware one that no friend is on
            if (Time.realtimeSinceStartup >= nextSubnetScan) { nextSubnetScan = Time.realtimeSinceStartup + 10f; subnetBroadcasts = SubnetBroadcasts(); }
            foreach (IPAddress b in subnetBroadcasts)
                try { udp.Send(bytes, bytes.Length, new IPEndPoint(b, MpConfig.DiscoveryPort)); } catch { }
            udp.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, MpConfig.DiscoveryPort)); // same-PC testing
        }
        catch { /* no network: joining by IP still works */ }
    }

    // ---- joiner
    public void StartListening()
    {
        if (listening) return;
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, MpConfig.DiscoveryPort));
            listening = true;
            var t = new Thread(ListenLoop) { IsBackground = true, Name = "MpLanDiscovery" };
            t.Start();
        }
        catch (Exception e)
        {
            Debug.LogWarning("Multiplayer: LAN discovery unavailable (" + e.Message + "). Type the host's IP instead.");
        }
    }

    private void ListenLoop()
    {
        while (listening)
        {
            try
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = udp.Receive(ref from);
                string[] p = Encoding.UTF8.GetString(data).Split('|');
                if (p.Length < 8 || p[0] != Tag || p[1] != MpConfig.ProtocolVersion.ToString()) continue;
                heard.Enqueue(new MpFoundGame
                {
                    Address = IPAddress.IsLoopback(from.Address) ? "127.0.0.1" : from.Address.ToString(),
                    Port = int.Parse(p[2]),
                    HostName = p[3],
                    Players = int.Parse(p[4]),
                    HasPassword = p[5] == "1",
                    InLobby = p[6] == "1",
                    SessionId = p[7],
                });
            }
            catch { if (!listening) break; Thread.Sleep(50); }
        }
    }

    /// <summary>Main thread: merge what was heard into the list and drop games not heard for 4 s.</summary>
    public void Poll(List<MpFoundGame> games)
    {
        float now = Time.realtimeSinceStartup;
        while (heard.TryDequeue(out MpFoundGame g))
        {
            g.LastSeen = now;
            int i = games.FindIndex(x => !string.IsNullOrEmpty(g.SessionId) && x.SessionId == g.SessionId);
            if (i >= 0) { if (g.Address == "127.0.0.1" && games[i].Address != "127.0.0.1") g.Address = games[i].Address; games[i] = g; }
            else games.Add(g);
        }
        games.RemoveAll(x => now - x.LastSeen > 4f);
    }

    public void Stop()
    {
        listening = false;
        try { udp?.Close(); } catch { }
        udp = null;
    }

    /// <summary>This computer's LAN IPv4 addresses (to show the host which IP to give friends).
    /// Real adapters with a router (gateway) first; VirtualBox / VMware / Hyper-V adapters left out.</summary>
    public static List<string> LocalAddresses()
    {
        var list = new List<string>();
        var noGateway = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                if (IsVirtualAdapter(ni)) continue;
                var props = ni.GetIPProperties();
                bool hasGateway = false;
                foreach (var g in props.GatewayAddresses)
                    if (g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) hasGateway = true;
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string a = ua.Address.ToString();
                    if (a.StartsWith("169.254.") || list.Contains(a) || noGateway.Contains(a)) continue;
                    (hasGateway ? list : noGateway).Add(a);
                }
            }
        }
        catch { }
        list.AddRange(noGateway);
        if (list.Count == 0)
        {
            try
            {
                foreach (IPAddress a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !list.Contains(a.ToString())) list.Add(a.ToString());
            }
            catch { }
        }
        return list;
    }
}
