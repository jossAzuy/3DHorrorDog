using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a block-only greybox of a small neighborhood in its own scene, to test hiding and escaping outdoors.
/// Menu: Tools > Neighborhood Greybox > Build Scene. Self-contained (does not depend on the school builder).
///
/// Layout (70 x 60 m, walled in): a main street (west-east) crossed by one side street (south-north), making four
/// blocks. Each block has three houses facing the main street, fenced backyards behind them and an alley along the
/// back wall, open to the side street.
/// - Every car is a hiding spot (the dog looks out from under it toward the road).
/// - Blue = other hiding spots: porches (lots 1 and 3) and doghouses (middle lot).
/// - Escape gaps (EscapePassage): broken boards in the fences between backyards, and in the middle lot's rear fence
///   into the alley. The other lots have an open gate to the alley.
///
/// X runs west to east, Z south to north. Rebuilding overwrites Neighborhood_Greybox.unity (hand edits are lost).
/// </summary>
public static class NeighborhoodGreyboxBuilder
{
    public const string ScenePath = "Assets/Scenes/Neighborhood_Greybox.unity";
    private const string MaterialFolder = "Assets/Greybox/Neighborhood";

    // ============================================================
    // DIMENSIONS (meters)
    // ============================================================
    private const float MapX = 70f, MapZ = 60f, BoundaryHeight = 3f, BoundaryThickness = 0.3f;
    private const float CurbHeight = 0.12f;                       // blocks and sidewalks sit this high above the road
    private const float MainRoadSouth = 26f, MainRoadNorth = 33f; // main street, x 0..70
    private const float SideRoadWest = 30f, SideRoadEast = 37f;   // side street, z 0..60

    // Inside a block, 'd' is the depth from the sidewalk edge going away from the main street.
    private const float HouseFront = 4f, HouseBack = 12f, HouseWidth = 7f, HouseHeight = 5.5f;
    private const float AlleyWidth = 3f, FenceHeight = 1.8f, FenceThickness = 0.1f, GateWidth = 1.2f;
    private const float CrackWidth = 0.35f, CrackHeight = 0.7f, CrackEndOffset = 0.6f, SideCrackDepth = 17f;

    private static readonly Vector3 DogSpawn = new Vector3(10f, CurbHeight + 0.05f, 25f); // south sidewalk
    private const float DogSpawnYaw = 90f;

    private struct CityBlock
    {
        public string Name;
        public float X0, X1;       // content area (without sidewalks)
        public float FrontZ, Dir;  // sidewalk edge, and +1 / -1: which way 'd' grows in world z
        public float Depth;        // from the sidewalk edge to the back wall
        public float SideStreetX;  // the content edge facing the side street
        public Rect Platform;      // raised area including sidewalks (x, z, width, depth)

        public float Z(float d) => FrontZ + Dir * d;
        public float LotEdge(int i) => X0 + (X1 - X0) * i / 3f;
    }

    private static readonly CityBlock[] Blocks =
    {
        new CityBlock { Name = "SouthWest", X0 = 0f, X1 = 28f, FrontZ = 24f, Dir = -1f, Depth = 24f, SideStreetX = 28f, Platform = new Rect(0f, 0f, 30f, 26f) },
        new CityBlock { Name = "SouthEast", X0 = 39f, X1 = 70f, FrontZ = 24f, Dir = -1f, Depth = 24f, SideStreetX = 39f, Platform = new Rect(37f, 0f, 33f, 26f) },
        new CityBlock { Name = "NorthWest", X0 = 0f, X1 = 28f, FrontZ = 35f, Dir = 1f, Depth = 25f, SideStreetX = 28f, Platform = new Rect(0f, 33f, 30f, 27f) },
        new CityBlock { Name = "NorthEast", X0 = 39f, X1 = 70f, FrontZ = 35f, Dir = 1f, Depth = 25f, SideStreetX = 39f, Platform = new Rect(37f, 33f, 33f, 27f) },
    };

