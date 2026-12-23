using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Inspector for RuinedWall (rebuilds when a setting changes, Regenerate / New Seed buttons, undo/redo aware) and the
/// Tools > Ruins menus:
/// - Create Wall Kit: measures the WW1 pack's straight broken walls and rubble into Assets/Ruins/RuinedWallKit_WW1.
/// - New Ruined Wall: places a wall at the Scene view's focus point.
/// - Convert Selected Greybox Walls: every "Wall" group (rows of "Piece" boxes, from the greybox builders) under the
///   selection becomes a RuinedWall on the same line, with the same gaps and height range; the greybox group is
///   switched off (not deleted). Restore Selected Greybox Walls undoes it.
/// </summary>
[CustomEditor(typeof(RuinedWall)), CanEditMultipleObjects]
public class RuinedWallEditor : Editor
{
    private const string KitPath = "Assets/Ruins/RuinedWallKit_WW1.asset";
    private const string BuildingsFolder = RuinsPackSetup.PackFolder + "/Prefabs/Buildings/";

    // Straight segments (no corner, no cross wall). 05 has a doorway: weight 0 (see RuinedWallKit.Piece.weight).
    private static readonly (string name, float weight)[] KitPieces =
    {
        ("Bld_House_Destroyed_04", 1f), ("Bld_House_Destroyed_06", 1f), ("Bld_House_Destroyed_Shard_01", 0.6f),
        ("Bld_House_Destroyed_Shard_02", 0.25f), ("Bld_House_Destroyed_05", 0f),
    };
    private static readonly string[] KitRubble =
    {
        "Bld_Rubble_01", "Bld_Destroyed_House_Wood_01", "Bld_Destroyed_House_Wood_02", "Bld_Destroyed_House_Wood_03",
        "Bld_Destroyed_House_Wood_04", "Bld_Destroyed_House_Wood_05",
    };

    static RuinedWallEditor()
    {
        Undo.undoRedoPerformed += RegenerateOutOfDate;
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawDefaultInspector();
        bool changed = EditorGUI.EndChangeCheck();
        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Regenerate"))
                changed = true;
            if (GUILayout.Button("New Seed"))
            {
                foreach (Object t in targets)
                {
                    var wall = (RuinedWall)t;
                    Undo.RecordObject(wall, "New Seed");
                    wall.seed = Random.Range(1, 100000);
                }
                changed = true;
            }
            if (GUILayout.Button("Clear"))
                foreach (Object t in targets)
                    ((RuinedWall)t).Clear();
        }
        var first = (RuinedWall)target;
        if (first.kit != null && first.height > first.MaxReachableHeight + 0.01f)
            EditorGUILayout.HelpBox($"The tallest segment reaches {first.MaxReachableHeight:F1} m at Max Piece Scale " +
                $"{first.maxPieceScale:F2}: raise Max Piece Scale for a taller wall.", MessageType.Info);
        if (((RuinedWall)target).kit == null)
            EditorGUILayout.HelpBox("No kit: Tools > Ruins > Create Wall Kit, then assign it.", MessageType.Warning);

