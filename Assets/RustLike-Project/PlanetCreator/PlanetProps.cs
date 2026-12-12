// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Drops prefabs, or simple rocks and trees, on the real ground height.
/// Each one stands on the radial up. Aquatic props are the only ones allowed underwater.
/// </summary>
public static class PlanetProps
{
    public const string RootName = "Planet Props";

    private static Mesh rockMesh;
    private static Mesh treeMesh;
    private static Mesh bushMesh;
    private static Material rockMaterial;
    private static Material treeMaterial;
    private static Material bushMaterial;

    public static void Scatter(MainPlanetCreator creator, PlanetTerrainSettings settings, PlanetBiomeSettings[] biomes)
    {
        Transform old = creator.transform.Find(RootName);
        if (old != null)
        {
            if (Application.isPlaying) Object.Destroy(old.gameObject);
            else Object.DestroyImmediate(old.gameObject);
        }
        if (!creator.scatterProps || biomes == null) return;

        GameObject root = new GameObject(RootName);
        root.transform.SetParent(creator.transform, false);

        int budget = 280;
        for (int b = 0; b < biomes.Length; b++)
        {
            PlanetBiomeSettings biome = biomes[b];
            if (biome == null || biome.props == null) continue;
            for (int p = 0; p < biome.props.Length; p++)
            {
                PlanetPropRule rule = biome.props[p];
                if (rule == null || rule.count <= 0) continue;
                int placed = 0;
                int tries = rule.count * 6;
                for (int n = 0; n < tries && placed < rule.count && budget > 0; n++)
                {
                    Vector3 dir = Direction(creator.seed, b, p, n);
                    float height = PlanetTerrain.RadiusAt(dir, settings);
                    bool under = height < settings.SeaRadius;
                    if (under && !rule.aquatic) continue;

                    float slope = PlanetTerrain.SlopeDegrees(dir, settings);
                    float elevation = PlanetTerrain.Elevation(height, settings);
                    float latitude = PlanetTerrain.Latitude(dir, settings);
                    if (PlanetBiomeMath.Best(biomes, elevation, slope, latitude) != b) continue;

                    Vector3 localPos = dir * height;
                    Vector3 worldNormal = creator.transform.TransformDirection(dir);
                    Quaternion rot = Quaternion.FromToRotation(Vector3.up, worldNormal)
                        * Quaternion.AngleAxis(Hash01(creator.seed, n, 3) * 360f, Vector3.up);
                    float scale = Mathf.Lerp(rule.minScale, rule.maxScale, Hash01(creator.seed, n, 9)) * Mathf.Max(0.2f, settings.Radius / 50f);

                    GameObject prop = Make(rule, root.transform);
                    prop.transform.SetPositionAndRotation(creator.transform.TransformPoint(localPos), rot);
                    prop.transform.localScale = Vector3.one * scale;
                    placed++;
                    budget--;
                }
            }
        }
    }

    private static GameObject Make(PlanetPropRule rule, Transform parent)
    {
        if (rule.prefab != null)
        {
            GameObject copy = Object.Instantiate(rule.prefab, parent);
            copy.name = rule.prefab.name;
            return copy;
        }

        GameObject go = new GameObject(rule.shape.ToString());
        go.transform.SetParent(parent, false);
        MeshFilter filter = go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        filter.sharedMesh = MeshFor(rule.shape);
        renderer.sharedMaterial = MaterialFor(rule.shape);
        return go;
    }

    private static Material MaterialFor(PlanetPropShape shape)
    {
        if (shape == PlanetPropShape.Tree)
        {
            if (treeMaterial == null) treeMaterial = MakeMaterial("PlanetCreator Tree", new Color(0.15f, 0.40f, 0.16f));
            return treeMaterial;
        }
        if (shape == PlanetPropShape.Bush)
        {
            if (bushMaterial == null) bushMaterial = MakeMaterial("PlanetCreator Bush", new Color(0.22f, 0.48f, 0.18f));
            return bushMaterial;
        }
        if (rockMaterial == null) rockMaterial = MakeMaterial("PlanetCreator Rock", new Color(0.45f, 0.42f, 0.38f));
        return rockMaterial;
    }

    private static Material MakeMaterial(string materialName, Color color)
    {
        Shader shader = Shader.Find("RustLike/Planet Surface");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) return null;
        Material material = new Material(shader);
        material.name = materialName;
        material.color = color;
        return material;
    }

    private static Mesh MeshFor(PlanetPropShape shape)
    {
        if (shape == PlanetPropShape.Tree)
        {
            if (treeMesh == null) treeMesh = Tree();
            return treeMesh;
        }
        if (shape == PlanetPropShape.Bush)
        {
            if (bushMesh == null)
            {
                bushMesh = PlanetMeshBuilder.Shell(0.6f, 1);
                Lift(bushMesh, 0.6f);
                bushMesh.name = "PlanetCreator Bush";
            }
            return bushMesh;
        }
        if (rockMesh == null)
        {
            rockMesh = PlanetMeshBuilder.Shell(0.55f, 1);
            Lift(rockMesh, 0.28f);
            rockMesh.name = "PlanetCreator Rock";
        }
        return rockMesh;
    }

    private static void Lift(Mesh mesh, float lift)
    {
        Vector3[] vertices = mesh.vertices;
        for (int i = 0; i < vertices.Length; i++) vertices[i].y += lift;
        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    private static Mesh Tree()
    {
        Mesh canopy = PlanetMeshBuilder.Shell(0.7f, 1);
        Mesh trunk = PlanetMeshBuilder.Shell(0.18f, 0);
        CombineInstance[] parts = new CombineInstance[2];
        parts[0].mesh = trunk;
        parts[0].transform = Matrix4x4.TRS(new Vector3(0f, 0.7f, 0f), Quaternion.identity, new Vector3(1f, 4f, 1f));
        parts[1].mesh = canopy;
        parts[1].transform = Matrix4x4.TRS(new Vector3(0f, 2.1f, 0f), Quaternion.identity, Vector3.one);
        Mesh mesh = new Mesh();
        mesh.name = "PlanetCreator Tree";
        mesh.CombineMeshes(parts, true, true);
        if (Application.isPlaying)
        {
            Object.Destroy(trunk);
            Object.Destroy(canopy);
        }
        else
        {
            Object.DestroyImmediate(trunk);
            Object.DestroyImmediate(canopy);
        }
        return mesh;
    }

    private static Vector3 Direction(int seed, int biome, int rule, int index)
    {
        float y = 1f - (Hash01(seed, index, biome + 1) * 2f);
        float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
        float turns = index * 2.399963f + rule * 0.7f + seed * 0.01f;
        return new Vector3(Mathf.Cos(turns) * ring, y, Mathf.Sin(turns) * ring);
    }

    private static float Hash01(int a, int b, int c)
    {
        int n = a * 374761393 + b * 668265263 + c * 1440671771;
        n = (n ^ (n >> 13)) * 1274126177;
        return ((n & 0xFFFF) / (float)0xFFFF);
    }
}
