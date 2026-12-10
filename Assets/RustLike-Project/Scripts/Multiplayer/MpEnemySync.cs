// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shared enemies and waves. In every combat scene with a WaveManager, and in the Dungeon (not the Hub),
/// ONE player runs the enemies: the existing WaveManager / EnemyStats / GunEnemyStats /
/// SwordEnemyStats AI, exactly as in solo. Everyone else in that scene gets copies ("puppets") that only
/// mirror the runner: same spawns, positions, facing, health, chase state, gun aim, swings, deaths, and
/// the same wave number / enemies left / break timer. Their own WaveManager does not spawn anything.
///
/// Who runs it: whoever is already running it in that scene; otherwise the lowest player id there
/// (the host when the host is there). If the runner leaves the scene or the game, the next player takes
/// over the existing enemies where they are, and the wave carries on.
///
/// Damage: a shot at a copy flashes it locally and is sent to the runner, who applies it (and the
/// enemy turns on the shooter). Enemies pick the nearest player in the scene (or whoever shot them),
/// using the normal chase/attack code; a hit on a player on another PC is sent to that PC.
/// Score: the player who last hit a shared enemy gets the kill (team total, no double counting).
/// </summary>
[DefaultExecutionOrder(-40)]
public class MpEnemySync : MonoBehaviour
{
    public static MpEnemySync Active { get; private set; }
    /// <summary>True when this PC runs the shared enemies of its scene.</summary>
    public static bool IsAuthority => Active != null && Active.authority;

    private const int SubSnap = 1, SubHit = 2, SubDie = 3, SubAttack = 4, SubHurt = 5;
    private const float DecideDelay = 1.5f;     // let everyone's "which scene am I in" arrive first
    private const float TakeoverDelay = 1.0f;   // runner gone this long -> next player takes over
    private const float KeyframeEvery = 1f;     // full list (also spawns copies for late arrivals)

    private class NetEnemy
    {
        public int Id;
        public EnemyStats Stats;
        public bool Gun;
        public bool WaveEnemy;
        public bool DieSent;
        // runner: what was last sent
        public Vector3 SentPos; public Quaternion SentRot; public int SentHp = -1; public int SentFlags = -1; public int SentHitFrom = -2;
        // puppet: where the runner says it is
        public Vector3 Pos, Vel; public Quaternion Rot = Quaternion.identity; public float At;
        public int Hp, Max, Flags; public int PendingSyncFrames;
        public int GunPhase;
        public float SwingEndAt;
        public int LastHitFrom = -1; // player id of the last SubHit; -1 = nobody has hit it yet
    }

    private string scene;
    private WaveManager wave;
    private bool decided, authority;
    private int lastObservers;
    private float loadedAt, noOwnerSince = -1f, nextSnap, nextKey;
    private int nextLocalId = 1;
    private readonly Dictionary<int, NetEnemy> byId = new Dictionary<int, NetEnemy>();
    private readonly Dictionary<EnemyStats, NetEnemy> byStats = new Dictionary<EnemyStats, NetEnemy>();
    private readonly Dictionary<EnemyStats, KeyValuePair<int, float>> aggro = new Dictionary<EnemyStats, KeyValuePair<int, float>>();
    private readonly List<EnemyStats> scratch = new List<EnemyStats>();
    private readonly List<NetEnemy> sendList = new List<NetEnemy>();
    private Transform localPlayer;
    private PlayerStats localStats;

    // ------------------------------------------------------------------ setup

    /// <summary>Called by MultiplayerSession when a game scene loads (before WaveManager.Start).</summary>
    public static void AttachIfShared(GameObject host)
    {
        string s = SceneManager.GetActiveScene().name;
        if (s == MpConfig.StartScene || s == MpConfig.DeathScene || s == MpConfig.MainMenuScene) return;
        if (MpConfig.PerPlayerScenes != null)
            foreach (string p in MpConfig.PerPlayerScenes) if (s == p) return;
        WaveManager w = FindAnyObjectByType<WaveManager>();
        bool waves = w != null && w.isActiveAndEnabled;
        // Dungeon: no waves, but every PC builds the same rooms + enemies from the shared seed.
        bool dungeon = !waves && FindAnyObjectByType<ProceduralDungeons.DungeonGenerator>() != null;
        if (!waves && !dungeon) return; // no combat to share here

        if (waves) w.NetRemote = true; // nobody spawns until it's decided who runs this scene
        host.AddComponent<MpEnemySync>().Init(waves ? w : null, s, dungeon);
    }