        if (changed)
            foreach (Object t in targets)
                Regenerate((RuinedWall)t);
    }

    private static void Regenerate(RuinedWall wall)
    {
        if (wall == null || EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        wall.Generate();
        EditorUtility.SetDirty(wall);
        EditorSceneManager.MarkSceneDirty(wall.gameObject.scene);
    }

    private static void RegenerateOutOfDate()
    {
        foreach (RuinedWall wall in Object.FindObjectsByType<RuinedWall>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (wall.IsOutOfDate)
                Regenerate(wall);
    }

    // ==================================================================
    // MENUS
    // ==================================================================
    [MenuItem("Tools/Ruins/Create Wall Kit")]
    public static RuinedWallKit CreateKit()
    {
        var kit = AssetDatabase.LoadAssetAtPath<RuinedWallKit>(KitPath);
        bool isNew = kit == null;
        if (isNew)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Ruins"))
                AssetDatabase.CreateFolder("Assets", "Ruins");
            kit = ScriptableObject.CreateInstance<RuinedWallKit>();
        }

        kit.pieces.Clear();
        foreach (var (name, weight) in KitPieces)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildingsFolder + name + ".prefab");
            if (prefab == null) { Debug.LogWarning($"[Ruins] {name} not found in {BuildingsFolder}"); continue; }
            if (!Measure(prefab, out float xMin, out float width, out float centerZ, out float height)) continue;
            kit.pieces.Add(new RuinedWallKit.Piece
            {
                prefab = prefab, weight = weight, xMin = xMin, width = width, wallCenterZ = centerZ, height = height,
            });
        }
        kit.rubble.Clear();
        foreach (string name in KitRubble)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildingsFolder + name + ".prefab");
            if (prefab != null) kit.rubble.Add(prefab);
        }

        // Enemies build their NavMesh at runtime from colliders: a build can only read meshes marked Read/Write.
        foreach (var p in kit.pieces) MakeReadable(p.prefab);

        if (isNew) AssetDatabase.CreateAsset(kit, KitPath);
        EditorUtility.SetDirty(kit);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Ruins] Wall kit {KitPath}: {kit.pieces.Count} segments, {kit.rubble.Count} rubble pieces.");
        return kit;
    }

    private static void MakeReadable(GameObject prefab)
    {
        var paths = new HashSet<string>();
        foreach (MeshFilter f in prefab.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh != null) paths.Add(AssetDatabase.GetAssetPath(f.sharedMesh));
        foreach (string path in paths)
            if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
    }

    /// <summary>Measures the segment's wall mesh (most detailed LOD, without the floor planks) in prefab space.</summary>
    private static bool Measure(GameObject prefab, out float xMin, out float width, out float centerZ, out float height)
    {
        xMin = width = centerZ = height = 0f;
        MeshFilter main = null;
        foreach (MeshFilter f in prefab.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh != null && f.name.EndsWith("LOD0") && !f.name.Contains("Plank"))
                main = f;
        if (main == null) { Debug.LogWarning($"[Ruins] {prefab.name}: no LOD0 wall mesh."); return false; }

        Matrix4x4 m = prefab.transform.worldToLocalMatrix * main.transform.localToWorldMatrix;
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, y1 = float.MinValue;
        foreach (Vector3 v in main.sharedMesh.vertices)
        {
            Vector3 p = m.MultiplyPoint3x4(v);
            x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
            if (p.y > 0.3f) { z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); } // the slab, not the foundation
        }
        xMin = x0; width = x1 - x0; height = y1; centerZ = z0 <= z1 ? (z0 + z1) * 0.5f : 0f;
        return true;
    }

    private static RuinedWallKit FindOrCreateKit() => AssetDatabase.LoadAssetAtPath<RuinedWallKit>(KitPath) ?? CreateKit();

    [MenuItem("Tools/Ruins/New Ruined Wall")]
    private static void NewWall()
    {
        Vector3 at = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        if (Physics.Raycast(at + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            at = hit.point;
        var go = new GameObject("RuinedWall");
        Undo.RegisterCreatedObjectUndo(go, "New Ruined Wall");
        go.transform.position = at;
        var wall = go.AddComponent<RuinedWall>();
        wall.kit = FindOrCreateKit();
        wall.seed = Random.Range(1, 100000);
        wall.Generate();
        Selection.activeGameObject = go;
    }

    [MenuItem("Tools/Ruins/Convert Selected Greybox Walls")]
    private static void ConvertSelected()
    {
        RuinedWallKit kit = FindOrCreateKit();
        int converted = 0;
        foreach (Transform group in GreyboxWallsInSelection(includeInactive: false))
        {
            RuinedWall wall = ConvertGreyboxWall(group, kit);
            if (wall != null) converted++;
        }
        Debug.Log($"[Ruins] Converted {converted} greybox wall(s). The greybox groups are switched off (Restore Selected Greybox Walls brings them back).");
    }

    [MenuItem("Tools/Ruins/Restore Selected Greybox Walls")]
    private static void RestoreSelected()
    {
        int restored = 0;
        foreach (Transform group in GreyboxWallsInSelection(includeInactive: true))
        {
            Transform ruined = group.parent != null ? group.parent.Find(group.name + "_Ruined") : null;
            if (ruined == null) continue;
            Undo.DestroyObjectImmediate(ruined.gameObject);
            Undo.RecordObject(group.gameObject, "Restore Greybox Wall");
            group.gameObject.SetActive(true);
            restored++;
        }
        Debug.Log($"[Ruins] Restored {restored} greybox wall(s).");
    }

    /// <summary>
    /// Reads a greybox "Wall" group (boxes named "Piece" on one line, gaps between them) and puts a RuinedWall on the
    /// same line, with the same gaps and height range. Returns null if the group isn't a straight row of pieces.
    /// </summary>
    public static RuinedWall ConvertGreyboxWall(Transform group, RuinedWallKit kit)
    {
        var pieces = new List<Transform>();
        foreach (Transform c in group)
            if (c.name == "Piece") pieces.Add(c);
        if (pieces.Count == 0) return null;

        Vector3 axis = pieces[0].forward;
        Vector3 origin = pieces[0].position;
        var spans = new List<Vector2>();
        float minH = float.MaxValue, maxH = 0f, ground = float.MaxValue, thickness = 0f;
        foreach (Transform p in pieces)
        {
            if (Vector3.Angle(p.forward, axis) > 1f && Vector3.Angle(p.forward, -axis) > 1f)
            {
                Debug.LogWarning($"[Ruins] {group.name} under {group.parent?.name}: pieces aren't on one line, skipped.", group);
                return null;
            }
            float s = Vector3.Dot(p.position - origin, axis), half = p.lossyScale.z * 0.5f;
            spans.Add(new Vector2(s - half, s + half));
            minH = Mathf.Min(minH, p.lossyScale.y);
            maxH = Mathf.Max(maxH, p.lossyScale.y);
            ground = Mathf.Min(ground, p.position.y - p.lossyScale.y * 0.5f);
            thickness = Mathf.Max(thickness, p.lossyScale.x);
        }
        spans.Sort((a, b) => a.x.CompareTo(b.x));
        float start = spans[0].x, end = spans[0].y;
        var openings = new List<RuinedWall.Opening>();
        for (int i = 1; i < spans.Count; i++)
        {
            if (spans[i].x > end + 0.05f)
                openings.Add(new RuinedWall.Opening { center = (end + spans[i].x) * 0.5f - start, width = spans[i].x - end });
            end = Mathf.Max(end, spans[i].y);
        }

        var go = new GameObject(group.name + "_Ruined");
        Undo.RegisterCreatedObjectUndo(go, "Convert Greybox Wall");
        go.layer = group.gameObject.layer;
        go.transform.SetParent(group.parent, false);
        Vector3 a = origin + axis * start;
        go.transform.SetPositionAndRotation(new Vector3(a.x, ground, a.z), Quaternion.LookRotation(axis, Vector3.up));
        go.transform.SetSiblingIndex(group.GetSiblingIndex() + 1);

        var wall = go.AddComponent<RuinedWall>();
        wall.kit = kit;
        wall.length = end - start;
        wall.height = maxH;
        wall.heightVariation = Mathf.Clamp01(1f - minH / Mathf.Max(0.1f, maxH));
        wall.openings = openings;
        wall.coreThickness = Mathf.Max(0.1f, thickness);
        // Low greybox walls were meant to be low: the core never makes the wall taller than its lowest piece was.
        wall.solidCoreHeight = Mathf.Min(wall.solidCoreHeight, minH);
        wall.seed = Mathf.Abs((group.parent != null ? group.parent.name.GetHashCode() : 0) * 31 + group.GetSiblingIndex()) % 100000 + 1;
        wall.Generate();

        Undo.RecordObject(group.gameObject, "Convert Greybox Wall");
        group.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(go.scene);
        return wall;
    }

    private static IEnumerable<Transform> GreyboxWallsInSelection(bool includeInactive)
    {
        var seen = new HashSet<Transform>();
        foreach (GameObject sel in Selection.gameObjects)
            foreach (Transform t in sel.GetComponentsInChildren<Transform>(includeInactive))
                if (t.name == "Wall" && t.Find("Piece") != null && seen.Add(t))
                    yield return t;
    }
}
