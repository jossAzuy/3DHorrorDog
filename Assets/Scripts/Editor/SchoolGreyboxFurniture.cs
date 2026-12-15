using UnityEngine;

/// <summary>
/// Block furniture for the school greybox (see SchoolGreyboxBuilder).
/// Blue furniture = hiding spot (HidingSpot): the dog hides underneath with E and looks out from the open side.
/// Furniture keeps ~1.2 m clear of the walls that have escape cracks, so the crack ends stay free.
/// Sizes in meters; student desks 0.7 m high, tables 0.75 m (the dog is ~0.56 m tall).
/// </summary>
public static partial class SchoolGreyboxBuilder
{
    private const float DeskHeight = 0.7f, TableHeight = 0.75f;

    private static void BuildFurniture(Transform root)
    {
        Transform furniture = Group("Furniture", root);

        // South rooms (corridor to the north).
        Library(Group("Library", furniture));
        Art(Group("Art", furniture), 20f);
        Classroom(Group("203 (sealed)", furniture), 28f, 0f);
        Counselor(Group("Counselor", furniture));
        Classroom(Group("201", furniture), 40f, 0f);
        Classroom(Group("202", furniture), 48f, 0f);
        HomeEc(Group("Home Ec", furniture));
        Washrooms(Group("WC", furniture));
        Classroom(Group("204", furniture), 72f, 0f);
        Seminar(Group("Seminar", furniture));

        // North rooms (corridor to the south).
        Classroom(Group("207", furniture), 0f, 12f);
        AvRoom(Group("AV", furniture));
        Storage(Group("Store, Janitor, Records, Store 2", furniture));
        Music(Group("Music", furniture));
        Classroom(Group("208", furniture), 44f, 12f);
        Classroom(Group("206", furniture), 52f, 12f);
        TeamAndWorkroom(Group("Team, Workroom", furniture));
        Classroom(Group("211", furniture), 80f, 12f);

        Auditorium(Group("Auditorium", furniture));
        Gym(Group("Gym", furniture));
    }

    // ============================================================
    // ROOMS
    // ============================================================

    /// <summary>8 x 8 m classroom: board on the west wall, teacher desk (hiding spot), 12 student desks facing it.</summary>
    private static void Classroom(Transform parent, float x0, float z0)
    {
        Block("Board", parent, new Vector3(x0 + 0.1f, 0.9f, z0 + 2.2f), new Vector3(x0 + 0.16f, 2.1f, z0 + 5.8f), _dark);
        HideTable(parent, "TeacherDesk", new Vector3(x0 + 1.8f, 0f, z0 + 4f), 1.4f, 0.7f, TableHeight, 90f, "Hide under the desk");
        Chair(parent, new Vector3(x0 + 1.0f, 0f, z0 + 4f), 90f);

        foreach (float column in new[] { 3.2f, 4.7f, 6.2f })
            foreach (float row in new[] { 1.8f, 3.2f, 4.8f, 6.2f })
                StudentDesk(parent, new Vector3(x0 + column, 0f, z0 + row), 270f);
    }

    private static void Library(Transform parent)
    {
        Block("Bookshelves_South", parent, new Vector3(4.5f, 0f, 0.15f), new Vector3(19f, 2f, 0.55f), _furniture);
        Block("Bookshelf", parent, new Vector3(11.85f, 0f, 1.3f), new Vector3(12.15f, 1.8f, 3.7f), _furniture);
        Block("Counter", parent, new Vector3(10f, 0f, 6.5f), new Vector3(12f, 1f, 7.1f), _furniture);

        foreach (Vector3 table in new[] { new Vector3(8f, 0f, 2.8f), new Vector3(8f, 0f, 5.6f), new Vector3(17f, 0f, 2.8f) })
        {
            HideTable(parent, "ReadingTable", table, 2.4f, 1.2f, TableHeight, 0f, "Hide under the table");
            foreach (float dx in new[] { -0.6f, 0.6f })
            {
                Chair(parent, table + new Vector3(dx, 0f, -0.95f), 0f);
                Chair(parent, table + new Vector3(dx, 0f, 0.95f), 180f);
            }
        }
    }

