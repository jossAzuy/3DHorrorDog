using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the snowy forest greybox from the user's layout (1 grid square = 1 m; X east, Z north, origin at the
/// layout's bottom-left). Route: west clearing (spawn, car to hide under, start of a scent trail) -> corridor east
/// (fallen trunk to jump, a cabin with a dead soldier at the end of the trail: tracking tutorial, not draggable) ->
/// north past a sleeping soldier (touch, running close or barking wakes him) and a barricade -> the patrol clearing
/// (Easy patrol, logs and rocks, a hollow rock to hide in) -> the survivor's cabin -> drag him into the safe zone.
/// Scent trails stay hidden until the dog sniffs at their start. The outer edges are a tree line; cabins and
/// barricades are wood. Rebuilding overwrites the scene: change the layout here.
/// </summary>
public static class SnowForestBuilder
{
    public const string ScenePath = "Assets/Scenes/SnowForest_Greybox.unity";
    private const string MaterialFolder = "Assets/Greybox/SnowForest";
    private const string SurvivorPrefabPath = "Assets/Characters/WoundedSoldier/WoundedSoldier.prefab";
    private const string EnemyPrefabPath = "Assets/Enemies/Soldier/EnemySoldier.prefab";
    private const string EasyProfilePath = "Assets/Enemies/Profiles/Stalker_Easy.asset";
    private const string SnowParticleMaterial = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat";
    private static readonly string[] CopiedObjects = { "Dog", "Main Camera", "Directional Light", "Global Volume", "GameAudio" };

    private const float EdgeHeight = 3f, EdgeThickness = 0.8f, CabinHeight = 2.8f, CabinThickness = 0.25f;
    private const float RockHeight = 1.3f, OpeningWidth = 1.6f;
    private static readonly Vector3 DogSpawn = new Vector3(6.5f, 0.05f, 11f);
    private const float DogSpawnYaw = 90f;

    private static Material _snow, _edge, _bark, _pine, _pineSnow, _rock, _wood, _safe, _burnt, _metal;

