using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A scent path the dog can follow with its nose (see <see cref="DogSmell"/>).
///
/// The path goes through this object's children in order (Point_0, Point_1, ...): move them in the Scene view
/// to change the route. The last point is the source (e.g. something the owner dropped). While the dog sniffs,
/// glowing wisps appear along the nearby part of the trail and drift toward the source, and a plume rises from
/// the source. Walking up to the source "finds" it (<see cref="OnFound"/>).
/// </summary>
public class ScentTrail : MonoBehaviour
{
    public static readonly List<ScentTrail> All = new List<ScentTrail>();

    /// <summary>Raised when the dog reaches the source of any trail.</summary>
    public static event System.Action<ScentTrail> OnAnyFound;

    // ============================================================
    // SCENT
    // ============================================================
    [Header("SCENT")]
    [Tooltip("What the dog smells. Shown when it finds the source (e.g. \"Owner's scarf\").")]
    public string scentName = "Owner's scent";

    [Tooltip("Color of the wisps. Bright colors read best: smell vision dims and desaturates the world.")]
    public Color color = new Color(1f, 0.78f, 0.35f);

    [Tooltip("How many wisps this trail shows. A fresher/stronger scent = more wisps.")]
    [Range(0.1f, 3f)]
    public float strength = 1f;

    [Tooltip("Wisps drift toward the source, so the dog knows which way to follow.")]
    public bool showDirection = true;

    // ============================================================
    // SOURCE
    // ============================================================
    [Header("SOURCE (last point)")]
    [Tooltip("A column of wisps rises from the source while sniffing, visible from far away.")]
    public bool showSourcePlume = true;

    [Tooltip("The dog finds the source within this distance of the last point. 0 = can't be found.")]
    public float findRadius = 1.5f;

    [Tooltip("The trail disappears once its source has been found.")]
    public bool hideWhenFound = true;

    // ============================================================
    // DISCOVERY
    // ============================================================
    [Header("DISCOVERY")]
    [Tooltip("The trail stays hidden until the dog sniffs within 'discoverRadius' of its start (first point). " +
             "Off = it shows whenever the dog sniffs nearby.")]
    public bool requireDiscovery = false;

    [Tooltip("How close (meters) the sniffing dog must get to the start to pick up the trail.")]
    public float discoverRadius = 2.5f;

    [Tooltip("While undiscovered, a faint puff rises from the start when the dog sniffs nearby, so it can be found.")]
    public bool showStartHint = true;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public bool Found { get; private set; }
    public event System.Action<ScentTrail> OnFound;

    /// <summary>Points every <see cref="SampleSpacing"/> m along the trail (world space).</summary>
    public IReadOnlyList<Vector3> Samples => _samples;

    /// <summary>Direction toward the source at each sample.</summary>
    public IReadOnlyList<Vector3> Directions => _directions;

    public Vector3 SourcePosition => _samples.Count > 0 ? _samples[_samples.Count - 1] : transform.position;
    public bool IsVisible => isActiveAndEnabled && !(Found && hideWhenFound) && (!requireDiscovery || Discovered);

    /// <summary>The dog has picked the trail up (always true when requireDiscovery is off).</summary>
    public bool Discovered { get; private set; }
    public event System.Action<ScentTrail> OnDiscovered;
    public static event System.Action<ScentTrail> OnAnyDiscovered;
    public Vector3 StartPosition => _samples.Count > 0 ? _samples[0] : transform.position;

    public const float SampleSpacing = 0.5f;

    private readonly List<Vector3> _samples = new List<Vector3>();
    private readonly List<Vector3> _directions = new List<Vector3>();

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void OnEnable()
    {
        All.Add(this);
        Rebuild();
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    /// <summary>Recomputes the samples from the child points (call it if you move points at runtime).</summary>
    public void Rebuild()
    {
        _samples.Clear();
        _directions.Clear();

        List<Vector3> points = GetPoints();
        if (points.Count == 0)
            return;

        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            Vector3 dir = (b - a).normalized;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / SampleSpacing));
            for (int s = 0; s < steps; s++)
            {
                _samples.Add(Vector3.Lerp(a, b, (float)s / steps));
                _directions.Add(dir);
            }
        }

        _samples.Add(points[points.Count - 1]);
        _directions.Add(_directions.Count > 0 ? _directions[_directions.Count - 1] : Vector3.forward);
    }

    /// <summary>Marks the source as found (DogSmell calls this when the dog reaches it).</summary>
    public void MarkFound()
    {
        if (Found)
            return;

        Found = true;
        OnFound?.Invoke(this);
        OnAnyFound?.Invoke(this);
    }

    /// <summary>The dog picked up the trail at its start (DogSmell calls this): it shows from now on.</summary>
    public void Discover()
    {
        if (Discovered)
            return;
        Discovered = true;
        OnDiscovered?.Invoke(this);
        OnAnyDiscovered?.Invoke(this);
    }

    /// <summary>Makes the trail followable again (e.g. after a respawn or for testing).</summary>
    public void ResetFound()
    {
        Found = false;
    }

    private List<Vector3> GetPoints()
    {
        var points = new List<Vector3>(transform.childCount);
        foreach (Transform child in transform)
            points.Add(child.position);
        return points;
    }

    // ============================================================
    // GIZMOS
    // ============================================================
    private void OnDrawGizmos()
    {
        List<Vector3> points = GetPoints();
        Gizmos.color = color;

        for (int i = 0; i < points.Count - 1; i++)
            Gizmos.DrawLine(points[i], points[i + 1]);

        for (int i = 0; i < points.Count; i++)
            Gizmos.DrawWireSphere(points[i], i == points.Count - 1 ? 0.3f : 0.12f);

        if (points.Count > 0 && findRadius > 0f)
        {
            Gizmos.color = new Color(color.r, color.g, color.b, 0.35f);
            Gizmos.DrawWireSphere(points[points.Count - 1], findRadius);
        }
    }
}
