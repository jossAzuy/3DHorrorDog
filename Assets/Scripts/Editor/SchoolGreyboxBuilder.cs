using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a block-only greybox of the school's upper floor (demo level) in its own scene,
/// to test how the dog feels at real-world scale. Menu: Tools > School Greybox > Build Scene.
///
/// Scale: classrooms 8 x 8 m, corridor 4 m wide, building 88 x 20 m, walls 3.2 m high,
/// doors 1.2 x 2.2 m. X runs west to east, Z runs south to north (north = top of the plan).
///
/// The Dog, Main Camera, Directional Light and Global Volume are copied from the scene that
/// is open when you build, so the dog plays the same as in the main scene.
/// Rebuilding overwrites School_Greybox.unity (hand edits to it are lost).
/// </summary>
public static partial class SchoolGreyboxBuilder
{
    public const string ScenePath = "Assets/Scenes/School_Greybox.unity";
    private const string MaterialFolder = "Assets/Greybox";

    // ============================================================
    // DIMENSIONS (meters)
    // ============================================================
    private const float WallHeight = 3.2f;
    private const float WallThickness = 0.2f;
    private const float ExteriorThickness = 0.3f;
    private const float DoorWidth = 1.2f;
    private const float DoorHeight = 2.2f;
    private const float FloorThickness = 0.2f;

    private const float BuildingLength = 88f;   // x: 0 (west) .. 88 (east)
    private const float CorridorSouth = 8f;     // z: south rooms 0..8, corridor 8..12, north rooms 12..20
    private const float CorridorNorth = 12f;
    private const float BuildingNorth = 20f;

    // Auditorium (north of AV / Store / Janitor) and gym (north of 206 / Team / Store / Workroom).
    private const float AuditoriumWest = 8f, AuditoriumEast = 28f, AuditoriumNorth = 40f, StageDepth = 6f, StageHeight = 0.9f;
    private const float GymWest = 56f, GymEast = 80f, GymNorth = 36f;

    private static readonly Vector3 DogSpawn = new Vector3(3f, 0.05f, 10f);
    private const float DogSpawnYaw = 90f; // facing east, down the corridor

    // Rooms: west/east edges along x, name, and the x of the door to the corridor (NaN = no door).
    private static readonly float[] NorthEdges = { 0f, 8f, 16f, 20f, 24f, 36f, 40f, 44f, 52f, 60f, 68f, 72f, 80f, 88f };
    private static readonly string[] NorthNames = { "207", "AV", "Store", "Janitor", "Music", "Records", "Stair C", "208", "206", "Team", "Store 2", "Workroom", "211" };
    private static readonly float[] NorthDoors = { 1.6f, 12f, 18f, 22f, 30f, 38f, 42f, 46f, 54f, 62f, 70f, 76f, 86f };

    private static readonly float[] SouthEdges = { 0f, 4f, 20f, 28f, 36f, 40f, 48f, 56f, 64f, 68f, 72f, 80f, 84f, 88f };
    private static readonly string[] SouthNames = { "Stair A", "Library", "Art", "203 (sealed)", "Counselor", "201", "202", "Home Ec", "WC", "WC 2", "204", "Seminar", "Stair B" };
    private static readonly float[] SouthDoors = { 2f, 13.5f, 24f, float.NaN, 38f, 42f, 54f, 60f, 66f, 70f, 74f, 82f, 86f };

    // Doors in the building's north wall (z = 20): into the auditorium (from AV, Janitor) and gym (from Team, Workroom).
    private static readonly float[] NorthWallDoors = { 12f, 22f, 64f, 76f };

    // Corridor lockers (decoration, solid): x ranges along the north and south corridor walls.
    private static readonly Vector2[] NorthLockers =
    {
        new Vector2(4.3f, 7.5f), new Vector2(24.3f, 25.9f), new Vector2(32.3f, 35.5f), new Vector2(48.3f, 51.7f),
        new Vector2(56.5f, 59.7f), new Vector2(65.9f, 67.5f), new Vector2(81.9f, 83.5f)
    };
    private static readonly Vector2[] SouthLockers =
    {
        new Vector2(4.3f, 7.5f), new Vector2(9.9f, 11.5f), new Vector2(16.3f, 19.5f), new Vector2(46.1f, 51.5f),
        new Vector2(76.3f, 79.5f)
    };

