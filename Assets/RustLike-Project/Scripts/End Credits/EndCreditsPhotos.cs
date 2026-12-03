using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// List of the screenshots shown during the end credits (End Credits folder).
///
///  - The asset lives at EndCredits/Resources/EndCreditsPhotos.asset so it is always in a build.
///  - You never edit it by hand: the editor helper (EndCredits/Editor/EndCreditsPhotoImporter.cs) refills it
///    with every .png / .jpg / .jpeg inside the EndCredits folder whenever one is added, changed or deleted.
///  - Because the asset references the pictures, Unity puts them in the build too (a loose picture in a
///    Scripts folder would otherwise be left out).
///
/// Photos are shown in file-name order (CreditShot_01, CreditShot_02, ...).
/// </summary>
[CreateAssetMenu(fileName = "EndCreditsPhotos", menuName = "RustLike/End Credits Photos")]
public class EndCreditsPhotos : ScriptableObject
{
    /// <summary>Resources path of the catalog asset (EndCredits/Resources/EndCreditsPhotos.asset).</summary>
    public const string ResourcePath = "EndCreditsPhotos";
    /// <summary>Optional extra folder: anything in EndCredits/Resources/CreditPhotos is picked up as well.</summary>
    public const string ExtraFolder = "CreditPhotos";

    [Tooltip("Filled automatically by the editor helper. Every picture in the EndCredits folder, sorted by file name.")]
    public List<Texture2D> photos = new List<Texture2D>();

    /// <summary>
    /// Every credits photo the game can find (catalog + EndCredits/Resources/CreditPhotos), no duplicates,
    /// sorted by file name.
    /// </summary>
    public static List<Texture2D> LoadAll()
    {
        List<Texture2D> found = new List<Texture2D>();
        HashSet<Texture2D> seen = new HashSet<Texture2D>();

        EndCreditsPhotos catalog = Resources.Load<EndCreditsPhotos>(ResourcePath);
        if (catalog != null && catalog.photos != null)
            foreach (Texture2D t in catalog.photos)
                if (t != null && seen.Add(t)) found.Add(t);

        Texture2D[] extra = Resources.LoadAll<Texture2D>(ExtraFolder);
        if (extra != null)
            foreach (Texture2D t in extra)
                if (t != null && seen.Add(t)) found.Add(t);

        found.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
        if (found.Count == 0)
            Debug.Log("EndCredits: no credit photos found (EndCredits/Resources/EndCreditsPhotos.asset is empty or missing). " +
                      "The credits still play, just without pictures.");
        return found;
    }
}
