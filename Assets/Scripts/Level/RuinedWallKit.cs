using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The pieces a RuinedWall is built from: straight broken wall segments (measured once by Tools > Ruins > Create Wall
/// Kit: width, left edge, wall plane, height) and low rubble for the wall's foot.
/// </summary>
[CreateAssetMenu(menuName = "Ruins/Ruined Wall Kit", fileName = "RuinedWallKit")]
public class RuinedWallKit : ScriptableObject
{
    [System.Serializable]
    public class Piece
    {
        [Tooltip("Prefab of a straight wall segment: runs along its local X, outside face toward +Z, pivot on the ground.")]
        public GameObject prefab;

        [Tooltip("How often it is picked (0 = never). Pieces with a doorway should stay 0: the wall's solid core " +
                 "would block a doorway that looks open.")]
        [Range(0f, 3f)] public float weight = 1f;

        [Tooltip("Measured: segment width along X (m).")]
        public float width;

        [Tooltip("Measured: X of the segment's left edge, relative to the pivot (m).")]
        public float xMin;

        [Tooltip("Measured: Z of the middle of the wall slab, relative to the pivot (m).")]
        public float wallCenterZ;

        [Tooltip("Measured: highest point of the wall above its pivot (m).")]
        public float height;
    }

    [Tooltip("Straight wall segments.")]
    public List<Piece> pieces = new List<Piece>();

    [Tooltip("Rubble scattered along the foot of the wall (decoration: no colliders, kept low).")]
    public List<GameObject> rubble = new List<GameObject>();

    [Tooltip("Neighbouring segments overlap this much (m), so their broken ends meet without slits of light.")]
    public float overlap = 0.35f;
}
