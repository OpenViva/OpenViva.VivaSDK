using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static VivaFormat;

public class CharacterExporter : EditorWindow
{
    public GameObject prefabToExport;
    public string bundleName = "char";

    public bool showContent = true;
    public bool showAdvanced;
    public bool showChecks = true;
    public bool showBuild = true;
    public Vector2 scroll;

    public readonly struct CharacterEntry
    {
        public readonly GameObject GameObject;
        public readonly string Label;
        public CharacterEntry(GameObject gameObject, string label)
        {
            GameObject = gameObject;
            Label = label;
        }
    }

    public List<CharacterEntry> Characters { get; private set; } = new();
    public CharacterStats Stats { get; private set; } = new();

    private bool needsRefresh = true;


    [MenuItem("VivaSDK/Character Exporter")]
    public static void ShowWindow()
    {
        CharacterExporter window = GetWindow<CharacterExporter>("VivaSDK Character Exporter");
        window.minSize = new Vector2(440, 520);
    }

    #region Auto Selection
    private void OnEnable()
    {
        ObjectChangeEvents.changesPublished += OnObjectChanges;
        Undo.undoRedoPerformed += MarkDirty;
        AutoSelectSceneObject();
        MarkDirty();
    }
    private void OnDisable()
    {
        ObjectChangeEvents.changesPublished -= OnObjectChanges;
        Undo.undoRedoPerformed -= MarkDirty;
    }

    private void OnHierarchyChange() => MarkDirty();
    private void OnProjectChange() => MarkDirty();
    private void OnFocus() => MarkDirty();
    private void OnObjectChanges(ref ObjectChangeEventStream stream) => MarkDirty();

    public void MarkDirty()
    {
        needsRefresh = true;
        Repaint();
    }

    public void Select(GameObject target)
    {
        prefabToExport = target;
        bundleName = target != null ? target.name : "";

        GUIUtility.keyboardControl = 0;
        MarkDirty();
    }

    private void AutoSelectSceneObject()
    {
        GameObject selectedObject = Selection.activeGameObject;

        if (selectedObject != null && selectedObject.GetComponent<VivaDescriptor>() != null)
        {
            prefabToExport = selectedObject;
            bundleName = selectedObject.name;
        }
    }

    private void Refresh()
    {
        needsRefresh = false;
        Characters = FindCharactersInScene();

        if (prefabToExport == null && Characters.Count > 0)
        {
            prefabToExport = Characters[0].GameObject;
            bundleName = prefabToExport.name;
        }

        Stats = CharacterStats.Analyze(prefabToExport);
    }
    #endregion

    #region GUI
    private void OnGUI()
    {
        if (needsRefresh && Event.current.type == EventType.Layout)
        {
            Refresh();
        }

        CharacterExporterGUI.DrawExportWindow(this);
    }

    public void OnExportClicked()
    {
        if (ExportVivaCharacter())
        {
            IncrementVersion();
        }

        MarkDirty();
    }
    #endregion