    // Walkable areas (for the trees outside the edges): rectangles x0, z0, x1, z1 and the clearing polygon.
    private static readonly Rect[] WalkRects =
    {
        Rect.MinMaxRect(16.3f, 7f, 48.4f, 11.6f),   // corridor
        Rect.MinMaxRect(29f, 11.6f, 35.5f, 17f),    // dead soldier's cabin
        Rect.MinMaxRect(43.9f, 11.6f, 48.4f, 24.5f), // north corridor
        Rect.MinMaxRect(48.4f, 15.1f, 49.8f, 18.4f), // sleeper's nook
        Rect.MinMaxRect(37.4f, 24.5f, 54f, 35f),    // patrol clearing
        Rect.MinMaxRect(54f, 27f, 59.1f, 35f),      // survivor's cabin
        Rect.MinMaxRect(54f, 24.5f, 67f, 27f),      // safe zone
    };
    private static readonly Vector2[] Clearing =
    {
        new Vector2(7f, 15.4f), new Vector2(15.9f, 15.4f), new Vector2(17f, 11.6f), new Vector2(17f, 7f),
        new Vector2(16.3f, 7f), new Vector2(14f, 4.1f), new Vector2(4.5f, 4.1f), new Vector2(4.5f, 7.2f), new Vector2(3.7f, 9.7f),
    };

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/Snow Forest/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Snow Forest", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (SceneManager.GetActiveScene().path == ScenePath)
        {
            EditorUtility.DisplayDialog("Snow Forest", "Open a scene with the Dog set up (CombatZone_Greybox) and build from there.", "OK");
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

        Transform root = new GameObject("SnowForest").transform;
        BuildGround(root);
        BuildEdges(root);
        BuildCabins(root);
        BuildObstacles(root);
        Transform spots = Group("HidingSpots", root);
        BuildHidingSpots(spots);
        int trees = BuildTrees(root);
        BuildActors(root, out Draggable survivor, out ScentTrail trailDead, out ScentTrail trailSurvivor, out GameObject patrol, out GameObject sleeper);
        BuildMission(root, survivor, trailDead, trailSurvivor, patrol, sleeper);
        SetAtmosphere(scene);
        int spotCount = spots.GetComponentsInChildren<HidingSpot>().Length;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return $"[SnowForest] Built {ScenePath}. Copied: {copied}. Trees: {trees}. Hiding spots: {spotCount}.";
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
        Quaternion yaw = Quaternion.Euler(0f, DogSpawnYaw, 0f);

        if (dog != null)
        {
            dog.transform.SetPositionAndRotation(DogSpawn, yaw);
            if (dog.TryGetComponent(out DogController controller))
                controller.cameraRig = rig;
            if (dog.TryGetComponent(out DogHiding hiding))
                hiding.cameraRig = rig;
            Enable<DogDrag>(dog); Enable<DogHiding>(dog); Enable<DogEscape>(dog); Enable<DogBark>(dog);
            Enable<DogSmell>(dog); Enable<DogListen>(dog); Enable<DogPlayDead>(dog);
            Enable<ThreatFeedback>(dog, false);
        }
        if (rig != null && dog != null)
            rig.target = dog.transform;
        if (cam != null)
        {
            cam.transform.SetPositionAndRotation(DogSpawn + yaw * new Vector3(0f, 1.2f, -2f), yaw * Quaternion.Euler(10f, 0f, 0f));
            AddSnowfall(cam.transform);
        }
        if (copies.TryGetValue("Directional Light", out GameObject sun) && sun.TryGetComponent(out Light light))
        {
            light.color = new Color(0.82f, 0.88f, 1f); // cold winter light
            light.intensity *= 0.85f;
        }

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

    /// <summary>Falling snow that follows the camera.</summary>
    private static void AddSnowfall(Transform cam)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(SnowParticleMaterial);
        if (mat == null)
            return;
        var go = new GameObject("Snowfall");
        go.transform.SetParent(cam, false);
        go.transform.localPosition = new Vector3(0f, 6f, 6f);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 7f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
        main.startColor = new Color(1f, 1f, 1f, 0.85f);
        main.gravityModifier = 0.05f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 3000;
        var emission = ps.emission;
        emission.rateOverTime = 260f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(26f, 0.5f, 26f);
        shape.rotation = new Vector3(90f, 0f, 0f);
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.3f;
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.8f, -0.5f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }

    // ============================================================
    // GROUND AND EDGES
    // ============================================================
    private static void BuildGround(Transform root)
    {
        Transform g = Group("Ground", root);
        Block("Snow", g, new Vector3(-12f, -0.5f, -12f), new Vector3(80f, 0f, 48f), _snow);
        Flat("SafeZone_Floor", g, 54.2f, 24.6f, 66.8f, 26.9f, 0.01f, _safe);
    }

    /// <summary>The playable area's outer edge: a dense tree line (solid), with trees outside it.</summary>
    private static void BuildEdges(Transform root)
    {
        Transform e = Group("ForestEdge", root);
        // West clearing.
        Edge(e, "Clearing", new Vector2(17f, 11.6f), new Vector2(15.9f, 15.4f), new Vector2(7f, 15.4f), new Vector2(3.7f, 9.7f),
             new Vector2(4.5f, 7.2f), new Vector2(4.5f, 4.1f), new Vector2(14f, 4.1f), new Vector2(16.3f, 7f));
        // Corridor.
        Edge(e, "Corridor_S", new Vector2(16.3f, 7f), new Vector2(48.4f, 7f), new Vector2(48.4f, 11.6f));
        Edge(e, "Corridor_N1", new Vector2(17f, 11.6f), new Vector2(29f, 11.6f));
        Edge(e, "Corridor_N2", new Vector2(35.5f, 11.6f), new Vector2(43.9f, 11.6f), new Vector2(43.9f, 24.5f), new Vector2(37.4f, 24.5f),
             new Vector2(37.4f, 35f), new Vector2(54f, 35f));
        // North corridor, east side, with the sleeper's nook.
        Edge(e, "North_E", new Vector2(48.4f, 11.6f), new Vector2(48.4f, 15.1f), new Vector2(49.8f, 15.1f), new Vector2(49.8f, 18.4f),
             new Vector2(48.4f, 18.4f), new Vector2(48.4f, 24.5f), new Vector2(54f, 24.5f), new Vector2(54f, 27f));
        // Safe zone.
        Edge(e, "SafeZone", new Vector2(54f, 24.5f), new Vector2(67f, 24.5f), new Vector2(67f, 27f), new Vector2(59.1f, 27f));
    }