    // Escape gaps: narrow cracks in the walls between rooms (EscapePassage). x = partition, z = position along it.
    // Narrower than the dog's 0.42 m capsule, so it can only get through with E. Art -> 203 is the only way into
    // the sealed classroom.
    private const float CrackWidth = 0.35f, CrackHeight = 0.9f, CrackEndOffset = 0.6f;
    private static readonly (float x, float z, string name)[] Cracks =
    {
        (20f, 2f, "Library-Art"), (28f, 2f, "Art-203"), (48f, 2f, "201-202"), (68f, 2f, "WC-WC2"),
        (20f, 18f, "Store-Janitor"), (36f, 18f, "Music-Records"), (52f, 18f, "208-206"), (68f, 18f, "Team-Store2")
    };

    private static readonly Vector3 DropMarker = new Vector3(13.9f, 0f, 5.8f); // D: collapsed library floor
    private const float SealedRoomDoorX = 32f;                                   // X: barricaded classroom 203

    private static readonly string[] CopiedObjects = { "Dog", "Main Camera", "Directional Light", "Global Volume" };

    // ============================================================
    // MATERIALS
    // ============================================================
    private static Material _wall, _floor, _ground, _locker, _furniture, _hideFurniture, _dark, _drop, _sealed, _stage, _ceiling, _stairs;

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/School Greybox/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("School Greybox", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Build();
    }

    /// <summary>Builds and saves the greybox scene, then opens it. Returns a short report.</summary>
    public static string Build()
    {
        Scene source = SceneManager.GetActiveScene();
        CreateMaterials();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        string copied = CopyPlayerObjects(source, scene);

        // New objects go into the active scene: make it the greybox one.
        SceneManager.SetActiveScene(scene);
        var root = new GameObject("School_UpperFloor");

        BuildGround(root.transform);
        BuildFloors(root.transform);
        BuildWalls(root.transform);
        BuildAuditoriumAndGym(root.transform);
        BuildLockers(root.transform);
        BuildFurniture(root.transform);
        BuildEscapeGaps(root.transform);
        BuildMarkers(root.transform);
        BuildCeiling(root.transform);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        return $"Built {ScenePath}. Copied: {copied}";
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

        // Re-link the copies to each other (Instantiate keeps links inside one object, not between objects).
        copies.TryGetValue("Dog", out GameObject dog);
        copies.TryGetValue("Main Camera", out GameObject cam);
        ThirdPersonCamera rig = cam != null ? cam.GetComponent<ThirdPersonCamera>() : null;

        if (dog != null)
        {
            dog.transform.SetPositionAndRotation(DogSpawn, Quaternion.Euler(0f, DogSpawnYaw, 0f));

            if (dog.TryGetComponent(out DogController controller))
                controller.cameraRig = rig;
            if (dog.TryGetComponent(out DogHiding hiding))
                hiding.cameraRig = rig;
        }

        if (rig != null && dog != null)
            rig.target = dog.transform;

        if (cam != null && dog != null)
            cam.transform.position = DogSpawn + new Vector3(-3f, 1.2f, 0f);

        return copies.Count == 0 ? "nothing (no Dog/Main Camera in the open scene)" : string.Join(", ", copies.Keys);
    }

    // ============================================================
    // GEOMETRY
    // ============================================================
    private static void BuildGround(Transform root)
    {
        // Courtyards and surroundings, just under the building floor.
        Block("Ground", root, new Vector3(-20f, -0.5f, -20f), new Vector3(110f, -0.02f, 60f), _ground);
    }

