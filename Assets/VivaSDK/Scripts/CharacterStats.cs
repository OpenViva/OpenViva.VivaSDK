
using System.Collections.Generic;
using UnityEngine;

public enum CheckLevel
{
    Low,
    Medium,
    High,
}

public readonly struct StatCheck
{
    public readonly string Label;
    public readonly int Value;
    public readonly CheckLevel Level;
    public readonly string Tooltip;
    public StatCheck(string label, int value, int lowMax, int mediumMax)
    {
        Label = label;
        Value = value;
        Level = value <= lowMax ? CheckLevel.Low
            : value <= mediumMax ? CheckLevel.Medium
            : CheckLevel.High;
        Tooltip = $"Low: up to {lowMax:N0}\nMedium: up to {mediumMax:N0}\nHigh: above {mediumMax:N0}";
    }
}

public class CharacterStats
{
    public readonly List<string> Errors = new();
    public readonly List<string> Warnings = new();
    public readonly List<StatCheck> Stats = new();

    public static CharacterStats Analyze(GameObject root)
    {
        CharacterStats result = new();
        if (root == null) return result;

        if (!root.TryGetComponent<VivaDescriptor>(out VivaDescriptor descriptor))
        {
            result.Errors.Add("No VivaDescriptor on this object");
        }
        else if (descriptor.HeadBone == null)
        {
            result.Errors.Add("HeadBone is missing");
        }
        else if (!descriptor.HeadBone.IsChildOf(root.transform))
        {
            result.Errors.Add("HeadBone is not a part of this character");
        }

        long triangles = 0;
        int skinnedMeshes = 0;
        HashSet<Transform> bones = new();

        foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            skinnedMeshes++;
            triangles += CountTriangles(renderer.sharedMesh);

            foreach (var bone in renderer.bones)
            {
                if (bone != null)
                {
                    bones.Add(bone);
                }
            }
        }

        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            triangles += CountTriangles(filter.sharedMesh);
        }

        var physicsBones = root.GetComponentsInChildren<VivaPhysicsBone>(true);
        int emptySlots = 0;

        foreach (var physicsBone in physicsBones)
        {
            if (physicsBone.colliders == null)
            {
                continue;
            }

            foreach (VivaCollider collider in physicsBone.colliders)
            {
                if (collider == null)
                {
                    emptySlots++;
                }
            }
        }

        if (emptySlots > 0)
        {
            result.Warnings.Add($"{emptySlots} empty collider slot(s), these will be skipped");
        }

        int colliders = root.GetComponentsInChildren<VivaCollider>(true).Length;

        result.Stats.Add(new StatCheck("Triangles", (int)triangles, 32000, 70000));
        result.Stats.Add(new StatCheck("Skinned Meshes", skinnedMeshes, 2, 8));
        result.Stats.Add(new StatCheck("Bones", bones.Count, 150, 256));
        result.Stats.Add(new StatCheck("Physics Bones", physicsBones.Length, 8, 16));
        result.Stats.Add(new StatCheck("Physics Colliders", colliders, 8, 16));

        return result;
    }

    private static long CountTriangles(Mesh mesh)
    {
        if (mesh == null) return 0;

        long count = 0;
        for (int i = 0; i < mesh.subMeshCount; i++)
        {
            if (mesh.GetTopology(i) == MeshTopology.Triangles)
            {
                count += (long)mesh.GetIndexCount(i) / 3;
            }
        }

        return count;
    }
}
