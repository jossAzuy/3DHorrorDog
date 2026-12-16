using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds the wounded soldier as a prefab and places it: the Kevin Iglesias "Human Soldier Animations FREE" male soldier
/// (green material, no weapon) with a full ragdoll (Unity's Ragdoll Wizard: hips, chest, head, upper/lower arms and legs),
/// lying on its back, head toward +Z. The dog grabs the collar (on the chest body) and the rest of the body trails behind.
/// Tools > Wounded Soldier > Add To Open Scene: places it 3 m in front of the dog (builds the prefab if missing).
/// Tools > Wounded Soldier > Rebuild Prefab: overwrites the prefab in place (scenes keep their link).
/// </summary>
public static class WoundedSoldierSetup
{
    private const string Folder = "Assets/Characters/WoundedSoldier";
    private const string PrefabPath = Folder + "/WoundedSoldier.prefab";

    private const string Pack = "Assets/Kevin Iglesias/Human Animations";
    private const string SourcePrefab = Pack + "/Unity Demo Scenes/Human Soldier Animations/Prefabs/SoldierRifleM.prefab";
    private const string Palette = Pack + "/Textures/HumanAnimations_ColorPalette.png";

    private const float TotalMass = 65f;      // kg, split over the 11 bodies by the Ragdoll Wizard
    private const float ArmsDown = 35f;       // degrees the arms are lowered from the T-pose (inside the joint limits)
    private const float HipsZ = -0.45f;       // where the hips lie (the collar ends up near z 0.3, as with the old block body)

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

