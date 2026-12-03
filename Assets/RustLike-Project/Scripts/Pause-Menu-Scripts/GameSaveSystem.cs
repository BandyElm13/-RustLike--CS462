// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// What a save file holds (JSON, written with JsonUtility).
/// </summary>
[System.Serializable]
public class RustLikeSaveData
{
    public int version = 1;

    // when / where
    public string savedAt = "";          // local time, for the slot list
    public long savedUtcTicks;           // for "newest save"
    public string scene = "";            // scene to load
    public string location = "";         // short text for the slot list ("Hub - orbit of Planet X")

    // player body
    public bool hasPosition;
    public bool positionRelativeToShip;  // Hub: position is local to the Starship (the ship moves around the planet)
    public Vector3 position;
    public Quaternion rotation = Quaternion.identity;

    // player stats (PlayerStats / PlayerShooting statics)
    public int health = 100;
    public int maxHealth = 100;
    public float energy = 30f;
    public float maxEnergy = 30f;

    // run (static in EnemyStats / RunTimer)
    public int score;
    public float runTime;

    // hotbar (static in PowerupInventory): one entry per slot, PowerupType number or -1 = empty.
    // Older saves don't have it and load with an empty hotbar.
    public List<int> hotbar = new List<int>();

    // ship (ShipState statics)
    public string shipPlanet = "";
    public float fuel = -1f;
    public float maxFuel = 100f;
    public float shipOrbitAngle;
    public List<string> orbitNames = new List<string>();
    public List<float> orbitAngles = new List<float>();
}

/// <summary>
/// Save / load for RustLike. Static API plus a tiny persistent runner (DontDestroyOnLoad) that restores the
/// player after the next scene has loaded.
///
///   GameSaveSystem.Save(slot, out error)   writes persistentDataPath/rustlike_save_{slot}.json
///   GameSaveSystem.Load(slot)              restores the static state, loads the saved scene, then puts the player back
///   GameSaveSystem.TryRead(slot, out data) for slot lists
///
/// Only existing game state is touched; no other script is modified.
/// </summary>
public class GameSaveSystem : MonoBehaviour
{
    public const int SlotCount = 3;

    /// <summary>Scenes you can't save in (menus). Pause menu / save use this list.</summary>
    public static readonly string[] BlockedScenes = { "Main Menu", "DeathScene" };

    private static GameSaveSystem instance;
    private static RustLikeSaveData pending;
    private static string pendingScene;

