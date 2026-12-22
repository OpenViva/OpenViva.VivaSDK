using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class CharacterExporterGUI : MonoBehaviour
{
    private const float ThumbnailSize = 160f;

    private static readonly Color Green = new Color32(80, 200, 80, 255);
    private static readonly Color Yellow = new Color32(220, 170, 40, 255);
    private static readonly Color Red = new Color32(230, 80, 70, 255);

    public static void DrawExportWindow(CharacterExporter exporter)
    {
        // Title
        GUILayout.Label("VivaSDK Character Exporter", EditorStyles.boldLabel);
        GUILayout.Label("Export your characters into a .viva file", EditorStyles.miniLabel);
        EditorGUILayout.Space(8);


        exporter.scroll = EditorGUILayout.BeginScrollView(exporter.scroll);

        DrawContentSection(exporter);
        EditorGUILayout.Space(8);
        DrawChecksSection(exporter);
        EditorGUILayout.Space(8);
        DrawBuildSection(exporter);

        EditorGUILayout.EndScrollView();
    }

    private static bool Header(bool open, string title)
    {
        return EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
    }

    private static VivaDescriptor GetDescriptor(CharacterExporter exporter)
    {
        GameObject target = exporter.prefabToExport;
        return target != null && target.TryGetComponent<VivaDescriptor>(out VivaDescriptor d) ? d : null;
    }

    #region 1. Content
    private static void DrawContentSection(CharacterExporter exporter)
    {
        exporter.showContent = Header(exporter.showContent, "1. Character Info");
        if (!exporter.showContent) return;

        VivaDescriptor descriptor = GetDescriptor(exporter);
        SerializedObject serialized = descriptor != null ? new SerializedObject(descriptor) : null;
        serialized?.Update();

        EditorGUILayout.BeginHorizontal();

        EditorGUILayout.BeginVertical();
        DrawCharacterSelection(exporter);

        bool matches = descriptor != null && descriptor == GetDescriptor(exporter);
        if (matches)
        {
            SerializedProperty name = serialized.FindProperty("Name");
            SerializedProperty author = serialized.FindProperty("AuthorName");

            EditorGUILayout.LabelField("Name");
            name.stringValue = EditorGUILayout.TextField(name.stringValue);

            EditorGUILayout.LabelField("Author Name");
            author.stringValue = EditorGUILayout.TextField(author.stringValue);

            EditorGUILayout.LabelField("Version", descriptor.Version.ToString());
        }

        EditorGUILayout.EndVertical();

        GUILayout.Space(8);
        DrawThumbnail(matches ? descriptor.Thumbnail : null, matches);

        EditorGUILayout.EndHorizontal();

        if (matches)
        {
            SerializedProperty description = serialized.FindProperty("Description");

            EditorGUILayout.LabelField("Description");
            GUIStyle wrapped = new(EditorStyles.textArea) { wordWrap = true };
            description.stringValue = EditorGUILayout.TextArea(description.stringValue, wrapped, GUILayout.MinHeight(60));

            DrawAdvanced(exporter, serialized);

            if (serialized.ApplyModifiedProperties())
            {
                exporter.MarkDirty();
            }
        }
    }

    private static void DrawCharacterSelection(CharacterExporter exporter)
    {
        List<CharacterExporter.CharacterEntry> characters = exporter.Characters;
        int current = characters.FindIndex(c => c.GameObject == exporter.prefabToExport);

        EditorGUILayout.LabelField("Selected Character");

        if (characters.Count == 0)
        {
            EditorGUILayout.LabelField("No characters found in the scene", EditorStyles.miniLabel);
        }
        else
        {
            string[] labels = characters.Select(c => c.Label).ToArray();
            int chosen = EditorGUILayout.Popup(current, labels);

            if (chosen != current && chosen >= 0)
            {
                exporter.Select(characters[chosen].GameObject);
                GUIUtility.ExitGUI();
            }
        }

        EditorGUILayout.LabelField("Custom Prefab (optional)", EditorStyles.miniLabel);
        GameObject custom = current < 0 ? exporter.prefabToExport : null;

        EditorGUI.BeginChangeCheck();
        custom = (GameObject)EditorGUILayout.ObjectField(custom, typeof(GameObject), true);
        if (EditorGUI.EndChangeCheck())
        {
            exporter.Select(custom);
            GUIUtility.ExitGUI();
        }
    }

    private static void DrawThumbnail(Texture2D thumbnail, bool enabled)
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(ThumbnailSize));

        Rect rect = GUILayoutUtility.GetRect(ThumbnailSize, ThumbnailSize,
            GUILayout.Width(ThumbnailSize), GUILayout.Height(ThumbnailSize));

        if (thumbnail != null)
        {
            GUI.DrawTexture(rect, thumbnail, ScaleMode.ScaleAndCrop);
        }
        else
        {
            GUIStyle centered = new(EditorStyles.helpBox) { alignment = TextAnchor.MiddleCenter };
            GUI.Box(rect, "No image", centered);
        }

        using (new EditorGUI.DisabledScope(!enabled))
        {
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Select\nImage", GUILayout.Height(36)))
            {
                Debug.Log("[Viva Exporter] Thumbnail not implemented!"); // TODO: Implement thumbnail
            }

            if (GUILayout.Button("Capture\nImage", GUILayout.Height(36)))
            {
                Debug.Log("[Viva Exporter] Thumbnail not implemented!");
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndVertical();
    }

    private static void DrawAdvanced(CharacterExporter exporter, SerializedObject serialized)
    {
        EditorGUI.indentLevel++;
        exporter.showAdvanced = EditorGUILayout.Foldout(exporter.showAdvanced, "Advanced", true);

        if (exporter.showAdvanced)
        {
            SerializedProperty voice = serialized.FindProperty("VoicePack");
            SerializedProperty personality = serialized.FindProperty("PersonalityType");
            SerializedProperty tags = serialized.FindProperty("Tags");
            SerializedProperty color = serialized.FindProperty("CustomColor");

            voice.enumValueIndex = (int)(VoicePack)EditorGUILayout.EnumPopup("Voice Pack", (VoicePack)voice.enumValueIndex);

            personality.intValue = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("Personality Type", "0 = default"), personality.intValue));

            tags.stringValue = EditorGUILayout.TextField(new GUIContent("Tags", "Comma-separated"), tags.stringValue);

            color.colorValue = EditorGUILayout.ColorField("Custom Color", color.colorValue);
        }

        EditorGUI.indentLevel--;
    }
    #endregion

    #region 2. Checks
    private static void DrawChecksSection(CharacterExporter exporter)
    {
        CharacterStats stats = exporter.Stats;
        int errors = stats.Errors.Count;
        string suffix = errors > 0 ? $" ({errors} error {(errors == 1 ? "" : "s")})" : "";

        exporter.showChecks = Header(exporter.showChecks, "2. Requirements and Checks" + suffix);
        if (!exporter.showChecks) return;

        if (exporter.prefabToExport == null)
        {
            EditorGUILayout.HelpBox("Select a character to show the ckecks.", MessageType.Info);
            return;
        }

        foreach (var error in stats.Errors)
        {
            EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        foreach (var warning in stats.Warnings)
        {
            EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }

        DrawHeadBone(exporter);

        foreach (StatCheck check in stats.Stats)
        {
            Color color = check.Level == CheckLevel.Low ? Green
                : check.Level == CheckLevel.Medium ? Yellow
                : Red;

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            GUILayout.Label("\u25CF", Colored(color), GUILayout.Width(16));
            GUILayout.Label(new GUIContent(check.Label, check.Tooltip), GUILayout.Width(130));
            GUILayout.FlexibleSpace();
            GUILayout.Label(check.Value.ToString("N0"));
            GUILayout.Label(check.Level.ToString(), Colored(color), GUILayout.Width(60));
            EditorGUILayout.EndHorizontal();
        }
    }

    private static void DrawHeadBone(CharacterExporter exporter)
    {
        VivaDescriptor descriptor = GetDescriptor(exporter);
        if (descriptor == null) return;

        SerializedObject serialized = new(descriptor);
        SerializedProperty headBone = serialized.FindProperty("HeadBone");

        headBone.objectReferenceValue = EditorGUILayout.ObjectField("Head Bone", headBone.objectReferenceValue, typeof(Transform), true);

        if (serialized.ApplyModifiedProperties())
        {
            exporter.MarkDirty();
        }
    }
    #endregion

    #region 3. Build
    private static void DrawBuildSection(CharacterExporter exporter)
    {
        exporter.showBuild = Header(exporter.showBuild, "3. Build");
        if (!exporter.showBuild) return;

        exporter.bundleName = EditorGUILayout.TextField("Bundle Name", exporter.bundleName);

        string blocker = GetBuildBlocker(exporter);
        if (blocker != null)
        {
            EditorGUILayout.HelpBox(blocker, MessageType.Info);
        }

        bool sharedName = exporter.Characters.Any(c =>
            c.GameObject != null
            && c.GameObject != exporter.prefabToExport
            && string.Equals(c.GameObject.name, exporter.bundleName, System.StringComparison.OrdinalIgnoreCase));

        if (sharedName)
        {
            EditorGUILayout.HelpBox("Another scene character has this name. Use different bundle names "
                + "so one export does not overwrite the other!", MessageType.Warning);
        }

        using(new EditorGUI.DisabledScope(blocker != null))
        {
            GUIStyle buildButton = new(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };

            if (GUILayout.Button("Build", buildButton, GUILayout.Height(64)))
            {
                EditorApplication.delayCall += exporter.OnExportClicked;
            }
        }
    }
    #endregion

    #region Helpers
    private static GUIStyle Colored(Color color)
    {
        GUIStyle style = new(EditorStyles.boldLabel);
        style.normal.textColor = color;
        style.hover.textColor = color;
        return style;
    }

    private static string GetBuildBlocker(CharacterExporter exporter)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return "Exit Play Mode to build.";
        }
        if (exporter.prefabToExport == null)
        {
            return "Select a character to build.";
        }
        if (exporter.Stats.Errors.Count > 0)
        {
            return "Fix the errors above to build.";
        }
        if (string.IsNullOrWhiteSpace(exporter.bundleName))
        {
            return "Enter a bundle name.";
        }

        if (exporter.bundleName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 
            || exporter.bundleName.IndexOfAny(new[] { '/', '\\' }) >= 0)
        {
            return "The bundle name contains characters that are not allowed in file names.";
        }

        return null;
    }
    #endregion
}
