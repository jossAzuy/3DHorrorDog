using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the enemy soldier prefab (Kevin Iglesias "Human Soldier Animations FREE" male model, red material, rifle)
/// with the Stalker AI and EnemySoldierAnimator, and places it in the open scene with a patrol route.
/// Menus: Tools > Enemy Soldier > Add To Open Scene / Rebuild Prefab.
/// </summary>
public static class EnemySoldierSetup
{
    public const string Folder = "Assets/Enemies/Soldier";
    public const string PrefabPath = Folder + "/EnemySoldier.prefab";
    private const string ControllerPath = Folder + "/EnemySoldier.controller";

    private const string Pack = "Assets/Kevin Iglesias/Human Animations";
    private const string SourcePrefab = Pack + "/Unity Demo Scenes/Human Soldier Animations/Prefabs/SoldierRifleM.prefab";
    private const string Palette = Pack + "/Textures/HumanAnimations_ColorPalette.png";
    private const string ArmsMask = Pack + "/Models/Avatar Masks/Arms/Human Arms Mask.mask";
    private const string UpperMask = Pack + "/Models/Avatar Masks/Human Body Upper Mask.mask";
    private const string Anims = Pack + "/Animations";

    // Combat zone: patrol around the wounded soldier's building (north-east ruin, soldier at 41, 35).
    private static readonly Vector3[] CombatZonePatrol =
    {
        new Vector3(39.5f, 0f, 39f),   // back room, next to the soldier
        new Vector3(33.5f, 0f, 31.5f), // front room
        new Vector3(27.5f, 0f, 34.5f), // outside the west door
        new Vector3(28.5f, 0f, 24.5f), // south-west corner of the building
    };

    /// <summary>Footstep clips in Assets/Audio/Footsteps whose names start with 'prefix'.</summary>
    public static AudioClip[] LoadClips(string prefix)
    {
        var clips = new System.Collections.Generic.List<AudioClip>();
        foreach (string guid in AssetDatabase.FindAssets(prefix + " t:AudioClip", new[] { "Assets/Audio/Footsteps" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileName(path).StartsWith(prefix))
                clips.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
        }
        clips.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
        return clips.ToArray();
    }

    [MenuItem("Tools/Enemy Soldier/Add To Open Scene")]
    private static void AddFromMenu()
    {
        Debug.Log("[EnemySoldierSetup] " + AddToOpenScene());
    }

    [MenuItem("Tools/Enemy Soldier/Rebuild Prefab")]
    private static void RebuildFromMenu()
    {
        BuildPrefab();
        Debug.Log("[EnemySoldierSetup] Rebuilt " + PrefabPath);
    }

    /// <summary>Places the enemy soldier and its patrol points in the open scene (replacing an earlier one).</summary>
    public static string AddToOpenScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == "EnemySoldier" || root.name == "EnemySoldier_Patrol")
                Undo.DestroyObjectImmediate(root);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            prefab = BuildPrefab();

        Vector3[] route = scene.path.EndsWith("CombatZone_Greybox.unity") ? CombatZonePatrol : DefaultRoute();
        var patrol = new GameObject("EnemySoldier_Patrol");
        Undo.RegisterCreatedObjectUndo(patrol, "Add Enemy Soldier");
        var points = new Transform[route.Length];
        for (int i = 0; i < route.Length; i++)
        {
            points[i] = new GameObject("Point_" + (i + 1)).transform;
            points[i].SetParent(patrol.transform, false);
            points[i].position = route[i];
        }

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(enemy, "Add Enemy Soldier");
        Vector3 start = route[1];
        enemy.transform.SetPositionAndRotation(start, Quaternion.LookRotation(route[0] - start));
        var ai = enemy.GetComponent<Stalker>();
        ai.patrolPoints = points;
        EditorUtility.SetDirty(ai);

