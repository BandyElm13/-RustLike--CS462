// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Multiplayer: everyone in a scene sees the same powerups (added next to MpGameScene; does nothing in solo).
///  - Every world powerup gets an id that is the same on every PC. Dungeon powerups are built from the shared
///    seed, so they are numbered 1, 2, 3... in spawn order. Spawned / dropped ones get "(player id + 1) * 1000000 + n"
///    so the host (id 0) does not reuse 1, 2, 3.
///  - The planet's PowerupSpawner only runs on one player (the lowest id in the scene); every new powerup it
///    makes, and every dropped one, is sent to the others, who make a copy (dropped ones fall the same way).
///  - Grabbing one removes it for everybody.
///  - Entering a scene asks for the current list, so late arrivals match the others.
/// Combat sub-messages 20-23 (MpEnemySync uses 1-5, MpGameScene shots 10).
/// </summary>
public class MpPowerupSync : MonoBehaviour
{
    private const int SubSpawn = 20, SubTake = 21, SubAsk = 22, SubList = 23;
    private const float SettleSeconds = 2f; // wait for teammates' states before deciding who spawns

    private static MpPowerupSync active;

    private string scene;
    private float loadedAt;
    private int nextId;
    private readonly Dictionary<int, Powerup> byId = new Dictionary<int, Powerup>();

    /// <summary>False while another player runs this scene's powerup spawner (always true in solo).</summary>
    public static bool MaySpawn => active == null || (Time.time - active.loadedAt >= SettleSeconds && active.IsOwner(-1));

    // Added while the scene loads (before any Start), so the PowerupSpawner already sees MaySpawn = false.
    private void Awake()
    {
        active = this;
        scene = SceneManager.GetActiveScene().name;
        loadedAt = Time.time;
        MultiplayerSession.CombatReceived += OnCombat;
    }

    private IEnumerator Start()
    {
        yield return null; // the dungeon builds its rooms (and powerups) in Start
        int n = 0;
        foreach (Powerup p in new List<Powerup>(Powerup.All))
            if (p != null && p.NetId == 0) Register(p, ++n);
        Send(Writer(SubAsk));
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
        MultiplayerSession.CombatReceived -= OnCombat;
    }

    // ------------------------------------------------------------------ local changes

    /// <summary>A powerup was made here (spawner or drop): give it an id and send it to the others.</summary>
    public static void Spawned(Powerup p, Vector3 velocity)
    {
        if (active == null || p == null) return;
        int id = (MultiplayerSession.LocalId + 1) * 1000000 + ++active.nextId;
        active.Register(p, id);
        Send(active.Writer(SubSpawn).Int(id).Int((int)p.Type).Vec(p.transform.position).Rot(p.transform.rotation).Vec(velocity));
    }

    /// <summary>The local player grabbed this powerup: remove it for the others.</summary>
    public static void Taken(Powerup p)
    {
        if (active == null || p == null || p.NetId == 0) return;
        active.byId.Remove(p.NetId);
        Send(active.Writer(SubTake).Int(p.NetId));
    }

    // ------------------------------------------------------------------ network

    private void OnCombat(int from, MpReader r)
    {
        int sub = r.Int();
        if (sub < SubSpawn || sub > SubList || r.Str() != scene) return;

        switch (sub)
        {
            case SubSpawn:
            {
                int id = r.Int();
                var type = (PowerupType)r.Int();
                Create(id, type, r.Vec(), r.Rot(), r.Vec());
                break;
            }
            case SubTake:
            {
                int id = r.Int();
                if (byId.TryGetValue(id, out Powerup p) && p != null) Destroy(p.gameObject);
                byId.Remove(id);
                break;
            }
            case SubAsk:
            {
                if (!IsOwner(from)) return; // only one player answers
                var live = new List<Powerup>();
                foreach (Powerup p in byId.Values) if (p != null) live.Add(p);
                MpWriter w = Writer(SubList, from).Int(live.Count);
                foreach (Powerup p in live) w.Int(p.NetId).Int((int)p.Type).Vec(p.transform.position).Rot(p.transform.rotation);
                Send(w, from);
                break;
            }
            case SubList:
            {
                var keep = new HashSet<int>();
                int count = r.Int();
                for (int i = 0; i < count; i++)
                {
                    int id = r.Int();
                    var type = (PowerupType)r.Int();
                    Create(id, type, r.Vec(), r.Rot(), Vector3.zero);
                    keep.Add(id);
                }
                // anything the others no longer have (grabbed before we arrived) goes
                foreach (int id in new List<int>(byId.Keys))
                {
                    if (keep.Contains(id)) continue;
                    if (byId[id] != null) Destroy(byId[id].gameObject);
                    byId.Remove(id);
                }
                break;
            }
        }
    }

    private void Create(int id, PowerupType type, Vector3 position, Quaternion rotation, Vector3 velocity)
    {
        if (byId.TryGetValue(id, out Powerup existing) && existing != null) return;
        GameObject prefab = PowerupInventory.PrefabOf(type);
        if (prefab == null) return;
        GameObject g = Instantiate(prefab, position, rotation);
        if (velocity != Vector3.zero) PowerupInventory.MakeFall(g, velocity); // a teammate's drop
        Register(g.GetComponent<Powerup>(), id);
    }

    private void Register(Powerup p, int id)
    {
        if (p == null) return;
        p.NetId = id;
        byId[id] = p;
    }

    // The lowest player id in this scene (ignoring 'exclude') runs the spawner and answers list requests.
    private bool IsOwner(int exclude)
    {
        int me = MultiplayerSession.LocalId;
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id < me && p.Id != exclude && p.HasState && p.Scene == scene) return false;
        return true;
    }

    private MpWriter Writer(int sub, int to = -1) => MultiplayerSession.CombatWriter(to).Int(sub).Str(scene);
    private static void Send(MpWriter w, int to = -1) => MultiplayerSession.SendCombat(to, w);
}