    // Cars: position on the road, yaw, and which way the dog looks out from under it.
    private static readonly (Vector3 position, float yaw, Vector3 lookOut)[] Cars =
    {
        // Parked on the main street, south curb (look north into the road) and north curb (look south).
        (new Vector3(6f, 0f, 27.2f), 90f, Vector3.forward), (new Vector3(14f, 0f, 27.2f), 90f, Vector3.forward),
        (new Vector3(46f, 0f, 27.2f), 270f, Vector3.forward), (new Vector3(60f, 0f, 27.2f), 90f, Vector3.forward),
        (new Vector3(10f, 0f, 31.8f), 270f, Vector3.back), (new Vector3(52f, 0f, 31.8f), 90f, Vector3.back),
        (new Vector3(64f, 0f, 31.8f), 270f, Vector3.back),
        // Parked on the side street, west curb (look east) and east curb (look west).
        (new Vector3(31.2f, 0f, 8f), 0f, Vector3.right), (new Vector3(31.2f, 0f, 48f), 180f, Vector3.right),
        (new Vector3(35.8f, 0f, 16f), 180f, Vector3.left), (new Vector3(35.8f, 0f, 54f), 0f, Vector3.left),
        // Abandoned across the road.
        (new Vector3(33.5f, 0f, 29.5f), 35f, Vector3.forward), (new Vector3(20f, 0f, 29.8f), 80f, Vector3.forward),
    };

    private static readonly string[] CopiedObjects = { "Dog", "Main Camera", "Directional Light", "Global Volume" };

    // ============================================================
    // MATERIALS
    // ============================================================
    private static Material _road, _line, _sidewalk, _grass, _alley, _roof, _fence, _boundary, _hide, _dark,
        _lamp, _trunk, _leaves, _dumpster, _outside;
    private static Material[] _houses, _paints;

    // ============================================================
    // ENTRY POINTS
    // ============================================================
    [MenuItem("Tools/Neighborhood Greybox/Build Scene")]
    private static void BuildFromMenu()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Neighborhood Greybox", $"{ScenePath} already exists. Rebuild and overwrite it?", "Rebuild", "Cancel"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (SceneManager.GetActiveScene().path == ScenePath)
        {
            EditorUtility.DisplayDialog("Neighborhood Greybox", "Open another scene with the Dog (e.g. MainGameScene) and build from there.", "OK");
            return;
        }

