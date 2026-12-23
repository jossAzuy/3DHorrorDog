using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEngine;

/// <summary>
/// Tools > Ruins > Convert Pack Materials To URP: the "Stylized World War 1 - Western front" pack ships Built-in
/// pipeline materials (pink in URP). Its Amplify "Dirt" materials (walls, props) switch to DogHorror/RuinsDirt (same
/// property names, so values are kept); Standard and particle materials go through URP's own material upgraders.
/// Safe to run again (already converted materials are skipped).
/// </summary>
public static class RuinsPackSetup
{
    public const string PackFolder = "Assets/Stylized World War 1 - Western front";

    [MenuItem("Tools/Ruins/Convert Pack Materials To URP")]
    public static void ConvertMaterials()
    {
        Shader dirt = Shader.Find("DogHorror/RuinsDirt");
        if (dirt == null)
        {
            Debug.LogError("[RuinsPackSetup] Shader DogHorror/RuinsDirt not found (Assets/Shaders/RuinsDirt.shader).");
            return;
        }

        var upgraders = new List<MaterialUpgrader>
        {
            new StandardUpgrader("Standard"),
            new StandardUpgrader("Standard (Specular setup)"),
            new ParticleUpgrader("Particles/Standard Unlit"),
            new ParticleUpgrader("Particles/Standard Surface"),
        };

        int toDirt = 0, upgraded = 0, skipped = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { PackFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null)
                continue;

            string shaderName = mat.shader.name;
            if (shaderName == "Dirt" || shaderName.StartsWith("Hidden/InternalErrorShader") && HasDirtProperties(mat))
            {
                Undo.RecordObject(mat, "Convert ruins material");
                mat.shader = dirt; // same property names: textures and values carry over
                EditorUtility.SetDirty(mat);
                toDirt++;
            }
            else if (shaderName.StartsWith("Universal Render Pipeline") || shaderName.StartsWith("DogHorror"))
            {
                skipped++;
            }
            else
            {
                MaterialUpgrader.Upgrade(mat, upgraders, MaterialUpgrader.UpgradeFlags.LogMessageWhenNoUpgraderFound);
                EditorUtility.SetDirty(mat);
                upgraded++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[RuinsPackSetup] Materials: {toDirt} -> DogHorror/RuinsDirt, {upgraded} upgraded to URP, {skipped} already URP.");
    }

    /// <summary>
    /// Enemies (Stalker) build their NavMesh at runtime from physics colliders, and in a build that can only read
    /// meshes imported with Read/Write. The pack's models aren't, so any pack prefab with a collider placed in a level
    /// would be missing from the NavMesh in a build. Costs a CPU copy of each mesh in memory.
    /// </summary>
    [MenuItem("Tools/Ruins/Make Pack Models Readable (runtime NavMesh)")]
    public static void MakeModelsReadable()
    {
        int changed = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { PackFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                    changed++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        Debug.Log($"[RuinsPackSetup] Read/Write turned on for {changed} model(s) in {PackFolder}.");
    }

    /// <summary>
    /// Removes the LOD groups from every prefab in the pack (user request: they make prototyping hard): only the most
    /// detailed version (LOD0, with its colliders) stays. Parts of nested prefabs are left to their own prefab, which
    /// is processed too, so presets and scene instances update through prefab propagation.
    /// </summary>
    [MenuItem("Tools/Ruins/Remove LODs From Pack Prefabs")]
    public static void RemoveLods()
    {
        int prefabs = 0, removed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PackFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int n = 0;
                foreach (LODGroup group in root.GetComponentsInChildren<LODGroup>(true))
                {
                    if (PrefabUtility.IsPartOfPrefabInstance(group)) continue; // nested: handled by its own prefab
                    n += StripGroup(group);
                }
                if (n > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    prefabs++;
                    removed += n;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[RuinsPackSetup] Removed LODs from {prefabs} prefab(s) ({removed} lower-LOD renderers).");
    }

    private static int StripGroup(LODGroup group)
    {
        LOD[] lods = group.GetLODs();
        var keep = new HashSet<Renderer>();
        if (lods.Length > 0)
            foreach (Renderer r in lods[0].renderers)
                if (r != null) keep.Add(r);
        int removed = 0;
        for (int i = 1; i < lods.Length; i++)
            foreach (Renderer r in lods[i].renderers)
            {
                if (r == null || keep.Contains(r)) continue;
                GameObject obj = r.gameObject;
                bool holdsLod0 = obj == group.gameObject;
                foreach (Renderer k in keep)
                    if (k != null && k.transform.IsChildOf(obj.transform)) holdsLod0 = true;
                if (PrefabUtility.IsPartOfPrefabInstance(obj)) continue;
                if (holdsLod0) Object.DestroyImmediate(r, true);
                else Object.DestroyImmediate(obj, true);
                removed++;
            }
        Object.DestroyImmediate(group, true);
        return removed + 1; // + the LOD group itself
    }

    private static bool HasDirtProperties(Material mat) => mat.HasProperty("_Overlay") && mat.HasProperty("_DirtAmount");
}