    private static GameSaveSystem Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject go = new GameObject("GameSaveSystem");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<GameSaveSystem>();
            }
            return instance;
        }
    }

    // Domain reload may be off in the editor.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        pending = null;
        pendingScene = null;
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
    }

    // ------------------------------------------------------------------ files

    public static string SlotPath(int slot)
    {
        return Path.Combine(Application.persistentDataPath, "rustlike_save_" + slot + ".json");
    }

    public static bool SlotExists(int slot)
    {
        return File.Exists(SlotPath(slot));
    }

    public static bool TryRead(int slot, out RustLikeSaveData data)
    {
        data = null;
        try
        {
            string path = SlotPath(slot);
            if (!File.Exists(path)) return false;
            data = JsonUtility.FromJson<RustLikeSaveData>(File.ReadAllText(path));
            return data != null && !string.IsNullOrEmpty(data.scene);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("GameSaveSystem: could not read slot " + slot + ": " + e.Message);
            data = null;
            return false;
        }
    }

    /// <summary>Slot with the newest save, or 0 if there are none.</summary>
    public static int NewestSlot()
    {
        int best = 0;
        long bestTicks = long.MinValue;
        for (int i = 1; i <= SlotCount; i++)
        {
            RustLikeSaveData d;
            if (TryRead(i, out d) && d.savedUtcTicks >= bestTicks) { best = i; bestTicks = d.savedUtcTicks; }
        }
        return best;
    }

    public static bool AnySave()
    {
        return NewestSlot() > 0;
    }

    public static void Delete(int slot)
    {
        try { if (SlotExists(slot)) File.Delete(SlotPath(slot)); }
        catch (System.Exception e) { Debug.LogWarning("GameSaveSystem: could not delete slot " + slot + ": " + e.Message); }
    }

    public static string Summary(RustLikeSaveData d)
    {
        return d.location + "  -  " + RunTimer.Format(d.runTime) + "  -  Score " + d.score + "  -  HP " + d.health + "  -  " + d.savedAt;
    }

    // ------------------------------------------------------------------ save

    public static bool IsBlockedScene(string sceneName)
    {
        for (int i = 0; i < BlockedScenes.Length; i++)
            if (BlockedScenes[i] == sceneName) return true;
        return false;
    }

    public static bool CanSave(out string reason)
    {
        reason = null;
        if (MultiplayerSession.IsActive) { reason = "Saving is off in multiplayer"; return false; }
        if (IsBlockedScene(SceneManager.GetActiveScene().name)) { reason = "Can't save here"; return false; }
        if (ShipCinematics.FindPlayer() == null) { reason = "No player to save"; return false; }
        PlayerStats stats = FindAnyObjectByType<PlayerStats>();
        if (stats != null && stats.isDead) { reason = "Can't save while dead"; return false; }
        return true;
    }

    public static bool Save(int slot, out string error)
    {
        error = null;
        if (slot < 1 || slot > SlotCount) { error = "Bad slot"; return false; }
        if (!CanSave(out error)) return false;

        try
        {
            RustLikeSaveData d = Capture();
            string json = JsonUtility.ToJson(d, true);
            string path = SlotPath(slot);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            return true;
        }
        catch (System.Exception e)
        {
            error = "Save failed";
            Debug.LogError("GameSaveSystem: save failed: " + e);
            return false;
        }
    }

    private static RustLikeSaveData Capture()
    {
        RustLikeSaveData d = new RustLikeSaveData();
        d.scene = SceneManager.GetActiveScene().name;
        System.DateTime now = System.DateTime.Now;
        d.savedAt = now.ToString("MMM d  HH:mm");
        d.savedUtcTicks = System.DateTime.UtcNow.Ticks;

        // player body
        Transform player = ShipCinematics.FindPlayer();
        PlanetaryInjectionTransition hub = FindAnyObjectByType<PlanetaryInjectionTransition>();
        bool inDungeon = FindAnyObjectByType<DungeonPlayerSpawner>() != null;
        if (player != null && !inDungeon)
        {
            if (hub != null && hub.isActiveAndEnabled && hub.Ship != null)
            {
                // Hub: the ship parks relative to the planets, so the player's spot is stored relative to the ship.
                d.hasPosition = true;
                d.positionRelativeToShip = true;
                d.position = hub.Ship.InverseTransformPoint(player.position);
                d.rotation = Quaternion.Inverse(hub.Ship.rotation) * player.rotation;
            }
            else
            {
                d.hasPosition = true;
                d.position = player.position;
                d.rotation = player.rotation;
            }
        }
        // The dungeon is generated fresh every time, so only the stats are restored there.

        // stats
        d.health = PlayerStats.currentPlayerHealth;
        d.maxHealth = PlayerStats.maxPlayerHealth;
        d.energy = PlayerShooting.energy;
        d.maxEnergy = PlayerShooting.maxEnergy;
        d.score = EnemyStats.currentScore;
        d.runTime = RunTimer.Elapsed;
        d.hotbar = PowerupInventory.SaveSlots();

        // ship
        d.shipPlanet = ShipState.CurrentPlanetName ?? "";
        d.fuel = ShipState.Fuel;
        d.maxFuel = ShipState.MaxFuel;
        d.shipOrbitAngle = ShipState.ShipOrbitAngle;
        CaptureOrbitAngles(d);

        d.location = Describe(d, inDungeon);
        return d;
    }

    private static string Describe(RustLikeSaveData d, bool inDungeon)
    {
        string place = d.scene;
        if (inDungeon) return place;
        if (!string.IsNullOrEmpty(d.shipPlanet)) place += " (" + d.shipPlanet + ")";
        return place;
    }

    // ShipState keeps the planets' orbit angles in a private dictionary; read it so every planet comes back where it was.
    private static void CaptureOrbitAngles(RustLikeSaveData d)
    {
        try
        {
            FieldInfo f = typeof(ShipState).GetField("orbitAngles", BindingFlags.NonPublic | BindingFlags.Static);
            Dictionary<string, float> dict = f != null ? f.GetValue(null) as Dictionary<string, float> : null;
            if (dict != null)
            {
                foreach (KeyValuePair<string, float> kv in dict)
                {
                    d.orbitNames.Add(kv.Key);
                    d.orbitAngles.Add(kv.Value);
                }
                return;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("GameSaveSystem: could not read planet orbit angles: " + e.Message);
        }

        // Fallback: the planets in this scene (Hub)
        PlanetOrbit[] planets = FindObjectsByType<PlanetOrbit>();
        for (int i = 0; i < planets.Length; i++)
        {
            float a;
            if (ShipState.TryGetOrbitAngle(planets[i].PlanetName, out a))
            {
                d.orbitNames.Add(planets[i].PlanetName);
                d.orbitAngles.Add(a);
            }
        }
    }

    // ------------------------------------------------------------------ load

    /// <summary>Returns false (with a reason) if the slot is empty/broken or its scene isn't in the Build Profile.</summary>
    public static bool Load(int slot, out string error)
    {
        error = null;
        if (MultiplayerSession.IsActive) { error = "Loading is off in multiplayer"; return false; }
        RustLikeSaveData d;
        if (!TryRead(slot, out d)) { error = "Slot is empty"; return false; }
        if (!Application.CanStreamedLevelBeLoaded(d.scene))
        {
            error = "Scene '" + d.scene + "' is not in the Build Profile scene list";
            Debug.LogError("GameSaveSystem: " + error);
            return false;
        }

        // Static game state first: the scene reads it while it starts (the Hub parks the ship from ShipState).
        ShipState.ResetRun();
        ShipState.CurrentPlanetName = string.IsNullOrEmpty(d.shipPlanet) ? null : d.shipPlanet;
        ShipState.MaxFuel = Mathf.Max(1f, d.maxFuel);
        ShipState.Fuel = d.fuel;
        ShipState.ShipOrbitAngle = d.shipOrbitAngle;
        ShipState.ArrivedByShip = false;
        ShipState.ArrivingFromSurface = false;
        for (int i = 0; i < d.orbitNames.Count && i < d.orbitAngles.Count; i++)
            ShipState.SetOrbitAngle(d.orbitNames[i], d.orbitAngles[i]);
        EnemyStats.currentScore = d.score;
        RunTimer.ResetRun();
        PowerupInventory.LoadSlots(d.hotbar); // before the scene loads, so the new Player starts with them

        // Normal time/audio for the new scene.
        Time.timeScale = 1f;
        AudioListener.pause = false;

        pending = d;
        pendingScene = d.scene;
        Instance.enabled = true; // make sure the runner exists before the scene loads
        SceneManager.LoadScene(d.scene);
        return true;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || pending == null) return;
        if (scene.name != pendingScene) { pending = null; return; }
        RustLikeSaveData d = pending;
        pending = null;
        StartCoroutine(RestoreRoutine(d));
    }

    // Scripts reset PlayerStats / PlayerShooting in Start, so wait until they have run.
    private IEnumerator RestoreRoutine(RustLikeSaveData d)
    {
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        Transform player = null;
        float waited = 0f;
        while (waited < 3f)
        {
            player = ShipCinematics.FindPlayer();
            if (player != null) break;
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        // stats
        PlayerStats.maxPlayerHealth = Mathf.Max(1, d.maxHealth);
        PlayerStats.currentPlayerHealth = Mathf.Clamp(d.health, 1, PlayerStats.maxPlayerHealth);
        PlayerShooting.maxEnergy = Mathf.Max(1f, d.maxEnergy);
        PlayerShooting.energy = Mathf.Clamp(d.energy, 0f, PlayerShooting.maxEnergy);
        EnemyStats.currentScore = d.score;
        RunTimer.ResetRun();
        RunTimer.Tick(Mathf.Max(0f, d.runTime));

        // position
        if (player != null && d.hasPosition)
        {
            Vector3 pos = d.position;
            Quaternion rot = d.rotation;
            bool ok = true;
            if (d.positionRelativeToShip)
            {
                PlanetaryInjectionTransition hub = FindAnyObjectByType<PlanetaryInjectionTransition>();
                if (hub != null && hub.Ship != null)
                {
                    pos = hub.Ship.TransformPoint(d.position);
                    rot = hub.Ship.rotation * d.rotation;
                }
                else ok = false;
            }
            if (ok) Teleport(player, pos, rot);
        }

        ShipCinematics.GrantInvulnerability(2f); // a moment to look around before anything can hurt you
    }

    private static void Teleport(Transform player, Vector3 pos, Quaternion rot)
    {
        Rigidbody body = player.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.position = pos;
            body.rotation = rot;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        player.SetPositionAndRotation(pos, rot);
        Physics.SyncTransforms();
    }
}
