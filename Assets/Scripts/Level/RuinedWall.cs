using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A destroyed wall built from a RuinedWallKit: set its length, height, raggedness and openings, and it fills the
/// line (this object's position, along its forward +Z axis) with broken wall segments, scaled to fit, plus rubble at
/// its foot. Regenerates in the Editor when a setting changes (RuinedWallEditor); the result is saved in the scene.
///
/// Collision: each segment gets a mesh collider that follows its broken top (camera, enemies, the dog jumping onto
/// it), and an invisible box runs along the whole wall up to solidCoreHeight, so a low dip between two segments never
/// lets the dog jump through where the layout says "wall". Openings are left completely clear.
/// </summary>
public class RuinedWall : MonoBehaviour
{
    [System.Serializable]
    public struct Opening
    {
        [Tooltip("Distance of the opening's middle from the start of the wall (m).")]
        public float center;

        [Tooltip("Opening width (m). The dog needs ~0.5 m; enemies ~0.9 m.")]
        public float width;
    }

    public const string GeneratedName = "Generated";

    [Tooltip("Pieces to build with (Tools > Ruins > Create Wall Kit makes one from the WW1 pack).")]
    public RuinedWallKit kit;

    [Tooltip("Wall length (m), from this object's position along its forward (blue, +Z) axis.")]
    [Min(0.3f)] public float length = 8f;

    [Tooltip("Height of the tallest parts of the wall (m).")]
    [Min(0.3f)] public float height = 3.5f;

    [Tooltip("How ragged the top is: 0 = every segment reaches the full height, 1 = segments anywhere from very low " +
             "to full height.")]
    [Range(0f, 1f)] public float heightVariation = 0.45f;

    [Tooltip("Picks which segments are used and how they're placed. Same seed + settings = same wall.")]
    public int seed = 1;

    [Tooltip("Gaps in the wall (doorways, breaches), measured along the wall.")]
    public List<Opening> openings = new List<Opening>();

    [Tooltip("Turn about half of the segments around (their other face outward) for variety.")]
    public bool flipSegments = true;

    [Tooltip("Smallest even size of a segment (1 = as modelled). Segments are always scaled the same on every axis, " +
             "so the texture never stretches. Only the last sliver of a run may go smaller.")]
    [Range(0.4f, 1f)] public float minPieceScale = 0.75f;

    [Tooltip("Largest even size of a segment. A wall taller than the tallest segment x this can't be reached " +
             "(the Inspector says so). Lower walls are made by setting segments deeper into the ground.")]
    [Range(1f, 2f)] public float maxPieceScale = 1.5f;

    [Tooltip("Strip LOD groups from the generated segments and rubble: only the most detailed version stays " +
             "(easier to prototype with; Tools > Ruins > Remove LODs From Pack Prefabs does the same to the pack).")]
    public bool removeLods = true;

    [Header("Collision")]
    [Tooltip("Each segment gets a mesh collider that follows its broken shape.")]
    public bool meshColliders = true;

    [Tooltip("Invisible box along the whole wall (not the openings) up to this height (m), so a low dip in the " +
             "broken top doesn't let the dog jump through (it jumps ~0.83 m). 0 = none.")]
    [Min(0f)] public float solidCoreHeight = 1.1f;

    [Tooltip("Thickness of the solid core box (m).")]
    [Min(0.05f)] public float coreThickness = 0.3f;

    [Header("Rubble")]
    [Tooltip("Rubble pieces per meter of wall, scattered on both sides of its foot.")]
    [Range(0f, 1.5f)] public float rubblePerMeter = 0.35f;

    [Tooltip("Rubble height (m). Rubble has no collider (the dog's step offset is 0.25), so keep it low.")]
    [Range(0.05f, 0.5f)] public float rubbleHeight = 0.22f;

    [Tooltip("Rubble stays this far from openings (m), so doorways look clear.")]
    [Min(0f)] public float rubbleClearOfOpenings = 0.6f;

    [SerializeField, HideInInspector] private int _generatedHash;

    /// <summary>True if the settings changed since the last Generate.</summary>
    public bool IsOutOfDate => _generatedHash != SettingsHash();