    private static void Art(Transform parent, float x0)
    {
        Block("SinkCounter", parent, new Vector3(x0 + 1.5f, 0f, 0.15f), new Vector3(x0 + 6.5f, 0.9f, 0.75f), _furniture);
        HideTable(parent, "WorkTable", new Vector3(x0 + 2.6f, 0f, 2.5f), 1.6f, 1f, TableHeight, 0f, "Hide under the table");
        HideTable(parent, "WorkTable", new Vector3(x0 + 5.4f, 0f, 2.5f), 1.6f, 1f, TableHeight, 0f, "Hide under the table");
        Table(parent, "WorkTable", new Vector3(x0 + 2.6f, 0f, 5.2f), 1.6f, 1f, TableHeight, 0f, _furniture);
        Table(parent, "WorkTable", new Vector3(x0 + 5.4f, 0f, 5.2f), 1.6f, 1f, TableHeight, 0f, _furniture);
        Block("Easel", parent, new Vector3(x0 + 6.7f, 0f, 6.3f), new Vector3(x0 + 7.3f, 1.6f, 6.7f), _furniture);
    }

    private static void Counselor(Transform parent)
    {
        HideTable(parent, "Desk", new Vector3(38f, 0f, 3f), 1.2f, 0.6f, TableHeight, 0f, "Hide under the desk");
        Chair(parent, new Vector3(38f, 0f, 2.4f), 0f);
        Chair(parent, new Vector3(37.2f, 0f, 5f), 180f);
        Chair(parent, new Vector3(38.8f, 0f, 5f), 180f);
        Block("Couch", parent, new Vector3(36.15f, 0f, 5.5f), new Vector3(36.75f, 0.45f, 7.3f), _furniture);
    }

    private static void HomeEc(Transform parent)
    {
        Block("Counter_South", parent, new Vector3(56.5f, 0f, 0.15f), new Vector3(63.5f, 0.9f, 0.75f), _furniture);
        Block("Counter_West", parent, new Vector3(56.15f, 0f, 0.75f), new Vector3(56.75f, 0.9f, 5f), _furniture);
        Block("Fridge", parent, new Vector3(63.2f, 0f, 6f), new Vector3(63.85f, 1.9f, 6.8f), _furniture);
        HideTable(parent, "Island", new Vector3(60.5f, 0f, 4f), 2f, 1f, 0.9f, 0f, "Hide under the counter");
    }

    private static void Washrooms(Transform parent)
    {
        // WC (64..68) and WC 2 (68..72): one stall each, sinks on the outer walls.
        Block("Toilet", parent, new Vector3(64.5f, 0f, 0.15f), new Vector3(64.9f, 0.45f, 0.75f), _furniture);
        Block("StallWall", parent, new Vector3(65.4f, 0f, 0.15f), new Vector3(65.45f, 1.8f, 1.6f), _furniture);
        Block("Sinks", parent, new Vector3(64.15f, 0f, 3f), new Vector3(64.65f, 0.85f, 5f), _furniture);

        Block("Toilet", parent, new Vector3(71.1f, 0f, 0.15f), new Vector3(71.5f, 0.45f, 0.75f), _furniture);
        Block("StallWall", parent, new Vector3(70.55f, 0f, 0.15f), new Vector3(70.6f, 1.8f, 1.6f), _furniture);
        Block("Sinks", parent, new Vector3(71.35f, 0f, 3f), new Vector3(71.85f, 0.85f, 5f), _furniture);
    }

    private static void Seminar(Transform parent)
    {
        HideTable(parent, "MeetingTable", new Vector3(82f, 0f, 4f), 1f, 2.4f, TableHeight, 0f, "Hide under the table");
        foreach (float z in new[] { 3.4f, 4.6f })
        {
            Chair(parent, new Vector3(81.05f, 0f, z), 90f);
            Chair(parent, new Vector3(82.95f, 0f, z), 270f);
        }
    }

    private static void AvRoom(Transform parent)
    {
        HideTable(parent, "EquipmentTable", new Vector3(10f, 0f, 16f), 1.6f, 0.8f, TableHeight, 180f, "Hide under the table");
        Block("Shelves", parent, new Vector3(15.35f, 0f, 13f), new Vector3(15.85f, 1.8f, 19f), _furniture);
        Block("TvCart", parent, new Vector3(8.6f, 0f, 18.6f), new Vector3(9.4f, 1.2f, 19.1f), _furniture);
    }