        var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Palette);
        Material green = GetMaterial("WoundedSoldier_Green", new Color(0.2f, 0.42f, 0.15f), palette);
        PhysicsMaterial cloth = GetPhysicsMaterial();

        var root = new GameObject("WoundedSoldier");

        // Model: the pack's male soldier, unpacked, without its demo script and weapons.
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab);
        if (source == null)
        {
            Object.DestroyImmediate(root);
            Debug.LogError("[WoundedSoldier] Soldier model not found: " + SourcePrefab);
            return null;
        }
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        foreach (MonoBehaviour script in model.GetComponentsInChildren<MonoBehaviour>(true))
            if (script != null && script.GetType().Namespace == "KevinIglesias")
                Object.DestroyImmediate(script);
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null)
                continue;
            bool weapon = r.name.Contains("Rifle") || r.name.Contains("Gun") || r.name.Contains("Bazooka");
            if (weapon && r.transform.childCount == 0)
            {
                Object.DestroyImmediate(r.gameObject);
                continue;
            }
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = green;
            r.sharedMaterials = mats;
        }

        // Ragdoll, built on the standing T-pose (the wizard's axes assume it).
        var animator = model.GetComponent<Animator>();
        bool built;
        try
        {
            built = BuildRagdoll(animator);
        }
        catch (System.Exception e)
        {
            Debug.LogError("[WoundedSoldier] Ragdoll failed: " + e.Message);
            built = false;
        }
        if (!built)
        {
            Object.DestroyImmediate(root); // never leave the half-built body in the open scene
            return null;
        }

        // Starting pose: arms lowered a little, then the whole body laid on its back, head toward +Z.
        Transform leftArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        leftArm.RotateAround(leftArm.position, Vector3.forward, ArmsDown);
        rightArm.RotateAround(rightArm.position, Vector3.forward, -ArmsDown);
        model.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); // front up, head +Z
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        model.transform.localPosition += new Vector3(-hips.position.x, 0f, HipsZ - hips.position.z);
        Physics.SyncTransforms();
        float lowest = float.MaxValue;
        foreach (Collider c in model.GetComponentsInChildren<Collider>())
            lowest = Mathf.Min(lowest, c.bounds.min.y);
        model.transform.localPosition += Vector3.up * (0.005f - lowest);

        // The animator would fight the physics: off (the ragdoll drives the bones).
        animator.runtimeAnimatorController = null;
        animator.enabled = false;

        // Physics tuning: stable when yanked by the collar, slides a little on the ground.
        foreach (Rigidbody body in model.GetComponentsInChildren<Rigidbody>())
        {
            body.linearDamping = 0.4f;
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.solverIterations = 16;
            body.solverVelocityIterations = 4;
        }
        foreach (CharacterJoint joint in model.GetComponentsInChildren<CharacterJoint>())
        {
            joint.enableProjection = true;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 8f;
            joint.enablePreprocessing = false;
        }
        foreach (Collider c in model.GetComponentsInChildren<Collider>())
            c.sharedMaterial = cloth;

        // Grip point: the collar, at the base of the neck on the chest's front (facing up while he lies on his back).
        Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? animator.GetBoneTransform(HumanBodyBones.Head);
        var collar = new GameObject("Collar (grip point)");
        collar.transform.SetParent(chest, false);
        collar.transform.position = Vector3.Lerp(chest.position, neck.position, 0.8f) + Vector3.up * 0.07f;

        var draggable = root.AddComponent<Draggable>();
        draggable.displayName = "soldier";
        draggable.gripBody = chest.GetComponent<Rigidbody>();
        draggable.gripPoint = collar.transform;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[WoundedSoldier] Prefab saved: {PrefabPath}");
        return prefab;
    }

    // ============================================================
    // RAGDOLL
    // ============================================================
    /// <summary>Runs Unity's Ragdoll Wizard (GameObject > 3D Object > Ragdoll...) on the humanoid's bones.</summary>
    private static bool BuildRagdoll(Animator animator)
    {
        System.Type type = null;
        foreach (Assembly assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            if (type == null && assembly.GetName().Name.StartsWith("UnityEditor"))
                type = assembly.GetType("UnityEditor.RagdollBuilder");
        MethodInfo create = type?.GetMethod("OnWizardCreate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (animator == null || !animator.isHuman || create == null)
        {
            Debug.LogError("[WoundedSoldier] Can't build the ragdoll: " +
                           (create == null ? "Unity's Ragdoll Wizard was not found in this Unity version." : "the model is not a humanoid."));
            return false;
        }

        // Unity 6: a plain class (older versions: a ScriptableWizard).
        object wizard = typeof(ScriptableObject).IsAssignableFrom(type)
            ? ScriptableObject.CreateInstance(type)
            : System.Activator.CreateInstance(type, true);
        void Set(string field, object value) => type.GetField(field)?.SetValue(wizard, value);
        Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);

        Set("pelvis", Bone(HumanBodyBones.Hips));
        Set("leftHips", Bone(HumanBodyBones.LeftUpperLeg));
        Set("leftKnee", Bone(HumanBodyBones.LeftLowerLeg));
        Set("leftFoot", Bone(HumanBodyBones.LeftFoot));
        Set("rightHips", Bone(HumanBodyBones.RightUpperLeg));
        Set("rightKnee", Bone(HumanBodyBones.RightLowerLeg));
        Set("rightFoot", Bone(HumanBodyBones.RightFoot));
        Set("leftArm", Bone(HumanBodyBones.LeftUpperArm));
        Set("leftElbow", Bone(HumanBodyBones.LeftLowerArm));
        Set("rightArm", Bone(HumanBodyBones.RightUpperArm));
        Set("rightElbow", Bone(HumanBodyBones.RightLowerArm));
        Set("middleSpine", Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine));
        Set("head", Bone(HumanBodyBones.Head));
        Set("totalMass", TotalMass);
        Set("strength", 0f);
        Set("flipForward", false);

        try
        {
            // The wizard's own update step fills its bone list and axes (normally run while its window is open).
            type.GetMethod("OnWizardUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(wizard, null);
            string error = type.GetProperty("errorString", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(wizard) as string;
            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogError("[WoundedSoldier] Ragdoll Wizard: " + error);
                return false;
            }
            create.Invoke(wizard, null);
        }
        catch (TargetInvocationException e)
        {
            Debug.LogError("[WoundedSoldier] Ragdoll Wizard failed: " + e.InnerException?.Message);
            return false;
        }
        finally
        {
            if (wizard is Object unityObject)
                Object.DestroyImmediate(unityObject);
        }

        int bodies = animator.GetComponentsInChildren<Rigidbody>().Length;
        if (bodies < 11)
        {
            Debug.LogError($"[WoundedSoldier] Ragdoll incomplete: {bodies} bodies (expected 11).");
            return false;
        }
        return true;
    }

    // ============================================================
    // ASSETS
    // ============================================================
    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Characters"))
            AssetDatabase.CreateFolder("Assets", "Characters");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Characters", "WoundedSoldier");
    }

    /// <summary>URP Lit material: the pack's color palette tinted (keeps its light/dark areas), like the enemy's red.</summary>
    private static Material GetMaterial(string name, Color color, Texture2D texture)
    {
        string path = $"{Folder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
                ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
                : Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = color;
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.15f);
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
