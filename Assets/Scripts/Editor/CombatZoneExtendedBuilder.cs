using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VS = VerticalSliceBuilder;
using CZ = CombatZoneGreyboxBuilder;
using HS = CombatZoneHidingSpots;

/// <summary>
/// Builds the extended combat zone (layout proposal A, "Straight to the front":
/// Docs/Layouts/CombatZone_NorthProposals.html). 48 x 140 m, X east / Z north:
/// - Area 1 (z 0..44): CombatZone_Greybox copied as it is, except an opening in its north wall where the street meets
///   it (x 17..30) and its patrol soldier, who is now a guard asleep against the wall next to the wounded soldier.
/// - Area 2 (z 48..92), market quarter: a sentry asleep behind a sandbag barricade across the street, an Easy patrol
///   around the market stalls (hiding spots), a tin shutter (bark lure), fallen soldiers (play dead), survivor 2 in the
///   church ruin, a forward aid post (safe zone, checkpoint, extraction) by the south gate.
/// - Area 3 (z 96..140), front line: an MG at the north end firing down the street (sandbags cross it with one gap), a
///   trench across the area (open at both ends), shelling, a Normal patrol around the bunker with survivor 3, and the
///   evac helipad in the north-west corner.
/// A MissionDirector runs the six objectives and shows the end screen. Rebuilding overwrites the scene and rereads
/// CombatZone_Greybox: change the new areas here, area 1 in CombatZone_Greybox.
/// </summary>
public static class CombatZoneExtendedBuilder
{
    public const string ScenePath = "Assets/Scenes/CombatZone_Extended_Greybox.unity";
    private const string SourcePath = "Assets/Scenes/CombatZone_Greybox.unity";
    private const string EasyProfilePath = "Assets/Enemies/Profiles/Stalker_Easy.asset";
    private const string NormalProfilePath = "Assets/Enemies/Profiles/Stalker_Normal.asset";

    private const float MapX = 48f, MapZ = 140f, BoundaryHeight = 3.5f, BoundaryThickness = 0.4f;
    private const float WallMin = 1.5f, WallMax = 3.8f; // ruin walls: never low enough to jump (dog jumps ~0.8 m)

    private static Material _ground, _road, _concrete, _metal, _sandbag, _tent, _crate, _pad, _padMark, _beacon, _boundary,
                            _scorch, _effect;