    private static void Storage(Transform parent)
    {
        // Store (16..20)
        Block("Shelves", parent, new Vector3(16.15f, 0f, 13f), new Vector3(16.65f, 2f, 19.85f), _furniture);
        Block("Shelves", parent, new Vector3(16.65f, 0f, 19.35f), new Vector3(19f, 2f, 19.85f), _furniture);
        // Janitor (20..24)
        Block("Shelves", parent, new Vector3(23.35f, 0f, 13f), new Vector3(23.85f, 2f, 17.5f), _furniture);
        Block("MopSink", parent, new Vector3(23f, 0f, 19f), new Vector3(23.8f, 0.6f, 19.8f), _furniture);
        Block("Bucket", parent, new Vector3(20.9f, 0f, 13.3f), new Vector3(21.3f, 0.4f, 13.7f), _furniture);
        // Records (36..40)
        Block("Shelves", parent, new Vector3(36.3f, 0f, 19.35f), new Vector3(39.3f, 2f, 19.85f), _furniture);
        Block("Shelves", parent, new Vector3(39.35f, 0f, 13f), new Vector3(39.85f, 2f, 19.85f), _furniture);
        Block("FilingCabinet", parent, new Vector3(36.2f, 0f, 13.2f), new Vector3(36.8f, 1.3f, 14.4f), _furniture);
        // Store 2 (68..72)
        Block("Shelves", parent, new Vector3(71.35f, 0f, 13f), new Vector3(71.85f, 2f, 19.85f), _furniture);
        Block("Shelves", parent, new Vector3(69f, 0f, 19.35f), new Vector3(71.35f, 2f, 19.85f), _furniture);
    }

    private static void Music(Transform parent)
    {
        Block("Risers", parent, new Vector3(25f, 0f, 18.6f), new Vector3(31f, 0.3f, 19.85f), _furniture);
        foreach (float x in new[] { 26f, 27.2f, 28.4f, 29.6f, 30.8f })
            foreach (float z in new[] { 14.6f, 16f, 17.4f })
                Chair(parent, new Vector3(x, 0f, z), 0f);

        HideTable(parent, "GrandPiano", new Vector3(33f, 0f, 17.2f), 1.5f, 1.8f, 1f, 180f, "Hide under the piano");
    }

    private static void TeamAndWorkroom(Transform parent)
    {
        HideTable(parent, "TeamTable", new Vector3(64f, 0f, 16f), 2.4f, 1.2f, TableHeight, 180f, "Hide under the table");
        foreach (float x in new[] { 63.4f, 64.6f })
        {
            Chair(parent, new Vector3(x, 0f, 15.05f), 0f);
            Chair(parent, new Vector3(x, 0f, 16.95f), 180f);
        }

        HideTable(parent, "WorkTable", new Vector3(75.5f, 0f, 16f), 2f, 1f, TableHeight, 180f, "Hide under the table");
        Block("Counter", parent, new Vector3(72.15f, 0f, 13.5f), new Vector3(72.75f, 0.9f, 19.5f), _furniture);
        Block("Copier", parent, new Vector3(78.8f, 0f, 18.6f), new Vector3(79.6f, 1.1f, 19.4f), _furniture);
    }

    private static void Auditorium(Transform parent)
    {
        // Two banks of seat rows with a centre aisle, facing the stage (north).
        foreach (Vector2 bank in new[] { new Vector2(9.5f, 16.5f), new Vector2(19.5f, 26.5f) })
        {
            for (float z = 23f; z <= 31f; z += 1f)
            {
                Block("SeatRow", parent, new Vector3(bank.x, 0f, z), new Vector3(bank.y, 0.45f, z + 0.45f), _furniture);
                Block("SeatBacks", parent, new Vector3(bank.x, 0.45f, z + 0.45f), new Vector3(bank.y, 0.9f, z + 0.55f), _furniture);
            }
        }
        Block("StageStep", parent, new Vector3(9f, 0f, 32.8f), new Vector3(10.5f, 0.45f, 34f), _furniture);
    }