    private static void Edge(Transform parent, string name, params Vector2[] points)
    {
        Transform t = Group("Edge_" + name, parent);
        for (int i = 0; i < points.Length - 1; i++)
            Wall("Seg" + i, t, points[i], points[i + 1], EdgeHeight, EdgeThickness, _edge, true);
    }

    // ============================================================
    // CABINS AND BARRICADES (wood)
    // ============================================================
    private static void BuildCabins(Transform root)
    {
        Transform c = Group("Cabins", root);

        // Dead soldier's cabin (x 29..35.5, z 11.6..17): two openings onto the corridor.
        Transform dead = Group("Cabin_DeadSoldier", c);
        Wall("W", dead, new Vector2(29f, 11.6f), new Vector2(29f, 17f), CabinHeight, CabinThickness, _wood);
        Wall("N", dead, new Vector2(29f, 17f), new Vector2(35.5f, 17f), CabinHeight, CabinThickness, _wood);
        Wall("E", dead, new Vector2(35.5f, 17f), new Vector2(35.5f, 11.6f), CabinHeight, CabinThickness, _wood);
        Wall("S", dead, new Vector2(29f, 11.6f), new Vector2(35.5f, 11.6f), CabinHeight, CabinThickness, _wood, false, (1.8f, OpeningWidth), (5.4f, OpeningWidth));

        // Survivor's cabin (x 54..59.1, z 27..35): door west (patrol clearing) and south (safe zone).
        Transform surv = Group("Cabin_Survivor", c);
        Wall("W", surv, new Vector2(54f, 27f), new Vector2(54f, 35f), CabinHeight, CabinThickness, _wood, false, (6.2f, OpeningWidth));
        Wall("N", surv, new Vector2(54f, 35f), new Vector2(59.1f, 35f), CabinHeight, CabinThickness, _wood);
        Wall("E", surv, new Vector2(59.1f, 35f), new Vector2(59.1f, 27f), CabinHeight, CabinThickness, _wood);
        Wall("S", surv, new Vector2(54f, 27f), new Vector2(59.1f, 27f), CabinHeight, CabinThickness, _wood, false, (3.3f, OpeningWidth));

        // Safe-zone fence along its north side, east of the cabin.
        Wall("SafeZone_Fence", c, new Vector2(59.1f, 27f), new Vector2(67f, 27f), 2.2f, 0.15f, _wood);

        // Barricade across the north corridor (gap on the west side).
        Wall("Barricade", c, new Vector2(43.9f, 13.5f), new Vector2(48.4f, 13.5f), 2.2f, 1f, _wood, false, (1.4f, 2f)); // wide enough for soldiers too
    }

    // ============================================================
    // OBSTACLES: fallen trunk, logs and rocks
    // ============================================================
    private static void BuildObstacles(Transform root)
    {
        Transform o = Group("Obstacles", root);

        // Fallen tree trunk across the corridor: jump over it.
        GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "FallenTrunk_Jump";
        trunk.transform.SetParent(o, false);
        trunk.transform.SetPositionAndRotation(new Vector3(22.2f, 0.25f, 9.3f), Quaternion.Euler(90f, 0f, 0f));
        trunk.transform.localScale = new Vector3(0.5f, 2.6f, 0.5f);
        trunk.GetComponent<Renderer>().sharedMaterial = _bark;
        Object.DestroyImmediate(trunk.GetComponent<Collider>());
        trunk.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f); // a box blocks the CharacterController cleanly

