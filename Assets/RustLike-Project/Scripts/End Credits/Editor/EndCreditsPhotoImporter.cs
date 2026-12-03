using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only helper for the End Credits photos. Nothing to set up.
///
///  - Any .png / .jpg / .jpeg you put in the EndCredits folder (or a subfolder, except Editor) is imported as a
///    Sprite (2D and UI), full rect, no mipmaps.
///  - It keeps EndCredits/Resources/EndCreditsPhotos.asset listing every one of those pictures (sorted by file
///    name). That list is what makes Unity include the pictures in a build, and what the credits read at runtime.
///  - Runs when Unity loads/compiles and whenever a picture in the folder is added, changed, moved or deleted.
///    You can also run it by hand: Tools > RustLike > Refresh End Credits Photos.
/// </summary>
[InitializeOnLoad]
public class EndCreditsPhotoImporter : AssetPostprocessor
{
    private const string CatalogName = "EndCreditsPhotos.asset";
    private static bool queued;

    static EndCreditsPhotoImporter()
    {
        Queue();
    }

    [MenuItem("Tools/RustLike/Refresh End Credits Photos")]
    private static void RefreshMenu() => RefreshCatalog(true);

    // ------------------------------------------------------------------ import settings

    private void OnPreprocessTexture()
    {
        if (!IsCreditsPhoto(assetPath)) return;
        TextureImporter importer = (TextureImporter)assetImporter;

        // Only touch pictures that aren't set up yet, so your own tweaks (e.g. Max Size) are kept on re-import.
        if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteGenerateFallbackPhysicsShape = false;
        importer.SetTextureSettings(settings);
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Compressed;
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (Touches(imported) || Touches(deleted) || Touches(moved) || Touches(movedFrom)) Queue();
    }

    private static bool Touches(string[] paths)
    {
        foreach (string p in paths)
            if (IsCreditsPhoto(p)) return true;
        return false;
    }

    private static void Queue()
    {
        if (queued) return;
        queued = true;
        EditorApplication.delayCall += () =>
        {
            queued = false;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Queue(); return; }
            RefreshCatalog(false);
        };
    }

    // ------------------------------------------------------------------ catalog

    /// <summary>Rebuild EndCredits/Resources/EndCreditsPhotos.asset from the pictures in the folder.</summary>
    public static void RefreshCatalog(bool log)
    {
        string folder = FindFolder();
        if (folder == null) return; // folder not imported yet

        List<Texture2D> found = new List<Texture2D>();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsCreditsPhoto(path)) continue;
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null && !found.Contains(tex)) found.Add(tex);
        }
        found.Sort((a, b) => string.Compare(Path.GetFileName(AssetDatabase.GetAssetPath(a)),
                                            Path.GetFileName(AssetDatabase.GetAssetPath(b)),
                                            System.StringComparison.OrdinalIgnoreCase));

        string resources = folder + "/Resources";
        if (!AssetDatabase.IsValidFolder(resources)) AssetDatabase.CreateFolder(folder, "Resources");
        string catalogPath = resources + "/" + CatalogName;
        EndCreditsPhotos catalog = AssetDatabase.LoadAssetAtPath<EndCreditsPhotos>(catalogPath);
        bool created = false;
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<EndCreditsPhotos>();
            AssetDatabase.CreateAsset(catalog, catalogPath);
            created = true;
        }

        bool same = !created && catalog.photos != null && catalog.photos.Count == found.Count;
        if (same)
            for (int i = 0; i < found.Count; i++)
                if (catalog.photos[i] != found[i]) { same = false; break; }

        if (!same)
        {
            catalog.photos = found;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }
        if (log || !same)
            Debug.Log($"EndCredits: {found.Count} credit photo(s) listed in {catalogPath}.", catalog);
    }

    // The folder that holds EndCreditsDirector.cs (normally Assets/RustLike-Project/Scripts/EndCredits).
    private static string FindFolder()
    {
        foreach (string guid in AssetDatabase.FindAssets("EndCreditsDirector t:MonoScript"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileName(path) == "EndCreditsDirector.cs") return Path.GetDirectoryName(path).Replace('\\', '/');
        }
        return null;
    }

    // A picture somewhere inside an "EndCredits" folder, but not in its Editor folder.
    private static bool IsCreditsPhoto(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        path = path.Replace('\\', '/');
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") return false;
        int i = path.IndexOf("/EndCredits/", System.StringComparison.Ordinal);
        if (i < 0) return false;
        string rest = path.Substring(i + "/EndCredits/".Length);
        return !rest.StartsWith("Editor/") && !rest.Contains("/Editor/");
    }
}