    private static void Gym(Transform parent)
    {
        Block("Bleachers_1", parent, new Vector3(58f, 0f, 33f), new Vector3(78f, 0.45f, 35.85f), _furniture);
        Block("Bleachers_2", parent, new Vector3(58f, 0.45f, 34f), new Vector3(78f, 0.9f, 35.85f), _furniture);
        Block("Bleachers_3", parent, new Vector3(58f, 0.9f, 35f), new Vector3(78f, 1.35f, 35.85f), _furniture);
        foreach (float x in new[] { 60f, 62f, 66f, 68f })
            Block("Bench", parent, new Vector3(x, 0f, 26f), new Vector3(x + 0.4f, 0.45f, 29f), _furniture);
        Block("VaultBox", parent, new Vector3(71.4f, 0f, 26.7f), new Vector3(72.6f, 1f, 27.3f), _furniture);
        Block("Mat", parent, new Vector3(73f, 0f, 23f), new Vector3(75f, 0.08f, 24f), _furniture);
    }

    // ============================================================
    // PIECES
    // ============================================================

    /// <summary>
    /// A table the dog can hide under. 'width' runs across, 'depth' along the view direction (yaw);
    /// the dog looks out of the open side it faces and comes out there.
    /// </summary>
    private static void HideTable(Transform parent, string name, Vector3 position, float width, float depth, float height, float yaw, string prompt)
    {
        Transform table = Table(parent, name + " (hide)", position, width, depth, height, yaw, _hideFurniture);
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        HidingSpot spot = table.gameObject.AddComponent<HidingSpot>();
        spot.promptText = prompt;
        spot.interactRadius = Mathf.Max(width, depth) * 0.5f + 0.7f;
        spot.lookYawLimit = 60f;
        spot.lookPitchLimit = 20f;
        spot.hidePoint = Point(table, "HidePoint", position, yaw);
        spot.viewPoint = Point(table, "ViewPoint", position + forward * (depth * 0.5f - 0.1f) + Vector3.up * 0.3f, yaw);
        spot.exitPoint = Point(table, "ExitPoint", position + forward * (depth * 0.5f + 0.7f), yaw);
    }

    /// <summary>Table top on four legs; the space underneath is open.</summary>
    private static Transform Table(Transform parent, string name, Vector3 position, float width, float depth, float height, float yaw, Material material)
    {
        Transform table = Group(name, parent);
        table.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        Box("Top", table, position, yaw, new Vector3(0f, height - 0.025f, 0f), new Vector3(width, 0.05f, depth), material);
        float legHeight = height - 0.05f, lx = width * 0.5f - 0.06f, lz = depth * 0.5f - 0.06f;
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Box("Leg", table, position, yaw, new Vector3(sx * lx, legHeight * 0.5f, sz * lz), new Vector3(0.06f, legHeight, 0.06f), material);
        return table;
    }

    /// <summary>Student desk (open between two side panels) with its chair behind it. Faces 'yaw'.</summary>
    private static void StudentDesk(Transform parent, Vector3 position, float yaw)
    {
        Transform desk = Group("StudentDesk", parent);
        Box("Top", desk, position, yaw, new Vector3(0f, DeskHeight - 0.02f, 0f), new Vector3(0.6f, 0.04f, 0.45f), _furniture);
        Box("Side", desk, position, yaw, new Vector3(-0.28f, (DeskHeight - 0.04f) * 0.5f, 0f), new Vector3(0.04f, DeskHeight - 0.04f, 0.45f), _furniture);
        Box("Side", desk, position, yaw, new Vector3(0.28f, (DeskHeight - 0.04f) * 0.5f, 0f), new Vector3(0.04f, DeskHeight - 0.04f, 0.45f), _furniture);
        Chair(desk, position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -0.45f), yaw);
    }

    /// <summary>Solid seat with a backrest; the sitter faces 'yaw'.</summary>
    private static void Chair(Transform parent, Vector3 position, float yaw)
    {
        Transform chair = Group("Chair", parent);
        Box("Seat", chair, position, yaw, new Vector3(0f, 0.21f, 0f), new Vector3(0.4f, 0.42f, 0.4f), _furniture);
        Box("Back", chair, position, yaw, new Vector3(0f, 0.645f, -0.18f), new Vector3(0.4f, 0.45f, 0.04f), _furniture);
    }

    /// <summary>A cube placed in a local frame (origin + yaw). Parents must not be scaled.</summary>
    private static void Box(string name, Transform parent, Vector3 origin, float yaw, Vector3 localCenter, Vector3 size, Material material)
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.SetPositionAndRotation(origin + rotation * localCenter, rotation);
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        UnityEditor.GameObjectUtility.SetStaticEditorFlags(box, UnityEditor.StaticEditorFlags.BatchingStatic);
    }
}