        // Clearing.
        Ridge(o, "Rock_Clearing_N", RockHeight, _rock, new Vector2(10.7f, 13.8f), new Vector2(12.2f, 11.2f));
        Ridge(o, "Log_Clearing_S", 1f, _bark, new Vector2(12.9f, 8.3f), new Vector2(12.9f, 5.3f));

        // Corridor, near the cover.
        Ridge(o, "Rock_Corridor_1", 1f, _rock, new Vector2(37.3f, 8.8f), new Vector2(38.3f, 7.8f));
        Ridge(o, "Rock_Corridor_2", 1f, _rock, new Vector2(39.6f, 8.5f), new Vector2(40.8f, 8.5f));

        // Patrol clearing.
        Ridge(o, "Logs_NW", RockHeight, _bark, new Vector2(42.3f, 31.5f), new Vector2(44f, 33.3f), new Vector2(45.1f, 33.6f));
        Ridge(o, "Logs_N", RockHeight, _bark, new Vector2(46.5f, 33.6f), new Vector2(49.6f, 33.6f), new Vector2(50.3f, 32.6f));
        Ridge(o, "Rocks_E", RockHeight, _rock, new Vector2(50.5f, 31f), new Vector2(50.9f, 27.7f), new Vector2(51.7f, 27.3f), new Vector2(53.5f, 27f));
        Ridge(o, "Log_SW", 1f, _bark, new Vector2(40.7f, 27f), new Vector2(43.2f, 27f));
    }

    /// <summary>A low wall of logs or rocks along the points (rounded joints).</summary>
    private static void Ridge(Transform parent, string name, float height, Material mat, params Vector2[] points)
    {
        Transform t = Group(name, parent);
        for (int i = 0; i < points.Length - 1; i++)
            Wall("Seg" + i, t, points[i], points[i + 1], height, 0.8f, mat, true);
    }

    // ============================================================
    // HIDING SPOTS
    // ============================================================
    private static void BuildHidingSpots(Transform spots)
    {
        CombatZoneHidingSpots.Car(spots, "Car_Clearing", new Vector3(7.6f, 0f, 7f), 70f, Vector3.forward);
        RockDen(spots, "HollowRock_Clearing", new Vector3(46.4f, 0f, 30.1f), 1.4f, 200f);
        RockDen(spots, "HollowRock_Corridor", new Vector3(46.5f, 0f, 9.1f), 1.25f, 270f);
    }

    /// <summary>Ring of rocks (a hollow boulder) with an opening facing 'openYaw'; the dog hides in the middle.</summary>
    private static void RockDen(Transform parent, string name, Vector3 center, float radius, float openYaw)
    {
        Transform den = Group(name, parent);
        den.position = center;
        Vector3 open = Quaternion.Euler(0f, openYaw, 0f) * Vector3.forward;
        for (int i = 0; i < 6; i++)
        {
            float yaw = openYaw + 30f + i * 60f;
            if (i == 5)
                break; // the sixth side is the opening
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = "Rock" + i;
            rock.transform.SetParent(den, false);
            rock.transform.SetPositionAndRotation(center + dir * radius + Vector3.up * 0.65f, Quaternion.LookRotation(dir));
            rock.transform.localScale = new Vector3(radius * 1.2f, 1.3f, 0.6f);
            rock.GetComponent<Renderer>().sharedMaterial = _rock;
        }
        GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roof.name = "Roof";
        roof.transform.SetParent(den, false);
        roof.transform.SetPositionAndRotation(center + Vector3.up * 1.4f, Quaternion.Euler(0f, openYaw, 0f));
        roof.transform.localScale = new Vector3(radius * 2.2f, 0.3f, radius * 2.2f);
        roof.GetComponent<Renderer>().sharedMaterial = _rock;

        float lookYaw = Quaternion.LookRotation(open).eulerAngles.y;
        CombatZoneHidingSpots.AddSpot(den.gameObject, "Hide in the hollow rock", radius + 1.4f, 55f, 12f,
            center, center + open * (radius * 0.6f) + Vector3.up * 0.3f, center + open * (radius + 1f), lookYaw);
    }

    // ============================================================
    // TREES (outside the edges)
    // ============================================================
    private static int BuildTrees(Transform root)
    {
        Transform t = Group("Trees", root);
        var rng = new System.Random(2027);
        int count = 0;
        for (float x = -8f; x <= 76f; x += 2.6f)
            for (float z = -8f; z <= 44f; z += 2.6f)
            {
                var p = new Vector2(x + (float)rng.NextDouble() * 1.6f - 0.8f, z + (float)rng.NextDouble() * 1.6f - 0.8f);
                float d = DistanceToWalkable(p);
                if (d < 1.3f || d > 9f)
                    continue;
                Pine(t, new Vector3(p.x, 0f, p.y), 5f + (float)rng.NextDouble() * 4f, rng);
                count++;
            }
        return count;
    }

    private static float DistanceToWalkable(Vector2 p)
    {
        float best = float.MaxValue;
        foreach (Rect r in WalkRects)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.y, 0f, p.y - r.yMax);
            best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
        }
        if (InPolygon(p, Clearing))
            return 0f;
        for (int i = 0; i < Clearing.Length; i++)
            best = Mathf.Min(best, SegmentDistance(p, Clearing[i], Clearing[(i + 1) % Clearing.Length]));
        return best;
    }

    private static bool InPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    /// <summary>Stylized snowy pine: trunk and three shrinking tiers, snow on the top. No colliders (outside the edges).</summary>
    private static void Pine(Transform parent, Vector3 at, float height, System.Random rng)
    {
        Transform tree = Group("Pine", parent);
        tree.SetPositionAndRotation(at, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
        Part(tree, PrimitiveType.Cylinder, new Vector3(0f, height * 0.2f, 0f), new Vector3(0.35f, height * 0.2f, 0.35f), _bark);
        float[] r = { 2.4f, 1.8f, 1.1f };
        for (int i = 0; i < 3; i++)
        {
            float y = height * (0.3f + i * 0.22f);
            float w = r[i] * height / 7f;
            Part(tree, PrimitiveType.Cylinder, new Vector3(0f, y, 0f), new Vector3(w, height * 0.1f, w), _pine);
            Part(tree, PrimitiveType.Cylinder, new Vector3(0f, y + height * 0.1f, 0f), new Vector3(w * 0.8f, 0.05f, w * 0.8f), _pineSnow);
        }
    }

    private static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    // ============================================================
    // SOLDIERS, TRAILS
    // ============================================================
    private static void BuildActors(Transform root, out Draggable survivor, out ScentTrail trailDead, out ScentTrail trailSurvivor,
                                    out GameObject patrol, out GameObject sleeper)
    {
        Transform a = Group("Actors", root);

        // Dead soldier: the tracking tutorial's end. Not draggable.
        Draggable dead = PlaceBody(a, "DeadSoldier", new Vector3(32.4f, 0f, 15.3f), -60f);
        Object.DestroyImmediate(dead);

        survivor = PlaceBody(a, "Survivor1", new Vector3(57.2f, 0f, 31.6f), 180f); // head toward the south door

        trailDead = Trail(a, "ScentTrail_DeadSoldier", "Fallen soldier",
            new Vector3(15.6f, 0f, 9.4f), new Vector3(22.2f, 0f, 9.8f), new Vector3(30.3f, 0f, 10.4f),
            new Vector3(31.4f, 0f, 12.6f), new Vector3(32.1f, 0f, 14.4f));
        trailSurvivor = Trail(a, "ScentTrail_Survivor", "Wounded soldier",
            new Vector3(47.2f, 0f, 19.5f), new Vector3(46.4f, 0f, 23.6f), new Vector3(39.5f, 0f, 25.8f), new Vector3(38.9f, 0f, 30.8f),
            new Vector3(42f, 0f, 34.3f), new Vector3(49.3f, 0f, 34.4f), new Vector3(53f, 0f, 33.2f), new Vector3(55.6f, 0f, 33f),
            new Vector3(57f, 0f, 32.2f));

        patrol = PlaceEnemy(a, "Enemy_Patrol", new Vector3(39.6f, 0f, 28.4f), 90f, false,
            new Vector3(40.6f, 0f, 30.5f), new Vector3(43.7f, 0f, 30.3f), new Vector3(45.8f, 0f, 32.3f), new Vector3(49.1f, 0f, 32.1f),
            new Vector3(49.2f, 0f, 26f), new Vector3(40.7f, 0f, 28.4f));
        sleeper = PlaceEnemy(a, "Enemy_Sleeping", new Vector3(48.8f, 0f, 16.7f), -90f, true);
    }

    private static Draggable PlaceBody(Transform parent, string name, Vector3 position, float yaw)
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

    private static GameObject PlaceEnemy(Transform parent, string name, Vector3 position, float yaw, bool asleep, params Vector3[] patrol)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
        if (prefab == null)
            prefab = EnemySoldierSetup.BuildPrefab();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        Stalker stalker = go.GetComponent<Stalker>();
        stalker.profile = AssetDatabase.LoadAssetAtPath<StalkerProfile>(EasyProfilePath);
        var list = new List<Transform>();
        if (patrol.Length > 0)
        {
            Transform points = Group(name + "_Patrol", parent);
            for (int i = 0; i < patrol.Length; i++)
                list.Add(Point(points, "P" + i, patrol[i], 0f));
        }
        stalker.patrolPoints = list.ToArray();
        if (asleep)
        {
            stalker.startAsleep = true;
            go.AddComponent<EnemySleepVisual>();
        }
        return go;
    }

    private static ScentTrail Trail(Transform parent, string name, string scent, params Vector3[] points)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = points[0];
        for (int i = 0; i < points.Length; i++)
            Point(go.transform, i == points.Length - 1 ? "Source" : "P" + i, points[i], 0f);
        ScentTrail t = go.AddComponent<ScentTrail>();
        t.scentName = scent;
        t.hideWhenFound = true;
        t.requireDiscovery = true;
        return t;
    }

    // ============================================================
    // MISSION
    // ============================================================
    private static void BuildMission(Transform root, Draggable survivor, ScentTrail trailDead, ScentTrail trailSurvivor,
                                     GameObject patrol, GameObject sleeper)
    {
        Transform m = Group("Mission", root);

        var zone = new GameObject("SafeZone");
        zone.transform.SetParent(m, false);
        zone.transform.position = new Vector3(60.5f, 2f, 25.75f);
        zone.AddComponent<SafeZone>().size = new Vector3(13f, 6f, 2.5f);

        var exGo = new GameObject("Extraction_Survivor");
        exGo.transform.SetParent(m, false);
        exGo.transform.position = new Vector3(60.5f, 0f, 25.75f);
        ExtractionPoint ex = exGo.AddComponent<ExtractionPoint>();
        ex.target = survivor;
        ex.radius = 4.2f;
        ex.showObjective = false;
        ex.doneText = "The survivor is safe";

        Transform cpT = Point(m, "Checkpoint_Corridor", new Vector3(44.6f, 0.05f, 9.3f), 0f);
        Checkpoint cp = cpT.gameObject.AddComponent<Checkpoint>();
        cp.radius = 2.5f;

        var dirGo = new GameObject("MissionDirector");
        dirGo.transform.SetParent(m, false);
        MissionDirector d = dirGo.AddComponent<MissionDirector>();
        d.steps = new[]
        {
            new MissionDirector.Step
            {
                objective = "Hold right mouse to sniff. Find where a scent trail starts, then follow it",
                goal = MissionDirector.Goal.FindScent, trail = trailDead,
            },
            new MissionDirector.Step
            {
                objective = "Too late for him. Head north and pick up a fresher scent. Don't wake the sleeping soldier",
                goal = MissionDirector.Goal.FindScent, trail = trailSurvivor, body = survivor,
            },
            new MissionDirector.Step
            {
                objective = "Drag him to the safe zone (E grabs and lets go)", goal = MissionDirector.Goal.Extract,
                body = survivor, extraction = ex,
            },
        };
        d.silenceOnFinish = new[] { patrol, sleeper };
        d.quietMomentTime = 3f;
        d.quietMomentText = "";
        d.endTitle = "SNOWY FOREST";
        d.endSubtitle = "The survivor is safe. Level complete.";
    }

    // ============================================================
    // GEOMETRY HELPERS
    // ============================================================
    /// <summary>Wall from a to b with full-height openings (distance from a to the center, width).</summary>
    private static void Wall(string name, Transform parent, Vector2 a, Vector2 b, float height, float thickness, Material mat,
                             bool extendEnds = false, params (float at, float width)[] openings)
    {
        Vector2 dir = (b - a).normalized;
        float length = Vector2.Distance(a, b);
        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        float pad = extendEnds ? thickness * 0.5f : 0f; // overlap at the corners
        var sorted = new List<(float at, float width)>(openings);
        sorted.Sort((p, q) => p.at.CompareTo(q.at));

        float start = -pad;
        int i = 0;
        foreach (var o in sorted)
        {
            float s = o.at - o.width * 0.5f;
            if (s > start)
                Segment(parent, name + "_" + i++, a, dir, start, s, height, thickness, yaw, mat);
            start = o.at + o.width * 0.5f;
        }
        if (length + pad > start)
            Segment(parent, name + "_" + i, a, dir, start, length + pad, height, thickness, yaw, mat);
    }

    private static void Segment(Transform parent, string name, Vector2 a, Vector2 dir, float from, float to, float height,
                                float thickness, float yaw, Material mat)
    {
        Vector2 mid = a + dir * ((from + to) * 0.5f);
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(new Vector3(mid.x, height * 0.5f, mid.y), Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = new Vector3(thickness, height, to - from);
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Transform Group(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static Transform Point(Transform parent, string name, Vector3 position, float yaw)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.transform;
    }

    private static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.SetPositionAndRotation((min + max) * 0.5f, Quaternion.identity);
        block.transform.localScale = max - min;
        block.GetComponent<Renderer>().sharedMaterial = mat;
        return block;
    }

    private static void Flat(string name, Transform parent, float x0, float z0, float x1, float z1, float y, Material mat)
    {
        GameObject go = Block(name, parent, new Vector3(x0, y - 0.005f, z0), new Vector3(x1, y, z1), mat);
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    // ============================================================
    // MATERIALS, ATMOSPHERE, BUILD SETTINGS
    // ============================================================
    private static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Greybox", "SnowForest");
        _snow = Mat("SF_Snow", new Color(0.86f, 0.89f, 0.93f));
        _edge = Mat("SF_TreeLine", new Color(0.16f, 0.23f, 0.2f));
        _bark = Mat("SF_Bark", new Color(0.3f, 0.22f, 0.16f));
        _pine = Mat("SF_Pine", new Color(0.13f, 0.24f, 0.19f));
        _pineSnow = Mat("SF_PineSnow", new Color(0.9f, 0.93f, 0.96f));
        _rock = Mat("SF_Rock", new Color(0.44f, 0.45f, 0.48f));
        _wood = Mat("SF_Wood", new Color(0.42f, 0.31f, 0.21f));
        _safe = Mat("SF_SafeZone", new Color(0.45f, 0.75f, 0.7f));
        _burnt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Greybox/CombatZone/CZ_Burnt.mat");
        _metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Greybox/CombatZone/CZ_Metal.mat");
        AssetDatabase.SaveAssets();
    }

    private static Material Mat(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
            return m;
        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultShader
            : Shader.Find("Standard");
        m = new Material(shader) { name = name, color = color };
        if (m.HasProperty("_BaseColor"))
            m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness"))
            m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static void SetAtmosphere(Scene scene)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.76f, 0.8f, 0.86f);
        RenderSettings.fogStartDistance = 6f;
        RenderSettings.fogEndDistance = 42f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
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