    /// <summary>Spans of solid wall between the openings, as (start, end) distances along the wall.</summary>
    public List<Vector2> SolidRuns()
    {
        var gaps = new List<Vector2>();
        foreach (Opening o in openings)
            if (o.width > 0.01f)
                gaps.Add(new Vector2(Mathf.Max(0f, o.center - o.width * 0.5f), Mathf.Min(length, o.center + o.width * 0.5f)));
        gaps.Sort((a, b) => a.x.CompareTo(b.x));

        var runs = new List<Vector2>();
        float s = 0f;
        foreach (Vector2 g in gaps)
        {
            if (g.x > s + 0.01f)
                runs.Add(new Vector2(s, g.x));
            s = Mathf.Max(s, g.y);
        }
        if (length > s + 0.01f)
            runs.Add(new Vector2(s, length));
        return runs;
    }

    /// <summary>Removes the generated pieces.</summary>
    public void Clear()
    {
        Transform old = transform.Find(GeneratedName);
        if (old == null)
            return;
        if (Application.isPlaying) Destroy(old.gameObject);
        else DestroyImmediate(old.gameObject);
    }

    /// <summary>Rebuilds the wall from the current settings.</summary>
    public void Generate()
    {
        Clear();
        _generatedHash = SettingsHash();
        if (kit == null || kit.pieces.Count == 0)
            return;

        var root = new GameObject(GeneratedName).transform;
        root.SetParent(transform, false);
        root.gameObject.layer = gameObject.layer;

        var rng = new System.Random(seed);
        foreach (Vector2 run in SolidRuns())
        {
            BuildRun(root, run.x, run.y, rng);
            if (solidCoreHeight > 0.01f)
                AddCore(root, run.x, run.y);
        }
        ScatterRubble(root, rng);
    }

