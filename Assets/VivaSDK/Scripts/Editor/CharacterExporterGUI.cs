using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class CharacterExporterGUI : MonoBehaviour
{
    public static void DrawExportWindow(CharacterExporter exporter)
    {
        // Title
        GUILayout.Label("VivaSDK Character Exporter", EditorStyles.boldLabel);
        GUILayout.Label("Export your characters into a .viva file", EditorStyles.miniLabel);
        EditorGUILayout.Space(8);

        // Char List
        EditorGUILayout.HelpBox("Auto-detects active characters with VivaDescriptor in the scene. \n"
            + "Click a character to select it, or use a custom one below.",
            MessageType.Info);

        DrawCharacterList(exporter);

        EditorGUILayout.Space(8);

        // Manual Override Section
        EditorGUILayout.LabelField("Override (optional)", EditorStyles.miniBoldLabel);
        exporter.prefabToExport = (GameObject)EditorGUILayout.ObjectField(
            "Custom Prefab", exporter.prefabToExport, typeof(GameObject), true);
        exporter.bundleName = EditorGUILayout.TextField("Bundle Name", exporter.bundleName);

        EditorGUILayout.Space(4);

        // Export Button
        GUI.enabled = exporter.prefabToExport != null && !string.IsNullOrEmpty(exporter.bundleName);

        GUIContent content = new("Export", "Export the selected character to a .viva file.");
        if (GUILayout.Button(content, EditorStyles.toolbarButton, GUILayout.Height(36)))
        {
            exporter.OnExportClicked();
        }

        GUI.enabled = true;
    }

    private static void DrawCharacterList(CharacterExporter exporter)
    {
        List<(GameObject go, VivaDescriptor descriptor)> characters = FindCharactersInScene();

        if (characters.Count == 0)
        {
            EditorGUILayout.LabelField("No characters with VivaDescriptor found in the scene!", EditorStyles.miniLabel);
            return;
        }

        GUILayout.Label("Scene Characters", EditorStyles.miniBoldLabel);

        foreach (var character in characters)
        {
            GameObject go = character.go;
            VivaDescriptor descriptor = character.descriptor;
            bool isHeadSet = descriptor.HeadBone != null;

            bool isCurrentSelection = exporter.prefabToExport == go;

            if (!isCurrentSelection && exporter.prefabToExport == null && characters.IndexOf(character) == 0)
            {
                exporter.prefabToExport = go;
                exporter.bundleName = go.name;
                isCurrentSelection = true;
            }

            Rect rowRect = EditorGUILayout.BeginHorizontal(
                isCurrentSelection
                ? new GUIStyle(EditorStyles.toolbar) { padding = new RectOffset(6, 6, 3, 3) }
                : EditorStyles.toolbar);

            if (isCurrentSelection)
            {
                EditorGUI.DrawRect(rowRect, new Color(0.15f, 0.4f, 0.8f, .25f));
            }

            GUILayout.BeginHorizontal();
            {
                // Head bone status dot
                string dotText = "\u25CF";
                Color dotColor = isHeadSet 
                    ? new Color32(80, 220, 80, 255) 
                    : new Color32(220, 160, 40, 255);

                GUIContent dotContent = new(dotText, $"HeadBone: {(isHeadSet ? "OK" : "MISSING")}");
                GUILayout.Label(dotContent, 
                    new GUIStyle(EditorStyles.label) 
                    { 
                        fontSize = 10, 
                        normal = new GUIStyleState() { textColor = dotColor } 
                    }, GUILayout.Width(16));

                if (isCurrentSelection)
                {
                    GUILayout.Label("[->]", EditorStyles.boldLabel);
                }

                // Char name
                string label = $"{descriptor.Name} ({go.name})";
                string tooltip = $"Author: {descriptor.AuthorName}\nVersion: {descriptor.Version}";
                if (GUILayout.Button(new GUIContent(label, tooltip), EditorStyles.label))
                {
                    exporter.prefabToExport = go;
                    exporter.bundleName = go.name;
                }

                GUILayout.FlexibleSpace();

                // Quick Export button
                if (GUILayout.Button("\u21E9 Export", EditorStyles.miniButton, GUILayout.Width(80)))
                {
                    exporter.prefabToExport = go;
                    exporter.bundleName = go.name;
                    exporter.OnExportClicked();
                }
            }

            GUILayout.EndHorizontal();

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(2);
        }
    }

    private static List<(GameObject go, VivaDescriptor descriptor)> FindCharactersInScene()
    {
        VivaDescriptor[] descriptors = Object.FindObjectsByType<VivaDescriptor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        List<(GameObject, VivaDescriptor)> result = new();
        foreach (var d in descriptors)
        {
            if (d.gameObject.activeInHierarchy)
            {
                result.Add((d.gameObject, d));
            }
        }
        return result;
    }
}
