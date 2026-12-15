using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A narrow space only the dog can get through (a crack in a wall, a gap under a fence,
/// a pipe...). Make the opening narrower than the dog's CharacterController so the dog
/// can't simply walk in: it gets through with DogEscape (press the key at either end).
/// Enemies, being bigger, can't follow.
///
/// The path runs from End A, through any Waypoints, to End B. With no ends assigned the
/// passage is a straight line along this object's forward axis (blue arrow), Default
/// Length long and centred on it.
/// </summary>
public class EscapePassage : MonoBehaviour
{
    /// <summary>Every enabled passage in the scene (DogEscape searches these).</summary>
    public static readonly List<EscapePassage> All = new List<EscapePassage>();

    // ============================================================
    // INTERACTION
    // ============================================================
    [Header("INTERACTION")]
    [Tooltip("Text shown in the prompt, e.g. 'Squeeze through'.")]
    public string promptText = "Squeeze through";

    [Tooltip("How close (in meters, measured flat) the dog must be to an end to use the passage.")]
    public float interactRadius = 0.9f;

    [Tooltip("Off = one way only, from End A to End B.")]
    public bool twoWay = true;

    // ============================================================
    // PATH
    // ============================================================
    [Header("PATH")]
    [Tooltip("One end of the passage (place it on the ground, just outside the opening). Empty = computed from Default Length.")]
    public Transform endA;

    [Tooltip("The other end. Empty = computed from Default Length.")]
    public Transform endB;

    [Tooltip("Optional points in between, in order from End A to End B, for passages that bend.")]
    public Transform[] waypoints = new Transform[0];

    [Tooltip("Length of the straight passage used when End A / End B are empty.")]
    public float defaultLength = 2f;

    // ============================================================
    // MOVEMENT
    // ============================================================
    [Header("MOVEMENT")]
    [Tooltip("How fast the dog moves through, in meters per second.")]
    public float crawlSpeed = 1.2f;

    // ============================================================
    // STATE
    // ============================================================
    /// <summary>True while the dog is going through.</summary>
    public bool IsInUse { get; internal set; }

    public Vector3 EndAPosition => endA != null
        ? endA.position
        : transform.position - FlatForward * (defaultLength * 0.5f);

    public Vector3 EndBPosition => endB != null
        ? endB.position
        : transform.position + FlatForward * (defaultLength * 0.5f);

    private Vector3 FlatForward
    {
        get
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }
    }

    /// <summary>True if the dog may start at this end.</summary>
    public bool CanEnterFrom(bool atEndA) => atEndA || twoWay;

    /// <summary>Fills 'path' with the points to follow, from the chosen end to the other one.</summary>
    public void GetPath(bool fromEndA, List<Vector3> path)
    {
        path.Clear();
        path.Add(EndAPosition);

        if (waypoints != null)
        {
            foreach (Transform point in waypoints)
            {
                if (point != null)
                    path.Add(point.position);
            }
        }

        path.Add(EndBPosition);

        if (!fromEndA)
            path.Reverse();
    }

    /// <summary>Flat distance from a point to one of the ends.</summary>
    public float FlatDistanceToEnd(Vector3 position, bool endAIsTarget)
    {
        Vector3 delta = position - (endAIsTarget ? EndAPosition : EndBPosition);
        delta.y = 0f;
        return delta.magnitude;
    }

    private void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    // ============================================================
    // GIZMOS
    // ============================================================
    private readonly List<Vector3> _gizmoPath = new List<Vector3>();

    private void OnDrawGizmos()
    {
        GetPath(true, _gizmoPath);

        // Path.
        Gizmos.color = new Color(0.4f, 1f, 0.9f, 0.9f);
        for (int i = 0; i < _gizmoPath.Count - 1; i++)
            Gizmos.DrawLine(_gizmoPath[i] + Vector3.up * 0.05f, _gizmoPath[i + 1] + Vector3.up * 0.05f);

        // Ends: green = A, red = B. Circle = where the dog can start (only A if one-way).
        Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.9f);
        Gizmos.DrawWireSphere(EndAPosition, 0.12f);
        DrawCircle(EndAPosition, interactRadius);

        Gizmos.color = new Color(1f, 0.35f, 0.3f, 0.9f);
        Gizmos.DrawWireSphere(EndBPosition, 0.12f);
        if (twoWay)
            DrawCircle(EndBPosition, interactRadius);
    }

    private static void DrawCircle(Vector3 center, float radius)
    {
        const int segments = 32;
        Vector3 previous = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }
}