    private static void BuildFloors(Transform root)
    {
        Transform floors = Group("Floors", root);

        Transform north = Group("North rooms", floors);
        for (int i = 0; i < NorthNames.Length; i++)
            Room(north, NorthNames[i], NorthEdges[i], NorthEdges[i + 1], CorridorNorth, BuildingNorth);

        Transform south = Group("South rooms", floors);
        for (int i = 0; i < SouthNames.Length; i++)
            Room(south, SouthNames[i], SouthEdges[i], SouthEdges[i + 1], 0f, CorridorSouth);

        Room(floors, "Corridor", 0f, BuildingLength, CorridorSouth, CorridorNorth);
        Room(floors, "Auditorium", AuditoriumWest, AuditoriumEast, BuildingNorth, AuditoriumNorth);
        Room(floors, "Gym", GymWest, GymEast, BuildingNorth, GymNorth);
    }

    private static void Room(Transform parent, string name, float x0, float x1, float z0, float z1)
    {
        Transform room = Group("Room_" + name, parent);
        Block("Floor", room, new Vector3(x0, -FloorThickness, z0), new Vector3(x1, 0f, z1), _floor);
        Label(room, name, new Vector3((x0 + x1) * 0.5f, 0.01f, (z0 + z1) * 0.5f));
    }

    private static void BuildWalls(Transform root)
    {
        Transform walls = Group("Walls", root);

        // Outside of the main block.
        WallX(walls, "Exterior_South", 0f, 0f, BuildingLength, null, ExteriorThickness);
        WallZ(walls, "Exterior_West", 0f, 0f, BuildingNorth, null, ExteriorThickness);
        WallZ(walls, "Exterior_East", BuildingLength, 0f, BuildingNorth, null, ExteriorThickness);
        WallX(walls, "Exterior_North", BuildingNorth, 0f, BuildingLength, NorthWallDoors, ExteriorThickness);

        // Corridor walls, with a door into every room (none into the sealed classroom).
        WallX(walls, "Corridor_North", CorridorNorth, 0f, BuildingLength, NorthDoors, WallThickness);
        WallX(walls, "Corridor_South", CorridorSouth, 0f, BuildingLength, SouthDoors, WallThickness);

        // Walls between rooms.
        for (int i = 1; i < NorthEdges.Length - 1; i++)
            WallZ(walls, "Partition_N_" + NorthEdges[i], NorthEdges[i], CorridorNorth, BuildingNorth, null, WallThickness, CracksAt(NorthEdges[i]));
        for (int i = 1; i < SouthEdges.Length - 1; i++)
            WallZ(walls, "Partition_S_" + SouthEdges[i], SouthEdges[i], 0f, CorridorSouth, null, WallThickness, CracksAt(SouthEdges[i]));
    }

    private static float[] CracksAt(float x)
    {
        var list = new List<float>();
        foreach (var crack in Cracks)
        {
            if (Mathf.Approximately(crack.x, x))
                list.Add(crack.z);
        }
        return list.ToArray();
    }

    private static void BuildEscapeGaps(Transform root)
    {
        Transform gaps = Group("EscapeGaps", root);
        foreach (var crack in Cracks)
        {
            var gap = new GameObject("EscapeGap_" + crack.name);
            gap.transform.SetParent(gaps, false);
            gap.transform.position = new Vector3(crack.x, 0f, crack.z);

            EscapePassage passage = gap.AddComponent<EscapePassage>();
            passage.endA = Point(gap.transform, "EndA", new Vector3(crack.x - CrackEndOffset, 0f, crack.z), 90f);
            passage.endB = Point(gap.transform, "EndB", new Vector3(crack.x + CrackEndOffset, 0f, crack.z), 270f);
        }
    }