    /// <summary>Objects the mission wiring needs, filled in while building.</summary>
    private class Refs
    {
        public Draggable survivor1, survivor2, survivor3;
        public ScentTrail trail1, trail2, trail3;
        public ExtractionPoint extract1, extract2, extract3;
        public Checkpoint aidPost, frontGate;
        public GameObject guard, sentry, marketPatrol, frontPatrol, machineGun, shelling;
    }

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/Combat Zone Extended/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Combat Zone Extended", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        Debug.Log(Build());
    }

    /// <summary>Builds and saves the scene from CombatZone_Greybox, then leaves it open. Returns a short report.</summary>
    public static string Build()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourcePath) == null)
            return $"[CombatZoneExtended] {SourcePath} not found.";

        // Area 1 = the combat zone as it is: open it and save it under the new name (the original file is untouched).
        Scene scene = EditorSceneManager.OpenScene(SourcePath, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(scene, ScenePath);

        CZ.PrepareHelpers(2027);
        VS.CreateMaterials();
        LoadMaterials();

        var refs = new Refs();
        string area1 = AdaptArea1(refs);
        Transform root = new GameObject("CombatZone_North").transform;
        BuildFrame(root);
        BuildMarketQuarter(root, refs);
        BuildFrontLine(root, refs);
        BuildMission(root, refs);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AddToBuildSettings();
        int spots = Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        return $"[CombatZoneExtended] Built {ScenePath}. {area1} Hiding spots: {spots}.";
    }

    private static void LoadMaterials()
    {
        _ground = VS.Mat("ground"); _road = VS.Mat("road"); _concrete = VS.Mat("concrete"); _metal = VS.Mat("metal");
        _sandbag = VS.Mat("sandbag"); _tent = VS.Mat("tent"); _crate = VS.Mat("crate"); _pad = VS.Mat("pad");
        _padMark = VS.Mat("padMark"); _beacon = VS.Mat("beacon"); _boundary = VS.Mat("boundary"); _scorch = VS.Mat("scorch");
        _effect = VS.Mat("effect");
    }

    // ============================================================
    // AREA 1: the copied combat zone
    // ============================================================
    private static string AdaptArea1(Refs refs)
    {
        var notes = new List<string>();

        // Opening in the north wall where the street runs into it.
        GameObject wallN = GameObject.Find("CombatZone/Boundary/Wall_N");
        Transform boundary = wallN != null ? wallN.transform.parent : null;
        if (wallN != null)
        {
            Object.DestroyImmediate(wallN);
            VS.Block("Wall_N_West", boundary, new Vector3(-BoundaryThickness, 0f, 44f), new Vector3(17f, BoundaryHeight, 44f + BoundaryThickness), _boundary);
            VS.Block("Wall_N_East", boundary, new Vector3(30f, 0f, 44f), new Vector3(MapX + BoundaryThickness, BoundaryHeight, 44f + BoundaryThickness), _boundary);
            notes.Add("north wall opened");
        }

        // Every dog mechanic on.
        GameObject dog = GameObject.Find("Dog");
        if (dog != null)
            foreach (var type in new[] { typeof(DogDrag), typeof(DogHiding), typeof(DogEscape), typeof(DogBark), typeof(DogSmell), typeof(DogListen), typeof(DogPlayDead) })
            {
                var c = (MonoBehaviour)(dog.GetComponent(type) ?? dog.AddComponent(type));
                c.enabled = true;
            }

        // Survivor 1, his trail and the evac pad.
        refs.survivor1 = Object.FindAnyObjectByType<Draggable>();
        if (refs.survivor1 != null)
        {
            refs.survivor1.gameObject.name = "Survivor1";
            // Head just past the scent trail's last point (41.5, 35), like the other survivors.
            refs.survivor1.transform.position = new Vector3(42.3f, 0f, 35f);
            Record(refs.survivor1.transform);
        }
        refs.trail1 = Object.FindAnyObjectByType<ScentTrail>();
        refs.extract1 = Object.FindAnyObjectByType<ExtractionPoint>();
        if (refs.extract1 != null)
        {
            refs.extract1.target = refs.survivor1;
            refs.extract1.showObjective = false; // the MissionDirector shows the objectives
            refs.extract1.doneText = "Survivor 1 is safe";
        }

        // The patrol soldier becomes a guard who fell asleep watching the wounded soldier, leaning on the east wall.
        Stalker guard = Object.FindAnyObjectByType<Stalker>(FindObjectsInactive.Include);
        if (guard != null)
        {
            guard.gameObject.name = "Enemy_SleepingGuard";
            guard.gameObject.SetActive(true);
            guard.transform.SetPositionAndRotation(new Vector3(45.4f, 0f, 35f), Quaternion.Euler(0f, -90f, 0f));
            guard.startAsleep = true;
            guard.patrolPoints = new Transform[0];
            EnemySleepVisual visual = guard.GetComponent<EnemySleepVisual>() ?? guard.gameObject.AddComponent<EnemySleepVisual>();
            visual.leanBack = 10f;
            AssignSleepSounds(visual);
            Record(guard, visual, guard.transform);
            refs.guard = guard.gameObject;
            notes.Add("patrol soldier -> sleeping guard");
        }
        GameObject patrol = GameObject.Find("EnemySoldier_Patrol");
        if (patrol != null)
            Object.DestroyImmediate(patrol);

        return "Area 1: " + string.Join(", ", notes) + ".";
    }

    // ============================================================
    // FRAME: ground, streets, boundary and the walls between the areas
    // ============================================================
    private static void BuildFrame(Transform root)
    {
        Transform g = VS.Group("Ground", root);
        VS.Block("Dirt_North", g, new Vector3(-2f, -0.5f, 46f), new Vector3(MapX + 2f, 0f, MapZ + 2f), _ground);
        VS.Flat("Street_North", g, 17f, 44f, 27f, 136f, 0.01f, _road);
        VS.Flat("Gate1_Road", g, 27f, 44f, 30f, 48.4f, 0.01f, _road);
        VS.Flat("FrontLine_Scorched", g, 0f, 96f, MapX, MapZ, 0.006f, _scorch);

        Transform b = VS.Group("Boundary", root);
        float t = BoundaryThickness, h = BoundaryHeight;
        VS.Block("Wall_W", b, new Vector3(-t, 0f, 44f), new Vector3(0f, h, MapZ), _boundary);
        VS.Block("Wall_E", b, new Vector3(MapX, 0f, 44f), new Vector3(MapX + t, h, MapZ), _boundary);
        VS.Block("Wall_N", b, new Vector3(-t, 0f, MapZ), new Vector3(MapX + t, h, MapZ + t), _boundary);
        // Area 2's south wall (gate x 17..30), and the wall pair between areas 2 and 3 (gate x 17..27).
        VS.Block("Area2_S_West", b, new Vector3(0f, 0f, 48f), new Vector3(17f, h, 48f + t), _boundary);
        VS.Block("Area2_S_East", b, new Vector3(30f, 0f, 48f), new Vector3(MapX, h, 48f + t), _boundary);
        VS.Block("Area2_N_West", b, new Vector3(0f, 0f, 92f - t), new Vector3(17f, h, 92f), _boundary);
        VS.Block("Area2_N_East", b, new Vector3(27f, 0f, 92f - t), new Vector3(MapX, h, 92f), _boundary);
        VS.Block("Area3_S_West", b, new Vector3(0f, 0f, 96f), new Vector3(17f, h, 96f + t), _boundary);
        VS.Block("Area3_S_East", b, new Vector3(27f, 0f, 96f), new Vector3(MapX, h, 96f + t), _boundary);
        VS.Block("Gate2_Side_W", b, new Vector3(17f - t, 0f, 92f), new Vector3(17f, h, 96f), _boundary);
        VS.Block("Gate2_Side_E", b, new Vector3(27f, 0f, 92f), new Vector3(27f + t, h, 96f), _boundary);
    }

    // ============================================================
    // AREA 2: market quarter (stealth)
    // ============================================================
    private static void BuildMarketQuarter(Transform root, Refs refs)
    {
        Transform a = VS.Group("Area2_MarketQuarter", root);
        Transform spots = VS.Group("HidingSpots_Area2", a);

        // Forward aid post by the gate: safe zone, checkpoint, extraction for survivor 2.
        Transform aid = VS.Group("ForwardAidPost", a);
        VS.Flat("Floor", aid, 30.2f, 48.4f, 47.8f, 53f, 0.014f, _pad);
        VS.SandbagWall(aid, "Bags_W", new Vector3(34f, 0f, 53.3f), 8f, 0f);
        VS.SandbagWall(aid, "Bags_E", new Vector3(44.6f, 0f, 53.3f), 6.6f, 0f);
        VS.Tent(aid, "Tent", new Vector3(44.6f, 0f, 50.6f), 0f);
        VS.PointLight("Lamp", aid, new Vector3(36f, 2.5f, 50.5f), new Color(0.55f, 1f, 0.85f), 8f, 1.5f);
        var zone = new GameObject("SafeZone_AidPost");
        zone.transform.SetParent(aid, false);
        zone.transform.position = new Vector3(39f, 2f, 50.7f);
        zone.AddComponent<SafeZone>().size = new Vector3(17.4f, 6f, 4.6f);
        refs.extract2 = MakeExtraction(aid, "Extraction_Survivor2", new Vector3(35f, 0f, 50.7f), 2.8f, "Survivor 2 is safe");
        refs.aidPost = VS.MakeCheckpoint(aid, "Checkpoint_AidPost", new Vector3(33f, 0.05f, 50.7f), 0f, 2.5f, true);

        // West: schoolhouse and shop row.
        Ruin(a, "Schoolhouse", 2f, 54f, 14f, 66f, ('E', 6.5f, 2.4f), ('N', 4f, 1.6f));
        HS.Desk(spots, "Desk_Schoolhouse", new Vector3(6f, 0f, 59f), 90f);
        Ruin(a, "ShopRow", 2f, 70f, 14f, 89f, ('E', 4f, 2f), ('E', 14f, 2f), ('S', 9f, 1.6f));
        CZ.RuinedWall(a, new Vector3(2f, 0f, 79.5f), new Vector3(14f, 0f, 79.5f), WallMin, 3f, new[] { (6f, 1.4f) });
        HS.Crate(spots, "Crate_ShopRow", new Vector3(5f, 0f, 75.5f), 90f);
        Transform shutter = VS.Group("BarkLure_TinShutter", a);
        VS.Rotated("Shutter", shutter, new Vector3(14.3f, 1.1f, 86.8f), new Vector3(2.4f, 2.2f, 0.08f), 90f, _metal);

        // East: market stalls (hide under them) and the church ruin with survivor 2.
        Transform market = VS.Group("Market", a);
        Stall(market, spots, "Stall_1", new Vector3(33f, 0f, 60f), 180f);
        Stall(market, spots, "Stall_2", new Vector3(40.5f, 0f, 60f), 180f);
        Stall(market, spots, "Stall_3", new Vector3(33f, 0f, 66f), 0f);
        Stall(market, spots, "Stall_4", new Vector3(40.5f, 0f, 66f), 0f);
        Stall(market, spots, "Stall_5", new Vector3(37f, 0f, 71.5f), 90f);

        Ruin(a, "Church", 30f, 76f, 46f, 90f, ('W', 6f, 2.6f), ('S', 4f, 2f));
        Transform church = a.Find("Church");
        VS.Rotated("Pew_1", church, new Vector3(38f, 0.25f, 78.6f), new Vector3(3.4f, 0.5f, 0.6f), 0f, _crate);
        VS.Rotated("Pew_2", church, new Vector3(38f, 0.25f, 80.3f), new Vector3(3.4f, 0.5f, 0.6f), 0f, _crate);
        VS.Block("Altar", church, new Vector3(42.8f, 0f, 87.6f), new Vector3(44.8f, 1f, 88.8f), _concrete);
        HS.Crate(spots, "Crate_Church", new Vector3(44.6f, 0f, 79f), -90f);
        CZ.Pile(church, new Vector3(32.2f, 0f, 87.8f), 1.3f, 10);
        refs.survivor2 = VS.PlaceSurvivor(a, "Survivor2", new Vector3(40.5f, 0f, 84.4f), -90f);

        // The street: barricade with a sleeping sentry, fallen soldiers, a wreck to hide under.
        Transform street = VS.Group("Street", a);
        CZ.Sandbags(street, new Vector3(20f, 0f, 71f), new Vector3(27f, 0f, 71f)); // gap x 17..20
        VS.FallenSoldiers(street, new Vector3(21.5f, 0f, 60f));
        HS.Car(spots, "Wreck_Street", new Vector3(24f, 0f, 81f), 20f, Vector3.left);
        CZ.FireLight(street, new Vector3(24.6f, 1.3f, 82.2f), 2.5f);
        CZ.Jersey(street, new Vector3(25f, 0f, 55f), 10f);
        CZ.Jersey(street, new Vector3(19f, 0f, 88.5f), 80f);
        CZ.TankTrap(street, new Vector3(25.5f, 0f, 64f));
        CZ.Pile(street, new Vector3(26f, 0f, 89.5f), 1.1f, 10);

        refs.sentry = VS.PlaceEnemy(a, "Enemy_SleepingSentry", EasyProfilePath, new Vector3(22f, 0f, 72.3f));
        refs.sentry.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
        MakeSleeper(refs.sentry, 0f);

        refs.marketPatrol = VS.PlaceEnemy(a, "Enemy_MarketPatrol", EasyProfilePath, new Vector3(31.5f, 0f, 74f),
            new Vector3(31.5f, 0f, 57f), new Vector3(45.5f, 0f, 57f), new Vector3(45.5f, 0f, 74f), new Vector3(31.5f, 0f, 74f));

        refs.trail2 = VS.Trail(a, "ScentTrail_Survivor2", "Second survivor",
            new Vector3(22f, 0f, 49f), new Vector3(21f, 0f, 60f), new Vector3(18.5f, 0f, 68f), new Vector3(18.5f, 0f, 72.5f),
            new Vector3(21f, 0f, 77f), new Vector3(27f, 0f, 80.5f), new Vector3(30.5f, 0f, 82f), new Vector3(36f, 0f, 83.6f),
            new Vector3(39.3f, 0f, 84.3f));
    }

    // ============================================================
    // AREA 3: front line (danger)
    // ============================================================
    private static void BuildFrontLine(Transform root, Refs refs)
    {
        Transform f = VS.Group("Area3_FrontLine", root);
        Transform spots = VS.Group("HidingSpots_Area3", f);

        refs.frontGate = VS.MakeCheckpoint(f, "Checkpoint_FrontGate", new Vector3(19.5f, 0.05f, 97.5f), 0f, 2.5f, true);
        CZ.Jersey(f, new Vector3(19.5f, 0f, 100.5f), 90f);
        CZ.Jersey(f, new Vector3(25f, 0f, 101f), 95f);

        // West ruin, trench (open at both ends), craters.
        Ruin(f, "Ruin_West", 2f, 98f, 14f, 108f, ('E', 5f, 2.2f), ('N', 6f, 1.6f));
        HS.Desk(spots, "Desk_RuinWest", new Vector3(6f, 0f, 101.5f), 90f);
        VS.Trench(f, "Trench", new Vector2(3f, 114f), new Vector2(10f, 110f), new Vector2(18f, 113.5f), new Vector2(26f, 110.5f),
            new Vector2(34f, 113.5f), new Vector2(44.5f, 110f));
        VS.Crater(f, new Vector3(44f, 0f, 99f), 1.6f);
        VS.Crater(f, new Vector3(5f, 0f, 119f), 1.5f);
        VS.Crater(f, new Vector3(23f, 0f, 105f), 1.5f);
        HS.Car(spots, "Wreck_Van", new Vector3(38f, 0f, 105.5f), 75f, Vector3.back);
        CZ.FireLight(f, new Vector3(38.5f, 1.3f, 106.5f), 3f);
        HS.Crate(spots, "Crate_Trench", new Vector3(12f, 0f, 117.5f), 0f);
        CZ.Pile(f, new Vector3(3.5f, 0f, 123.5f), 1.2f, 10);

        // The MG fires down the street; sandbags cross it at z 121 with one 3 m gap (cross between bursts).
        refs.machineGun = VS.MachineGun(f, new Vector3(22f, 0f, 137.5f), 180f, 16f, 38f);
        VS.SandbagWall(f, "Cover_StreetWest", new Vector3(18.75f, 0f, 121.2f), 3.5f, 0f);
        VS.SandbagWall(f, "Cover_StreetEast", new Vector3(25.25f, 0f, 121.2f), 3.5f, 0f);
        VS.SandbagWall(f, "Cover_West", new Vector3(15.2f, 0f, 121.4f), 2.6f, 0f);
        VS.SandbagWall(f, "Cover_East", new Vector3(29.2f, 0f, 117f), 3f, 20f);

        // Bunker with survivor 3, Normal patrol around it.
        Ruin(f, "Bunker", 30f, 118f, 46f, 134f, ('S', 5f, 2.2f), ('W', 10f, 1.8f));
        HS.Crate(spots, "Crate_Bunker", new Vector3(43.2f, 0f, 131.2f), 180f);
        refs.survivor3 = VS.PlaceSurvivor(f, "Survivor3", new Vector3(40f, 0f, 127f), -150f);
        refs.frontPatrol = VS.PlaceEnemy(f, "Enemy_FrontPatrol", NormalProfilePath, new Vector3(28.5f, 0f, 116.3f),
            new Vector3(47f, 0f, 116.3f), new Vector3(47f, 0f, 137.3f), new Vector3(28.5f, 0f, 137.3f), new Vector3(28.5f, 0f, 116.3f));

        // Evac helipad, north-west.
        Transform pad = VS.Group("EvacHelipad", f);
        Vector3 c = new Vector3(8.5f, 0f, 132.5f);
        VS.Flat("Floor", pad, 2f, 126f, 15f, 139.6f, 0.012f, _pad);
        VS.Disc("Ring", pad, c, 4f, 0.03f, _padMark);
        VS.Disc("Inner", pad, c, 3.5f, 0.035f, _pad);
        VS.Flat("H_Left", pad, c.x - 1.3f, c.z - 1.6f, c.x - 0.8f, c.z + 1.6f, 0.04f, _padMark);
        VS.Flat("H_Right", pad, c.x + 0.8f, c.z - 1.6f, c.x + 1.3f, c.z + 1.6f, 0.04f, _padMark);
        VS.Flat("H_Bar", pad, c.x - 0.8f, c.z - 0.25f, c.x + 0.8f, c.z + 0.25f, 0.04f, _padMark);
        VS.PointLight("EvacLight", pad, c + Vector3.up * 4f, new Color(0.55f, 1f, 0.85f), 12f, 2f);
        VS.SandbagWall(pad, "Bags_E", new Vector3(15.4f, 0f, 133.5f), 11f, 90f);
        refs.extract3 = MakeExtraction(pad, "Extraction_Survivor3", c, 4f, "Survivor 3 is safe");

        // Shelling over the middle of the area (the gate, the helipad and survivor 3 stay clear).
        var go = new GameObject("Shelling_FrontLine");
        go.transform.SetParent(f, false);
        go.transform.position = new Vector3(24f, 0f, 112f);
        ShellingZone z = go.AddComponent<ShellingZone>();
        z.size = new Vector2(48f, 28f);
        z.effectMaterial = _effect;
        z.keepClear = new[] { refs.survivor3.transform, refs.frontGate.transform, VS.Point(go.transform, "Clear_Crossing", new Vector3(22f, 0f, 120f), 0f) };
        z.clearRadius = 4f;
        go.SetActive(false); // bombs off for now (user, 2026-12-17): switch the object on to bring them back
        refs.shelling = go;

        refs.trail3 = VS.Trail(f, "ScentTrail_Survivor3", "Third survivor",
            new Vector3(22f, 0f, 97.5f), new Vector3(30f, 0f, 100.5f), new Vector3(36.5f, 0f, 102.6f), new Vector3(42.5f, 0f, 102.6f), new Vector3(46.5f, 0f, 107f),
            new Vector3(46.5f, 0f, 113f), new Vector3(36f, 0f, 116.6f), new Vector3(35.4f, 0f, 119.5f), new Vector3(37.6f, 0f, 124.4f),
            new Vector3(39.2f, 0f, 126.2f));
    }

    // ============================================================
    // MISSION
    // ============================================================
    private static void BuildMission(Transform root, Refs r)
    {
        var go = new GameObject("MissionDirector");
        go.transform.SetParent(root, false);
        MissionDirector m = go.AddComponent<MissionDirector>();
        r.extract2.target = r.survivor2; // each rescue counts only its own survivor
        foreach (Draggable d in new[] { r.survivor1, r.survivor2, r.survivor3 })
        {
            d.dragSpeedMultiplier = 1f; // drag at walking speed (user, 2026-12-17)
            Record(d);
        }
        r.extract3.target = r.survivor3;
        m.steps = new[]
        {
            new MissionDirector.Step
            {
                objective = "A wounded soldier is somewhere ahead. Hold right mouse to sniff his scent and follow it",
                goal = MissionDirector.Goal.FindScent, trail = r.trail1, body = r.survivor1,
            },
            new MissionDirector.Step
            {
                objective = "Drag him to the helipad (E grabs and lets go). His guard is asleep: don't wake him",
                goal = MissionDirector.Goal.Extract, body = r.survivor1, extraction = r.extract1,
            },
            new MissionDirector.Step
            {
                objective = "Head north up the street and find the next survivor. A sentry sleeps at the barricade: walk, don't run",
                goal = MissionDirector.Goal.FindScent, trail = r.trail2, body = r.survivor2,
                activateOnStart = new[] { r.trail2.gameObject },
            },
            new MissionDirector.Step
            {
                objective = "Drag him to the forward aid post by the gate. Hide (E), bark (left mouse), play dead (G)",
                goal = MissionDirector.Goal.Extract, body = r.survivor2, extraction = r.extract2,
                checkpointOnComplete = r.aidPost,
            },
            new MissionDirector.Step
            {
                objective = "Find the last survivor on the front line. An MG covers the street",
                goal = MissionDirector.Goal.FindScent, trail = r.trail3, body = r.survivor3,
                activateOnStart = new[] { r.trail3.gameObject, r.frontPatrol, r.machineGun },
            },
            new MissionDirector.Step
            {
                objective = "Drag him to the helipad. Cross the street behind the sandbags, between bursts",
                goal = MissionDirector.Goal.Extract, body = r.survivor3, extraction = r.extract3,
            },
        };
        m.silenceOnFinish = new[] { r.shelling, r.machineGun, r.frontPatrol, r.marketPatrol, r.sentry, r.guard };
        m.endTitle = "RESCUE OPERATION";
        m.endSubtitle = "Three survivors brought home.";
    }

    // ============================================================
    // HELPERS
    // ============================================================
    /// <summary>Ruined building like area 1's: concrete floor, ragged walls with doorways (side, distance along it, width).</summary>
    private static void Ruin(Transform parent, string name, float x0, float z0, float x1, float z1, params (char side, float at, float width)[] doors)
    {
        Transform h = VS.Group(name, parent);
        VS.Flat("Floor", h, x0, z0, x1, z1, 0.02f, _concrete);
        var sides = new (char side, Vector3 a, Vector3 b)[]
        {
            ('S', new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0)), ('N', new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1)),
            ('W', new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1)), ('E', new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1)),
        };
        foreach (var s in sides)
        {
            var gaps = new List<(float at, float width)>();
            foreach (var d in doors)
                if (d.side == s.side)
                    gaps.Add((d.at, d.width));
            CZ.RuinedWall(h, s.a, s.b, WallMin, WallMax, gaps.Count > 0 ? gaps.ToArray() : null);
        }
    }

    /// <summary>Market stall the dog hides under: table, back board, awning; open on the side facing 'yaw'.</summary>
    private static void Stall(Transform parent, Transform spots, string name, Vector3 center, float yaw)
    {
        Transform s = VS.Group(name, parent);
        s.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        VS.Box("Top", s, new Vector3(0f, 0.95f, 0f), new Vector3(3.2f, 0.08f, 1.6f), _crate);
        foreach (float x in new[] { -1.5f, 1.5f })
            foreach (float z in new[] { -0.7f, 0.7f })
                VS.Box("Leg", s, new Vector3(x, 0.45f, z), new Vector3(0.08f, 0.9f, 0.08f), _metal);
        VS.Box("Back", s, new Vector3(0f, 0.45f, -0.76f), new Vector3(3f, 0.8f, 0.05f), _crate);
        foreach (float x in new[] { -1.6f, 1.6f })
            VS.Box("Post", s, new Vector3(x, 1.05f, -0.9f), new Vector3(0.06f, 2.1f, 0.06f), _metal);
        VS.Box("Awning", s, new Vector3(0f, 2.1f, -0.1f), new Vector3(3.4f, 0.06f, 2f), _tent, false);

        Vector3 forward = s.forward;
        HS.AddSpot(s.gameObject, "Hide under the stall", 1.9f, 60f, 12f,
            center, center + forward * 0.6f + Vector3.up * 0.25f, center + forward * 1.6f, yaw);
    }

    private static void MakeSleeper(GameObject enemy, float leanBack)
    {
        Stalker s = enemy.GetComponent<Stalker>();
        s.startAsleep = true;
        s.patrolPoints = new Transform[0];
        EnemySleepVisual v = enemy.GetComponent<EnemySleepVisual>() ?? enemy.AddComponent<EnemySleepVisual>();
        v.leanBack = leanBack;
        AssignSleepSounds(v);
        Record(s, v);
    }

    /// <summary>The user's snore (trimmed loop) and wake growl.</summary>
    private static void AssignSleepSounds(EnemySleepVisual v)
    {
        v.snoreClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Enemy/snore_loop.wav");
        v.growlClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Enemy/growl.wav");
        v.stirClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Enemy/snore_loud.wav");
    }

    /// <summary>Script changes to a prefab instance are only saved once recorded as overrides.</summary>
    private static void Record(params Object[] objects)
    {
        foreach (Object o in objects)
            if (PrefabUtility.IsPartOfPrefabInstance(o))
                PrefabUtility.RecordPrefabInstancePropertyModifications(o);
    }

    private static ExtractionPoint MakeExtraction(Transform parent, string name, Vector3 position, float radius, string done)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        ExtractionPoint e = go.AddComponent<ExtractionPoint>();
        e.radius = radius;
        e.showObjective = false;
        e.doneText = done;
        return e;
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
