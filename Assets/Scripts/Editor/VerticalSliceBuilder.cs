using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the vertical slice greybox, "Rescue Operation" (layout proposal B, the field hospital hub:
/// Docs/Layouts/VerticalSlice_MapProposals.html). 130 x 110 m:
/// - Center: the walled field hospital (safe zone, checkpoint, evac pad). Enemies ignore the dog inside.
/// - South: the approach road from the dog's spawn (beat 1, exploration).
/// - West: bombed houses; survivor 1 in the north-west house, found by scent, dragged back (beat 2).
/// - North: the walled compound under an Easy patrol: hiding spots, fallen soldiers, a crack in its east wall (beat 3).
///   Barred until survivor 1 is safe.
/// - East: the front line: trenches, craters, wrecks, telegraphed shelling, an MG nest sweeping the drag route and a
///   Normal patrol; survivor 2 to find and drag home through a wire gate that only opens from that side (beats 4-5).
/// A MissionDirector runs the objectives and shows the end screen.
///
/// X runs west to east, Z south to north (same as the map page). Build from a scene that has the Dog set up
/// (CombatZone_Greybox): the Dog, camera, light, volume and GameAudio are copied. Rebuilding overwrites the scene.
/// </summary>
public static class VerticalSliceBuilder
{
    public const string ScenePath = "Assets/Scenes/VerticalSlice_Greybox.unity";
    private const string MaterialFolder = "Assets/Greybox/VerticalSlice";
    private const string CzMaterials = "Assets/Greybox/CombatZone/";
    private const string SurvivorPrefabPath = "Assets/Characters/WoundedSoldier/WoundedSoldier.prefab";
    private const string EnemyPrefabPath = "Assets/Enemies/Soldier/EnemySoldier.prefab";
    private const string EasyProfilePath = "Assets/Enemies/Profiles/Stalker_Easy.asset";
    private const string NormalProfilePath = "Assets/Enemies/Profiles/Stalker_Normal.asset";
    private static readonly string[] CopiedObjects = { "Dog", "Main Camera", "Directional Light", "Global Volume", "GameAudio" };

    // ============================================================
    // LAYOUT (meters)
    // ============================================================
    private const float MapX = 130f, MapZ = 110f, BoundaryHeight = 4f;
    private const float WallHeight = 3.2f, WallThickness = 0.4f, HouseHeight = 3f, HouseThickness = 0.3f;
    private const float CrackWidth = 0.35f, CrackHeight = 0.9f;
    private static readonly Vector3 DogSpawn = new Vector3(61f, 0.05f, 3f);
    private static readonly Vector3 HubCenter = new Vector3(61f, 0f, 53f);

    // ============================================================
    // STATE
    // ============================================================
    private static Material _ground, _road, _concrete, _wall, _wallDark, _rubble, _sandbag, _metal, _burnt, _tent,
                            _crate, _pad, _padMark, _beacon, _boundary, _scorch, _effect, _body;

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/Vertical Slice/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Vertical Slice", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (SceneManager.GetActiveScene().path == ScenePath)
        {
            EditorUtility.DisplayDialog("Vertical Slice", "Open a scene with the Dog set up (CombatZone_Greybox) and build from there.", "OK");
            return;
        }
        Debug.Log(Build());
    }

    /// <summary>Builds and saves the scene, then opens it. Returns a short report.</summary>
    public static string Build()
    {
        Scene source = SceneManager.GetActiveScene();
        CreateMaterials();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        string copied = CopyPlayerObjects(source, scene);
        SceneManager.SetActiveScene(scene);

        Transform root = new GameObject("VerticalSlice").transform;
        var refs = new Refs();

        BuildGround(root);
        BuildHospital(root, refs);
        BuildSouthApproach(root);
        BuildWestHouses(root, refs);
        BuildCompound(root, refs);
        BuildFrontLine(root, refs);
        BuildMission(root, refs);
        SetAtmosphere();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return $"[VerticalSlice] Built {ScenePath}. Copied: {copied}. Hiding spots: {Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}.";
    }

    /// <summary>Objects the mission wiring needs, filled in while building.</summary>
    private class Refs
    {
        public Draggable survivor1, survivor2;
        public ScentTrail trail1, trail2;
        public ExtractionPoint extract1, extract2;
        public Checkpoint hubCheckpoint, frontCheckpoint;
        public GameObject compoundBarrier, enemyCompound, enemyFront, shelling, machineGun;
        public Transform hubGoal, frontGoal;
    }

    // ============================================================
    // PLAYER OBJECTS
    // ============================================================
    private static string CopyPlayerObjects(Scene source, Scene target)
    {
        var copies = new Dictionary<string, GameObject>();
        foreach (GameObject original in source.GetRootGameObjects())
        {
            if (System.Array.IndexOf(CopiedObjects, original.name) < 0 || copies.ContainsKey(original.name))
                continue;
            GameObject copy = Object.Instantiate(original);
            copy.name = original.name;
            SceneManager.MoveGameObjectToScene(copy, target);
            copies[original.name] = copy;
        }

        copies.TryGetValue("Dog", out GameObject dog);
        copies.TryGetValue("Main Camera", out GameObject cam);
        ThirdPersonCamera rig = cam != null ? cam.GetComponent<ThirdPersonCamera>() : null;

        if (dog != null)
        {
            dog.transform.SetPositionAndRotation(DogSpawn, Quaternion.identity);
            if (dog.TryGetComponent(out DogController controller))
                controller.cameraRig = rig;
            if (dog.TryGetComponent(out DogHiding hiding))
                hiding.cameraRig = rig;

            // Every mechanic of the slice on (the copy keeps the source scene's tuning).
            Enable<DogDrag>(dog); Enable<DogHiding>(dog); Enable<DogEscape>(dog); Enable<DogBark>(dog);
            Enable<DogSmell>(dog); Enable<DogListen>(dog); Enable<DogPlayDead>(dog);
            Enable<ThreatFeedback>(dog, false);
        }
        if (rig != null && dog != null)
            rig.target = dog.transform;
        if (cam != null)
            cam.transform.SetPositionAndRotation(DogSpawn + new Vector3(0f, 1.2f, -2f), Quaternion.Euler(10f, 0f, 0f));

        return copies.Count == 0 ? "nothing (no Dog/Main Camera in the open scene)" : string.Join(", ", copies.Keys);
    }

    private static void Enable<T>(GameObject go, bool addIfMissing = true) where T : MonoBehaviour
    {
        T c = go.GetComponent<T>();
        if (c == null && addIfMissing)
            c = go.AddComponent<T>();
        if (c != null)
            c.enabled = true;
    }

    // ============================================================
    // GROUND
    // ============================================================
    private static void BuildGround(Transform root)
    {
        Transform g = Group("Ground", root);
        Block("Ground", g, new Vector3(0f, -0.5f, 0f), new Vector3(MapX, 0f, MapZ), _ground);
        Flat("FrontLine_Scorched", g, 84f, 0f, MapX, MapZ, 0.006f, _scorch);
        Flat("Road_South", g, 56f, 0f, 66f, 38f, 0.01f, _road);
        Flat("Road_West", g, 0f, 52f, 44f, 60f, 0.01f, _road);
        Flat("Road_East", g, 78f, 52f, MapX, 60f, 0.012f, _road);
        Flat("Road_North", g, 58f, 68f, 64f, 76f, 0.01f, _road);

        // Boundary walls.
        Transform b = Group("Boundary", root);
        Block("Boundary_S", b, new Vector3(-0.5f, 0f, -0.5f), new Vector3(MapX + 0.5f, BoundaryHeight, 0f), _boundary);
        Block("Boundary_N", b, new Vector3(-0.5f, 0f, MapZ), new Vector3(MapX + 0.5f, BoundaryHeight, MapZ + 0.5f), _boundary);
        Block("Boundary_W", b, new Vector3(-0.5f, 0f, 0f), new Vector3(0f, BoundaryHeight, MapZ), _boundary);
        Block("Boundary_E", b, new Vector3(MapX, 0f, 0f), new Vector3(MapX + 0.5f, BoundaryHeight, MapZ), _boundary);
    }

    // ============================================================
    // FIELD HOSPITAL (hub, x 44..78, z 38..68)
    // ============================================================
    private static void BuildHospital(Transform root, Refs refs)
    {
        Transform h = Group("FieldHospital", root);
        Flat("Hospital_Floor", h, 44f, 38f, 78f, 68f, 0.014f, _pad);

        // Walls with four gates: west road (z 52..60), north (x 56..66), east (z 52..60), south road (x 56..66).
        Wall("Wall_W", h, new Vector2(44f, 38f), new Vector2(44f, 68f), WallHeight, WallThickness, _wall, (18f, 8f, 0f));
        Wall("Wall_N", h, new Vector2(44f, 68f), new Vector2(78f, 68f), WallHeight, WallThickness, _wall, (17f, 10f, 0f));
        Wall("Wall_E", h, new Vector2(78f, 38f), new Vector2(78f, 68f), WallHeight, WallThickness, _wall, (18f, 8f, 0f));
        Wall("Wall_S", h, new Vector2(44f, 38f), new Vector2(78f, 38f), WallHeight, WallThickness, _wall, (17f, 10f, 0f));

        // Tents and supplies.
        Tent(h, "Tent_NW", new Vector3(50f, 0f, 63f), 0f);
        Tent(h, "Tent_NE", new Vector3(72f, 0f, 63f), 0f);
        Tent(h, "Tent_SW", new Vector3(50f, 0f, 43f), 0f);
        Block("Crates_SE", h, new Vector3(73f, 0f, 41f), new Vector3(76f, 1f, 43f), _crate);
        Block("Crates_SE2", h, new Vector3(74f, 1f, 41.5f), new Vector3(75.5f, 1.8f, 42.7f), _crate);

        // Evac pad: disc and an H.
        Disc("EvacPad", h, HubCenter, 5f, 0.03f, _padMark);
        Disc("EvacPad_Inner", h, HubCenter, 4.4f, 0.035f, _pad);
        Flat("H_Left", h, 59.2f, 51f, 59.8f, 55f, 0.04f, _padMark);
        Flat("H_Right", h, 62.2f, 51f, 62.8f, 55f, 0.04f, _padMark);
        Flat("H_Bar", h, 59.8f, 52.7f, 62.2f, 53.3f, 0.04f, _padMark);
        PointLight("EvacLight", h, HubCenter + Vector3.up * 4f, new Color(0.55f, 1f, 0.85f), 14f, 2.2f);

        // Checkpoint flag.
        Transform flag = Group("CheckpointFlag", h);
        flag.position = new Vector3(70f, 0f, 48f);
        Box("Pole", flag, new Vector3(0f, 1.5f, 0f), new Vector3(0.08f, 3f, 0.08f), _metal);
        Box("Flag", flag, new Vector3(0.45f, 2.7f, 0f), new Vector3(0.8f, 0.5f, 0.03f), _beacon, false);

        var zone = new GameObject("SafeZone_Hospital");
        zone.transform.SetParent(h, false);
        zone.transform.position = new Vector3(61f, 2f, 53f);
        zone.AddComponent<SafeZone>().size = new Vector3(34f, 8f, 30f);

        refs.hubCheckpoint = MakeCheckpoint(h, "Checkpoint_Hospital", new Vector3(68f, 0.05f, 46f), 0f, 5f, true);
        refs.hubGoal = Point(h, "Goal_Hospital", HubCenter, 0f);

        refs.extract1 = MakeExtraction(h, "Extraction_Survivor1", "Survivor 1 is safe");
        refs.extract2 = MakeExtraction(h, "Extraction_Survivor2", "Survivor 2 is safe");
    }

    private static ExtractionPoint MakeExtraction(Transform parent, string name, string done)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = HubCenter;
        ExtractionPoint e = go.AddComponent<ExtractionPoint>();
        e.radius = 5f;
        e.showObjective = false; // the MissionDirector shows the objectives
        e.doneText = done;
        return e;
    }

    // ============================================================
    // SOUTH APPROACH (beat 1)
    // ============================================================
    private static void BuildSouthApproach(Transform root)
    {
        Transform s = Group("SouthApproach", root);
        House("House_S1", s, 40f, 8f, 54f, 22f, ('E', 7f, 2.4f));
        House("House_S2", s, 68f, 4f, 82f, 18f, ('W', 6f, 2.4f));
        House("House_S3", s, 40f, 25f, 52f, 34f, ('E', 4f, 2f));

        // Things to learn on: low sandbags to jump, a fallen pole, rubble.
        Block("Sandbags_Jump", s, new Vector3(57.5f, 0f, 11.6f), new Vector3(64.5f, 0.45f, 12.4f), _sandbag);
        Rotated("FallenPole", s, new Vector3(60f, 0.2f, 26f), new Vector3(5f, 0.35f, 0.35f), 15f, _burnt);
        Rubble(s, new Vector3(65f, 0f, 20f), 6);
        Rubble(s, new Vector3(56.5f, 0f, 32f), 5);
        Rotated("Wreck_Car_S", s, new Vector3(64f, 0.7f, 30f), new Vector3(1.8f, 1.4f, 4.2f), 12f, _burnt);
    }

    // ============================================================
    // WEST: BOMBED HOUSES (beat 2)
    // ============================================================
    private static void BuildWestHouses(Transform root, Refs refs)
    {
        Transform w = Group("WestHouses", root);
        House("House_W1", w, 4f, 64f, 20f, 80f, ('S', 8f, 2.4f));
        House("House_W2", w, 24f, 66f, 38f, 82f, ('S', 5f, 2.4f), ('W', 6f, 2f));
        House("House_W3_Survivor", w, 6f, 86f, 22f, 102f, ('S', 6f, 2.4f));
        House("House_W4", w, 8f, 30f, 22f, 46f, ('N', 7f, 2.4f));
        House("House_W5", w, 26f, 28f, 38f, 42f, ('N', 6f, 2.4f));
        Rotated("FallenBeam", w, new Vector3(17.5f, 0.35f, 98f), new Vector3(5f, 0.6f, 0.6f), 25f, _burnt);
        Rubble(w, new Vector3(18f, 0f, 96f), 7);
        Rubble(w, new Vector3(30f, 0f, 62f), 5);
        Rubble(w, new Vector3(12f, 0f, 58f), 6);

        // Survivor 1: inside the north-west house, head toward its door (south).
        refs.survivor1 = PlaceSurvivor(w, "Survivor1", new Vector3(12f, 0f, 92f), 180f);
        refs.trail1 = Trail(w, "ScentTrail_Survivor1", "Wounded soldier",
            new Vector3(43f, 0f, 56f), new Vector3(32f, 0f, 60f), new Vector3(22f, 0f, 70f), new Vector3(22f, 0f, 82f),
            new Vector3(14f, 0f, 84.5f), new Vector3(12f, 0f, 88f), new Vector3(12f, 0f, 91f));
    }

    // ============================================================
    // NORTH: WALLED COMPOUND (beat 3, x 40..84, z 76..108)
    // ============================================================
    private static void BuildCompound(Transform root, Refs refs)
    {
        Transform c = Group("Compound", root);
        Flat("Compound_Floor", c, 40f, 76f, 84f, 108f, 0.008f, _concrete);
        Wall("Wall_S", c, new Vector2(40f, 76f), new Vector2(84f, 76f), WallHeight + 0.4f, WallThickness, _wallDark, (21f, 6f, 0f));
        Wall("Wall_W", c, new Vector2(40f, 76f), new Vector2(40f, 108f), WallHeight + 0.4f, WallThickness, _wallDark);
        Wall("Wall_N", c, new Vector2(40f, 108f), new Vector2(84f, 108f), WallHeight + 0.4f, WallThickness, _wallDark);
        // East wall: the dog-only crack to the front line at z 92, and on to the map edge.
        Wall("Wall_E", c, new Vector2(84f, 76f), new Vector2(84f, MapZ), WallHeight + 0.4f, WallThickness, _wallDark, (16f, CrackWidth, CrackHeight));
        Crack(c, "Crack_East", new Vector3(83.3f, 0f, 92f), new Vector3(84.7f, 0f, 92f), "Squeeze through the crack");

        House("Barracks", c, 46f, 84f, 60f, 100f, ('E', 8f, 2.4f));
        House("Office", c, 66f, 90f, 80f, 104f, ('S', 6f, 2.4f));
        Block("Sandbags_Gate", c, new Vector3(52.5f, 0f, 79.5f), new Vector3(55.5f, 0.9f, 80.5f), _sandbag);

        // Barred gate: opens once survivor 1 is safe.
        GameObject barrier = new GameObject("CompoundGate_Barrier");
        barrier.transform.SetParent(c, false);
        Block("Barricade", barrier.transform, new Vector3(58f, 0f, 75.4f), new Vector3(64f, 2.6f, 76.6f), _metal);
        refs.compoundBarrier = barrier;

        // Hiding spots.
        Transform spots = Group("HidingSpots_Compound", c);
        CombatZoneHidingSpots.Crate(spots, "Crate_Gate", new Vector3(56f, 0f, 81.6f), 180f);
        CombatZoneHidingSpots.Car(spots, "Van_Yard", new Vector3(70f, 0f, 82f), 30f, Vector3.left);
        CombatZoneHidingSpots.Desk(spots, "Desk_Barracks", new Vector3(52f, 0f, 94f), 90f);
        CombatZoneHidingSpots.Desk(spots, "Desk_Office", new Vector3(74f, 0f, 96f), 180f);
        CombatZoneHidingSpots.Crate(spots, "Crate_WestWall", new Vector3(42f, 0f, 92f), 90f);

        // Fallen soldiers to play dead among, and a tin shutter to bark at (lure).
        FallenSoldiers(c, new Vector3(73f, 0f, 87f));
        Transform shutter = Group("BarkLure_TinShutter", c);
        shutter.position = new Vector3(42f, 0f, 106f);
        Box("Shutter", shutter, new Vector3(0f, 1.1f, 1.5f), new Vector3(2.4f, 2.2f, 0.08f), _metal);

        // Easy patrol around the barracks.
        refs.enemyCompound = PlaceEnemy(c, "Enemy_Compound", EasyProfilePath, new Vector3(63f, 0f, 92f),
            new Vector3(44f, 0f, 80f), new Vector3(63f, 0f, 80f), new Vector3(63f, 0f, 104f), new Vector3(44f, 0f, 104f));
    }

    // ============================================================
    // EAST: FRONT LINE (beats 4-5, x 84..130)
    // ============================================================
    private static void BuildFrontLine(Transform root, Refs refs)
    {
        Transform f = Group("FrontLine", root);

        // The fence that separates it from the rest (gate at the east road, z 52..60).
        Wall("Fence_South", f, new Vector2(84f, 0f), new Vector2(84f, 52f), WallHeight, 0.25f, _metal);
        Wall("Fence_North", f, new Vector2(84f, 60f), new Vector2(84f, 76f), WallHeight, 0.25f, _metal);
        OneWay(f, refs);

        // Trenches (sandbag parapets either side) and craters.
        Trench(f, "Trench_North", new Vector2(92f, 100f), new Vector2(96f, 86f), new Vector2(92f, 74f), new Vector2(98f, 64f));
        Trench(f, "Trench_South", new Vector2(100f, 44f), new Vector2(96f, 30f), new Vector2(102f, 16f), new Vector2(98f, 4f));
        Crater(f, new Vector3(108f, 0f, 70f), 2.4f);
        Crater(f, new Vector3(116f, 0f, 40f), 2f);
        Crater(f, new Vector3(104f, 0f, 88f), 2f);
        Crater(f, new Vector3(120f, 0f, 20f), 1.8f);
        Crater(f, new Vector3(110f, 0f, 58f), 1.6f);
        Crater(f, new Vector3(122f, 0f, 84f), 2.2f);

        // Cover along the drag route home (every 10-15 m), on the side facing the MG, square to its line of fire.
        SandbagWall(f, "Cover_1", new Vector3(106.5f, 0f, 30.5f), 3f, 32f);
        SandbagWall(f, "Cover_2", new Vector3(103f, 0f, 41f), 3f, 32f);
        SandbagWall(f, "Cover_3", new Vector3(96f, 0f, 53.5f), 3.5f, 34f);
        SandbagWall(f, "Cover_4", new Vector3(89.5f, 0f, 58.6f), 4f, 37f);

        // Wrecks you can hide under, and crates.
        Transform spots = Group("HidingSpots_FrontLine", f);
        CombatZoneHidingSpots.Car(spots, "Wreck_Truck", new Vector3(106f, 0f, 48f), 30f, Vector3.left);
        CombatZoneHidingSpots.Car(spots, "Wreck_Van", new Vector3(118f, 0f, 64f), -20f, Vector3.left);
        CombatZoneHidingSpots.Crate(spots, "Crate_SouthTrench", new Vector3(93.2f, 0f, 33f), 90f);
        CombatZoneHidingSpots.Crate(spots, "Crate_NorthTrench", new Vector3(89f, 0f, 70f), 90f);
        PointLight("Fire_Truck", f, new Vector3(106f, 1.5f, 48f), new Color(1f, 0.55f, 0.25f), 9f, 2.5f);
        PointLight("Fire_Van", f, new Vector3(118f, 1.5f, 64f), new Color(1f, 0.55f, 0.25f), 8f, 2f);

        // Survivor 2 near the southern trench, head toward the way home (north-west).
        refs.survivor2 = PlaceSurvivor(f, "Survivor2", new Vector3(110f, 0f, 24f), -28f);
        refs.trail2 = Trail(f, "ScentTrail_Survivor2", "Second survivor",
            new Vector3(86f, 0f, 92f), new Vector3(90f, 0f, 84f), new Vector3(97f, 0f, 76f), new Vector3(101f, 0f, 64f),
            new Vector3(106f, 0f, 52f), new Vector3(111f, 0f, 38f), new Vector3(111f, 0f, 29f), new Vector3(110.5f, 0f, 25.5f));

        // Normal patrol along the southern trench.
        refs.enemyFront = PlaceEnemy(f, "Enemy_FrontLine", NormalProfilePath, new Vector3(104f, 0f, 12f),
            new Vector3(104f, 0f, 8f), new Vector3(106f, 0f, 22f), new Vector3(104f, 0f, 40f), new Vector3(112f, 0f, 44f), new Vector3(114f, 0f, 14f));

        refs.frontCheckpoint = MakeCheckpoint(f, "Checkpoint_FrontLine", new Vector3(86.5f, 0.05f, 92f), 90f, 2.5f, true);
        refs.frontGoal = refs.frontCheckpoint.transform;

        refs.machineGun = MachineGun(f, new Vector3(124f, 0f, 104f));
        refs.shelling = Shelling(f, refs);
    }

    private static void OneWay(Transform parent, Refs refs)
    {
        // Gate across z 52..60 (origin at its middle), hinged at the south post; it opens from the east
        // (forward = +X) and swings west. Local +X points south (world -Z).
        Transform gate = Group("WireGate_OneWay", parent);
        gate.SetPositionAndRotation(new Vector3(84f, 0f, 56f), Quaternion.Euler(0f, 90f, 0f));
        Transform panel = Group("Panel", gate);
        panel.localPosition = new Vector3(4f, 0f, 0f); // the hinge
        Box("Wire", panel, new Vector3(-4f, 1.25f, 0f), new Vector3(8f, 2.5f, 0.12f), _metal);
        Box("Post_S", parent, new Vector3(84f, 1.4f, 51.8f), new Vector3(0.3f, 2.8f, 0.3f), _metal);
        Box("Post_N", parent, new Vector3(84f, 1.4f, 60.2f), new Vector3(0.3f, 2.8f, 0.3f), _metal);
        OneWayGate g = gate.gameObject.AddComponent<OneWayGate>();
        g.panel = panel;
        g.openAngle = -100f;
        g.openRadius = 4.5f;
    }

    // Aimed at the drag route home (yaw 212 = toward the south-west).
    private static GameObject MachineGun(Transform parent, Vector3 at) => MachineGun(parent, at, 212f, 40f, 68f);

    /// <summary>Sandbagged MG nest at 'at' facing 'yaw', sweeping 'cone' degrees out to 'range' m.</summary>
    internal static GameObject MachineGun(Transform parent, Vector3 at, float yaw, float cone, float range)
    {
        Transform nest = Group("MG_Nest", parent);
        nest.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        Box("Sandbags_Front", nest, new Vector3(0f, 0.5f, 1.4f), new Vector3(3.6f, 1f, 0.8f), _sandbag);
        Box("Sandbags_L", nest, new Vector3(-1.8f, 0.5f, 0.3f), new Vector3(0.8f, 1f, 2.6f), _sandbag);
        Box("Sandbags_R", nest, new Vector3(1.8f, 0.5f, 0.3f), new Vector3(0.8f, 1f, 2.6f), _sandbag);
        Box("Gun", nest, new Vector3(0f, 1.15f, 0.9f), new Vector3(0.3f, 0.25f, 0.9f), _metal);
        Box("Barrel", nest, new Vector3(0f, 1.2f, 1.7f), new Vector3(0.08f, 0.08f, 0.9f), _metal);
        Transform muzzle = Point(nest, "Muzzle", at + nest.rotation * new Vector3(0f, 1.25f, 2.2f), yaw);
        MachineGunNest mg = nest.gameObject.AddComponent<MachineGunNest>();
        mg.muzzle = muzzle;
        mg.coneAngle = cone;
        mg.range = range;
        mg.tracerMaterial = _effect;
        return nest.gameObject;
    }

    private static GameObject Shelling(Transform parent, Refs refs)
    {
        var go = new GameObject("Shelling_FrontLine");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(108f, 0f, 55f);
        ShellingZone z = go.AddComponent<ShellingZone>();
        z.size = new Vector2(40f, 106f); // x 88..128: the front-line checkpoint (x 86.5) stays outside
        z.effectMaterial = _effect;
        z.keepClear = new[]
        {
            refs.survivor2.transform, refs.frontCheckpoint.transform,
            Point(go.transform, "Clear_Gate", new Vector3(86f, 0f, 56f), 0f),
        };
        z.clearRadius = 4.5f;
        return go;
    }

    // ============================================================
    // MISSION
    // ============================================================
    private static void BuildMission(Transform root, Refs r)
    {
        var go = new GameObject("MissionDirector");
        go.transform.SetParent(root, false);
        MissionDirector m = go.AddComponent<MissionDirector>();
        r.extract1.target = r.survivor1; // each rescue counts only its own survivor
        r.extract2.target = r.survivor2;
        m.steps = new[]
        {
            new MissionDirector.Step
            {
                objective = "Follow the road north to the field hospital", goal = MissionDirector.Goal.Reach,
                place = r.hubGoal, radius = 10f, checkpointOnComplete = r.hubCheckpoint,
            },
            new MissionDirector.Step
            {
                objective = "A soldier is missing in the bombed houses. Hold right mouse to sniff his scent",
                goal = MissionDirector.Goal.FindScent, trail = r.trail1, body = r.survivor1,
                activateOnStart = new[] { r.trail1.gameObject },
            },
            new MissionDirector.Step
            {
                objective = "Drag him to the field hospital (E grabs and lets go)", goal = MissionDirector.Goal.Extract,
                body = r.survivor1, extraction = r.extract1,
                activateOnComplete = new[] { r.enemyCompound }, deactivateOnComplete = new[] { r.compoundBarrier },
            },
            new MissionDirector.Step
            {
                objective = "Cross the guarded compound north and find a way east. Hide (E), bark (left mouse), play dead (G)",
                goal = MissionDirector.Goal.Reach, place = r.frontGoal, radius = 3f,
                activateOnComplete = new[] { r.enemyFront }, checkpointOnComplete = r.frontCheckpoint,
            },
            new MissionDirector.Step
            {
                objective = "Find the second survivor on the front line. Watch for red rings: shells are coming",
                goal = MissionDirector.Goal.FindScent, trail = r.trail2, body = r.survivor2,
                activateOnStart = new[] { r.trail2.gameObject },
            },
            new MissionDirector.Step
            {
                objective = "Bring him home. The wire gate opens from this side; move between bursts",
                goal = MissionDirector.Goal.Extract, body = r.survivor2, extraction = r.extract2,
            },
        };
        m.silenceOnFinish = new[] { r.shelling, r.machineGun, r.enemyFront, r.enemyCompound };

        r.trail1.gameObject.SetActive(false);
        r.trail2.gameObject.SetActive(false);
        r.enemyCompound.SetActive(false);
        r.enemyFront.SetActive(false);
    }

    // ============================================================
    // PLACEMENT HELPERS
    // ============================================================
    internal static Draggable PlaceSurvivor(Transform parent, string name, Vector3 position, float yaw)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorPrefabPath);
        if (prefab == null)
            prefab = WoundedSoldierSetup.BuildPrefab();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.GetComponent<Draggable>();
    }

    internal static GameObject PlaceEnemy(Transform parent, string name, string profilePath, Vector3 position, params Vector3[] patrol)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
        if (prefab == null)
            prefab = EnemySoldierSetup.BuildPrefab();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.identity);

        Transform points = Group(name + "_Patrol", parent);
        var list = new List<Transform>();
        for (int i = 0; i < patrol.Length; i++)
            list.Add(Point(points, "P" + i, patrol[i], 0f));

        Stalker stalker = go.GetComponent<Stalker>();
        stalker.patrolPoints = list.ToArray();
        stalker.profile = AssetDatabase.LoadAssetAtPath<StalkerProfile>(profilePath);
        return go;
    }

    internal static ScentTrail Trail(Transform parent, string name, string scent, params Vector3[] points)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = points[0];
        for (int i = 0; i < points.Length; i++)
            Point(go.transform, i == points.Length - 1 ? "Source" : "P" + i, points[i], 0f);
        ScentTrail t = go.AddComponent<ScentTrail>();
        t.scentName = scent;
        t.hideWhenFound = true;
        return t;
    }

    internal static Checkpoint MakeCheckpoint(Transform parent, string name, Vector3 position, float yaw, float radius, bool onEnter)
    {
        Transform t = Point(parent, name, position, yaw);
        Checkpoint c = t.gameObject.AddComponent<Checkpoint>();
        c.radius = radius;
        c.triggerOnEnter = onEnter;
        return c;
    }

    internal static void Crack(Transform parent, string name, Vector3 a, Vector3 b, string prompt)
    {
        var gap = new GameObject(name);
        gap.transform.SetParent(parent, false);
        gap.transform.position = (a + b) * 0.5f;
        EscapePassage p = gap.AddComponent<EscapePassage>();
        p.promptText = prompt;
        p.endA = Point(gap.transform, "EndA", a, Quaternion.LookRotation(b - a).eulerAngles.y);
        p.endB = Point(gap.transform, "EndB", b, Quaternion.LookRotation(a - b).eulerAngles.y);
    }

    // ============================================================
    // PROPS
    // ============================================================
    /// <summary>Roofless ruined house: floor + walls with door gaps (side N/S/E/W, distance along the side, width).</summary>
    internal static void House(string name, Transform parent, float x0, float z0, float x1, float z1, params (char side, float at, float width)[] doors)
    {
        Transform h = Group(name, parent);
        Flat("Floor", h, x0, z0, x1, z1, 0.02f, _concrete);
        var sides = new Dictionary<char, (Vector2 a, Vector2 b)>
        {
            ['S'] = (new Vector2(x0, z0), new Vector2(x1, z0)), ['N'] = (new Vector2(x0, z1), new Vector2(x1, z1)),
            ['W'] = (new Vector2(x0, z0), new Vector2(x0, z1)), ['E'] = (new Vector2(x1, z0), new Vector2(x1, z1)),
        };
        foreach (var kv in sides)
        {
            var gaps = new List<(float, float, float)>();
            foreach (var d in doors)
                if (d.side == kv.Key)
                    gaps.Add((d.at, d.width, 0f));
            Wall("Wall_" + kv.Key, h, kv.Value.a, kv.Value.b, HouseHeight, HouseThickness, _wall, gaps.ToArray());
        }
    }

    /// <summary>
    /// Straight wall from a to b (XZ) with openings (distance from a to the opening's center, width, height;
    /// height 0 = full-height gap, otherwise a hole that tall with wall above it).
    /// </summary>
    internal static void Wall(string name, Transform parent, Vector2 a, Vector2 b, float height, float thickness, Material mat,
                             params (float at, float width, float height)[] openings)
    {
        Transform w = Group(name, parent);
        Vector2 dir = (b - a).normalized;
        float length = Vector2.Distance(a, b);
        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        var sorted = new List<(float at, float width, float height)>(openings);
        sorted.Sort((p, q) => p.at.CompareTo(q.at));

        float start = 0f;
        int i = 0;
        foreach (var o in sorted)
        {
            float s = o.at - o.width * 0.5f, e = o.at + o.width * 0.5f;
            if (s > start)
                Segment(w, "Seg" + i++, a, dir, start, s, 0f, height, thickness, yaw, mat);
            if (o.height > 0f)
                Segment(w, "Lintel" + i++, a, dir, s, e, o.height, height, thickness, yaw, mat);
            start = e;
        }
        if (length > start)
            Segment(w, "Seg" + i, a, dir, start, length, 0f, height, thickness, yaw, mat);
    }

    private static void Segment(Transform parent, string name, Vector2 a, Vector2 dir, float from, float to, float y0, float y1,
                                float thickness, float yaw, Material mat)
    {
        Vector2 mid = a + dir * ((from + to) * 0.5f);
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(new Vector3(mid.x, (y0 + y1) * 0.5f, mid.y), Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = new Vector3(thickness, y1 - y0, to - from);
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    /// <summary>A trench: low sandbag parapets either side of a path through the points.</summary>
    internal static void Trench(Transform parent, string name, params Vector2[] points)
    {
        Transform t = Group(name, parent);
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector2 a = points[i], b = points[i + 1];
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * 1.1f;
            float len = Vector2.Distance(a, b);
            Wall("Parapet_L" + i, t, a + n + d * 0.6f, a + n + d * (len - 0.6f), 0.75f, 0.6f, _sandbag);
            Wall("Parapet_R" + i, t, a - n + d * 0.6f, a - n + d * (len - 0.6f), 0.75f, 0.6f, _sandbag);
            Vector2 mid = (a + b) * 0.5f;
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor" + i;
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.SetParent(t, false);
            floor.transform.SetPositionAndRotation(new Vector3(mid.x, 0.005f, mid.y), Quaternion.Euler(0f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 0f));
            floor.transform.localScale = new Vector3(2.2f, 0.005f, len + 1f);
            floor.GetComponent<Renderer>().sharedMaterial = _rubble;
        }
    }

    internal static void SandbagWall(Transform parent, string name, Vector3 center, float length, float yaw)
    {
        Rotated(name, parent, center + Vector3.up * 0.5f, new Vector3(length, 1f, 0.7f), yaw, _sandbag);
    }

    internal static void Crater(Transform parent, Vector3 center, float radius)
    {
        Transform c = Group("Crater", parent);
        c.position = center;
        Disc("Scorch", c, center, radius + 0.6f, 0.02f, _scorch);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f + radius;
            Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            Rotated("Rim", c, p + Vector3.up * 0.2f, new Vector3(radius * 0.7f, 0.4f, 0.6f), -a * Mathf.Rad2Deg + 90f, _rubble);
        }
    }

    private static void Rubble(Transform parent, Vector3 center, int count)
    {
        Transform r = Group("Rubble", parent);
        r.position = center;
        var rng = new System.Random((int)(center.x * 31 + center.z * 7));
        for (int i = 0; i < count; i++)
        {
            Vector3 p = center + new Vector3((float)rng.NextDouble() * 3f - 1.5f, 0f, (float)rng.NextDouble() * 3f - 1.5f);
            float s = 0.3f + (float)rng.NextDouble() * 0.5f;
            Rotated("Chunk", r, p + Vector3.up * s * 0.4f, new Vector3(s * 1.4f, s * 0.8f, s), (float)rng.NextDouble() * 180f, _rubble);
        }
    }

    internal static void Tent(Transform parent, string name, Vector3 center, float yaw)
    {
        Transform t = Group(name, parent);
        t.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        Box("Body", t, new Vector3(0f, 1.1f, 0f), new Vector3(5f, 2.2f, 3f), _tent, true, true);
        Box("Roof", t, new Vector3(0f, 2.35f, 0f), new Vector3(5.2f, 0.3f, 3.2f), _tent, true, true);
    }

    internal static void FallenSoldiers(Transform parent, Vector3 center)
    {
        Transform f = Group("FallenSoldiers_PlayDead", parent);
        f.position = center;
        Vector3[] offsets = { new Vector3(-1.5f, 0f, 0.5f), new Vector3(0.8f, 0f, -1f), new Vector3(1.9f, 0f, 1.2f) };
        float[] yaws = { 20f, 110f, -40f };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body" + i;
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(f, false);
            body.transform.position = center + offsets[i] + Vector3.up * 0.18f;
            body.transform.rotation = Quaternion.Euler(0f, yaws[i], 0f) * Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(0.45f, 0.85f, 0.3f);
            body.GetComponent<Renderer>().sharedMaterial = _body;
        }
    }

    // ============================================================
    // GEOMETRY HELPERS
    // ============================================================
    internal static Transform Group(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    internal static Transform Point(Transform parent, string name, Vector3 position, float yaw)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.transform;
    }

    /// <summary>Axis-aligned cube spanning min..max in world space.</summary>
    internal static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.SetPositionAndRotation((min + max) * 0.5f, Quaternion.identity);
        block.transform.localScale = max - min;
        block.GetComponent<Renderer>().sharedMaterial = mat;
        return block;
    }

    /// <summary>Flat ground marking (no collider: the ground below is walked on).</summary>
    internal static void Flat(string name, Transform parent, float x0, float z0, float x1, float z1, float y, Material mat)
    {
        GameObject go = Block(name, parent, new Vector3(x0, y - 0.005f, z0), new Vector3(x1, y, z1), mat);
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    internal static void Disc(string name, Transform parent, Vector3 center, float radius, float y, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, true);
        go.transform.position = new Vector3(center.x, y, center.z);
        go.transform.localScale = new Vector3(radius * 2f, 0.005f, radius * 2f);
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    internal static void Rotated(string name, Transform parent, Vector3 center, Vector3 size, float yaw, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    /// <summary>Cube at a local position of the parent (or world position if the parent is unrotated at the origin).</summary>
    internal static void Box(string name, Transform parent, Vector3 localCenter, Vector3 size, Material mat, bool collider = true, bool local = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localCenter;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider)
            Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    internal static void PointLight(string name, Transform parent, Vector3 position, Color color, float range, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.intensity = intensity;
    }

    // ============================================================
    // MATERIALS, ATMOSPHERE, BUILD SETTINGS
    // ============================================================
    internal static void CreateMaterials()
    {
        _ground = Cz("CZ_Dirt"); _road = Cz("CZ_Road"); _concrete = Cz("CZ_Concrete"); _wall = Cz("CZ_Wall");
        _wallDark = Cz("CZ_WallDark"); _rubble = Cz("CZ_Rubble"); _sandbag = Cz("CZ_Sandbag"); _metal = Cz("CZ_Metal");
        _burnt = Cz("CZ_Burnt"); _tent = Cz("CZ_Tent"); _crate = Cz("CZ_Crate"); _pad = Cz("CZ_Pad");
        _padMark = Cz("CZ_PadMark"); _beacon = Cz("CZ_Beacon"); _boundary = Cz("CZ_Boundary"); _scorch = Cz("CZ_Scorch");

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Greybox", "VerticalSlice");

        _effect = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/VS_HazardEffect.mat");
        if (_effect == null)
        {
            _effect = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "VS_HazardEffect" };
            HazardFx.SetupTransparent(_effect, Color.white);
            AssetDatabase.CreateAsset(_effect, MaterialFolder + "/VS_HazardEffect.mat");
        }

        _body = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/VS_FallenSoldier.mat");
        if (_body == null)
        {
            _body = new Material(_burnt) { name = "VS_FallenSoldier" };
            _body.SetColor("_BaseColor", new Color(0.27f, 0.3f, 0.22f));
            AssetDatabase.CreateAsset(_body, MaterialFolder + "/VS_FallenSoldier.mat");
        }
        AssetDatabase.SaveAssets();
    }

    /// <summary>Material by role for other builders (call CreateMaterials first).</summary>
    internal static Material Mat(string role) => role switch
    {
        "ground" => _ground, "road" => _road, "concrete" => _concrete, "wall" => _wall, "wallDark" => _wallDark,
        "rubble" => _rubble, "sandbag" => _sandbag, "metal" => _metal, "burnt" => _burnt, "tent" => _tent, "crate" => _crate,
        "pad" => _pad, "padMark" => _padMark, "beacon" => _beacon, "boundary" => _boundary, "scorch" => _scorch,
        "effect" => _effect, "body" => _body, _ => null,
    };

    private static Material Cz(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(CzMaterials + name + ".mat");
        if (m == null)
            Debug.LogWarning($"[VerticalSlice] Missing {CzMaterials}{name}.mat (build the combat zone once to create it).");
        return m;
    }

    private static void SetAtmosphere()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.45f, 0.42f, 0.38f);
        RenderSettings.fogStartDistance = 12f;
        RenderSettings.fogEndDistance = 70f;
    }

    private static void AddToBuildSettings()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (EditorBuildSettingsScene s in scenes)
            if (s.path == ScenePath)
                return;
        scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