    private bool ExportVivaCharacter()
    {
        if (prefabToExport == null)
        {
            Debug.LogError("[Viva Exporter] No object assigned.");
            return false;
        }

        if (string.IsNullOrEmpty(bundleName))
        {
            Debug.LogError("[Viva Exporter] Model name cannot be empty.");
            return false;
        }

        CharacterStats stats = CharacterStats.Analyze(prefabToExport);
        if (stats.Errors.Count > 0)
        {
            Debug.LogError("[Viva Exporter] Export aborted: " + string.Join(", ", stats.Errors));
            return false;
        }

        // Sanitize scripts before export
        if (!VivaScriptSanitizer.ValidateAllScripts(prefabToExport))
        {
            Debug.LogError("[Viva Exporter] Script sanitization failed. Export aborted.");
            return false;
        }

        // Unity lowercases assset bundle names so look for built file under that name
        string assetBundleName = bundleName.ToLowerInvariant();
        string tempPrefabPath = "Assets/__TempExportPrefab.prefab";
        string tempBuildPath = "TempBundleBuild";
        string exportFolder = "Assets/Character Exports";
        GameObject tempCopy = null;

        try
        {
            // 0. Warm up shaders
            Shader.WarmupAllShaders();

            // 1. Create an in-memory copy
            tempCopy = Instantiate(prefabToExport);
            tempCopy.name = prefabToExport.name + "_ExportCopy";

            // 2. If it's a prefab instance unpack only the copy
            if (PrefabUtility.IsPartOfPrefabInstance(tempCopy))
            {
                Debug.Log("[Viva Exporter] Unpacking prefab instance on temporary copy...");
                PrefabUtility.UnpackPrefabInstance(tempCopy, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction);
            }

            // 3. Collect character data
            VivaCharacterData characterData = new()
            {
                Version = VivaFormat.CurrentVersion,
                PrefabName = prefabToExport.name,
                ScriptCount = 0,
            };

            CollectCharacterData(tempCopy, characterData);

            // 4. Remove custom scripts from the copy (so they don't appear as Missing Scripts at runtime)
            RemoveCustomScripts(tempCopy);

            // 5. Save the clean copy as a prefab
            if (!PrefabUtility.SaveAsPrefabAsset(tempCopy, tempPrefabPath))
            {
                Debug.LogError("[Viva Exporter] Failed to save temp prefab with current changes!");
                return false;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Prepare export folders
            Directory.CreateDirectory(exportFolder);
            Directory.CreateDirectory(tempBuildPath);

            // Collect dependencies
            var allDependencies = new HashSet<string>(AssetDatabase.GetDependencies(tempPrefabPath, true)
                .Where(path => !string.IsNullOrEmpty(path) && !path.EndsWith(".cs")));

            AssetBundleBuild build = new()
            {
                assetBundleName = bundleName,
                assetNames = allDependencies.ToArray(),
            };

            var manifest = BuildPipeline.BuildAssetBundles(tempBuildPath, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression,
            EditorUserBuildSettings.activeBuildTarget);

            Debug.Log($"--- Build target: {EditorUserBuildSettings.activeBuildTarget}");

            string builtFilePath = Path.Combine(tempBuildPath, bundleName);
            string finalBundlePath = Path.Combine(exportFolder, bundleName + ".bundle");

            if (manifest == null || !File.Exists(builtFilePath))
            {
                Debug.LogError("[Viva Exporter] Export failed: .bundle file was not built!");
                return false;
            }

            File.Copy(builtFilePath, finalBundlePath, true);

            string json = JsonUtility.ToJson(characterData, true);
            byte[] characterDataBytes = System.Text.Encoding.UTF8.GetBytes(json);

            // Create .viva file
            string vivaFilePath = Path.Combine(exportFolder, bundleName + ".viva");
            CreateVivaFile(vivaFilePath, finalBundlePath, characterDataBytes, characterData.ScriptCount);

            AssetDatabase.Refresh();
            EditorUtility.RevealInFinder(vivaFilePath);
            Debug.Log($"[Viva Exporter] Exported to: {Path.GetFullPath(vivaFilePath)}");
            return true;
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            Debug.LogError("[Viva Exporter] Export failed, see the exception above!");
            return false;
        }
        finally
        {
            // Cleanup
            if (tempCopy != null)
            {
                DestroyImmediate(tempCopy);
            }

            if (File.Exists(tempPrefabPath))
            {
                AssetDatabase.DeleteAsset(tempPrefabPath);
            }

            if (Directory.Exists(tempBuildPath))
            {
                Directory.Delete(tempBuildPath, true);
            }
        }
    }

    #region Data Collection
    private void CollectCharacterData(GameObject character, VivaCharacterData data)
    {
        if (character.TryGetComponent<VivaDescriptor>(out var descriptor))
        {
            data.Info = new CharacterInfo
            {
                Name = descriptor.Name,
                AuthorName = descriptor.AuthorName,
                Version = descriptor.Version,
                HeadBonePath = VivaUtilities.GenerateGameObjectPath(descriptor.HeadBone.gameObject, character),
                PersonalityType = descriptor.PersonalityType,
                VoicePack = descriptor.VoicePack,
                Description = descriptor.Description,
                Tags = descriptor.Tags,
                CustomColor = descriptor.CustomColor,
                Aux1 = descriptor.Aux1,
                Aux2 = descriptor.Aux2,
                Aux3 = descriptor.Aux3,
                AuxString1 = descriptor.AuxString1,
                AuxString2 = descriptor.AuxString2,
                AuxString3 = descriptor.AuxString3,
            };

            data.CharacterName = data.Info.Name;

            data.ScriptCount++;
        }

        foreach (var pb in character.GetComponentsInChildren<VivaPhysicsBone>(true))
        {
            PhysicsBoneData boneData = new()
            {
                GameObjectPath = VivaUtilities.GenerateGameObjectPath(pb.gameObject, character),
                GameObjectName = pb.gameObjectName,
                // \/ Add Colliders below! \/
                Gravity = pb.gravity,
                Damping = pb.damping,
                DistanceCompression = pb.distanceCompression,
                StiffnessValue = pb.stiffnessValue,
                UseStiffnessCurve = pb.useStiffnessCurve,
                StiffnessCurveStart = pb.stiffnessCurveStart,
                StiffnessCurveEnd = pb.stiffnessCurveEnd,
                VelocityAttenuation = pb.velocityAttenuation,
                UseLimit = pb.useLimit,
                SpeedLimit = pb.speedLimit
            };

            // Add all recorded root bone paths if any
            if (pb.rootBones != null && pb.rootBones.Count > 0)
            {
                boneData.bonePaths = pb.bonePaths;
            }

            // Begin adding collider data if current cloth has any
            if (pb.colliders != null)
            {
                foreach (VivaCollider collider in pb.colliders)
                {
                    if (collider == null) continue;

                    ColliderData newCollider = new()
                    {
                        BonePath = VivaUtilities.GenerateGameObjectPath(collider.transform.gameObject, character),
                        ShapeType = collider.shapeType,
                        AxisDirection = collider.direction,
                        Length = collider.length,
                        Radius = collider.radius,
                        Center = collider.center
                    };

                    boneData.Colliders.Add(newCollider);
                }
            }

            data.PhysicsBones.Add(boneData);
            data.ScriptCount++;
        }

        // TODO: Add more components here
    }
    #endregion

    private void CreateVivaFile(string vivaFilePath, string bundlePath, byte[] characterDataBytes, int scriptCount)
    {
        byte[] bundleData = File.ReadAllBytes(bundlePath);

        using var stream = new FileStream(vivaFilePath, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);

        var header = new VivaHeader
        {
            VivaKey = VivaFormat.VivaBytes,
            Version = VivaFormat.CurrentVersion,
            BundleSize = bundleData.Length,
            CharacterDataSize = characterDataBytes.Length,
            ScriptCount = scriptCount,
            Checksum = VivaFormat.CalculateChecksum(bundleData)
        };

        VivaFormat.WriteHeader(writer, header);

        // Write character data
        writer.Write(characterDataBytes);

        // Write bundle data
        writer.Write(bundleData);
    }

    #region Helpers
    private void RemoveCustomScripts(GameObject root)
    {
        foreach (var component in root.GetComponentsInChildren<Component>(true))
        {
            if (component == null) continue;

            System.Type type = component.GetType();

            // Keep built in components
            if (type.Namespace == null || !type.Namespace.StartsWith("UnityEngine"))
            {
                if (VivaScriptSanitizer.IsScriptAllowed(type) ||
                    type == typeof(VivaDescriptor) ||
                    type == typeof(VivaPhysicsBone))
                {
                    DestroyImmediate(component);
                }
            }
        }
    }

    private static List<CharacterEntry> FindCharactersInScene()
    {
        var descriptors = Object.FindObjectsByType<VivaDescriptor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .OrderBy(d => d.gameObject.name)
            .ThenBy(d => d.transform.GetSiblingIndex());

        List<CharacterEntry> result = new();
        HashSet<string> usedLabels = new();

        foreach (var descriptor in descriptors)
        {
            string baseLabel = $"{descriptor.name} ({descriptor.gameObject.name})".Replace('/', '\u2215');
            string label = baseLabel;

            for (int i = 2; !usedLabels.Add(label); i++)
            {
                label = $"{baseLabel} #{i}";
            }

            result.Add(new CharacterEntry(descriptor.gameObject, label));
        }

        return result;
    }

    private void IncrementVersion()
    {
        if (!prefabToExport.TryGetComponent<VivaDescriptor>(out var descriptor))
        {
            return;
        }

        Undo.RecordObject(descriptor, "Increment Character Version");
        descriptor.IncrementVersion();
        EditorUtility.SetDirty(descriptor);
        PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);

        if (EditorUtility.IsPersistent(descriptor))
        {
            AssetDatabase.SaveAssets();
        }
    }
    #endregion
}