        Selection.activeGameObject = enemy;
        EditorSceneManager.MarkSceneDirty(scene);
        return $"Added the enemy soldier at {start} with {points.Length} patrol points (save the scene to keep it).";
    }

    private static Vector3[] DefaultRoute()
    {
        DogController dog = Object.FindFirstObjectByType<DogController>();
        Vector3 c = dog != null ? dog.transform.position + dog.transform.forward * 12f : Vector3.zero;
        return new[] { c + new Vector3(4f, 0f, 0f), c, c + new Vector3(0f, 0f, 4f) };
    }

    // ============================================================
    // PREFAB
    // ============================================================
    public static GameObject BuildPrefab()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Enemies"))
            AssetDatabase.CreateFolder("Assets", "Enemies");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Enemies", "Soldier");

        var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Palette);
        Material red = GetMaterial("EnemySoldier_Red", new Color(0.62f, 0.09f, 0.07f), palette);
        Material metal = GetMaterial("EnemySoldier_Weapon", new Color(0.13f, 0.12f, 0.12f), null);
        AnimatorController controller = BuildController();

        var root = new GameObject("EnemySoldier");
        var capsule = root.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0f, 0.95f, 0f);
        capsule.height = 1.9f;
        capsule.radius = 0.3f;

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.4f;
        agent.height = 1.9f;
        agent.speed = 1.3f;
        agent.angularSpeed = 360f;
        agent.acceleration = 12f;
        agent.stoppingDistance = 0.2f;
        agent.enabled = false; // the Stalker AI turns it on once a NavMesh exists

        var ai = root.AddComponent<Stalker>();
        ai.eyeHeight = 1.65f;
        ai.canShoot = true; // shoots when it sees the dog but can't reach it
        ai.shootWhileChasing = true; // and fires inaccurate bursts while chasing (untick on the prefab to compare)
        root.AddComponent<EnemySoldierAnimator>();

        // Boot footsteps (generated clips), synced to the feet; fully 3D so the dog can tell where he is.
        var steps = root.AddComponent<Footsteps>();
        steps.clips = LoadClips("soldier_step_");
        steps.category = AudioCategory.Enemies;
        steps.walkVolume = 0.55f;
        steps.runVolume = 1f;
        steps.walkSpeed = 1.3f;
        steps.runSpeed = 4f;
        steps.spatialBlend = 1f;
        steps.minDistance = 2f;
        steps.maxDistance = 30f;

        // Model: the pack's male rifle soldier, unpacked, demo script and unused weapons removed.
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        foreach (MonoBehaviour script in model.GetComponents<MonoBehaviour>())
            if (script != null && script.GetType().Name == "HumanSoldierController")
                Object.DestroyImmediate(script);

        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            if (t != null && t.name.StartsWith("HumanM_") && t.GetComponent<MeshFilter>() != null && !t.gameObject.activeSelf)
                Object.DestroyImmediate(t.gameObject);

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            bool weapon = r.name.Contains("Rifle") || r.name.Contains("Gun") || r.name.Contains("Bazooka");
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = weapon ? metal : red;
            r.sharedMaterials = mats;
        }

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            if (r.name == "HumanM_Rifle")
                ai.gunRenderer = r;

        var animator = model.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // ============================================================
    // ANIMATOR: Base (idle / walk / run by Speed), Rifle Arms (hold pose), Aim (upper body, weight set by script;
    // its Shoot state plays the recoil of each shot)
    // ============================================================
    private static AnimatorController BuildController()
    {
        // Reuse the asset if it exists (deleting and recreating it breaks the prefab's reference): clear and refill it.
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }
        else
        {
            while (controller.layers.Length > 0)
                controller.RemoveLayer(0);
            while (controller.parameters.Length > 0)
                controller.RemoveParameter(0);
            controller.AddLayer("Base");
        }
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter { name = "AnimRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        AnimatorControllerLayer[] layers = controller.layers;
        layers[0].name = "Base";
        controller.layers = layers;

        AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(Clip("Male/Idles/HumanM@MilitaryIdle01"), 0f);
        tree.AddChild(Clip("Male/Movement/Walk/HumanM@Walk01_Forward"), 1.9f);
        tree.AddChild(Clip("Male/Movement/Run/HumanM@Run01_Forward"), 3.8f);
        locomotion.speedParameterActive = true;
        locomotion.speedParameter = "AnimRate";

        AddPoseLayer(controller, "Rifle Arms", ArmsMask, Clip("Masked Poses/HumanM@WeaponHold_Rifle01"), 1f);
        AnimatorStateMachine aim = AddPoseLayer(controller, "Aim", UpperMask, Clip("Male/Combat/Rifle/HumanM@Rifle_Aim01"), 0f);

        // One shot with recoil, played from the start on every shot (EnemySoldierAnimator), then back to aiming.
        AnimatorState shoot = aim.AddState("Shoot");
        shoot.motion = Clip("Male/Combat/Rifle/HumanM@Rifle_Aim01_Shoot01");
        AnimatorStateTransition back = shoot.AddTransition(aim.defaultState);
        back.hasExitTime = true;
        back.exitTime = 0.85f;
        back.duration = 0.1f;

        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
    }

    private static AnimatorStateMachine AddPoseLayer(AnimatorController controller, string name, string maskPath, Motion motion, float weight)
    {
        var layer = new AnimatorControllerLayer
        {
            name = name,
            defaultWeight = weight,
            avatarMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath),
            blendingMode = AnimatorLayerBlendingMode.Override,
            stateMachine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy },
        };
        AssetDatabase.AddObjectToAsset(layer.stateMachine, controller);
        controller.AddLayer(layer);
        AnimatorState state = layer.stateMachine.AddState(name);
        state.motion = motion;
        return layer.stateMachine;
    }

    /// <summary>The clip inside an FBX of the pack (path under Animations, without extension).</summary>
    private static AnimationClip Clip(string pathUnderAnimations)
    {
        string path = $"{Anims}/{pathUnderAnimations}.fbx";
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is AnimationClip clip && !clip.name.StartsWith("__preview"))
                return clip;
        Debug.LogWarning("[EnemySoldierSetup] Clip not found: " + path);
        return null;
    }

    private static Material GetMaterial(string name, Color color, Texture2D texture)
    {
        string path = $"{Folder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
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
            material.SetTexture("_BaseMap", texture); // the pack's palette, tinted red: keeps its light/dark areas
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(material);
        return material;
    }
}
