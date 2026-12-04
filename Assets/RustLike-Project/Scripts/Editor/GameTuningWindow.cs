// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Tools > RustLike > Game Tuning: every tunable script in the game, grouped by mechanic, in one window.
/// It draws each component's normal Inspector, so edits go straight to the real prefab / asset / scene
/// object (with Undo) and nothing is duplicated. See TUNING.md in the project root for what each value does.
///  - Prefab and asset values: edit any time; press "Save Assets" (or Ctrl+S) to write them to disk.
///  - Scene values: the scene must be open; the window offers an "Open scene" button.
/// Scripts are looked up by class name, so a renamed/removed script just shows "not found" here.
/// </summary>
public class GameTuningWindow : EditorWindow
{
    private const string Root = "Assets/RustLike-Project/";

    // ------------------------------------------------------------------ what to show

    private class Target
    {
        public string Type;      // component / ScriptableObject class name
        public string Prefab;    // prefab or asset path (relative to Root), or null
        public string Scene;     // scene name (in Scenes/), or null
        public Target(string type, string prefab = null, string scene = null) { Type = type; Prefab = prefab; Scene = scene; }
    }

    private class Section
    {
        public string Name, Summary;
        public Target[] Targets;
        public Section(string name, string summary, params Target[] targets) { Name = name; Summary = summary; Targets = targets; }
    }

    private const string Player = "Prefabs/Player.prefab";
    private const string Hud = "Prefabs/Player_Hud_V2.prefab";
    private const string Planet = "Prefabs/XP2-010.prefab";
    private const string GunBot = "Models/Gun-Robot-Enemy.prefab";
    private const string SwordBot = "Models/Sword-Robot-Enemy.prefab";