    private static void BuildAuditoriumAndGym(Transform root)
    {
        Transform hall = Group("Auditorium", root);
        WallZ(hall, "Wall_West", AuditoriumWest, BuildingNorth, AuditoriumNorth, null, ExteriorThickness);
        WallZ(hall, "Wall_East", AuditoriumEast, BuildingNorth, AuditoriumNorth, null, ExteriorThickness);
        WallX(hall, "Wall_North", AuditoriumNorth, AuditoriumWest, AuditoriumEast, null, ExteriorThickness);
        Block("Stage", hall, new Vector3(AuditoriumWest, 0f, AuditoriumNorth - StageDepth),
              new Vector3(AuditoriumEast, StageHeight, AuditoriumNorth), _stage);

        Transform gym = Group("Gym", root);
        WallZ(gym, "Wall_West", GymWest, BuildingNorth, GymNorth, null, ExteriorThickness);
        WallZ(gym, "Wall_East", GymEast, BuildingNorth, GymNorth, null, ExteriorThickness);
        WallX(gym, "Wall_North", GymNorth, GymWest, GymEast, null, ExteriorThickness);
    }

    private static void BuildLockers(Transform root)
    {
        Transform lockers = Group("Lockers", root);
        const float depth = 0.5f, height = 1.9f;
        float northFace = CorridorNorth - WallThickness * 0.5f;
        float southFace = CorridorSouth + WallThickness * 0.5f;

        foreach (Vector2 range in NorthLockers)
            Block("Lockers", lockers, new Vector3(range.x, 0f, northFace - depth), new Vector3(range.y, height, northFace), _locker);
        foreach (Vector2 range in SouthLockers)
            Block("Lockers", lockers, new Vector3(range.x, 0f, southFace), new Vector3(range.y, height, southFace + depth), _locker);
    }

    private static void BuildMarkers(Transform root)
    {
        Transform markers = Group("Markers", root);

        // D: one-way drop through the library's collapsed floor (the lower floor isn't built yet).
        GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        drop.name = "OneWayDrop_D (lower floor not built)";
        drop.transform.SetParent(markers, false);
        drop.transform.localPosition = DropMarker + new Vector3(0f, 0.01f, 0f);
        drop.transform.localScale = new Vector3(2.4f, 0.01f, 2.4f);
        Object.DestroyImmediate(drop.GetComponent<Collider>());
        drop.GetComponent<Renderer>().sharedMaterial = _drop;

        // X: classroom 203 has no door; a barricade sits where its door would be.
        Transform barricade = Group("Barricade_203", markers);
        float z = CorridorSouth + WallThickness * 0.5f;
        Block("Plank_1", barricade, new Vector3(SealedRoomDoorX - 0.9f, 0.3f, z), new Vector3(SealedRoomDoorX + 0.9f, 0.5f, z + 0.15f), _sealed);
        Block("Plank_2", barricade, new Vector3(SealedRoomDoorX - 0.9f, 1.1f, z), new Vector3(SealedRoomDoorX + 0.9f, 1.3f, z + 0.15f), _sealed);
        Block("Crate", barricade, new Vector3(SealedRoomDoorX - 0.4f, 0f, z + 0.15f), new Vector3(SealedRoomDoorX + 0.4f, 0.8f, z + 0.95f), _sealed);

        // Stairwells: dark plates where the stairs go down.
        Transform stairs = Group("Stairwells", markers);
        StairPlate(stairs, "StairA_Down", SouthEdges[0], SouthEdges[1], 0f, CorridorSouth);
        StairPlate(stairs, "StairB_Down", SouthEdges[12], SouthEdges[13], 0f, CorridorSouth);
        StairPlate(stairs, "StairC_Down", NorthEdges[6], NorthEdges[7], CorridorNorth, BuildingNorth);
    }

    private static void StairPlate(Transform parent, string name, float x0, float x1, float z0, float z1)
    {
        GameObject plate = Block(name, parent, new Vector3(x0 + 0.5f, 0f, z0 + 1.5f), new Vector3(x1 - 0.5f, 0.01f, z1 - 0.5f), _stairs);
        Object.DestroyImmediate(plate.GetComponent<Collider>());
    }

