using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A place the dog can hide in (under a car, a bed, a bench...).
///
/// Put this on the hiding object (or an empty next to it). When the dog is within
/// Interact Radius and presses the hide key (see DogHiding), the screen fades, the dog
/// is moved to Hide Point and the camera looks out from View Point.
///
/// Every point is optional: with none assigned the spot works around this object's own
/// position and forward direction (blue arrow).
/// </summary>
public class HidingSpot : MonoBehaviour
{
    /// <summary>Every enabled hiding spot in the scene (DogHiding searches these).</summary>
    public static readonly List<HidingSpot> All = new List<HidingSpot>();

    // ============================================================
    // INTERACTION
    // ============================================================
    [Header("INTERACTION")]
    [Tooltip("Text shown in the prompt, e.g. 'Hide under the car'.")]
    public string promptText = "Hide";

    [Tooltip("Center of the area where the dog can start hiding. Empty = this object.")]
    public Transform interactPoint;

    [Tooltip("How close (in meters, measured flat) the dog must be to Interact Point to hide.")]
    public float interactRadius = 1.5f;

    // ============================================================
    // POINTS
    // ============================================================
    [Header("POINTS")]
    [Tooltip("Where the dog is placed while hidden (position and facing). Empty = this object.")]
    public Transform hidePoint;

    [Tooltip("Where the camera sits while hidden, and the direction it looks. " +
             "Empty = at the dog's head height above Hide Point, looking where Hide Point faces.")]
    public Transform viewPoint;

    [Tooltip("Head height used when View Point is empty.")]
    public float defaultViewHeight = 0.3f;

    [Tooltip("Where the dog comes out (position and facing). Empty = where it was when it started hiding.")]
    public Transform exitPoint;

    // ============================================================
    // VIEW
    // ============================================================
    [Header("VIEW WHILE HIDDEN")]
    [Tooltip("How far the camera can turn left/right from View Point's direction, in degrees.")]
    public float lookYawLimit = 50f;

    [Tooltip("How far the camera can look up/down from View Point's direction, in degrees.")]
    public float lookPitchLimit = 15f;

    [Tooltip("Camera field of view while hidden. 0 = keep the normal one.")]
    public float hiddenFieldOfView = 0f;

    // ============================================================
    // STATE
    // ============================================================
    /// <summary>True while the dog is hiding here.</summary>
    public bool IsOccupied { get; internal set; }

    public Vector3 InteractPosition => interactPoint != null ? interactPoint.position : transform.position;
    public Transform HideTransform => hidePoint != null ? hidePoint : transform;

    /// <summary>Camera position and rotation while hidden (before the player looks around).</summary>
    public void GetView(out Vector3 position, out Quaternion rotation)
    {
        if (viewPoint != null)
        {
            position = viewPoint.position;
            rotation = viewPoint.rotation;
            return;
        }

        Transform hide = HideTransform;
        Vector3 forward = Vector3.ProjectOnPlane(hide.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        position = hide.position + Vector3.up * defaultViewHeight;
        rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    /// <summary>Flat distance from a point to Interact Point.</summary>
    public float FlatDistanceTo(Vector3 position)
    {
        Vector3 delta = position - InteractPosition;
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
    private void OnDrawGizmos()
    {
        // Interact area (flat circle).
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        DrawCircle(InteractPosition, interactRadius);

        // Hide point: where the dog lies.
        Transform hide = HideTransform;
        Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.9f);
        Gizmos.DrawWireSphere(hide.position, 0.15f);
        Gizmos.DrawLine(hide.position, hide.position + hide.forward * 0.5f);

        // View: camera position and look direction, with the look limits.
        GetView(out Vector3 viewPos, out Quaternion viewRot);
        Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.9f);
        Gizmos.DrawWireSphere(viewPos, 0.06f);
        Gizmos.DrawLine(viewPos, viewPos + viewRot * Vector3.forward * 1.5f);
        Gizmos.DrawLine(viewPos, viewPos + viewRot * Quaternion.Euler(0f, -lookYawLimit, 0f) * Vector3.forward);
        Gizmos.DrawLine(viewPos, viewPos + viewRot * Quaternion.Euler(0f, lookYawLimit, 0f) * Vector3.forward);

        // Exit point.
        if (exitPoint != null)
        {
            Gizmos.color = new Color(1f, 0.4f, 0.3f, 0.9f);
            Gizmos.DrawWireSphere(exitPoint.position, 0.15f);
            Gizmos.DrawLine(exitPoint.position, exitPoint.position + exitPoint.forward * 0.5f);
        }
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
