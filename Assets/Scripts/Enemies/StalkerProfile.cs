using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// A difficulty profile for a <see cref="Stalker"/>: the settings that decide how hard the enemy is (speeds, sight,
/// hearing, chase, search, play-dead reactions, shooting). Assign it to a Stalker's Profile field and it overrides
/// those settings when the game starts; the enemy's own values for them are then ignored.
///
/// Make one with Create > Stalker Profile, or copy an enemy's current values with the Stalker's context menu
/// (three dots on the component) > Save Settings To New Profile. Enemy-type switches (can shoot, shoot while
/// chasing, NavMesh, debug) stay on the Stalker.
///
/// Every field here must have the same name and type as a field on Stalker: values are copied by name.
/// </summary>
[CreateAssetMenu(fileName = "StalkerProfile", menuName = "Stalker Profile")]
public class StalkerProfile : ScriptableObject
{
    [TextArea(2, 4)]
    [Tooltip("What this profile is for (not used by the game).")]
    public string notes;

    [Header("MOVEMENT")]
    public float patrolSpeed = 1.3f;
    public float searchSpeed = 2.2f;
    public float chaseSpeed = 4f;

    [Header("SIGHT")]
    public float viewDistance = 14f;
    public float viewAngle = 110f;
    public float closeSenseRadius = 1.8f;
    public float detectionTime = 0.5f;

    [Header("HEARING")]
    public float hearRunRadius = 9f;
    public float hearWalkRadius = 2.5f;
    public float barkHearingMultiplier = 1f;
    public float barkInvestigateSpeed = 3f;

    [Header("CHASE")]
    public float trackingAfterLostSight = 2.5f;
    public float sawHideWindow = 0.6f;
    public float catchDistance = 1.3f;
    public float giveUpWhenBlocked = 1.5f;

    [Header("SEARCH")]
    public float searchRadius = 9f;
    public int spotsToCheck = 2;
    public float checkTime = 1.6f;
    [Range(0f, 1f)] public float findChance = 0.4f;
    public float searchDuration = 15f;
    public int sweepPoints = 3;
    public Vector2 sweepDistance = new Vector2(3f, 7f);

    [Header("PLAY DEAD")]
    public float inspectDistance = 2f;
    public float inspectTime = 3f;
    [Range(0f, 1f)] public float seeThroughChance = 0.25f;
    public float sawDropWindow = 0.5f;

    [Header("RANGED ATTACK")]
    public float shootRange = 15f;
    public float unreachableTime = 0.4f;
    public float stuckTime = 1f;
    public float aimTime = 1f;
    [Range(0f, 1f)] public float hitChance = 1f;
    public float shootCooldown = 1.5f;

    [Header("SHOOTING WHILE CHASING")]
    public float chaseShootRange = 18f;
    public float firstBurstDelay = 1.2f;
    public Vector2 burstInterval = new Vector2(2.5f, 4.5f);
    public float burstAimTime = 0.5f;
    public int shotsPerBurst = 3;
    public float timeBetweenShots = 0.2f;
    [Range(0f, 1f)] public float chaseHitChance = 0.08f;
    [Range(0f, 1f)] public float farHitFactor = 0.35f;
    [Range(0f, 1f)] public float movingHitFactor = 0.45f;

    // ============================================================
    // COPYING (by field name)
    // ============================================================
    private static List<(FieldInfo profile, FieldInfo stalker)> _pairs;

    private static List<(FieldInfo profile, FieldInfo stalker)> Pairs
    {
        get
        {
            if (_pairs != null)
                return _pairs;
            _pairs = new List<(FieldInfo, FieldInfo)>();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (FieldInfo field in typeof(StalkerProfile).GetFields(flags))
            {
                if (field.DeclaringType != typeof(StalkerProfile) || field.Name == nameof(notes))
                    continue;
                FieldInfo target = typeof(Stalker).GetField(field.Name, flags);
                if (target != null && target.FieldType == field.FieldType)
                    _pairs.Add((field, target));
                else
                    Debug.LogWarning($"[StalkerProfile] Stalker has no field '{field.Name}' of type {field.FieldType.Name}: it won't be applied.");
            }
            return _pairs;
        }
    }

    /// <summary>Writes this profile's values onto the enemy.</summary>
    public void ApplyTo(Stalker stalker)
    {
        foreach (var (profile, target) in Pairs)
            target.SetValue(stalker, profile.GetValue(this));
    }

    /// <summary>Reads the enemy's current values into this profile.</summary>
    public void CopyFrom(Stalker stalker)
    {
        foreach (var (profile, target) in Pairs)
            profile.SetValue(this, target.GetValue(stalker));
    }
}