        Build();
    }

    /// <summary>Builds and saves the neighborhood scene, then opens it. Returns a short report.</summary>
    public static string Build()
    {
        Scene source = SceneManager.GetActiveScene();
        CreateMaterials();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        string copied = CopyPlayerObjects(source, scene);

        SceneManager.SetActiveScene(scene);
        Transform root = new GameObject("Neighborhood").transform;

        BuildGroundAndRoads(root);
        BuildBoundary(root);
        foreach (CityBlock block in Blocks)
            BuildBlock(root, block);
        BuildCars(root);
        BuildStreetProps(root);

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
        if (cam != null)
            cam.transform.position = DogSpawn + new Vector3(-3f, 1.2f, 0f);

        return copies.Count == 0 ? "nothing (no Dog/Main Camera in the open scene)" : string.Join(", ", copies.Keys);
    }

    // ============================================================
    // GROUND, ROADS, BOUNDARY
    // ============================================================
    private static void BuildGroundAndRoads(Transform root)
    {
        Transform ground = Group("Ground", root);
        Block("Outside", ground, new Vector3(-40f, -0.6f, -40f), new Vector3(MapX + 40f, -0.21f, MapZ + 40f), _outside);
        Block("Asphalt", ground, new Vector3(0f, -0.2f, 0f), new Vector3(MapX, 0f, MapZ), _road);

        float mid = (MainRoadSouth + MainRoadNorth) * 0.5f, midX = (SideRoadWest + SideRoadEast) * 0.5f;
        Plate("CenterLine", ground, new Vector3(0f, 0f, mid - 0.06f), new Vector3(SideRoadWest, 0.01f, mid + 0.06f), _line);
        Plate("CenterLine", ground, new Vector3(SideRoadEast, 0f, mid - 0.06f), new Vector3(MapX, 0.01f, mid + 0.06f), _line);
        Plate("CenterLine", ground, new Vector3(midX - 0.06f, 0f, 0f), new Vector3(midX + 0.06f, 0.01f, MainRoadSouth), _line);
        Plate("CenterLine", ground, new Vector3(midX - 0.06f, 0f, MainRoadNorth), new Vector3(midX + 0.06f, 0.01f, MapZ), _line);
    }

    private static void BuildBoundary(Transform root)
    {
        // A wall all around: the streets dead-end at it.
        Transform walls = Group("Boundary", root);
        float t = BoundaryThickness * 0.5f;
        Block("South", walls, new Vector3(-t, 0f, -t), new Vector3(MapX + t, BoundaryHeight, t), _boundary);
        Block("North", walls, new Vector3(-t, 0f, MapZ - t), new Vector3(MapX + t, BoundaryHeight, MapZ + t), _boundary);
        Block("West", walls, new Vector3(-t, 0f, -t), new Vector3(t, BoundaryHeight, MapZ + t), _boundary);
        Block("East", walls, new Vector3(MapX - t, 0f, -t), new Vector3(MapX + t, BoundaryHeight, MapZ + t), _boundary);
    }

    // ============================================================
    // BLOCKS
    // ============================================================
    private static void BuildBlock(Transform root, CityBlock b)
    {
        Transform block = Group("Block_" + b.Name, root);
        float y = CurbHeight;

        // Raised ground (sidewalks + lots), grass, alley.
        Block("Sidewalks and lots", block, new Vector3(b.Platform.xMin, 0f, b.Platform.yMin), new Vector3(b.Platform.xMax, y, b.Platform.yMax), _sidewalk);
        PlateD(block, "Grass", b, b.X0, b.X1, 0f, b.Depth - AlleyWidth, _grass);
        PlateD(block, "Alley", b, b.X0, b.X1, b.Depth - AlleyWidth, b.Depth, _alley);

        float rearFenceD = b.Depth - AlleyWidth;
        float facingStreetYaw = b.Dir < 0f ? 0f : 180f;  // looking from the block toward the main street
        float facingBackYaw = b.Dir < 0f ? 180f : 0f;    // looking toward the alley

        for (int i = 0; i < 3; i++)
        {
            float e0 = b.LotEdge(i), e1 = b.LotEdge(i + 1), cx = (e0 + e1) * 0.5f;
            Transform lot = Group($"Lot_{i + 1}", block);

            // House and roof.
            BlockD(lot, "House", b, cx - HouseWidth * 0.5f, cx + HouseWidth * 0.5f, HouseFront, HouseBack, y, y + HouseHeight, _houses[(i + (b.Dir > 0 ? 1 : 0)) % _houses.Length]);
            BlockD(lot, "Roof", b, cx - HouseWidth * 0.5f - 0.3f, cx + HouseWidth * 0.5f + 0.3f, HouseFront - 0.3f, HouseBack + 0.3f, y + HouseHeight, y + HouseHeight + 0.3f, _roof);

            if (i == 1)
            {
                // Middle lot: no porch, a tree in front, a doghouse in the backyard, and a crack (not a gate) to the alley.
                BlockD(lot, "TreeTrunk", b, cx + 2.6f, cx + 2.9f, 1.6f, 1.9f, y, y + 2.2f, _trunk);
                BlockD(lot, "TreeCrown", b, cx + 1.75f, cx + 3.75f, 0.75f, 2.75f, y + 2.2f, y + 4.2f, _leaves);
                Doghouse(lot, new Vector3(cx, y, b.Z(14.6f)), facingBackYaw);
            }
            else
            {
                Porch(lot, new Vector3(cx, y, b.Z(HouseFront - 0.8f)), facingStreetYaw);
            }

            // Rear fence: a gate (lots 1, 3) or a crack (lot 2).
            var rear = new List<(float, float, float)> { (cx - e0, i == 1 ? CrackWidth : GateWidth, i == 1 ? CrackHeight : FenceHeight) };
            Fence(lot, "RearFence", new Vector3(e0, y, b.Z(rearFenceD)), new Vector3(e1, y, b.Z(rearFenceD)), rear);
            if (i == 1)
                Gap(lot, $"EscapeGap_{b.Name}_Backyard{i + 1}-Alley", new Vector3(cx, y, b.Z(rearFenceD - CrackEndOffset)), new Vector3(cx, y, b.Z(rearFenceD + CrackEndOffset)));

            // Alley clutter (kept away from the gates and the crack).
            if (i != 1)
            {
                float dx = i == 0 ? 1.6f : -1.6f;
                float dumpsterX = (i == 0 ? e0 : e1) + dx;
                BlockD(lot, "Dumpster", b, dumpsterX - 0.9f, dumpsterX + 0.9f, b.Depth - 1.2f, b.Depth - 0.2f, y, y + 1.3f, _dumpster);
                BlockD(lot, "TrashBin", b, cx + 1.4f, cx + 1.95f, b.Depth - 0.8f, b.Depth - 0.25f, y, y + 0.9f, _dark);
            }
        }

        // Side fences between backyards, each with a broken board (escape gap).
        for (int i = 1; i < 3; i++)
        {
            float x = b.LotEdge(i);
            float s = SideCrackDepth - HouseBack;
            Fence(block, $"SideFence_{i}", new Vector3(x, y, b.Z(HouseBack)), new Vector3(x, y, b.Z(rearFenceD)),
                  new List<(float, float, float)> { (s, CrackWidth, CrackHeight) });
            Gap(block, $"EscapeGap_{b.Name}_Backyard{i}-Backyard{i + 1}",
                new Vector3(x - CrackEndOffset, y, b.Z(SideCrackDepth)), new Vector3(x + CrackEndOffset, y, b.Z(SideCrackDepth)));
        }

        // The backyard on the side-street end is fenced off from the sidewalk; the alley stays open to it.
        Fence(block, "StreetFence", new Vector3(b.SideStreetX, y, b.Z(HouseBack)), new Vector3(b.SideStreetX, y, b.Z(rearFenceD)), null);
    }

    // ============================================================
    // CARS AND STREET PROPS
    // ============================================================
    private static void BuildCars(Transform root)
    {
        Transform cars = Group("Cars", root);
        for (int i = 0; i < Cars.Length; i++)
            Car(cars, $"Car_{i + 1}", Cars[i].position, Cars[i].yaw, Cars[i].lookOut, _paints[i % _paints.Length]);
    }

    private static void BuildStreetProps(Transform root)
    {
        Transform props = Group("StreetLamps", root);
        foreach (float x in new[] { 8f, 22f, 45f, 60f })
        {
            Lamp(props, new Vector3(x, CurbHeight, MainRoadSouth - 1.6f));
            Lamp(props, new Vector3(x + 6f, CurbHeight, MainRoadNorth + 1.6f));
        }
        foreach (float z in new[] { 10f, 50f })
        {
            Lamp(props, new Vector3(SideRoadWest - 1.6f, CurbHeight, z));
            Lamp(props, new Vector3(SideRoadEast + 1.6f, CurbHeight, z + 6f));
        }
    }

    private static void Lamp(Transform parent, Vector3 foot)
    {
        Transform lamp = Group("Lamp", parent);
        Block("Pole", lamp, foot + new Vector3(-0.08f, 0f, -0.08f), foot + new Vector3(0.08f, 4.2f, 0.08f), _lamp);
        Block("Head", lamp, foot + new Vector3(-0.3f, 4.2f, -0.3f), foot + new Vector3(0.3f, 4.4f, 0.3f), _lamp);
    }

    // ============================================================
    // HIDING SPOTS
    // ============================================================

    /// <summary>Car the dog hides under. It looks out (and comes out) on the side facing 'lookOut'.</summary>
    private static void Car(Transform parent, string name, Vector3 position, float yaw, Vector3 lookOut, Material paint)
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Transform car = Group(name, parent);
        car.SetPositionAndRotation(position, rotation);

        Box("Body", car, position, yaw, new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 0.7f, 4.3f), paint);
        Box("Cabin", car, position, yaw, new Vector3(0f, 1.375f, -0.2f), new Vector3(1.6f, 0.55f, 2.2f), _dark);
        foreach (float sx in new[] { -0.8f, 0.8f })
            foreach (float sz in new[] { -1.35f, 1.35f })
                Box("Wheel", car, position, yaw, new Vector3(sx, 0.3f, sz), new Vector3(0.26f, 0.6f, 0.62f), _dark);

        Vector3 right = rotation * Vector3.right;
        Vector3 outward = Vector3.Dot(right, lookOut) >= 0f ? right : -right;
        float outYaw = Quaternion.LookRotation(outward).eulerAngles.y;

        AddSpot(car.gameObject, "Hide under the car", 2.6f, 70f, 15f,
                position, position + outward * 0.75f + Vector3.up * 0.2f, position + outward * 1.6f, outYaw);
    }

    /// <summary>Front porch on posts; the dog hides underneath and looks at the street.</summary>
    private static void Porch(Transform parent, Vector3 center, float yaw)
    {
        Transform porch = Group("Porch (hide)", parent);
        porch.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        const float width = 3f, depth = 1.6f, height = 0.55f;

        Box("Deck", porch, center, yaw, new Vector3(0f, height - 0.05f, 0f), new Vector3(width, 0.1f, depth), _hide);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Box("Post", porch, center, yaw, new Vector3(sx * (width * 0.5f - 0.08f), (height - 0.1f) * 0.5f, sz * (depth * 0.5f - 0.08f)),
                    new Vector3(0.1f, height - 0.1f, 0.1f), _hide);

        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        AddSpot(porch.gameObject, "Hide under the porch", 1.9f, 60f, 10f,
                center, center + forward * (depth * 0.5f - 0.1f) + Vector3.up * 0.25f, center + forward * (depth * 0.5f + 0.8f), yaw);
    }

    /// <summary>Doghouse open on the side facing 'yaw'.</summary>
    private static void Doghouse(Transform parent, Vector3 center, float yaw)
    {
        Transform house = Group("Doghouse (hide)", parent);
        house.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        const float width = 1.1f, depth = 1.3f, height = 0.95f, wall = 0.06f;

        Box("Back", house, center, yaw, new Vector3(0f, height * 0.5f, -depth * 0.5f + wall * 0.5f), new Vector3(width, height, wall), _hide);
        Box("Left", house, center, yaw, new Vector3(-width * 0.5f + wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, depth), _hide);
        Box("Right", house, center, yaw, new Vector3(width * 0.5f - wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, depth), _hide);
        Box("Roof", house, center, yaw, new Vector3(0f, height + 0.05f, 0f), new Vector3(width + 0.15f, 0.1f, depth + 0.15f), _roof);
        Box("FrontTop", house, center, yaw, new Vector3(0f, height - 0.15f, depth * 0.5f - wall * 0.5f), new Vector3(width, 0.3f, wall), _hide);

        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        AddSpot(house.gameObject, "Hide in the doghouse", 1.5f, 50f, 15f,
                center, center + forward * (depth * 0.5f - 0.15f) + Vector3.up * 0.3f, center + forward * (depth * 0.5f + 0.7f), yaw);
    }

    private static void AddSpot(GameObject go, string prompt, float radius, float yawLimit, float pitchLimit,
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
    }

    /// <summary>Escape gap through a fence: the dog squeezes from 'a' to 'b' (or back) with E.</summary>
    private static void Gap(Transform parent, string name, Vector3 a, Vector3 b)
    {
        var gap = new GameObject(name);
        gap.transform.SetParent(parent, false);
        gap.transform.position = (a + b) * 0.5f;

        EscapePassage passage = gap.AddComponent<EscapePassage>();
        passage.promptText = "Squeeze through the fence";
        passage.endA = Point(gap.transform, "EndA", a, Quaternion.LookRotation(b - a).eulerAngles.y);
        passage.endB = Point(gap.transform, "EndB", b, Quaternion.LookRotation(a - b).eulerAngles.y);
    }

    // ============================================================
    // GEOMETRY HELPERS
    // ============================================================

    /// <summary>Fence from 'a' to 'b' (straight), with openings (distance from 'a', width, height). Height = full → gate.</summary>
    private static void Fence(Transform parent, string name, Vector3 a, Vector3 b, List<(float at, float width, float height)> openings)
    {
        Transform fence = Group(name, parent);
        Vector3 along = b - a;
        float length = along.magnitude, yaw = Quaternion.LookRotation(along).eulerAngles.y;

        var sorted = openings != null ? new List<(float at, float width, float height)>(openings) : new List<(float at, float width, float height)>();
        sorted.Sort((p, q) => p.at.CompareTo(q.at));

        float start = 0f;
        foreach (var opening in sorted)
        {
            float o0 = opening.at - opening.width * 0.5f, o1 = opening.at + opening.width * 0.5f;
            if (o0 > start)
                FencePiece(fence, a, yaw, start, o0, 0f, FenceHeight);
            if (opening.height < FenceHeight)
                FencePiece(fence, a, yaw, o0, o1, opening.height, FenceHeight);
            start = o1;
        }
        if (length > start)
            FencePiece(fence, a, yaw, start, length, 0f, FenceHeight);
    }

    private static void FencePiece(Transform parent, Vector3 origin, float yaw, float s0, float s1, float y0, float y1)
    {
        Box("Boards", parent, origin, yaw, new Vector3(0f, (y0 + y1) * 0.5f, (s0 + s1) * 0.5f), new Vector3(FenceThickness, y1 - y0, s1 - s0), _fence);
    }

    /// <summary>A block inside a city block: x range, depth range (d), height range.</summary>
    private static void BlockD(Transform parent, string name, CityBlock b, float x0, float x1, float d0, float d1, float y0, float y1, Material material)
    {
        float za = b.Z(d0), zb = b.Z(d1);
        Block(name, parent, new Vector3(x0, y0, Mathf.Min(za, zb)), new Vector3(x1, y1, Mathf.Max(za, zb)), material);
    }

    private static void PlateD(Transform parent, string name, CityBlock b, float x0, float x1, float d0, float d1, Material material)
    {
        float za = b.Z(d0), zb = b.Z(d1);
        Plate(name, parent, new Vector3(x0, CurbHeight, Mathf.Min(za, zb)), new Vector3(x1, CurbHeight + 0.01f, Mathf.Max(za, zb)), material);
    }

    /// <summary>Thin decorative plate without a collider.</summary>
    private static void Plate(string name, Transform parent, Vector3 min, Vector3 max, Material material)
    {
        GameObject plate = Block(name, parent, min, max, material);
        Object.DestroyImmediate(plate.GetComponent<Collider>());
    }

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

    /// <summary>A cube in a local frame (origin + yaw). The parent must be unscaled and either unrotated or rotated by the same yaw.</summary>
    private static void Box(string name, Transform parent, Vector3 origin, float yaw, Vector3 localCenter, Vector3 size, Material material)
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.SetPositionAndRotation(origin + rotation * localCenter, rotation);
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.BatchingStatic);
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

    private static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Greybox"))
            AssetDatabase.CreateFolder("Assets", "Greybox");
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Greybox", "Neighborhood");

        _road = GetMaterial("NB_Road", new Color(0.18f, 0.18f, 0.20f));
        _line = GetMaterial("NB_RoadLine", new Color(0.85f, 0.72f, 0.20f));
        _sidewalk = GetMaterial("NB_Sidewalk", new Color(0.60f, 0.60f, 0.58f));
        _grass = GetMaterial("NB_Grass", new Color(0.30f, 0.40f, 0.24f));
        _alley = GetMaterial("NB_Alley", new Color(0.33f, 0.31f, 0.29f));
        _roof = GetMaterial("NB_Roof", new Color(0.35f, 0.18f, 0.15f));
        _fence = GetMaterial("NB_Fence", new Color(0.50f, 0.38f, 0.25f));
        _boundary = GetMaterial("NB_Boundary", new Color(0.45f, 0.45f, 0.45f));
        _hide = GetMaterial("NB_HidingSpot", new Color(0.20f, 0.60f, 1.00f));
        _dark = GetMaterial("NB_Dark", new Color(0.10f, 0.10f, 0.11f));
        _lamp = GetMaterial("NB_Lamp", new Color(0.30f, 0.30f, 0.32f));
        _trunk = GetMaterial("NB_TreeTrunk", new Color(0.35f, 0.25f, 0.15f));
        _leaves = GetMaterial("NB_TreeLeaves", new Color(0.20f, 0.35f, 0.18f));
        _dumpster = GetMaterial("NB_Dumpster", new Color(0.20f, 0.35f, 0.25f));
        _outside = GetMaterial("NB_Outside", new Color(0.25f, 0.30f, 0.22f));
        _houses = new[]
        {
            GetMaterial("NB_House_A", new Color(0.75f, 0.70f, 0.60f)),
            GetMaterial("NB_House_B", new Color(0.60f, 0.66f, 0.72f)),
            GetMaterial("NB_House_C", new Color(0.72f, 0.60f, 0.55f)),
        };
        _paints = new[]
        {
            GetMaterial("NB_Car_Red", new Color(0.60f, 0.15f, 0.12f)),
            GetMaterial("NB_Car_Blue", new Color(0.20f, 0.30f, 0.55f)),
            GetMaterial("NB_Car_White", new Color(0.80f, 0.80f, 0.78f)),
            GetMaterial("NB_Car_Green", new Color(0.25f, 0.40f, 0.30f)),
        };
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
