// This file was written or refactored with the assistance of AI coding tools
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MainPlanetCreator))]
public class MainPlanetCreatorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space(8f);

        MainPlanetCreator creator = (MainPlanetCreator)target;

        if (GUILayout.Button("Apply Reality Preset", GUILayout.Height(28f)))
        {
            Undo.RecordObject(creator, "Apply Reality Preset");
            creator.ApplyPreset();
            EditorUtility.SetDirty(creator);
        }

        if (GUILayout.Button("Build Planet", GUILayout.Height(32f)))
        {
            Undo.RegisterCompleteObjectUndo(creator.gameObject, "Build Planet");
            creator.Build();
            EditorUtility.SetDirty(creator);
        }

        EditorGUILayout.HelpBox(
            "Drag this onto a sphere and set that object's scale to 1. Use Radius for the size. Environment sets the colors. Apply Reality Preset fills gravity, spin, hills, and water. Build Planet creates the mesh. Save the scene after. You do not need Blender.",
            MessageType.Info);
    }
}