    private static readonly Section[] Sections =
    {
        new Section("Player Movement", "Walk/sprint speed, jump height, slopes, mouse look, FOV, aim-down-sights zoom.",
            new Target("FirstPersonController", Player), new Target("GravityBody", Player)),
        new Section("Health & Damage", "Max health, regen speed/delays, damage vignette and hit sound.",
            new Target("PlayerStats", Player)),
        new Section("Gun & Energy", "Damage, fire rate, energy pool/recharge, shot sound, ADS hand offset, tracer look.",
            new Target("PlayerShooting", Player), new Target("BulletTracer", "../Resources/Tracer.prefab")),
        new Section("Hands & Footsteps", "First-person hand animation settings and footstep sounds/timing.",
            new Target("FirstPersonHands", Player), new Target("FirstPersonHand", Player), new Target("PlayerFootsteps", Player)),
        new Section("HUD", "Health/Energy bars (size, colors, low warning, boot/recharge sounds), timer, score, crosshair. Canvas Scaler sets overall size.",
            new Target("HealthHUD", Hud), new Target("TimerHUD", Hud), new Target("ScoreHUD", Hud), new Target("CrosshairHUD", Hud),
            new Target("CanvasScaler", Hud)),
        new Section("Powerups", "Grab range, hotbar, max equipped, every effect's strength/duration, laser look, spawn counts and rarities, pickup looks.",
            new Target("PowerupInventory", Player), new Target("PowerupEffects", Player),
            new Target("PowerupSpawner", scene: "Planet-1-RobotWorld"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_Health.prefab"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_Ammo.prefab"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_JumpBoost.prefab"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_Speed.prefab"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_Damage.prefab"),
            new Target("PowerupAesthetic", "Prefabs/Powerups/Powerup_MegaLaser.prefab")),
        new Section("Enemies", "Health, speeds, detection ranges, gun/sword damage and timing, procedural animation feel.",
            new Target("GunEnemyStats", GunBot), new Target("EnemyProceduralAnimator", GunBot), new Target("EnemyAnimations", GunBot),
            new Target("SwordEnemyStats", SwordBot), new Target("EnemyProceduralAnimator", SwordBot), new Target("EnemyAnimations", SwordBot)),
        new Section("Waves", "Enemies per wave, time between waves, spawn distances, out-of-view spawning, relocating far enemies.",
            new Target("WaveManager", scene: "Planet-1-RobotWorld")),
        new Section("Planet & Sky", "Planet gravity and colliders, day/night speed and star glow, dungeon beacon, Bandy's planet overhaul (fog, sky, storms) and planet mods.",
            new Target("GravityAttractor", Planet), new Target("PlanetMod", Planet),
            new Target("DayNightCycle", scene: "Planet-1-RobotWorld"),
            new Target("PlanetOverhaul", scene: "Planet-1-RobotWorld"), new Target("ReturnToShip", scene: "Planet-1-RobotWorld")),
        new Section("Dungeon", "Room count/spacing, seed, enemy spawn weights per room, exit rules.",
            new Target("DungeonSettings", "DungeonData/DungeonSettings.asset"),
            new Target("EnemySpawnProfile", "DungeonData/EnemyProfiles/GeneralRoomEnemyProf.asset"),
            new Target("EnemySpawnProfile", "DungeonData/EnemyProfiles/BossRoomEnemyProf.asset"),
            new Target("DungeonGenerator", scene: "Dungeon"),
            new Target("DungeonExit", "Prefabs/DungeonParts/Rooms/BossRoom.prefab"),
            new Target("Transition", "Prefabs/DungeonTeleporter.prefab")),
        new Section("Hub & Ship", "Fuel and travel costs, orbit/travel cinematics, monitor menus, landing, planet orbits.",
            new Target("PlanetaryInjectionTransition", scene: "Hub"), new Target("Screen1Script", scene: "Hub"),
            new Target("LandLaunchScript", scene: "Hub"), new Target("PlanetOrbit", scene: "Hub"), new Target("HubNoCombat", scene: "Hub")),
        new Section("Menus, Death & Music", "Music clips per scene, pause menu look, settings menu, Continue button, death screen timing.",
            new Target("AudioManager", "../Resources/Global_Audio_Manager.prefab"),
            new Target("PauseMenu", "Prefabs/PauseMenu.prefab"),
            new Target("SettingsMenu", scene: "Main Menu"), new Target("MainMenuContinue", scene: "Main Menu"), new Target("LoadingScreen", scene: "Main Menu"),
            new Target("DeathSequence", scene: "DeathScene")),
    };

    // ------------------------------------------------------------------ window

    [MenuItem("Tools/RustLike/Game Tuning")]
    private static void Open() => GetWindow<GameTuningWindow>("Game Tuning");

    private int selected;
    private string search = "";
    private Vector2 listScroll, bodyScroll;
    private readonly Dictionary<Object, Editor> editors = new Dictionary<Object, Editor>();
    private readonly Dictionary<Object, bool> open = new Dictionary<Object, bool>();
    private static Dictionary<string, Type> typeCache;

    private void OnDisable()
    {
        foreach (Editor e in editors.Values) if (e != null) DestroyImmediate(e);
        editors.Clear();
    }

    private void OnGUI()
    {
        EditorGUILayout.BeginHorizontal();

        // left: mechanics
        EditorGUILayout.BeginVertical(GUILayout.Width(190));
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        listScroll = EditorGUILayout.BeginScrollView(listScroll);
        for (int i = 0; i < Sections.Length; i++)
        {
            Section s = Sections[i];
            if (!Matches(s)) continue;
            if (GUILayout.Toggle(selected == i, s.Name, EditorStyles.toolbarButton)) selected = i;
        }
        EditorGUILayout.EndScrollView();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Save Assets")) AssetDatabase.SaveAssets();
        if (GUILayout.Button("Open TUNING.md")) OpenGuide();
        EditorGUILayout.EndVertical();

        // right: the components of that mechanic
        EditorGUILayout.BeginVertical();
        Section sec = Sections[Mathf.Clamp(selected, 0, Sections.Length - 1)];
        EditorGUILayout.LabelField(sec.Name, EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(sec.Summary, MessageType.None);
        bodyScroll = EditorGUILayout.BeginScrollView(bodyScroll);
        foreach (Target t in sec.Targets) DrawTarget(t);
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();

        EditorGUILayout.EndHorizontal();
    }

    private bool Matches(Section s)
    {
        if (string.IsNullOrEmpty(search)) return true;
        string q = search.ToLowerInvariant();
        return s.Name.ToLowerInvariant().Contains(q) || s.Summary.ToLowerInvariant().Contains(q)
            || s.Targets.Any(t => t.Type.ToLowerInvariant().Contains(q));
    }

    private void DrawTarget(Target t)
    {
        Type type = FindType(t.Type);
        string where = t.Prefab != null ? t.Prefab.Replace("../", "") : "scene " + t.Scene;
        if (type == null)
        {
            EditorGUILayout.HelpBox($"{t.Type}: script not found ({where}).", MessageType.Warning);
            return;
        }

        List<Object> objects = Resolve(t, type, out string problem);
        if (problem != null)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox($"{t.Type} ({where}): {problem}", MessageType.Info);
            if (t.Scene != null && GUILayout.Button("Open scene", GUILayout.Width(90), GUILayout.Height(38))) OpenScene(t.Scene);
            EditorGUILayout.EndHorizontal();
            return;
        }

        foreach (Object o in objects)
        {
            string owner = o is Component c ? c.gameObject.name : o.name;
            if (!open.TryGetValue(o, out bool isOpen)) isOpen = false;

            EditorGUILayout.BeginHorizontal();
            isOpen = EditorGUILayout.Foldout(isOpen, $"{type.Name}  ({owner} - {where})", true, EditorStyles.foldoutHeader);
            if (GUILayout.Button("Ping", GUILayout.Width(44))) EditorGUIUtility.PingObject(o);
            EditorGUILayout.EndHorizontal();
            open[o] = isOpen;
            if (!isOpen) continue;

            if (!editors.TryGetValue(o, out Editor ed) || ed == null) { ed = Editor.CreateEditor(o); editors[o] = ed; }
            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();
            ed.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(o);
                if (o is Component comp && comp.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(comp.gameObject.scene);
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(6);
        }
    }

    // ------------------------------------------------------------------ lookup

    private static List<Object> Resolve(Target t, Type type, out string problem)
    {
        problem = null;
        var result = new List<Object>();

        if (t.Prefab != null)
        {
            string path = Root + t.Prefab;
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (asset == null) { problem = "asset not found at " + path; return result; }

            if (asset is GameObject go)
                result.AddRange(go.GetComponentsInChildren(type, true).Cast<Object>());
            else if (type.IsInstanceOfType(asset))
                result.Add(asset);
            if (result.Count == 0) problem = "not on this asset any more";
            return result;
        }

        Scene scene = SceneManager.GetSceneByName(t.Scene);
        if (!scene.IsValid() || !scene.isLoaded) { problem = "edit with the scene open"; return result; }
        foreach (GameObject rootObject in scene.GetRootGameObjects())
            result.AddRange(rootObject.GetComponentsInChildren(type, true).Cast<Object>());
        if (result.Count == 0) problem = "not found in the open scene";
        return result;
    }

    private static Type FindType(string name)
    {
        if (typeCache == null)
        {
            typeCache = new Dictionary<string, Type>();
            foreach (Type ty in TypeCache.GetTypesDerivedFrom<Object>())
            {
                // the game's own scripts win over same-named Unity/package types
                bool ours = ty.Assembly.GetName().Name == "Assembly-CSharp";
                if (!typeCache.ContainsKey(ty.Name) || ours) typeCache[ty.Name] = ty;
            }
        }
        typeCache.TryGetValue(name, out Type found);
        return found;
    }

    private static void OpenScene(string sceneName)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(Root + "Scenes/" + sceneName + ".unity");
    }

    private static void OpenGuide()
    {
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "TUNING.md"));
        if (System.IO.File.Exists(path)) EditorUtility.OpenWithDefaultApp(path);
        else Debug.LogWarning("TUNING.md not found at " + path);
    }
}
