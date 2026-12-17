using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a block-only greybox of a small combat zone to test the rescue loop: find the wounded soldier, drag him
/// back to the extraction point. Menu: Tools > Combat Zone Greybox > Build Scene (build from a scene with the Dog,
/// e.g. Neighborhood_Greybox: the Dog, camera, light and volume are copied from it).
///
/// Layout (48 x 44 m, walled in). X runs west to east, Z south to north.
/// - Safe zone (south-west corner): sandbag walls, tent, crates and the extraction pad (green beacon). The dog starts here.
/// - Rubble street (x 17..27) going north, with car wrecks, a sandbag barricade with one gap, debris and barriers.
/// - Ruins: two on the west side, a warehouse (south-east) and the soldier's building (north-east). Jagged broken walls.
/// - Open yard between the eastern ruins: tank traps and a crater.
/// - The soldier lies in the back room of the north-east ruin, head toward the door.
///
/// Rebuilding overwrites CombatZone_Greybox.unity (hand edits are lost): change the layout here.
/// </summary>
public static class CombatZoneGreyboxBuilder
{
    public const string ScenePath = "Assets/Scenes/CombatZone_Greybox.unity";
    private const string MaterialFolder = "Assets/Greybox/CombatZone";
    private const string SoldierPrefabPath = "Assets/Characters/WoundedSoldier/WoundedSoldier.prefab";

    // ============================================================
    // LAYOUT (meters)
    // ============================================================
    private const float MapX = 48f, MapZ = 44f, BoundaryHeight = 3.5f, BoundaryThickness = 0.4f;
    private const float WallThickness = 0.35f, SandbagHeight = 1.1f, SandbagDepth = 0.6f;

    private static readonly Vector3 DogSpawn = new Vector3(12.5f, 0.05f, 8f);
    private const float DogSpawnYaw = 0f;

    private static readonly Vector3 ExtractionCenter = new Vector3(7f, 0f, 6.5f);
    private const float ExtractionRadius = 3f;

    private static readonly Vector3 SoldierPosition = new Vector3(41f, 0f, 35f);
    private const float SoldierYaw = -90f; // head (and collar) toward the west door

    private static readonly string[] CopiedObjects = { "Dog", "Main Camera", "Directional Light", "Global Volume" };

    // ============================================================
    // STATE
    // ============================================================
    private static Material _ground, _road, _concrete, _wall, _wallDark, _rubble, _sandbag, _metal, _burnt, _tent,
                            _crate, _pad, _padMark, _beacon, _fire, _boundary, _scorch;
    private static System.Random _rng;

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/Combat Zone Greybox/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Combat Zone Greybox", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (SceneManager.GetActiveScene().path == ScenePath)
        {
            EditorUtility.DisplayDialog("Combat Zone Greybox", "Open another scene with the Dog (e.g. Neighborhood_Greybox) and build from there.", "OK");
            return;
        }