    // Dungeon mode: every PC already has the same enemies (same seed, same spawn order), so instead of the
    // runner spawning copies, each PC numbers its own enemies 1, 2, 3... in spawn order on the first frame,
    // and the runner's updates for enemy N go to everyone's enemy N.
    private bool prespawned;

    private void Init(WaveManager w, string sceneName, bool prespawnedEnemies = false)
    {
        wave = w;
        scene = sceneName;
        prespawned = prespawnedEnemies;
        loadedAt = Time.time;
        Active = this;
        // Enemies placed in the scene by hand: freeze them until we know who runs this scene.
        foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
            if (e != null) e.NetPuppet = true;
        MultiplayerSession.CombatReceived += OnCombat;
        EnemyStats.NetAttack += OnEnemyAttack;
    }

    private void OnDestroy()
    {
        MultiplayerSession.CombatReceived -= OnCombat;
        EnemyStats.NetAttack -= OnEnemyAttack;
        if (Active == this) Active = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallHooks()
    {
        EnemyStats.NetChooseTarget = e => Active != null ? Active.ChooseTarget(e) : null;
        EnemyStats.NetTargetAlive = (e, t) => Active != null && Active.RemoteTargetAlive(t);
        EnemyStats.NetDamageTarget = (e, t, amount) => Active != null && Active.DamageRemote(t, amount);
        EnemyStats.NetForwardDamage = (e, amount) => Active != null && Active.ForwardHit(e, amount);
        WaveManager.NetSpawnAnchor = () => Active != null ? Active.SpawnAnchor() : null;
        WaveManager.NetNearAnyPlayer = (pos, range) => Active != null && Active.NearRemotePlayer(pos, range);
    }

    // ------------------------------------------------------------------ main loop

    private void Update()
    {
        if (!MultiplayerSession.InGame)
        {
            GoSolo();
            return;
        }

        if (localPlayer == null)
        {
            localPlayer = ShipCinematics.FindPlayer();
            localStats = localPlayer != null ? localPlayer.GetComponentInParent<PlayerStats>() : null;
        }

        // Dungeon: number the generated enemies in spawn order right away (before any can die), frozen until decided.
        // Also runs at the start of OnCombat, so a snapshot cannot arrive before they are registered.
        RegisterPrespawned();

        // A fully dead spectator must not run the shared enemies (that would spawn a second set).
        // Flush first, so kills they had already landed are awarded to them and not to whoever takes over.
        if (MpSpectate.IsSpectating && (authority || !decided))
        {
            if (authority) RunnerTick();
            foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
                if (e != null) e.NetPuppet = true;
            BecomeRemote();
        }

        if (!decided) Decide();
        else if (!authority) WatchRunner();
        else CheckYield();

        if (!decided) return;
        if (authority) RunnerTick();
        else PuppetTick();
    }

    private void FixedUpdate()
    {
        if (!decided || authority) return;
        float dt = Time.fixedDeltaTime;
        foreach (NetEnemy n in byId.Values)
        {
            EnemyStats e = n.Stats;
            if (e == null || e.IsDead) continue;
            Rigidbody rb = e.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) continue;

            Vector3 target = n.Pos + n.Vel * Mathf.Min(Time.time - n.At, 0.25f);
            Vector3 delta = target - rb.position;
            if (delta.sqrMagnitude > 25f)
            {
                rb.position = target;
                e.transform.position = target;
                rb.linearVelocity = Vector3.zero;
            }
            else rb.linearVelocity = Vector3.ClampMagnitude(delta / 0.12f, 25f);
            rb.angularVelocity = Vector3.zero;
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, n.Rot, 1f - Mathf.Exp(-15f * dt)));
        }
    }

    // ------------------------------------------------------------------ who runs this scene

    private MpPlayer FindRunner()
    {
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id != MultiplayerSession.LocalId && p.HasState && p.OwnsCombat && !p.Dead && p.Scene == scene)
                return p;
        return null;
    }

    private bool IAmLowestHere()
    {
        if (MpSpectate.IsSpectating) return false;
        int me = MultiplayerSession.LocalId;
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id < me && p.HasState && !p.Dead && p.Scene == scene) return false;
        return true;
    }

    private void Decide()
    {
        if (Time.time - loadedAt < DecideDelay) return;
        if (MpSpectate.IsSpectating) { BecomeRemote(); return; }
        if (FindRunner() != null) BecomeRemote();
        else if (IAmLowestHere() || Time.time - loadedAt > 6f) BecomeAuthority();
    }

    private void WatchRunner()
    {
        if (MpSpectate.IsSpectating) return;
        if (FindRunner() != null) { noOwnerSince = -1f; return; }
        if (noOwnerSince < 0f) noOwnerSince = Time.time;
        if (Time.time - noOwnerSince > TakeoverDelay && IAmLowestHere())
        {
            Debug.Log("[Multiplayer] Taking over the enemies in " + scene);
            BecomeAuthority();
        }
    }

    // Two runners at once (both loaded at the same moment): the lower id keeps it.
    private void CheckYield()
    {
        MpPlayer other = FindRunner();
        if (other != null && other.Id < MultiplayerSession.LocalId)
        {
            Debug.Log("[Multiplayer] " + other.Name + " already runs the enemies here; switching to theirs.");
            if (prespawned)
            {
                // Dungeon: our numbered enemies are the same ones; just hand them over (they become copies).
                foreach (NetEnemy n in byId.Values) if (n.Stats != null) n.Stats.NetPuppet = true;
                aggro.Clear();
                BecomeRemote();
                return;
            }
            foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
                if (e != null) Destroy(e.gameObject);
            byId.Clear(); byStats.Clear(); aggro.Clear();
            BecomeRemote();
        }
    }

    private void BecomeAuthority()
    {
        decided = true;
        authority = true;
        noOwnerSince = -1f;
        var waveEnemies = new List<EnemyStats>();
        foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
        {
            if (e == null || e.IsDead) continue;
            e.NetPuppet = false;
            if (localPlayer != null) e.SetTarget(localPlayer);
            Rigidbody rb = e.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            NetEnemy n = Register(e);
            if (n.WaveEnemy) waveEnemies.Add(e);
        }
        if (wave != null) wave.NetBecomeAuthority(waveEnemies);
        nextKey = 0f;
    }

    private void RegisterPrespawned()
    {
        if (!prespawned || decided) return;
        foreach (EnemyStats e in EnemyStats.ActiveEnemies)
            if (e != null && !e.IsDead && !byStats.ContainsKey(e)) { Register(e); e.NetPuppet = true; }
    }

    private void BecomeRemote()
    {
        decided = true;
        authority = false;
        if (wave != null) wave.NetRemote = true;
        // Dungeon enemies are already the same on every PC (shared seed). Deleting the ones a snapshot
        // beat to registration made them vanish, and SpawnPuppet cannot rebuild them (no wave prefab).
        int destroyed = 0;
        if (!prespawned)
        {
            foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
                if (e != null && !byStats.ContainsKey(e)) { Destroy(e.gameObject); destroyed++; }
        }
        Debug.Log("[Multiplayer] BecomeRemote destroyed " + destroyed + " enemies" + (prespawned ? " (prespawned dungeon set kept)." : "."));
    }

    // Session over (host left): keep playing solo with the enemies where they are.
    private void GoSolo()
    {
        Transform me = ShipCinematics.FindPlayer();
        if (!authority)
        {
            foreach (EnemyStats e in new List<EnemyStats>(EnemyStats.ActiveEnemies))
                if (e != null) { e.NetPuppet = false; if (me != null) e.SetTarget(me); }
            var waveEnemies = new List<EnemyStats>();
            foreach (NetEnemy n in byId.Values) if (n.Stats != null && n.WaveEnemy) waveEnemies.Add(n.Stats);
            if (wave != null) wave.NetBecomeAuthority(waveEnemies);
        }
        else
        {
            foreach (EnemyStats e in EnemyStats.ActiveEnemies)
                if (e != null && me != null) e.SetTarget(me);
        }
        authority = false;
        Destroy(this);
    }

    private NetEnemy Register(EnemyStats e)
    {
        if (byStats.TryGetValue(e, out NetEnemy n)) { n.WaveEnemy |= wave != null && wave.NetIsWaveEnemy(e); return n; }
        // Dungeon ids are the same on every PC (spawn order). Otherwise prefix with (runner id + 1) so the
        // host (id 0) does not collide with the 1..n ids used by prespawned enemies and dungeon powerups.
        int prefix = prespawned ? 0 : (MultiplayerSession.LocalId + 1) * 1000000;
        n = new NetEnemy
        {
            Id = prefix + nextLocalId++,
            Stats = e,
            Gun = e is GunEnemyStats,
            WaveEnemy = wave != null && wave.NetIsWaveEnemy(e),
        };
        while (byId.ContainsKey(n.Id)) n.Id = prefix + nextLocalId++;
        byId[n.Id] = n;
        byStats[e] = n;
        return n;
    }

    // Anyone still in this scene needs the enemies, including a dead player who is spectating.
    // Skipping them froze their copies while the person they watch kept the live ones.
    private int OthersInScene()
    {
        int n = 0;
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id != MultiplayerSession.LocalId && p.HasState && p.Scene == scene) n++;
        return n;
    }

    private bool AnyoneElseHere() => OthersInScene() > 0;

    // ------------------------------------------------------------------ runner

    private void RunnerTick()
    {
        // pick up new enemies (WaveManager spawns, anything else that spawns enemies here)
        foreach (EnemyStats e in EnemyStats.ActiveEnemies)
            if (e != null && !e.IsDead && !byStats.ContainsKey(e)) Register(e);

        // deaths / removals
        List<int> gone = null;
        foreach (NetEnemy n in byId.Values)
        {
            bool dead = n.Stats == null || n.Stats.IsDead;
            if (!dead) continue;
            if (!n.DieSent)
            {
                n.DieSent = true;
                int killer = n.LastHitFrom >= 0 ? n.LastHitFrom : MultiplayerSession.LocalId;
                int points = n.Stats != null ? n.Stats.KillScore : 0;
                MultiplayerSession.SendCombat(-1, MultiplayerSession.CombatWriter(-1).Int(SubDie).Str(scene).Int(n.Id).Int(killer).Int(points));
                CreditKill(killer, points);
            }
            if (n.Stats == null) (gone ?? (gone = new List<int>())).Add(n.Id);
        }
        if (gone != null)
            foreach (int id in gone)
            {
                NetEnemy n = byId[id];
                byId.Remove(id);
                foreach (var kv in new List<KeyValuePair<EnemyStats, NetEnemy>>(byStats))
                    if (kv.Value == n) byStats.Remove(kv.Key);
            }

        if (Time.unscaledTime < nextSnap) return;
        nextSnap = Time.unscaledTime + 1f / Mathf.Max(2f, MpConfig.EnemySyncRate);
        int others = OthersInScene();
        if (others == 0) { lastObservers = 0; return; }
        // Someone just showed up (a teammate, or a spectator after bleeding out): send the whole set now,
        // not only the enemies that moved, so their view matches immediately.
        if (others != lastObservers) { lastObservers = others; nextKey = 0f; }

        bool key = Time.unscaledTime >= nextKey;
        if (key) nextKey = Time.unscaledTime + KeyframeEvery;

        sendList.Clear();
        foreach (NetEnemy n in byId.Values)
        {
            EnemyStats e = n.Stats;
            if (e == null || e.IsDead) continue;
            int flags = Flags(e);
            Transform t = e.transform;
            bool changed = key || n.SentHp != e.CurrentHealth || n.SentFlags != flags || n.SentHitFrom != n.LastHitFrom
                || (t.position - n.SentPos).sqrMagnitude > 0.0009f || Quaternion.Angle(t.rotation, n.SentRot) > 2f;
            if (!changed) continue;
            n.SentPos = t.position; n.SentRot = t.rotation; n.SentHp = e.CurrentHealth; n.SentFlags = flags; n.SentHitFrom = n.LastHitFrom;
            sendList.Add(n);
        }

        MpWriter w = MultiplayerSession.CombatWriter(-1).Int(SubSnap).Str(scene);
        if (wave != null) w.Int(wave.CurrentWave).Int(wave.EnemiesRemaining).Bool(wave.IsBetweenWaves).Float(wave.TimeUntilNextWave);
        else w.Int(0).Int(0).Bool(false).Float(0f);
        w.Bool(key).Int(sendList.Count);
        foreach (NetEnemy n in sendList)
        {
            Rigidbody rb = n.Stats.GetComponent<Rigidbody>();
            w.Int(n.Id).Bool(n.Gun).Bool(n.WaveEnemy).Vec(n.SentPos).Rot(n.SentRot)
             .Vec(rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero)
             .Int(n.SentHp).Int(n.Stats.MaxHealth).Int(n.SentFlags).Int(n.LastHitFrom);
        }
        MultiplayerSession.SendCombat(-1, w);
    }

    private static int Flags(EnemyStats e)
    {
        int f = e.CurrentMoveState == EnemyStats.MoveState.Chase ? 1 : 0;
        if (e is GunEnemyStats g) f |= (int)g.Phase << 1;
        return f;
    }

    private void OnEnemyAttack(EnemyStats e, int kind)
    {
        if (!authority || e == null || !byStats.TryGetValue(e, out NetEnemy n) || !AnyoneElseHere()) return;
        MultiplayerSession.SendCombat(-1, MultiplayerSession.CombatWriter(-1).Int(SubAttack).Str(scene).Int(n.Id).Int(kind));
    }

    // ------------------------------------------------------------------ puppets

    private void PuppetTick()
    {
        foreach (NetEnemy n in byId.Values)
        {
            EnemyStats e = n.Stats;
            if (e == null || e.IsDead) continue;
            // Start() on a fresh copy resets its health; put the runner's numbers back
            if (n.PendingSyncFrames > 0) { n.PendingSyncFrames--; e.NetSync(n.Hp, n.Max, (n.Flags & 1) != 0 ? EnemyStats.MoveState.Chase : EnemyStats.MoveState.Wander); }
            if (n.GunPhase == 2 && e.Animations != null) e.Animations.MaintainHoldPose();
            if (n.SwingEndAt > 0f && Time.time >= n.SwingEndAt)
            {
                n.SwingEndAt = 0f;
                if (e.Procedural != null) e.Procedural.EndAttack();
                if (e.Animations != null) e.Animations.EnsureIdle();
            }
        }
    }

    private NetEnemy SpawnPuppet(int id, bool gun, bool waveEnemy, Vector3 pos, Quaternion rot)
    {
        GameObject prefab = wave != null ? wave.NetPrefab(gun) : null;
        if (prefab == null) return null;
        GameObject go = Instantiate(prefab, pos, rot);
        EnemyStats e = go.GetComponent<EnemyStats>();
        if (e == null) { Destroy(go); return null; }
        e.NetPuppet = true;
        var n = new NetEnemy { Id = id, Stats = e, Gun = gun, WaveEnemy = waveEnemy, Pos = pos, Rot = rot, At = Time.time };
        byId[id] = n;
        byStats[e] = n;
        return n;
    }

    private void ApplyGunPhase(NetEnemy n, int phase)
    {
        if (phase == n.GunPhase) return;
        EnemyAnimations a = n.Stats != null ? n.Stats.Animations : null;
        n.GunPhase = phase;
        if (a == null) return;
        if (phase == 1) a.PlayAttackOnceForHold();        // aiming
        else if (phase == 2) a.EnterHoldAtEndOfAttack();  // holding / firing
        else a.ReleaseHoldToIdle();
    }

    // ------------------------------------------------------------------ messages

    private void OnCombat(int from, MpReader r)
    {
        RegisterPrespawned();
        int sub = r.Int();
        if (sub == SubHurt) { int dmg = r.Int(); string sc = r.Str(); if (sc == scene) HurtLocal(dmg); return; }
        if (r.Str() != scene) return;

        switch (sub)
        {
            case SubSnap:
                if (authority) return; // the lower-id runner rule (CheckYield) sorts out double runners
                if (!decided) BecomeRemote();
                ReadSnap(r);
                break;
            case SubHit:
            {
                int id = r.Int(), amount = r.Int();
                if (!authority || !byId.TryGetValue(id, out NetEnemy n) || n.Stats == null || n.Stats.IsDead) return;
                n.LastHitFrom = from;
                n.Stats.TakeDamage(amount);
                aggro[n.Stats] = new KeyValuePair<int, float>(from, Time.time + 8f); // turns on the shooter
                Transform t = TargetOf(from);
                if (t != null && !n.Stats.IsDead) n.Stats.SetTarget(t);
                break;
            }
            case SubDie:
            {
                int id = r.Int();
                r.Int(); // killer: the runner already awarded the points
                r.Int(); // points
                if (authority || !byId.TryGetValue(id, out NetEnemy n)) return;
                byId.Remove(id);
                if (n.Stats != null) { byStats.Remove(n.Stats); n.Stats.NetKill(); }
                break;
            }
            case SubAttack:
            {
                int id = r.Int(), kind = r.Int();
                if (authority || !byId.TryGetValue(id, out NetEnemy n) || n.Stats == null || n.Stats.IsDead) return;
                EnemyProceduralAnimator pa = n.Stats.Procedural;
                if (kind == 0) { if (pa != null) pa.PlayShot(); if (n.Stats is GunEnemyStats g) g.ShowShot(); }
                else if (kind == 1)
                {
                    if (pa != null) pa.BeginWindup();
                    if (n.Stats.Animations != null) n.Stats.Animations.PlayAttackOnceThenIdle();
                    n.SwingEndAt = Time.time + 1.4f;
                }
                else if (kind == 2) { if (pa != null) pa.PlayStrike(); n.SwingEndAt = Time.time + 0.5f; }
                break;
            }
        }
    }

    private void ReadSnap(MpReader r)
    {
        int waveNo = r.Int(), remaining = r.Int();
        bool between = r.Bool();
        float timer = r.Float();
        if (wave != null) wave.NetApplyState(waveNo, remaining, between, timer);

        bool key = r.Bool();
        int count = r.Int();
        HashSet<int> seen = key ? new HashSet<int>() : null;
        for (int i = 0; i < count; i++)
        {
            int id = r.Int();
            bool gun = r.Bool(), waveEnemy = r.Bool();
            Vector3 pos = r.Vec();
            Quaternion rot = r.Rot();
            Vector3 vel = r.Vec();
            int hp = r.Int(), max = r.Int(), flags = r.Int(), hitFrom = r.Int();
            seen?.Add(id);

            if (!byId.TryGetValue(id, out NetEnemy n))
            {
                n = SpawnPuppet(id, gun, waveEnemy, pos, rot);
                if (n == null) continue;
                n.PendingSyncFrames = 3;
            }
            if (n.Stats == null || n.Stats.IsDead) continue;
            n.Pos = pos; n.Rot = rot; n.Vel = vel; n.At = Time.time;
            n.Hp = hp; n.Max = max; n.Flags = flags; n.WaveEnemy = waveEnemy; n.LastHitFrom = hitFrom;
            n.Stats.NetSync(hp, max, (flags & 1) != 0 ? EnemyStats.MoveState.Chase : EnemyStats.MoveState.Wander);
            if (gun) ApplyGunPhase(n, (flags >> 1) & 3);
        }

        if (key)
        {
            // anything the runner no longer has (missed death message, despawned): remove quietly
            var drop = new List<int>();
            foreach (var kv in byId) if (!seen.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (int id in drop)
            {
                NetEnemy n = byId[id];
                byId.Remove(id);
                if (n.Stats != null) { byStats.Remove(n.Stats); if (!n.Stats.IsDead) Destroy(n.Stats.gameObject); }
            }
        }
    }

    // Only the runner awards the kill, and it goes to whoever landed the hit even if that player
    // has since died. Everyone else is told the new total, so it is not added again and it does
    // not move onto the player who took the enemies over.
    private static void CreditKill(int killerId, int points)
    {
        if (points <= 0 || killerId < 0) return;
        MpPlayer p = MultiplayerSession.Find(killerId);
        if (p == null) return;
        MultiplayerSession.PublishScore(killerId, p.Score + points);
    }

    // ------------------------------------------------------------------ hooks used by EnemyStats / WaveManager

    /// <summary>A copy was shot here: the runner applies it. False = not a shared copy (normal damage).</summary>
    private bool ForwardHit(EnemyStats e, int amount)
    {
        if (authority || e == null) return false;            // we run the enemies: normal damage
        if (!decided) return true;                           // frozen until we know who runs this scene
        if (!byStats.TryGetValue(e, out NetEnemy n)) return false;
        MpPlayer runner = FindRunner();
        if (runner != null)
            MultiplayerSession.SendCombat(runner.Id, MultiplayerSession.CombatWriter(runner.Id).Int(SubHit).Str(scene).Int(n.Id).Int(amount));
        return true;
    }

    private void HurtLocal(int amount)
    {
        if (localStats == null)
        {
            localPlayer = ShipCinematics.FindPlayer();
            localStats = localPlayer != null ? localPlayer.GetComponentInParent<PlayerStats>() : null;
        }
        if (localStats != null) localStats.takeDamage(amount);
    }

    private bool DamageRemote(Transform target, int amount)
    {
        int id = IdOf(target);
        if (id < 0 || id == MultiplayerSession.LocalId) return false;
        MultiplayerSession.SendCombat(id, MultiplayerSession.CombatWriter(id).Int(SubHurt).Int(amount).Str(scene));
        return true;
    }

    private bool RemoteTargetAlive(Transform target)
    {
        int id = IdOf(target);
        if (id < 0) return false;
        MpPlayer p = MultiplayerSession.Find(id);
        return p != null && p.Alive && !p.Paused && p.Scene == scene;
    }

    private bool LocalAlive() => localPlayer != null && localStats != null && !localStats.isDead && !MpDowned.IsDown && !PauseMenu.IsPaused;

    private Transform TargetOf(int playerId)
    {
        if (playerId == MultiplayerSession.LocalId) return localPlayer;
        MpGameScene gs = MpGameScene.Instance;
        if (gs != null && gs.Avatars.TryGetValue(playerId, out MpRemoteAvatar a) && a != null) return a.transform;
        return null;
    }

    private int IdOf(Transform t)
    {
        if (t == null) return -1;
        if (t == localPlayer) return MultiplayerSession.LocalId;
        MpRemoteAvatar a = t.GetComponent<MpRemoteAvatar>();
        return a != null ? a.PlayerId : -1;
    }

    private bool Alive(int playerId)
    {
        if (playerId == MultiplayerSession.LocalId) return LocalAlive();
        MpPlayer p = MultiplayerSession.Find(playerId);
        return p != null && p.Alive && !p.Paused && p.Scene == scene;
    }

    // Everyone the enemies here can go after: (id, transform)
    private void Candidates(List<KeyValuePair<int, Transform>> into)
    {
        into.Clear();
        if (LocalAlive()) into.Add(new KeyValuePair<int, Transform>(MultiplayerSession.LocalId, localPlayer));
        MpGameScene gs = MpGameScene.Instance;
        if (gs == null) return;
        foreach (var kv in gs.Avatars)
            if (kv.Value != null && Alive(kv.Key)) into.Add(new KeyValuePair<int, Transform>(kv.Key, kv.Value.transform));
    }

    private readonly List<KeyValuePair<int, Transform>> candidates = new List<KeyValuePair<int, Transform>>();

    private Transform ChooseTarget(EnemyStats e)
    {
        if (!authority || e == null) return null;
        Candidates(candidates);
        if (candidates.Count == 0) return null;

        // whoever shot it lately
        if (aggro.TryGetValue(e, out var ag))
        {
            if (Time.time < ag.Value && Alive(ag.Key)) { Transform t = TargetOf(ag.Key); if (t != null) return t; }
            else aggro.Remove(e);
        }

        Vector3 pos = e.transform.position;
        Transform best = null;
        float bestD = float.MaxValue;
        foreach (var c in candidates)
        {
            float d = (c.Value.position - pos).sqrMagnitude;
            if (d < bestD) { bestD = d; best = c.Value; }
        }
        // keep the current target unless someone is clearly closer (no flip-flopping)
        Transform cur = e.player;
        int curId = IdOf(cur);
        if (cur != null && curId >= 0 && Alive(curId) && best != cur)
        {
            float curD = (cur.position - pos).sqrMagnitude;
            if (curD < bestD * 1.5f) return cur;
        }
        return best;
    }

    private Transform SpawnAnchor()
    {
        if (!authority) return null;
        Candidates(candidates);
        if (candidates.Count <= 1) return null; // only us: normal behaviour
        return candidates[Random.Range(0, candidates.Count)].Value;
    }

    private bool NearRemotePlayer(Vector3 pos, float range)
    {
        if (!authority) return false;
        Candidates(candidates);
        foreach (var c in candidates)
            if (c.Key != MultiplayerSession.LocalId && (c.Value.position - pos).sqrMagnitude < range * range) return true;
        return false;
    }
}
