using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something the dog can grab with its mouth and drag (see <see cref="DogDrag"/>), e.g. a wounded soldier.
/// It needs a Rigidbody on the part the dog bites (Grip Body) and a Grip Point on it (the collar).
/// Other parts (legs...) can hang from it with joints, so they trail behind like a real body.
/// </summary>
public class Draggable : MonoBehaviour
{
    public static readonly List<Draggable> All = new List<Draggable>();

    [Tooltip("Shown in the prompt: \"[E] Drag the <name>\".")]
    public string displayName = "soldier";

    [Tooltip("Rigidbody the dog pulls (the torso). Empty = the Rigidbody on this object.")]
    public Rigidbody gripBody;

    [Tooltip("Where the dog bites (the collar). Must be on or under Grip Body.")]
    public Transform gripPoint;

    [Tooltip("The dog can grab it within this distance of the Grip Point (m).")]
    public float grabRadius = 1.2f;

    [Tooltip("Multiplies the dog's walk speed while dragging (heavier = slower).")]
    [Range(0.1f, 1f)]
    public float dragSpeedMultiplier = 0.55f;

    /// <summary>True while a dog is dragging it.</summary>
    public bool IsDragged { get; set; }

    public event System.Action<Draggable> OnGrabbed;
    public event System.Action<Draggable> OnReleased;

    public Vector3 GripPosition => gripPoint != null ? gripPoint.position : transform.position;

    private void Reset()
    {
        gripBody = GetComponent<Rigidbody>();
    }

    private void Awake()
    {
        if (gripBody == null)
            gripBody = GetComponent<Rigidbody>();
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    /// <summary>All colliders of the body (DogDrag stops them colliding with the dog while dragging).</summary>
    public Collider[] GetColliders() => GetComponentsInChildren<Collider>();

    public void RaiseGrabbed() => OnGrabbed?.Invoke(this);
    public void RaiseReleased() => OnReleased?.Invoke(this);

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(GripPosition, grabRadius);
        Gizmos.DrawSphere(GripPosition, 0.05f);
    }
}
