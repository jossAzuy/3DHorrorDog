using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Combat Zone Greybox > Add Hiding Spots: (re)creates the "HidingSpots" group in the open combat zone scene.
/// Separate from the level builder so it doesn't wipe the mechanics set up on the scene.
///
/// - Wounded soldier's building (north-east ruin): a desk and an open crate in each room, plus the van wreck by the
///   west door and the truck wreck south of it (hide under them).
/// - Elsewhere: the street and cross-street wrecks, a desk in the west ruin.
/// Desks and crates are blue (greybox convention: blue = hiding spot); wrecks keep their look.
/// After building it checks that no new prop overlaps the level and that every exit point is free.
/// </summary>
public static class CombatZoneHidingSpots
{
    private const string RootName = "HidingSpots";
    private const string MaterialPath = "Assets/Greybox/CombatZone/CZ_HidingSpot.mat";

    private static Material _blue;
    private static readonly List<GameObject> _props = new List<GameObject>();
    private static readonly List<HidingSpot> _spots = new List<HidingSpot>();

    [MenuItem("Tools/Combat Zone Greybox/Add Hiding Spots")]
    private static void AddFromMenu()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[CombatZoneHidingSpots] Exit Play mode first.");
            return;
        }
        Debug.Log(Build());
    }

    /// <summary>Builds the spots in the open scene and returns a report (also used from scripts).</summary>
    public static string Build()
    {
        GameObject old = GameObject.Find(RootName);
        if (old != null)
            Undo.DestroyObjectImmediate(old);

        _blue = GetBlueMaterial();
        _props.Clear();
        _spots.Clear();

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Add Hiding Spots");
        Transform r = root.transform;

        // ---- Wounded soldier's building (x 30..46, z 27..42; inner wall at x 37, west door at z ~34) ----
        Desk(r, "Desk_SoldierRoom", new Vector3(44.2f, 0f, 32.2f), -90f);   // east room, faces the body and the door
        Crate(r, "Crate_SoldierRoom", new Vector3(38.6f, 0f, 40.3f), 180f); // east room, by the back patrol point
        Desk(r, "Desk_FrontRoom", new Vector3(33.5f, 0f, 29.2f), 0f);       // west room
        Crate(r, "Crate_FrontRoom", new Vector3(31.4f, 0f, 36.8f), 90f);    // west room, next to the door
        Car(r, "Van_WestDoor", new Vector3(27f, 0f, 38.5f), 0f, Vector3.right); // outside the west door
        WreckSpot(r, "Wreck_Truck", Vector3.forward);                       // south of the building, looks at it

        // ---- Elsewhere ----
        WreckSpot(r, "Wreck_A", Vector3.left);
        WreckSpot(r, "Wreck_B", Vector3.right);
        WreckSpot(r, "Wreck_C", Vector3.back);
        Desk(r, "Desk_WestRuin", new Vector3(5f, 0f, 19.2f), 0f);

        EditorSceneManager.MarkSceneDirty(root.scene);
        return "[CombatZoneHidingSpots] " + _spots.Count + " hiding spots. " + Validate();
    }

    // ============================================================
    // SPOT TYPES
    // ============================================================
    internal static void Desk(Transform parent, string name, Vector3 center, float yaw)
    {
        Transform desk = Group(name, parent, center, yaw);
        const float width = 1.6f, depth = 0.9f, height = 0.76f;
        Box("Top", desk, new Vector3(0f, height - 0.03f, 0f), new Vector3(width, 0.06f, depth));
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Box("Leg", desk, new Vector3(sx * (width * 0.5f - 0.05f), (height - 0.06f) * 0.5f, sz * (depth * 0.5f - 0.05f)),
                    new Vector3(0.06f, height - 0.06f, 0.06f));
        Box("Back", desk, new Vector3(0f, height * 0.55f, -depth * 0.5f + 0.02f), new Vector3(width - 0.1f, height * 0.5f, 0.04f));

        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        AddSpot(desk.gameObject, "Hide under the desk", 1.6f, 55f, 12f,
                center, center + forward * (depth * 0.5f - 0.05f) + Vector3.up * 0.25f, center + forward * (depth * 0.5f + 0.75f), yaw);
    }

    /// <summary>Big supply crate lying open on the side facing 'yaw'.</summary>
    internal static void Crate(Transform parent, string name, Vector3 center, float yaw)
    {
        Transform crate = Group(name, parent, center, yaw);
        const float width = 1.2f, depth = 1.2f, height = 1f, wall = 0.06f;
        Box("Back", crate, new Vector3(0f, height * 0.5f, -depth * 0.5f + wall * 0.5f), new Vector3(width, height, wall));
        Box("Left", crate, new Vector3(-width * 0.5f + wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, depth));
        Box("Right", crate, new Vector3(width * 0.5f - wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, depth));
        Box("Lid", crate, new Vector3(0f, height - wall * 0.5f, 0f), new Vector3(width, wall, depth));
        Box("Floor", crate, new Vector3(0f, wall * 0.5f, 0f), new Vector3(width, wall, depth));
        Box("FallenLid", crate, new Vector3(0.1f, 0.04f, depth * 0.5f + 0.45f), new Vector3(width * 0.9f, 0.05f, 0.7f), 12f);

        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        AddSpot(crate.gameObject, "Hide in the crate", 1.6f, 50f, 15f,
                center, center + forward * (depth * 0.5f - 0.1f) + Vector3.up * 0.3f, center + forward * (depth * 0.5f + 1.05f), yaw);
    }

    /// <summary>A burnt van on blocks the dog hides under. It looks out (and comes out) on the side facing 'lookOut'.</summary>
    internal static void Car(Transform parent, string name, Vector3 position, float yaw, Vector3 lookOut)
    {
        Transform car = Group(name, parent, position, yaw);
        Material burnt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Greybox/CombatZone/CZ_Burnt.mat");
        Material metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Greybox/CombatZone/CZ_Metal.mat");
        Box("Body", car, new Vector3(0f, 0.85f, 0f), new Vector3(1.9f, 0.9f, 4.4f), 0f, burnt);
        Box("Roof", car, new Vector3(0f, 1.6f, 0.3f), new Vector3(1.8f, 0.6f, 3f), -3f, metal);
        foreach (float sz in new[] { -1.5f, 1.5f })
            Box("Blocks", car, new Vector3(0f, 0.2f, sz), new Vector3(1.6f, 0.4f, 0.4f), 0f, burnt);

        Vector3 right = car.right;
        Vector3 outward = Vector3.Dot(right, lookOut) >= 0f ? right : -right;
        AddSpot(car.gameObject, "Hide under the van", 2.6f, 70f, 15f,
                position, position + outward * 0.8f + Vector3.up * 0.2f, position + outward * 1.75f, Quaternion.LookRotation(outward).eulerAngles.y);
    }

    /// <summary>Hiding spot under one of the level's existing wrecks (no new geometry).</summary>
    internal static void WreckSpot(Transform parent, string wreckName, Vector3 lookOut)
    {
        GameObject wreck = GameObject.Find(wreckName);
        if (wreck == null)
        {
            Debug.LogWarning("[CombatZoneHidingSpots] No " + wreckName + " in the scene: skipped.");
            return;
        }

        Transform w = wreck.transform;
        Vector3 center = w.position;
        // Come out on the side facing 'lookOut', or the other one if that side is blocked.
        Vector3 outward = Vector3.Dot(w.right, lookOut) >= 0f ? w.right : -w.right;
        if (!ExitClear(center + outward * 1.75f, null))
            outward = -outward;

        var go = new GameObject("HideUnder_" + wreckName);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(center, w.rotation);
        AddSpot(go, "Hide under the wreck", 2.6f, 70f, 15f,
                center, center + outward * 0.8f + Vector3.up * 0.2f, center + outward * 1.75f, Quaternion.LookRotation(outward).eulerAngles.y);
    }

    // ============================================================
    // HELPERS
    // ============================================================
    internal static void AddSpot(GameObject go, string prompt, float radius, float yawLimit, float pitchLimit,
                                Vector3 hide, Vector3 view, Vector3 exit, float yaw)
    {
        HidingSpot spot = go.AddComponent<HidingSpot>();
        spot.promptText = prompt;
        spot.interactRadius = radius;
        spot.lookYawLimit = yawLimit;
        spot.lookPitchLimit = pitchLimit;
        spot.hidePoint = Point(go.transform, "HidePoint", hide, yaw);
        spot.viewPoint = Point(go.transform, "ViewPoint", view, yaw);
        spot.exitPoint = Point(go.transform, "ExitPoint", exit, yaw);
        _spots.Add(spot);
    }

    private static Transform Group(string name, Transform parent, Vector3 position, float yaw)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.transform;
    }

    private static Transform Point(Transform parent, string name, Vector3 position, float yaw)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.transform;
    }

    private static void Box(string name, Transform parent, Vector3 localCenter, Vector3 size, float tilt = 0f, Material material = null)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localCenter;
        box.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
        box.transform.localScale = size;
        if (_blue == null)
            _blue = GetBlueMaterial(); // also used by other builders (VerticalSliceBuilder)
        box.GetComponent<Renderer>().sharedMaterial = material != null ? material : _blue;
        _props.Add(box);
    }

    private static Material GetBlueMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null)
            return material;
        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
            : Shader.Find("Standard");
        material = new Material(shader) { color = new Color(0.20f, 0.60f, 1.00f) };
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }

    // ============================================================
    // CHECKS
    // ============================================================
    private static bool IsGround(Collider c) => c.bounds.max.y < 0.06f;

    private static bool ExitClear(Vector3 exit, Transform ignore)
    {
        Physics.SyncTransforms();
        foreach (Collider c in Physics.OverlapCapsule(exit + Vector3.up * 0.35f, exit + Vector3.up * 0.8f, 0.32f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (IsGround(c) || (ignore != null && c.transform.IsChildOf(ignore)))
                continue;
            return false;
        }
        return true;
    }

    private static string Validate()
    {
        Physics.SyncTransforms();
        var problems = new List<string>();
        Transform root = GameObject.Find(RootName).transform;

        foreach (GameObject prop in _props)
        {
            Collider own = prop.GetComponent<Collider>();
            Bounds b = own.bounds;
            foreach (Collider c in Physics.OverlapBox(b.center, b.extents * 0.92f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == own || IsGround(c) || c.transform.IsChildOf(prop.transform.parent))
                    continue;
                problems.Add(prop.transform.parent.name + "/" + prop.name + " overlaps " + c.name + " (" + c.transform.parent?.name + ")");
            }
        }

        foreach (HidingSpot spot in _spots)
        {
            if (!ExitClear(spot.exitPoint.position, spot.transform))
                problems.Add(spot.name + ": exit point is blocked");
        }

        return problems.Count == 0 ? "No overlaps, all exits clear." : problems.Count + " problem(s): " + string.Join("; ", problems);
    }
}