    private static void BuildCeiling(Transform root)
    {
        // Off by default: turn it on to try the level dark and enclosed.
        Transform ceiling = Group("Ceiling (enable to test)", root);
        Block("Main", ceiling, new Vector3(0f, WallHeight, 0f), new Vector3(BuildingLength, WallHeight + 0.2f, BuildingNorth), _ceiling);
        Block("Auditorium", ceiling, new Vector3(AuditoriumWest, WallHeight + 2f, BuildingNorth), new Vector3(AuditoriumEast, WallHeight + 2.2f, AuditoriumNorth), _ceiling);
        Block("Gym", ceiling, new Vector3(GymWest, WallHeight + 2f, BuildingNorth), new Vector3(GymEast, WallHeight + 2.2f, GymNorth), _ceiling);
        ceiling.gameObject.SetActive(false);

        // The auditorium and gym are double height: raise their walls to meet that ceiling.
        Transform extra = Group("Tall hall walls", root);
        float y0 = WallHeight, y1 = WallHeight + 2f;
        Block("Auditorium_W", extra, new Vector3(AuditoriumWest - 0.15f, y0, BuildingNorth), new Vector3(AuditoriumWest + 0.15f, y1, AuditoriumNorth), _wall);
        Block("Auditorium_E", extra, new Vector3(AuditoriumEast - 0.15f, y0, BuildingNorth), new Vector3(AuditoriumEast + 0.15f, y1, AuditoriumNorth), _wall);
        Block("Auditorium_N", extra, new Vector3(AuditoriumWest, y0, AuditoriumNorth - 0.15f), new Vector3(AuditoriumEast, y1, AuditoriumNorth + 0.15f), _wall);
        Block("Auditorium_S", extra, new Vector3(AuditoriumWest, y0, BuildingNorth - 0.15f), new Vector3(AuditoriumEast, y1, BuildingNorth + 0.15f), _wall);
        Block("Gym_W", extra, new Vector3(GymWest - 0.15f, y0, BuildingNorth), new Vector3(GymWest + 0.15f, y1, GymNorth), _wall);
        Block("Gym_E", extra, new Vector3(GymEast - 0.15f, y0, BuildingNorth), new Vector3(GymEast + 0.15f, y1, GymNorth), _wall);
        Block("Gym_N", extra, new Vector3(GymWest, y0, GymNorth - 0.15f), new Vector3(GymEast, y1, GymNorth + 0.15f), _wall);
        Block("Gym_S", extra, new Vector3(GymWest, y0, BuildingNorth - 0.15f), new Vector3(GymEast, y1, BuildingNorth + 0.15f), _wall);
    }

    // ============================================================
    // WALL HELPERS
    // ============================================================

    /// <summary>A wall running west-east at 'z', from x0 to x1, with door gaps centred on 'doors'.</summary>
    private static void WallX(Transform parent, string name, float z, float x0, float x1, float[] doors, float thickness)
    {
        Transform wall = Group(name, parent);
        float half = thickness * 0.5f;
        float start = x0;

        foreach (float door in SortedDoors(doors, x0, x1))
        {
            float a = door - DoorWidth * 0.5f, b = door + DoorWidth * 0.5f;
            if (a > start)
                Block("Segment", wall, new Vector3(start, 0f, z - half), new Vector3(a, WallHeight, z + half), _wall);
            Block("Lintel", wall, new Vector3(a, DoorHeight, z - half), new Vector3(b, WallHeight, z + half), _wall);
            start = b;
        }

        if (x1 > start)
            Block("Segment", wall, new Vector3(start, 0f, z - half), new Vector3(x1, WallHeight, z + half), _wall);
    }

