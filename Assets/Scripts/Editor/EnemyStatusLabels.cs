using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > Enemies > Toggle Status Labels: turns the status label (ASLEEP / PATROL / CHASE...) above every
/// enemy in the open scene on or off at once (Stalker.showStatusLabel). Works in Play mode too (not saved then).</summary>
public static class EnemyStatusLabels
{
    [MenuItem("Tools/Enemies/Toggle Status Labels")]
    private static void Toggle()
    {
        Stalker[] all = Object.FindObjectsByType<Stalker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (all.Length == 0)
        {
            Debug.Log("[EnemyStatusLabels] No enemies in the open scene.");
            return;
        }
        bool show = !all[0].showStatusLabel;
        foreach (Stalker s in all)
        {
            Undo.RecordObject(s, "Toggle Status Labels");
            s.showStatusLabel = show;
            if (PrefabUtility.IsPartOfPrefabInstance(s))
                PrefabUtility.RecordPrefabInstancePropertyModifications(s);
        }
        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[EnemyStatusLabels] Status labels {(show ? "on" : "off")} for {all.Length} enemies.");
    }
}
