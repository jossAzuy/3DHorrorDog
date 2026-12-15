using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Menu: Tools > Stalker > Add To Open Scene.
/// Creates the Stalker prefab (a block figure, ~2.1 m tall) the first time, then places one in the open scene:
/// at the far end of the corridor in the school greybox, down the main street in the neighborhood greybox,
/// or 12 m in front of the dog anywhere else. No NavMesh baking needed (the stalker builds one at runtime).
/// Rebuilding a greybox scene removes it: run this menu again afterwards.
/// </summary>
public static class StalkerSetup
{
    public const string Folder = "Assets/Enemies/Stalker";
    public const string PrefabPath = Folder + "/Stalker.prefab";

    [MenuItem("Tools/Stalker/Add To Open Scene")]
    private static void AddFromMenu()
    {
        Debug.Log("[StalkerSetup] " + AddToOpenScene());
    }

    [MenuItem("Tools/Stalker/Rebuild Prefab")]
    private static void RebuildFromMenu()
    {
        BuildPrefab(); // overwrites in place, so scenes keep their link to it
        Debug.Log("[StalkerSetup] Rebuilt " + PrefabPath);
    }

    /// <summary>Places a stalker in the open scene (unless it has one). Returns a short report.</summary>
    public static string AddToOpenScene()
    {
        Stalker existing = Object.FindFirstObjectByType<Stalker>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            return "The scene already has a stalker: " + existing.name;
        }

        GameObject prefab = GetOrCreatePrefab();
        var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(stalker, "Add Stalker");

        (Vector3 position, float yaw) = SpawnFor(SceneManager.GetActiveScene().path);
        stalker.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        Selection.activeGameObject = stalker;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        return $"Added a stalker at {position} (save the scene to keep it).";
    }

    private static (Vector3, float) SpawnFor(string scenePath)
    {
        if (scenePath.EndsWith("School_Greybox.unity"))
            return (new Vector3(85f, 0f, 10f), 270f);       // east end of the corridor, facing west
        if (scenePath.EndsWith("Neighborhood_Greybox.unity"))
            return (new Vector3(66f, 0f, 29.5f), 270f);     // east end of the main street, facing west

        DogController dog = Object.FindFirstObjectByType<DogController>();
        if (dog != null)
        {
            Vector3 position = dog.transform.position + dog.transform.forward * 12f;
            return (position, Quaternion.LookRotation(-dog.transform.forward).eulerAngles.y);
        }
        return (Vector3.zero, 0f);
    }

    // ============================================================
    // PREFAB
    // ============================================================
    private static GameObject GetOrCreatePrefab()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        return prefab != null ? prefab : BuildPrefab();
    }

    private static GameObject BuildPrefab()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Enemies"))
            AssetDatabase.CreateFolder("Assets", "Enemies");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Enemies", "Stalker");

        Material body = GetMaterial("Stalker_Body", new Color(0.16f, 0.15f, 0.14f), false);
        Material skin = GetMaterial("Stalker_Skin", new Color(0.42f, 0.36f, 0.33f), false);
        Material eyes = GetMaterial("Stalker_Eyes", new Color(1f, 0.1f, 0.05f), true);

        var root = new GameObject("Stalker");
        var capsule = root.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0f, 1.05f, 0f);
        capsule.height = 2.1f;
        capsule.radius = 0.35f;

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.4f;
        agent.height = 2.1f;
        agent.speed = 1.3f;
        agent.angularSpeed = 360f;
        agent.acceleration = 12f;
        agent.stoppingDistance = 0.2f;
        agent.enabled = false; // the Stalker turns it on once a NavMesh exists

        root.AddComponent<Stalker>();

        // Block figure: tall, broad, slightly hunched. Model parts have no colliders.
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        Part(model, "Leg_L", new Vector3(-0.16f, 0.45f, 0f), new Vector3(0.22f, 0.9f, 0.26f), body);
        Part(model, "Leg_R", new Vector3(0.16f, 0.45f, 0f), new Vector3(0.22f, 0.9f, 0.26f), body);
        Part(model, "Torso", new Vector3(0f, 1.3f, 0f), new Vector3(0.72f, 0.8f, 0.42f), body);
        Part(model, "Shoulders", new Vector3(0f, 1.74f, 0.05f), new Vector3(0.9f, 0.26f, 0.48f), body);
        Part(model, "Head", new Vector3(0f, 1.98f, 0.12f), new Vector3(0.28f, 0.32f, 0.3f), skin);
        Part(model, "Arm_L", new Vector3(-0.53f, 1.2f, 0.05f), new Vector3(0.17f, 1f, 0.2f), body);
        Part(model, "Arm_R", new Vector3(0.53f, 1.2f, 0.05f), new Vector3(0.17f, 1f, 0.2f), body);
        Part(model, "Hand_L", new Vector3(-0.53f, 0.62f, 0.05f), new Vector3(0.15f, 0.18f, 0.2f), skin);
        Part(model, "Hand_R", new Vector3(0.53f, 0.62f, 0.05f), new Vector3(0.15f, 0.18f, 0.2f), skin);
        Part(model, "Eye_L", new Vector3(-0.065f, 2.01f, 0.275f), new Vector3(0.06f, 0.03f, 0.02f), eyes);
        Part(model, "Eye_R", new Vector3(0.065f, 2.01f, 0.275f), new Vector3(0.06f, 0.03f, 0.02f), eyes);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void Part(Transform parent, string name, Vector3 center, Vector3 size, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = center;
        part.transform.localScale = size;
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static Material GetMaterial(string name, Color color, bool emissive)
    {
        string path = $"{Folder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
            : Shader.Find("Standard");

        material = new Material(shader) { color = color };
        if (emissive)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 3f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
