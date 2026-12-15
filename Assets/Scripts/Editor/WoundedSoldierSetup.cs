using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds the placeholder wounded soldier (blocks + physics, like a simple ragdoll) as a prefab and places it.
/// Tools > Wounded Soldier > Add To Open Scene: places it 3 m in front of the dog (builds the prefab if missing).
/// Tools > Wounded Soldier > Rebuild Prefab: overwrites the prefab in place (scenes keep their link).
/// The body lies on its back along +Z (head at +Z). Torso, hips and legs are Rigidbodies joined with
/// CharacterJoints, so the hips and legs trail behind when the dog drags it by the collar.
/// </summary>
public static class WoundedSoldierSetup
{
    private const string Folder = "Assets/Characters/WoundedSoldier";
    private const string PrefabPath = Folder + "/WoundedSoldier.prefab";

    [MenuItem("Tools/Wounded Soldier/Add To Open Scene")]
    public static void AddToOpenScene()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            prefab = BuildPrefab();

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        GameObject dog = GameObject.Find("Dog");
        if (dog != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(dog.transform.forward, Vector3.up).normalized;
            Vector3 position = dog.transform.position + forward * 3f;
            if (Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f))
                position.y = hit.point.y;
            instance.transform.position = position;
            // Head toward the dog, so it can grab the collar right away.
            instance.transform.rotation = Quaternion.LookRotation(-forward, Vector3.up);
        }

        Undo.RegisterCreatedObjectUndo(instance, "Add Wounded Soldier");
        Selection.activeGameObject = instance;
        EditorSceneManager.MarkSceneDirty(instance.scene);
    }

    [MenuItem("Tools/Wounded Soldier/Rebuild Prefab")]
    public static GameObject BuildPrefab()
    {
        EnsureFolder();

        Material uniform = GetMaterial("Soldier_Uniform", new Color(0.36f, 0.4f, 0.26f));
        Material gear = GetMaterial("Soldier_Gear", new Color(0.22f, 0.24f, 0.18f));
        Material skin = GetMaterial("Soldier_Skin", new Color(0.72f, 0.56f, 0.45f));
        Material boots = GetMaterial("Soldier_Boots", new Color(0.12f, 0.1f, 0.09f));
        Material blood = GetMaterial("Soldier_Blood", new Color(0.35f, 0.04f, 0.03f));
        PhysicsMaterial cloth = GetPhysicsMaterial();

        var root = new GameObject("WoundedSoldier");

        // Torso (the part the dog pulls), lying on its back.
        GameObject torso = Part("Torso", root.transform, new Vector3(0f, 0.13f, 0f), new Vector3(0.44f, 0.24f, 0.62f), uniform, cloth);
        Rigidbody torsoBody = Body(torso, 25f);
        Block("Vest", torso.transform, new Vector3(0f, 0.04f, 0.02f), new Vector3(0.48f, 0.22f, 0.5f), gear);
        Block("Wound", torso.transform, new Vector3(0.1f, 0.155f, -0.12f), new Vector3(0.14f, 0.01f, 0.12f), blood);
        Block("Arm_L", torso.transform, new Vector3(-0.29f, -0.02f, -0.04f), new Vector3(0.11f, 0.11f, 0.58f), uniform);
        Block("Arm_R", torso.transform, new Vector3(0.29f, -0.02f, -0.04f), new Vector3(0.11f, 0.11f, 0.58f), uniform);
        Block("Head", torso.transform, new Vector3(0f, -0.01f, 0.43f), new Vector3(0.2f, 0.2f, 0.22f), skin);
        Block("Helmet", torso.transform, new Vector3(0f, 0.01f, 0.47f), new Vector3(0.26f, 0.24f, 0.2f), gear);

        var collar = new GameObject("Collar (grip point)");
        collar.transform.SetParent(torso.transform, false);
        collar.transform.localPosition = new Vector3(0f, 0.11f, 0.29f);

        // Hips and legs trail behind on joints.
        GameObject hips = Part("Hips", root.transform, new Vector3(0f, 0.11f, -0.47f), new Vector3(0.4f, 0.2f, 0.3f), uniform, cloth);
        Rigidbody hipsBody = Body(hips, 12f);
        Joint(hips, torsoBody, new Vector3(0f, 0f, 0.15f), 25f);

        GameObject legs = Part("Legs", root.transform, new Vector3(0f, 0.09f, -1.07f), new Vector3(0.36f, 0.16f, 0.9f), uniform, cloth);
        Body(legs, 15f);
        Joint(legs, hipsBody, new Vector3(0f, 0f, 0.45f), 35f);
        Block("Boot_L", legs.transform, new Vector3(-0.09f, 0.05f, -0.47f), new Vector3(0.13f, 0.2f, 0.1f), boots);
        Block("Boot_R", legs.transform, new Vector3(0.09f, 0.05f, -0.47f), new Vector3(0.13f, 0.2f, 0.1f), boots);

        var draggable = root.AddComponent<Draggable>();
        draggable.displayName = "soldier";
        draggable.gripBody = torsoBody;
        draggable.gripPoint = collar.transform;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[WoundedSoldier] Prefab saved: {PrefabPath}");
        return prefab;
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private static GameObject Part(string name, Transform parent, Vector3 position, Vector3 size, Material material, PhysicsMaterial physics)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;

        var collider = part.AddComponent<BoxCollider>();
        collider.size = size;
        collider.sharedMaterial = physics;

        Block("Mesh", part.transform, Vector3.zero, size, material);
        return part;
    }

    private static void Block(string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        Object.DestroyImmediate(block.GetComponent<Collider>());
        block.transform.SetParent(parent, false);
        block.transform.localPosition = position;
        block.transform.localScale = size;
        block.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static Rigidbody Body(GameObject part, float mass)
    {
        var body = part.AddComponent<Rigidbody>();
        body.mass = mass;
        body.linearDamping = 0.6f;
        body.angularDamping = 3f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return body;
    }

    /// <summary>Joint at 'anchor' (local to the part) to the part in front; bends up/down more than sideways.</summary>
    private static void Joint(GameObject part, Rigidbody connected, Vector3 anchor, float bend)
    {
        var joint = part.AddComponent<CharacterJoint>();
        joint.connectedBody = connected;
        joint.anchor = anchor;
        joint.axis = Vector3.right;       // bend like a waist / hip
        joint.swingAxis = Vector3.up;     // a little sideways
        joint.lowTwistLimit = new SoftJointLimit { limit = -bend };
        joint.highTwistLimit = new SoftJointLimit { limit = bend };
        joint.swing1Limit = new SoftJointLimit { limit = bend * 0.5f };
        joint.swing2Limit = new SoftJointLimit { limit = 10f };
        joint.enableProjection = true;
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Characters"))
            AssetDatabase.CreateFolder("Assets", "Characters");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Characters", "WoundedSoldier");
    }

    private static Material GetMaterial(string name, Color color)
    {
        string path = $"{Folder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        material.color = color;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static PhysicsMaterial GetPhysicsMaterial()
    {
        string path = $"{Folder}/Soldier_Cloth.physicMaterial";
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
        if (material == null)
        {
            material = new PhysicsMaterial("Soldier_Cloth");
            AssetDatabase.CreateAsset(material, path);
        }
        // Low enough friction to slide when pulled, high enough not to skate.
        material.dynamicFriction = 0.35f;
        material.staticFriction = 0.45f;
        material.bounciness = 0f;
        material.frictionCombine = PhysicsMaterialCombine.Average;
        EditorUtility.SetDirty(material);
        return material;
    }
}