        Debug.Log(Build());
    }

    /// <summary>Builds and saves the combat zone scene, then opens it. Returns a short report.</summary>
    public static string Build()
    {
        _rng = new System.Random(1944); // same layout every rebuild
        Scene source = SceneManager.GetActiveScene();
        CreateMaterials();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        string copied = CopyPlayerObjects(source, scene);

        SceneManager.SetActiveScene(scene);
        Transform root = new GameObject("CombatZone").transform;

        BuildGround(root);
        BuildBoundary(root);
        BuildSafeZone(root);
        BuildRuins(root);
        BuildStreetObstacles(root);
        BuildYard(root);
        string soldier = PlaceSoldier(root);
        SetAtmosphere();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return $"Built {ScenePath}. Copied: {copied}. {soldier}";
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
            dog.transform.SetPositionAndRotation(DogSpawn, Quaternion.Euler(0f, DogSpawnYaw, 0f));
            if (dog.TryGetComponent(out DogController controller))
                controller.cameraRig = rig;
            if (dog.TryGetComponent(out DogHiding hiding))
                hiding.cameraRig = rig;
            if (!dog.TryGetComponent(out DogDrag _))
                dog.AddComponent<DogDrag>();
        }
        if (rig != null && dog != null)
            rig.target = dog.transform;
        if (cam != null)
            cam.transform.SetPositionAndRotation(DogSpawn + new Vector3(0f, 1.2f, -2f), Quaternion.Euler(10f, DogSpawnYaw, 0f));

        return copies.Count == 0 ? "nothing (no Dog/Main Camera in the open scene)" : string.Join(", ", copies.Keys);
    }

    // ============================================================
    // GROUND, BOUNDARY, ATMOSPHERE
    // ============================================================
    private static void BuildGround(Transform root)
    {
        Transform ground = Group("Ground", root);
        Block("Dirt", ground, new Vector3(-2f, -0.5f, -2f), new Vector3(MapX + 2f, 0f, MapZ + 2f), _ground);
        Plate("Street", ground, new Vector3(17f, 0f, 12f), new Vector3(27f, 0.01f, MapZ), _road);
        Plate("CrossStreet", ground, new Vector3(0f, 0f, 12.5f), new Vector3(30f, 0.01f, 15.5f), _road);

        // Cracked slabs and scorch marks on the street (no colliders).
        for (int i = 0; i < 14; i++)
        {
            Vector3 c = new Vector3(Range(17.5f, 26.5f), 0.015f, Range(13f, 43f));
            Vector3 half = new Vector3(Range(0.25f, 0.6f), 0f, Range(0.25f, 0.6f));
            Plate("Scorch", ground, c - half, c + half + new Vector3(0f, 0.005f, 0f), _scorch);
        }
    }

    private static void BuildBoundary(Transform root)
    {
        Transform boundary = Group("Boundary", root);
        float t = BoundaryThickness, h = BoundaryHeight;
        Block("Wall_S", boundary, new Vector3(-t, 0f, -t), new Vector3(MapX + t, h, 0f), _boundary);
        Block("Wall_N", boundary, new Vector3(-t, 0f, MapZ), new Vector3(MapX + t, h, MapZ + t), _boundary);
        Block("Wall_W", boundary, new Vector3(-t, 0f, 0f), new Vector3(0f, h, MapZ), _boundary);
        Block("Wall_E", boundary, new Vector3(MapX, 0f, 0f), new Vector3(MapX + t, h, MapZ), _boundary);
    }

    private static void SetAtmosphere()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.45f, 0.42f, 0.38f);
        RenderSettings.fogStartDistance = 10f;
        RenderSettings.fogEndDistance = 55f;
    }

    // ============================================================
    // SAFE ZONE + EXTRACTION
    // ============================================================
    private static void BuildSafeZone(Transform root)
    {
        Transform safe = Group("SafeZone", root);

        // Sandbag walls: north side (entrance gap x 11..14) and east side. South/west = map boundary.
        Sandbags(safe, new Vector3(0f, 0f, 12f), new Vector3(11f, 0f, 12f));
        Sandbags(safe, new Vector3(14f, 0f, 12f), new Vector3(16f, 0f, 12f));
        Sandbags(safe, new Vector3(16f, 0f, 0f), new Vector3(16f, 0f, 12f));

        // Tent, crates, barrels along the walls (away from the pad and the walking line).
        Prop("Tent", safe, new Vector3(13.7f, 1f, 2.6f), Quaternion.identity, new Vector3(3.6f, 2f, 3f), _tent);
        Prop("Tent_Roof", safe, new Vector3(13.7f, 2.15f, 2.6f), Quaternion.identity, new Vector3(3.8f, 0.3f, 3.2f), _tent);
        Prop("Crate_A", safe, new Vector3(1.2f, 0.4f, 10.8f), Quaternion.Euler(0f, 10f, 0f), new Vector3(0.8f, 0.8f, 0.8f), _crate);
        Prop("Crate_B", safe, new Vector3(2.2f, 0.4f, 10.9f), Quaternion.Euler(0f, -5f, 0f), new Vector3(0.8f, 0.8f, 0.8f), _crate);
        Prop("Crate_C", safe, new Vector3(1.6f, 1.1f, 10.8f), Quaternion.Euler(0f, 20f, 0f), new Vector3(0.7f, 0.6f, 0.7f), _crate);
        Prop("Crate_D", safe, new Vector3(3f, 0.4f, 1.2f), Quaternion.Euler(0f, 0f, 0f), new Vector3(1.2f, 0.8f, 0.8f), _crate);

        // Extraction pad (decorative, no step) + H + corner lamps + beacon column.
        Transform pad = Group("ExtractionPoint", safe);
        pad.position = ExtractionCenter;
        Vector3 c = ExtractionCenter;
        Plate("Pad", pad, c + new Vector3(-ExtractionRadius, 0.012f, -ExtractionRadius), c + new Vector3(ExtractionRadius, 0.02f, ExtractionRadius), _pad);
        Plate("H_Left", pad, c + new Vector3(-1.2f, 0.02f, -1.5f), c + new Vector3(-0.7f, 0.03f, 1.5f), _padMark);
        Plate("H_Right", pad, c + new Vector3(0.7f, 0.02f, -1.5f), c + new Vector3(1.2f, 0.03f, 1.5f), _padMark);
        Plate("H_Bar", pad, c + new Vector3(-0.7f, 0.02f, -0.25f), c + new Vector3(0.7f, 0.03f, 0.25f), _padMark);
        foreach (Vector2 corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
        {
            Vector3 p = c + new Vector3(corner.x, 0f, corner.y) * (ExtractionRadius - 0.3f);
            Plate("Lamp", pad, p + new Vector3(-0.15f, 0f, -0.15f), p + new Vector3(0.15f, 0.12f, 0.15f), _beacon);
        }

        GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beacon.name = "Beacon";
        beacon.transform.SetParent(pad, false);
        beacon.transform.position = c + Vector3.up * 9f;
        beacon.transform.localScale = new Vector3(0.12f, 9f, 0.12f);
        beacon.GetComponent<Renderer>().sharedMaterial = _beacon;
        beacon.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Object.DestroyImmediate(beacon.GetComponent<Collider>());

        var light = new GameObject("BeaconLight").AddComponent<Light>();
        light.transform.SetParent(pad, false);
        light.transform.position = c + Vector3.up * 2.5f;
        light.type = LightType.Point;
        light.color = new Color(0.3f, 1f, 0.4f);
        light.range = 8f;
        light.intensity = 3f;

        ExtractionPoint point = pad.gameObject.AddComponent<ExtractionPoint>();
        point.radius = ExtractionRadius;
    }

    internal static void Sandbags(Transform parent, Vector3 a, Vector3 b)
    {
        Transform row = Group("Sandbags", parent);
        Vector3 along = b - a;
        float length = along.magnitude, yaw = Quaternion.LookRotation(along).eulerAngles.y;
        // Two courses, the top one slightly narrower: reads as stacked bags.
        Box("Bags_Low", row, a, yaw, new Vector3(0f, SandbagHeight * 0.3f, length * 0.5f), new Vector3(SandbagDepth, SandbagHeight * 0.6f, length), _sandbag);
        Box("Bags_High", row, a, yaw, new Vector3(0f, SandbagHeight * 0.8f, length * 0.5f), new Vector3(SandbagDepth * 0.8f, SandbagHeight * 0.4f, length - 0.2f), _sandbag);
    }

    // ============================================================
    // RUINS
    // ============================================================
    private static void BuildRuins(Transform root)
    {
        Transform ruins = Group("Ruins", root);

        // West ruin 1 (x 2..14, z 17..26): two rooms, street side broken open.
        Transform w1 = Group("Ruin_West_1", ruins);
        Plate("Floor", w1, new Vector3(2f, 0f, 17f), new Vector3(14f, 0.02f, 26f), _concrete);
        RuinedWall(w1, new Vector3(2f, 0f, 17f), new Vector3(14f, 0f, 17f), 1.0f, 3.8f, new[] { (6f, 1.4f) });
        RuinedWall(w1, new Vector3(2f, 0f, 26f), new Vector3(14f, 0f, 26f), 1.5f, 4.2f, null);
        RuinedWall(w1, new Vector3(2f, 0f, 17f), new Vector3(2f, 0f, 26f), 2.0f, 4.5f, null);
        RuinedWall(w1, new Vector3(14f, 0f, 17f), new Vector3(14f, 0f, 26f), 0.6f, 3.0f, new[] { (2.5f, 2.4f), (7f, 1.5f) });
        RuinedWall(w1, new Vector3(8f, 0f, 17f), new Vector3(8f, 0f, 26f), 1.0f, 3.2f, new[] { (4.5f, 1.6f) });
        Pile(w1, new Vector3(4.5f, 0f, 23.5f), 1.6f, 14);
        Slab(w1, new Vector3(11f, 1.0f, 22f), Quaternion.Euler(0f, 15f, 24f), new Vector3(4.5f, 0.25f, 3.5f));

        // West ruin 2 (x 2..14, z 30..42): collapsed roof slab inside.
        Transform w2 = Group("Ruin_West_2", ruins);
        Plate("Floor", w2, new Vector3(2f, 0f, 30f), new Vector3(14f, 0.02f, 42f), _concrete);
        RuinedWall(w2, new Vector3(2f, 0f, 30f), new Vector3(14f, 0f, 30f), 1.2f, 4.0f, new[] { (9.5f, 2.0f) });
        RuinedWall(w2, new Vector3(2f, 0f, 42f), new Vector3(14f, 0f, 42f), 2.5f, 4.8f, null);
        RuinedWall(w2, new Vector3(2f, 0f, 30f), new Vector3(2f, 0f, 42f), 2.0f, 4.8f, null);
        RuinedWall(w2, new Vector3(14f, 0f, 30f), new Vector3(14f, 0f, 42f), 0.8f, 3.5f, new[] { (4f, 2.2f), (9f, 1.4f) });
        Slab(w2, new Vector3(6f, 1.4f, 36f), Quaternion.Euler(18f, 0f, -12f), new Vector3(6f, 0.3f, 7f));
        Pile(w2, new Vector3(11.5f, 0f, 39.5f), 1.4f, 12);

        // South-east warehouse (x 30..46, z 3..14): low broken walls, open toward the street.
        Transform se = Group("Ruin_Warehouse", ruins);
        Plate("Floor", se, new Vector3(30f, 0f, 3f), new Vector3(46f, 0.02f, 14f), _concrete);
        RuinedWall(se, new Vector3(30f, 0f, 3f), new Vector3(46f, 0f, 3f), 1.0f, 4.0f, null);
        RuinedWall(se, new Vector3(46f, 0f, 3f), new Vector3(46f, 0f, 14f), 1.5f, 4.5f, null);
        RuinedWall(se, new Vector3(30f, 0f, 14f), new Vector3(46f, 0f, 14f), 0.5f, 2.6f, new[] { (5f, 3f), (12f, 2f) });
        RuinedWall(se, new Vector3(30f, 0f, 3f), new Vector3(30f, 0f, 14f), 0.4f, 2.2f, new[] { (7.5f, 3.5f) });
        Pile(se, new Vector3(36f, 0f, 8f), 2.2f, 20);
        Pile(se, new Vector3(42.5f, 0f, 6f), 1.2f, 10);
        Slab(se, new Vector3(40f, 0.9f, 11f), Quaternion.Euler(-20f, 30f, 0f), new Vector3(5f, 0.3f, 3f));

        // North-east ruin: the soldier's building (x 30..46, z 27..42). West door -> front room -> inner door -> back room.
        Transform ne = Group("Ruin_Soldier", ruins);
        Plate("Floor", ne, new Vector3(30f, 0f, 27f), new Vector3(46f, 0.02f, 42f), _concrete);
        RuinedWall(ne, new Vector3(30f, 0f, 27f), new Vector3(46f, 0f, 27f), 1.2f, 4.2f, new[] { (11f, 1.8f) });
        RuinedWall(ne, new Vector3(30f, 0f, 42f), new Vector3(46f, 0f, 42f), 2.5f, 5.0f, null);
        RuinedWall(ne, new Vector3(46f, 0f, 27f), new Vector3(46f, 0f, 42f), 2.5f, 5.0f, null);
        RuinedWall(ne, new Vector3(30f, 0f, 27f), new Vector3(30f, 0f, 42f), 1.5f, 4.5f, new[] { (7.2f, 2.6f) });
        RuinedWall(ne, new Vector3(37f, 0f, 27f), new Vector3(37f, 0f, 42f), 2.0f, 3.6f, new[] { (8.2f, 2.6f) });
        Pile(ne, new Vector3(41f, 0f, 28.4f), 1.3f, 12);   // blocks the broken south hole
        Pile(ne, new Vector3(33f, 0f, 40f), 1.4f, 12);
        Slab(ne, new Vector3(43.5f, 1.3f, 39f), Quaternion.Euler(25f, 0f, 10f), new Vector3(4f, 0.3f, 4f));
        Prop("Helmet_Dropped", ne, new Vector3(34.5f, 0.12f, 33.2f), Quaternion.Euler(0f, 40f, 15f), new Vector3(0.3f, 0.2f, 0.35f), _metal);
        FireLight(ne, new Vector3(44f, 0.5f, 30f), 4f);
    }

    /// <summary>Broken wall from 'a' to 'b': short pieces of random height, with gaps (distance from 'a', width).</summary>
    internal static void RuinedWall(Transform parent, Vector3 a, Vector3 b, float minHeight, float maxHeight, (float at, float width)[] gaps)
    {
        Transform wall = Group("Wall", parent);
        Vector3 along = b - a;
        float length = along.magnitude, yaw = Quaternion.LookRotation(along).eulerAngles.y;

        float s = 0f;
        while (s < length - 0.01f)
        {
            float piece = Mathf.Min(Range(0.8f, 1.8f), length - s);
            float s1 = s + piece;

            // Cut the piece at any gap it overlaps.
            if (gaps != null)
                foreach (var gap in gaps)
                {
                    float g0 = gap.at - gap.width * 0.5f, g1 = gap.at + gap.width * 0.5f;
                    if (s >= g0 && s < g1) { s = g1; s1 = -1f; break; }
                    if (s1 > g0 && s < g0) s1 = g0;
                }
            if (s1 < 0f)
                continue;

            float h = Range(minHeight, maxHeight);
            Box("Piece", wall, a, yaw, new Vector3(0f, h * 0.5f, (s + s1) * 0.5f), new Vector3(WallThickness, h, s1 - s), Pick(_wall, _wallDark));
            s = s1;
        }

        // A little debris at the foot of the wall (low, the dog steps over it).
        int bits = Mathf.RoundToInt(length / 3f);
        for (int i = 0; i < bits; i++)
        {
            float at = Range(0.5f, length - 0.5f);
            bool inGap = false;
            if (gaps != null)
                foreach (var gap in gaps)
                    if (Mathf.Abs(at - gap.at) < gap.width * 0.5f + 0.6f) inGap = true;
            if (inGap)
                continue;
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 side = r * Vector3.right * (Range(0f, 1f) < 0.5f ? -0.45f : 0.45f);
            Prop("Debris", wall, a + r * new Vector3(0f, 0.08f, at) + side, Quaternion.Euler(Range(-15f, 15f), Range(0f, 360f), Range(-15f, 15f)),
                 new Vector3(Range(0.3f, 0.6f), 0.16f, Range(0.3f, 0.6f)), _rubble);
        }
    }

    /// <summary>Heap of broken concrete: blocks it (too steep and uneven to walk over).</summary>
    internal static void Pile(Transform parent, Vector3 center, float radius, int count)
    {
        Transform pile = Group("RubblePile", parent);
        for (int i = 0; i < count; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f), dist = Mathf.Sqrt(Range(0f, 1f)) * radius;
            float size = Mathf.Lerp(0.9f, 0.35f, dist / radius);
            Vector3 p = center + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            p.y = Mathf.Lerp(0.6f, 0.1f, dist / radius);
            Prop("Chunk", pile, p, Quaternion.Euler(Range(-30f, 30f), Range(0f, 360f), Range(-30f, 30f)),
                 new Vector3(size * Range(0.8f, 1.4f), size * Range(0.5f, 0.9f), size * Range(0.8f, 1.4f)), Pick(_rubble, _concrete));
        }
    }

    /// <summary>Broken floor/roof slab leaning at an angle; its lowest edge is pushed into the ground (never floats).</summary>
    internal static void Slab(Transform parent, Vector3 center, Quaternion rotation, Vector3 size)
    {
        GameObject slab = Prop("CollapsedSlab", parent, center, rotation, size, _concrete);
        float lowest = slab.GetComponent<Renderer>().bounds.min.y;
        slab.transform.position += Vector3.up * (-0.05f - lowest);
    }

    // ============================================================
    // STREET + YARD OBSTACLES
    // ============================================================
    private static void BuildStreetObstacles(Transform root)
    {
        Transform street = Group("Street", root);

        // The way back: north along the street, through the barricade gap (west side), past the wreck (east side).
        CarWreck(street, "Wreck_A", new Vector3(19f, 0f, 18f), 5f);
        Sandbags(street, new Vector3(21.5f, 0f, 23.5f), new Vector3(29f, 0f, 23.5f));   // barricade, gap x 17..21.5
        Prop("Barricade_Post", street, new Vector3(21.6f, 0.6f, 23.5f), Quaternion.identity, new Vector3(0.15f, 1.2f, 0.15f), _metal);
        CarWreck(street, "Wreck_B", new Vector3(24.5f, 0f, 29.5f), 35f);
        Pile(street, new Vector3(19f, 0f, 33f), 1.5f, 14);
        Jersey(street, new Vector3(18f, 0f, 38.5f), 90f);
        Jersey(street, new Vector3(21.5f, 0f, 38.5f), 80f);
        Jersey(street, new Vector3(25f, 0f, 40.5f), 20f);
        TankTrap(street, new Vector3(23.5f, 0f, 35.5f));
        TankTrap(street, new Vector3(26f, 0f, 19.5f));
        FireLight(street, new Vector3(19f, 1.3f, 18f), 3f);
        FireLight(street, new Vector3(24.5f, 1.3f, 29.5f), 2.5f);

        // Cross street between the safe zone and the street: one wreck, room to pass both sides.
        CarWreck(street, "Wreck_C", new Vector3(23f, 0f, 9f), 80f);
        Jersey(street, new Vector3(27.5f, 0f, 6f), 0f);
    }

    private static void BuildYard(Transform root)
    {
        Transform yard = Group("Yard", root);

        // Tank-trap field (x 30..45, z 16..25): spaced so the dog can weave through, tight with the body.
        for (int ix = 0; ix < 5; ix++)
            for (int iz = 0; iz < 3; iz++)
            {
                if ((ix + iz) % 2 == 1) continue;
                TankTrap(yard, new Vector3(31.5f + ix * 3f + Range(-0.4f, 0.4f), 0f, 17.5f + iz * 3.2f + Range(-0.4f, 0.4f)));
            }

        // Crater: ring of low rubble with a dark scorched center.
        Vector3 crater = new Vector3(42f, 0f, 21f);
        Plate("CraterScorch", yard, crater + new Vector3(-2f, 0.01f, -2f), crater + new Vector3(2f, 0.02f, 2f), _burnt);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2f / 12f;
            Prop("CraterRim", yard, crater + new Vector3(Mathf.Cos(a) * 2.3f, 0.12f, Mathf.Sin(a) * 2.3f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, Range(-10f, 10f)),
                 new Vector3(0.7f, 0.24f, 1.3f), _rubble);
        }

        CarWreck(yard, "Wreck_Truck", new Vector3(36.5f, 0f, 24.5f), 100f, true);
    }

    internal static void CarWreck(Transform parent, string name, Vector3 position, float yaw, bool truck = false)
    {
        Transform car = Group(name, parent);
        car.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        float length = truck ? 6f : 4.2f;
        Local(car, "Body", new Vector3(0f, 0.55f, 0f), Quaternion.Euler(0f, 0f, 3f), new Vector3(1.9f, 0.9f, length), _burnt);
        Local(car, "Cabin", new Vector3(0.05f, 1.25f, truck ? 1.8f : -0.2f), Quaternion.Euler(4f, 0f, -6f), new Vector3(1.7f, 0.6f, truck ? 1.8f : 2.1f), _metal);
        Local(car, "Debris", new Vector3(1.4f, 0.1f, 0.8f), Quaternion.Euler(0f, 30f, 10f), new Vector3(0.6f, 0.15f, 0.9f), _metal);
    }

    internal static void Jersey(Transform parent, Vector3 position, float yaw)
    {
        Transform j = Group("ConcreteBarrier", parent);
        j.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        Local(j, "Base", new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector3(0.6f, 0.4f, 3f), _concrete);
        Local(j, "Top", new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(0.3f, 0.4f, 3f), _concrete);
    }

    /// <summary>Czech hedgehog: three crossed steel beams.</summary>
    internal static void TankTrap(Transform parent, Vector3 position)
    {
        Transform t = Group("TankTrap", parent);
        t.SetPositionAndRotation(position, Quaternion.Euler(0f, Range(0f, 360f), 0f));
        Local(t, "Beam_A", new Vector3(0f, 0.6f, 0f), Quaternion.Euler(45f, 0f, 0f), new Vector3(0.14f, 0.14f, 1.8f), _metal);
        Local(t, "Beam_B", new Vector3(0f, 0.6f, 0f), Quaternion.Euler(0f, 0f, 45f), new Vector3(1.8f, 0.14f, 0.14f), _metal);
        Local(t, "Beam_C", new Vector3(0f, 0.6f, 0f), Quaternion.Euler(0f, 45f, -45f), new Vector3(1.8f, 0.14f, 0.14f), _metal);
    }

    internal static void FireLight(Transform parent, Vector3 position, float intensity)
    {
        var light = new GameObject("FireLight").AddComponent<Light>();
        light.transform.SetParent(parent, false);
        light.transform.position = position;
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.2f);
        light.range = 7f;
        light.intensity = intensity;
        Plate("Embers", parent, new Vector3(position.x - 0.3f, 0f, position.z - 0.3f), new Vector3(position.x + 0.3f, 0.05f, position.z + 0.3f), _fire);
    }

    // ============================================================
    // SOLDIER
    // ============================================================
    private static string PlaceSoldier(Transform root)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
        if (prefab == null)
            prefab = WoundedSoldierSetup.BuildPrefab();
        if (prefab == null)
            return "No soldier prefab (Tools > Wounded Soldier > Rebuild Prefab).";

        var soldier = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        soldier.transform.SetPositionAndRotation(SoldierPosition, Quaternion.Euler(0f, SoldierYaw, 0f));

        foreach (ExtractionPoint point in Object.FindObjectsByType<ExtractionPoint>(FindObjectsSortMode.None))
            point.target = soldier.GetComponent<Draggable>();
        return $"Soldier at {SoldierPosition}.";
    }

    // ============================================================
    // GEOMETRY HELPERS
    // ============================================================
    private static float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
    private static Material Pick(Material a, Material b) => _rng.NextDouble() < 0.5 ? a : b;

    /// <summary>Axis-aligned cube spanning min..max in world space.</summary>
    private static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, Material material)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.SetPositionAndRotation((min + max) * 0.5f, Quaternion.identity);
        block.transform.localScale = max - min;
        block.GetComponent<Renderer>().sharedMaterial = material;
        GameObjectUtility.SetStaticEditorFlags(block, StaticEditorFlags.BatchingStatic);
        return block;
    }

    /// <summary>Thin decorative plate without a collider.</summary>
    private static void Plate(string name, Transform parent, Vector3 min, Vector3 max, Material material)
    {
        GameObject plate = Block(name, parent, min, max, material);
        Object.DestroyImmediate(plate.GetComponent<Collider>());
    }

    /// <summary>A cube in a local frame (origin + yaw). The parent must be unscaled and unrotated.</summary>
    private static void Box(string name, Transform parent, Vector3 origin, float yaw, Vector3 localCenter, Vector3 size, Material material)
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Prop(name, parent, origin + rotation * localCenter, rotation, size, material);
    }

    /// <summary>A cube at a world position and rotation.</summary>
    private static GameObject Prop(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 size, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, true);
        box.transform.SetPositionAndRotation(position, rotation);
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.BatchingStatic);
        return box;
    }

    /// <summary>A cube in the parent's local space (the parent may be rotated, not scaled).</summary>
    private static void Local(Transform parent, string name, Vector3 localPosition, Quaternion localRotation, Vector3 size, Material material)
    {
        Prop(name, parent, parent.TransformPoint(localPosition), parent.rotation * localRotation, size, material);
    }

    private static Transform Group(string name, Transform parent)
    {
        var group = new GameObject(name);
        group.transform.SetParent(parent, false);
        return group.transform;
    }

    /// <summary>Lets another builder use the ruin/prop helpers: loads the materials and seeds the random layout.</summary>
    internal static void PrepareHelpers(int seed)
    {
        _rng = new System.Random(seed);
        CreateMaterials();
    }

    private static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Greybox"))
            AssetDatabase.CreateFolder("Assets", "Greybox");
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Greybox", "CombatZone");

        _ground = GetMaterial("CZ_Dirt", new Color(0.36f, 0.32f, 0.26f));
        _road = GetMaterial("CZ_Road", new Color(0.22f, 0.22f, 0.23f));
        _concrete = GetMaterial("CZ_Concrete", new Color(0.52f, 0.51f, 0.48f));
        _wall = GetMaterial("CZ_Wall", new Color(0.62f, 0.58f, 0.52f));
        _wallDark = GetMaterial("CZ_WallDark", new Color(0.48f, 0.45f, 0.41f));
        _rubble = GetMaterial("CZ_Rubble", new Color(0.42f, 0.39f, 0.35f));
        _sandbag = GetMaterial("CZ_Sandbag", new Color(0.55f, 0.50f, 0.36f));
        _metal = GetMaterial("CZ_Metal", new Color(0.25f, 0.25f, 0.27f));
        _burnt = GetMaterial("CZ_Burnt", new Color(0.12f, 0.11f, 0.10f));
        _tent = GetMaterial("CZ_Tent", new Color(0.33f, 0.38f, 0.25f));
        _crate = GetMaterial("CZ_Crate", new Color(0.45f, 0.40f, 0.25f));
        _pad = GetMaterial("CZ_Pad", new Color(0.16f, 0.17f, 0.17f));
        _padMark = GetMaterial("CZ_PadMark", new Color(0.85f, 0.85f, 0.80f));
        _beacon = GetMaterial("CZ_Beacon", new Color(0.30f, 1.00f, 0.40f), new Color(0.3f, 1.2f, 0.4f));
        _fire = GetMaterial("CZ_Embers", new Color(1.00f, 0.45f, 0.15f), new Color(1.5f, 0.5f, 0.1f));
        _boundary = GetMaterial("CZ_Boundary", new Color(0.40f, 0.38f, 0.35f));
        _scorch = GetMaterial("CZ_Scorch", new Color(0.17f, 0.16f, 0.15f));
    }

    private static Material GetMaterial(string name, Color color, Color? emission = null)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
            : Shader.Find("Standard");

        material = new Material(shader) { color = color };
        if (emission.HasValue)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission.Value);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
