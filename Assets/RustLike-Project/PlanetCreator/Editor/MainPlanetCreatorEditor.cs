// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MainPlanetCreator))]
public class MainPlanetCreatorEditor : Editor
{
    private static bool shapeOpen = true;
    private static bool lookOpen = true;
    private static bool terrainOpen = true;
    private static bool waterOpen = true;
    private static bool behaviorOpen = true;

    private bool liveQueued;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        MainPlanetCreator creator = (MainPlanetCreator)target;

        shapeOpen = EditorGUILayout.Foldout(shapeOpen, "Shape", true);
        if (shapeOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("radius"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("detail"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("seed"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("liveUpdate"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("useLod"));
            EditorGUI.indentLevel--;
        }

        lookOpen = EditorGUILayout.Foldout(lookOpen, "Look", true);
        if (lookOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("environment"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("preset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("reality"));
            EditorGUI.indentLevel--;
        }

        terrainOpen = EditorGUILayout.Foldout(terrainOpen, "Terrain", true);
        if (terrainOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("continentStrength"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("ridgeStrength"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("detailStrength"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("beachWidth"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("scatterProps"));
            EditorGUI.indentLevel--;
        }

        waterOpen = EditorGUILayout.Foldout(waterOpen, "Water", true);
        if (waterOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("water"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("seaLevel"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("useEnvironmentWater"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("waterColor"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("shallowColor"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("deepColor"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("foamColor"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("waveHeight"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("waveSpeed"));
            EditorGUI.indentLevel--;
        }

        behaviorOpen = EditorGUILayout.Foldout(behaviorOpen, "Behaviors", true);
        if (behaviorOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("useGravity"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("gravity"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("spin"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("spinDegreesPerSecond"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("solidCollider"));
            EditorGUI.indentLevel--;
        }

        bool changed = serializedObject.ApplyModifiedProperties();
        EditorGUILayout.Space(8f);

        if (GUILayout.Button("Randomize Seed", GUILayout.Height(24f)))
        {
            Undo.RecordObject(creator, "Randomize Planet Seed");
            creator.seed = Random.Range(1, 99999);
            EditorUtility.SetDirty(creator);
            changed = true;
        }

        if (GUILayout.Button("Apply Preset", GUILayout.Height(26f)))
        {
            Undo.RecordObject(creator, "Apply Planet Preset");
            creator.ApplyPreset();
            EditorUtility.SetDirty(creator);
            changed = true;
        }

        if (GUILayout.Button("Create Preset From This Planet", GUILayout.Height(26f)))
            CreatePreset(creator);

        if (GUILayout.Button("Build Planet", GUILayout.Height(32f)))
        {
            Undo.RegisterCompleteObjectUndo(creator.gameObject, "Build Planet");
            creator.Build();
            EditorUtility.SetDirty(creator);
        }

        if (GUILayout.Button("Bake Prefab", GUILayout.Height(28f)))
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Bake Planet Prefab",
                creator.gameObject.name,
                "prefab",
                "Saves a prefab whose meshes and materials are assets, so the planet keeps its shape.",
                "Assets/RustLike-Project/PlanetCreator");
            if (!string.IsNullOrEmpty(path))
            {
                creator.Build();
                Bake(creator, path);
            }
        }

        if (creator.liveUpdate && changed)
            QueueLive();

        EditorGUILayout.HelpBox(
            "Scale stays at 1. Radius is the size. Apply Preset fills hills, water, and gravity from the Reality, or from the Preset asset when one is assigned. Build Planet makes the mesh, the collider, and the props. Select the planet and press F to frame it. Save the scene after. Bake Prefab writes a prefab that keeps its mesh.\n\nAdd Planet Swim on the player (next to First Person Controller). Add Planet Buoyancy and Gravity Body on crates. Do not put a Rigidbody on the planet. If a Planet Mod is on this object, Build writes its Radius Override.",
            MessageType.Info);
    }

    private void QueueLive()
    {
        if (liveQueued) return;
        liveQueued = true;
        EditorApplication.delayCall += LiveRebuild;
    }

    private void LiveRebuild()
    {
        liveQueued = false;
        if (target == null) return;
        MainPlanetCreator creator = (MainPlanetCreator)target;
        if (creator == null || !creator.liveUpdate) return;
        creator.Rebuild(false);
        SceneView.RepaintAll();
    }

    private static void CreatePreset(MainPlanetCreator creator)
    {
        const string folder = "Assets/RustLike-Project/PlanetCreator/Presets";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets/RustLike-Project/PlanetCreator", "Presets");

        string path = EditorUtility.SaveFilePanelInProject("Create Planet Preset", "PlanetPreset", "asset", "Saves the current biomes and hill sizes.", folder);
        if (string.IsNullOrEmpty(path)) return;

        PlanetWorldPreset preset = ScriptableObject.CreateInstance<PlanetWorldPreset>();
        PlanetBiomeSettings[] source = creator.ActiveBiomes();
        if (source != null)
        {
            preset.biomes = new PlanetBiomeSettings[source.Length];
            for (int i = 0; i < source.Length; i++)
                preset.biomes[i] = CopyBiome(source[i]);
        }
        preset.continentStrength = creator.continentStrength;
        preset.ridgeStrength = creator.ridgeStrength;
        preset.detailStrength = creator.detailStrength;
        preset.beachWidth = creator.beachWidth;
        preset.seaLevel = creator.seaLevel;
        preset.shallowColor = creator.shallowColor;
        preset.deepColor = creator.deepColor;
        preset.foamColor = creator.foamColor;
        preset.gravity = creator.gravity;
        preset.water = creator.water;

        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();
        Undo.RecordObject(creator, "Assign Planet Preset");
        creator.preset = preset;
        EditorUtility.SetDirty(creator);
        EditorGUIUtility.PingObject(preset);
    }

    private static PlanetBiomeSettings CopyBiome(PlanetBiomeSettings source)
    {
        if (source == null) return null;
        PlanetBiomeSettings copy = JsonUtility.FromJson<PlanetBiomeSettings>(JsonUtility.ToJson(source));
        if (source.props == null || copy.props == null) return copy;
        int count = Mathf.Min(source.props.Length, copy.props.Length);
        for (int i = 0; i < count; i++)
        {
            if (source.props[i] == null || copy.props[i] == null) continue;
            copy.props[i].prefab = source.props[i].prefab;
        }
        return copy;
    }

    private static void Bake(MainPlanetCreator creator, string path)
    {
        string dir = Path.GetDirectoryName(path).Replace('\\', '/');
        string baseName = Path.GetFileNameWithoutExtension(path);
        GameObject clone = Object.Instantiate(creator.gameObject);
        clone.name = baseName;

        var meshes = new Dictionary<Mesh, Mesh>();
        var materials = new Dictionary<Material, Material>();
        int meshIndex = 0;
        int materialIndex = 0;

        MeshFilter[] filters = clone.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            Mesh source = filters[i].sharedMesh;
            if (source == null) continue;
            filters[i].sharedMesh = SavedMesh(source, meshes, dir, baseName, ref meshIndex);
        }

        MeshCollider[] colliders = clone.GetComponentsInChildren<MeshCollider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Mesh source = colliders[i].sharedMesh;
            if (source == null) continue;
            if (meshes.TryGetValue(source, out Mesh saved)) colliders[i].sharedMesh = saved;
        }

        Renderer[] renderers = clone.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Material source = renderers[i].sharedMaterial;
            if (source == null) continue;
            renderers[i].sharedMaterial = SavedMaterial(source, materials, dir, baseName, ref materialIndex);
        }

        PrefabUtility.SaveAsPrefabAsset(clone, path);
        Object.DestroyImmediate(clone);
        AssetDatabase.SaveAssets();
        Debug.Log("Baked planet prefab to " + path, creator);
    }

    private static Mesh SavedMesh(Mesh source, Dictionary<Mesh, Mesh> meshes, string dir, string baseName, ref int index)
    {
        if (meshes.TryGetValue(source, out Mesh found)) return found;
        if (AssetDatabase.Contains(source))
        {
            meshes[source] = source;
            return source;
        }

        Mesh copy = Object.Instantiate(source);
        copy.name = source.name;
        string assetPath = AssetDatabase.GenerateUniqueAssetPath(dir + "/" + baseName + "_" + index + ".asset");
        index++;
        AssetDatabase.CreateAsset(copy, assetPath);
        meshes[source] = copy;
        return copy;
    }

    private static Material SavedMaterial(Material source, Dictionary<Material, Material> materials, string dir, string baseName, ref int index)
    {
        if (materials.TryGetValue(source, out Material found)) return found;
        if (AssetDatabase.Contains(source))
        {
            materials[source] = source;
            return source;
        }

        Material copy = Object.Instantiate(source);
        copy.name = source.name;
        string assetPath = AssetDatabase.GenerateUniqueAssetPath(dir + "/" + baseName + "_mat_" + index + ".mat");
        index++;
        AssetDatabase.CreateAsset(copy, assetPath);
        materials[source] = copy;
        return copy;
    }
}