    /// <summary>A wall running south-north at 'x', from z0 to z1, with door gaps centred on 'doors'
    /// and low escape cracks centred on 'cracks'.</summary>
    private static void WallZ(Transform parent, string name, float x, float z0, float z1, float[] doors, float thickness, float[] cracks = null)
    {
        Transform wall = Group(name, parent);
        float half = thickness * 0.5f;
        float start = z0;

        var openings = new List<(float center, float width, float height)>();
        foreach (float door in SortedDoors(doors, z0, z1))
            openings.Add((door, DoorWidth, DoorHeight));
        foreach (float crack in SortedDoors(cracks, z0, z1))
            openings.Add((crack, CrackWidth, CrackHeight));
        openings.Sort((p, q) => p.center.CompareTo(q.center));

        foreach (var opening in openings)
        {
            float a = opening.center - opening.width * 0.5f, b = opening.center + opening.width * 0.5f;
            if (a > start)
                Block("Segment", wall, new Vector3(x - half, 0f, start), new Vector3(x + half, WallHeight, a), _wall);
            Block(opening.height < DoorHeight ? "AboveCrack" : "Lintel", wall,
                  new Vector3(x - half, opening.height, a), new Vector3(x + half, WallHeight, b), _wall);
            start = b;
        }

        if (z1 > start)
            Block("Segment", wall, new Vector3(x - half, 0f, start), new Vector3(x + half, WallHeight, z1), _wall);
    }

    private static List<float> SortedDoors(float[] doors, float min, float max)
    {
        var list = new List<float>();
        if (doors != null)
        {
            foreach (float door in doors)
            {
                if (!float.IsNaN(door) && door > min && door < max)
                    list.Add(door);
            }
        }
        list.Sort();
        return list;
    }

    // ============================================================
    // BASIC HELPERS
    // ============================================================

    /// <summary>A cube spanning min..max (world space; the parents of these blocks sit at the origin).</summary>
    private static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, Material material, bool worldSpace = false)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, worldSpace);
        block.transform.position = (min + max) * 0.5f;
        block.transform.rotation = Quaternion.identity;
        block.transform.localScale = max - min;
        block.GetComponent<Renderer>().sharedMaterial = material;
        GameObjectUtility.SetStaticEditorFlags(block, StaticEditorFlags.BatchingStatic);
        return block;
    }

    private static Transform Group(string name, Transform parent)
    {
        var group = new GameObject(name);
        group.transform.SetParent(parent, false);
        return group.transform;
    }

    private static Transform Point(Transform parent, string name, Vector3 position, float yaw)
    {
        var point = new GameObject(name);
        point.transform.SetParent(parent, true);
        point.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return point.transform;
    }

    /// <summary>Room name written flat on the floor, readable from above (north = up).</summary>
    private static void Label(Transform parent, string text, Vector3 position)
    {
        var label = new GameObject("Label");
        label.transform.SetParent(parent, false);
        label.transform.SetPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));

        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.characterSize = 0.12f;
        mesh.fontSize = 48;
        mesh.color = new Color(0.1f, 0.1f, 0.1f, 0.8f);

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
        {
            mesh.font = font;
            label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }
    }

    private static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets", "Greybox");

        _wall = GetMaterial("GB_Wall", new Color(0.78f, 0.78f, 0.76f));
        _floor = GetMaterial("GB_Floor", new Color(0.55f, 0.47f, 0.40f));
        _ground = GetMaterial("GB_Ground", new Color(0.38f, 0.40f, 0.32f));
        _locker = GetMaterial("GB_Locker", new Color(0.30f, 0.45f, 0.70f));
        _furniture = GetMaterial("GB_Furniture", new Color(0.45f, 0.36f, 0.28f));
        _hideFurniture = GetMaterial("GB_HidingFurniture", new Color(0.20f, 0.60f, 1.00f));
        _dark = GetMaterial("GB_Dark", new Color(0.12f, 0.13f, 0.14f));
        _drop = GetMaterial("GB_Marker_Drop", new Color(1.00f, 0.60f, 0.10f));
        _sealed = GetMaterial("GB_Marker_Sealed", new Color(0.80f, 0.15f, 0.15f));
        _stage = GetMaterial("GB_Stage", new Color(0.50f, 0.36f, 0.28f));
        _ceiling = GetMaterial("GB_Ceiling", new Color(0.60f, 0.60f, 0.60f));
        _stairs = GetMaterial("GB_Stairwell", new Color(0.15f, 0.15f, 0.15f));
    }

    private static Material GetMaterial(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
            : Shader.Find("Standard");

        material = new Material(shader) { color = color };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
