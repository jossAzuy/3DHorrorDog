using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An area enemies ignore the dog in (the field hospital): stalkers can't see or hear a dog inside, so a chase ends
/// at the gate. Box = this transform's position, rotation and <see cref="size"/>. Ask with <see cref="Contains"/>.
/// </summary>
public class SafeZone : MonoBehaviour
{
    public static readonly List<SafeZone> All = new List<SafeZone>();

    [Tooltip("Size of the safe box (meters, local axes). Height should cover the dog jumping.")]
    public Vector3 size = new Vector3(30f, 6f, 26f);

    [Tooltip("Enemies can't see or hear the dog while it is inside.")]
    public bool hideFromEnemies = true;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    /// <summary>Is this point inside this zone's box?</summary>
    public bool ContainsPoint(Vector3 point)
    {
        Vector3 local = Quaternion.Inverse(transform.rotation) * (point - transform.position);
        return Mathf.Abs(local.x) <= size.x * 0.5f && Mathf.Abs(local.y) <= size.y * 0.5f && Mathf.Abs(local.z) <= size.z * 0.5f;
    }

    /// <summary>Is the point inside any safe zone that hides the dog from enemies?</summary>
    public static bool Contains(Vector3 point)
    {
        foreach (SafeZone zone in All)
            if (zone.hideFromEnemies && zone.ContainsPoint(point))
                return true;
        return false;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.4f, 1f, 0.8f, 0.35f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, size);
    }
}