    // ------------------------------------------------------------------
    private void BuildRun(Transform root, float r0, float r1, System.Random rng)
    {
        float runLength = r1 - r0;
        if (runLength < 0.25f)
            return;

        // Segments are only ever scaled evenly (same on every axis), so the texture keeps its proportions: the wall
        // gets lower by setting segments deeper into the ground (they have a ~1.8 m foundation under the pivot) and
        // taller by scaling them up; the run's length is met by choosing and sizing the segments, never stretching.
        float overlap = Mathf.Max(0f, kit.overlap);
        float minHeight = height * (1f - heightVariation);
        float s = r0;
        for (int i = 0; i < 64 && s < r1 - 0.05f; i++)
        {
            float remaining = r1 - s;
            float wanted = Mathf.Lerp(minHeight, height, (float)rng.NextDouble());

            RuinedWallKit.Piece p;
            float scale;
            if (!PickToFinish(rng, remaining, out p, out scale))
            {
                p = PickWeighted(rng, remaining, wanted);
                scale = Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble());
                if (p.height * scale < wanted)
                    scale = Mathf.Min(wanted / Mathf.Max(0.1f, p.height), maxPieceScale);

                // Leave either nothing or enough for a whole segment: no sliver at the end of the run.
                float minFinish = Smallest().width * minPieceScale;
                float left = remaining - (p.width * scale - overlap);
                if (left > 0.05f && left < minFinish)
                {
                    float coverAll = remaining / p.width;                              // reach the end
                    float leaveRoom = (remaining + overlap - minFinish) / p.width;     // leave a finishable gap
                    if (coverAll <= maxPieceScale) scale = coverAll;
                    else if (leaveRoom >= minPieceScale) scale = leaveRoom;
                }
                // Never past the end of the run (into an opening).
                if (p.width * scale > remaining)
                    scale = remaining / p.width;
            }
            float span = p.width * scale;
            float top = p.height * scale;
            float sink = top > wanted ? Mathf.Min(top - wanted, top - 0.5f) : 0f;
            sink = Mathf.Max(0f, sink);
            bool flip = flipSegments && rng.NextDouble() < 0.5;
            float jitter = ((i & 1) == 0 ? 1f : -1f) * 0.025f; // neighbours never share a plane (no z-fighting)

            GameObject piece = Instantiate(p.prefab, root);
            piece.name = p.prefab.name;
            if (removeLods) StripLods(piece);
            // The segment's local X runs along the wall (our +Z); flipped ones run the other way.
            float along = flip ? s + span + p.xMin * scale : s - p.xMin * scale;
            float across = (flip ? -p.wallCenterZ : p.wallCenterZ) * scale + jitter;
            piece.transform.localPosition = new Vector3(across, -sink, along);
            piece.transform.localRotation = Quaternion.Euler(0f, flip ? 90f : -90f, 0f);
            piece.transform.localScale = Vector3.one * scale;
            SetupColliders(piece);
            SetLayer(piece, gameObject.layer);

            if (s + span >= r1 - 0.05f)
                break;
            s += Mathf.Max(0.2f, span - overlap);
        }
    }

    /// <summary>
    /// If one segment can end the run exactly at a natural size (or, when nothing else fits, any size between
    /// minPieceScale and maxPieceScale), picks it.
    /// </summary>
    private bool PickToFinish(System.Random rng, float remaining, out RuinedWallKit.Piece pick, out float scale)
    {
        pick = null; scale = 1f;
        float maxNatural = 0f;
        foreach (var p in kit.pieces)
            if (Usable(p)) maxNatural = Mathf.Max(maxNatural, p.width * 1.25f);
        // Wide enough left for regular segments plus one more: keep going.
        if (remaining > maxNatural)
            return false;

        foreach ((float lo, float hi) in new[] { (0.8f, 1.25f), (minPieceScale, maxPieceScale) })
        {
            float total = 0f;
            foreach (var p in kit.pieces)
                if (Usable(p) && InRange(remaining / p.width, lo, hi)) total += p.weight;
            if (total <= 0f)
                continue;
            float r = (float)rng.NextDouble() * total;
            foreach (var p in kit.pieces)
            {
                if (!Usable(p) || !InRange(remaining / p.width, lo, hi)) continue;
                r -= p.weight;
                if (r <= 0f) { pick = p; scale = remaining / p.width; return true; }
            }
        }
        return false;
    }

    private static bool InRange(float v, float lo, float hi) => v >= lo && v <= hi;

    /// <summary>Tallest the wall can get with the kit's segments at maxPieceScale.</summary>
    public float MaxReachableHeight
    {
        get
        {
            float h = 0f;
            if (kit != null)
                foreach (var p in kit.pieces)
                    if (Usable(p)) h = Mathf.Max(h, p.height * maxPieceScale);
            return h;
        }
    }

    private void SetupColliders(GameObject piece)
    {
        foreach (Collider c in piece.GetComponentsInChildren<Collider>(true))
            DestroyImmediate(c);
        if (!meshColliders)
            return;
        // One collider per segment: the most detailed LOD's meshes (the pack put one on every LOD).
        foreach (MeshFilter f in piece.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh != null && f.name.EndsWith("LOD0"))
                f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
    }

    private void AddCore(Transform root, float r0, float r1)
    {
        var core = new GameObject("SolidCore");
        core.layer = gameObject.layer;
        core.transform.SetParent(root, false);
        var box = core.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, solidCoreHeight * 0.5f, (r0 + r1) * 0.5f);
        box.size = new Vector3(coreThickness, solidCoreHeight, r1 - r0);
    }

    private void ScatterRubble(Transform root, System.Random rng)
    {
        if (kit.rubble.Count == 0 || rubblePerMeter <= 0f)
            return;
        int count = Mathf.RoundToInt(length * rubblePerMeter);
        for (int i = 0; i < count; i++)
        {
            float at = (float)rng.NextDouble() * length;
            bool clear = true;
            foreach (Opening o in openings)
                if (Mathf.Abs(at - o.center) < o.width * 0.5f + rubbleClearOfOpenings)
                    clear = false;
            if (!clear)
                continue;

            GameObject prefab = kit.rubble[rng.Next(kit.rubble.Count)];
            if (prefab == null)
                continue;
            GameObject bit = Instantiate(prefab, root);
            bit.name = prefab.name;
            if (removeLods) StripLods(bit);
            foreach (Collider c in bit.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(c);

            float side = (rng.NextDouble() < 0.5 ? -1f : 1f) * Mathf.Lerp(0.3f, 0.7f, (float)rng.NextDouble());
            bit.transform.localPosition = new Vector3(side, 0f, at);
            bit.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            // Scale so its height is ~rubbleHeight and its footprint stays modest (<= ~1.2 m).
            Bounds b = RendererBounds(bit);
            float h = Mathf.Max(0.05f, b.size.y), w = Mathf.Max(0.05f, Mathf.Max(b.size.x, b.size.z));
            float wantH = rubbleHeight * Mathf.Lerp(0.6f, 1f, (float)rng.NextDouble());
            float sXZ = Mathf.Min(wantH / h * 2.5f, Mathf.Lerp(0.6f, 1.2f, (float)rng.NextDouble()) / w);
            bit.transform.localScale = new Vector3(sXZ, wantH / h, sXZ);
            SetLayer(bit, gameObject.layer);
        }
    }

    // ------------------------------------------------------------------
    private RuinedWallKit.Piece PickWeighted(System.Random rng, float remaining, float wantedHeight)
    {
        float total = 0f;
        foreach (var p in kit.pieces)
            if (Usable(p)) total += Weight(p, remaining, wantedHeight);
        if (total <= 0f)
            return Smallest();
        float r = (float)rng.NextDouble() * total;
        foreach (var p in kit.pieces)
        {
            if (!Usable(p)) continue;
            r -= Weight(p, remaining, wantedHeight);
            if (r <= 0f) return p;
        }
        return Smallest();
    }

    // Pieces much wider than what's left would be squeezed, and pieces that would need scaling up a lot to reach
    // the wanted height would look oversized: both are made rare. Too tall is fine (it's set into the ground).
    private float Weight(RuinedWallKit.Piece p, float remaining, float wantedHeight)
    {
        float fitsWidth = p.width <= remaining * 1.3f ? 1f : 0.05f;
        float need = wantedHeight / Mathf.Max(0.1f, p.height);
        float fitsHeight = need <= 1.08f ? 1f : need <= maxPieceScale ? 1f / (1f + (need - 1f) * 4f) : 0.03f;
        return p.weight * fitsWidth * fitsHeight;
    }

    private static bool Usable(RuinedWallKit.Piece p) => p != null && p.prefab != null && p.weight > 0f && p.width > 0.1f;

    private RuinedWallKit.Piece Smallest()
    {
        RuinedWallKit.Piece best = null;
        foreach (var p in kit.pieces)
            if (Usable(p) && (best == null || p.width < best.width))
                best = p;
        return best ?? kit.pieces[0];
    }

    /// <summary>
    /// Removes every LODGroup under 'go': renderers that only appear in lower LODs are deleted (with their objects,
    /// unless an LOD0 renderer lives under them), the LOD0 ones stay and always show.
    /// </summary>
    public static int StripLods(GameObject go)
    {
        int removed = 0;
        foreach (LODGroup group in go.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();
            var keep = new HashSet<Renderer>();
            if (lods.Length > 0)
                foreach (Renderer r in lods[0].renderers)
                    if (r != null) keep.Add(r);
            for (int i = 1; i < lods.Length; i++)
                foreach (Renderer r in lods[i].renderers)
                {
                    if (r == null || keep.Contains(r)) continue;
                    GameObject obj = r.gameObject;
                    bool holdsLod0 = obj == group.gameObject;
                    foreach (Renderer k in keep)
                        if (k != null && k.transform.IsChildOf(obj.transform)) holdsLod0 = true;
                    if (holdsLod0) DestroyImmediate(r);
                    else DestroyImmediate(obj);
                    removed++;
                }
            DestroyImmediate(group);
        }
        return removed;
    }

    private static Bounds RendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static void SetLayer(GameObject go, int layer)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }

    private int SettingsHash()
    {
        unchecked
        {
            int h = kit != null ? kit.GetInstanceID() : 0;
            h = h * 31 + length.GetHashCode();
            h = h * 31 + height.GetHashCode();
            h = h * 31 + heightVariation.GetHashCode();
            h = h * 31 + seed;
            h = h * 31 + flipSegments.GetHashCode();
            h = h * 31 + removeLods.GetHashCode();
            h = h * 31 + minPieceScale.GetHashCode();
            h = h * 31 + maxPieceScale.GetHashCode();
            h = h * 31 + meshColliders.GetHashCode();
            h = h * 31 + solidCoreHeight.GetHashCode();
            h = h * 31 + coreThickness.GetHashCode();
            h = h * 31 + rubblePerMeter.GetHashCode();
            h = h * 31 + rubbleHeight.GetHashCode();
            h = h * 31 + rubbleClearOfOpenings.GetHashCode();
            foreach (Opening o in openings)
                h = h * 31 + o.center.GetHashCode() * 7 + o.width.GetHashCode();
            return h;
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.9f);
        foreach (Vector2 run in SolidRuns())
            Gizmos.DrawWireCube(new Vector3(0f, height * 0.5f, (run.x + run.y) * 0.5f), new Vector3(0.05f, height, run.y - run.x));
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
        foreach (Opening o in openings)
            Gizmos.DrawWireCube(new Vector3(0f, 1f, o.center), new Vector3(0.6f, 2f, o.width));
    }
}
