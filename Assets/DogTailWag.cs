using UnityEngine;

/// <summary>
/// Idle tail wag: when the dog stands still and the player isn't pressing anything, the tail lifts a little and
/// wags side to side, so the dog feels alive and playful. Movement, input, jumping, dragging, hiding, escaping,
/// barking, sniffing, sleeping or dying stop it (it fades in and out).
///
/// Done in code on the tail bones (LateUpdate, after the Animator), not with the pack's Advanced_Tail layer: that
/// layer's "tail up" clip also moves the rest of the body. Works with any of the dog's animator controllers.
/// </summary>
public class DogTailWag : MonoBehaviour
{
    // ============================================================
    // SETTINGS
    // ============================================================
    [Header("When")]
    [Tooltip("Wag when the dog is idle.")]
    public bool wagWhenIdle = true;

    [Tooltip("Seconds of standing still with no button pressed before the tail starts.")]
    public float idleDelay = 1.0f;

    [Tooltip("Seconds to fade the wag in (it fades out twice as fast).")]
    public float fadeTime = 0.5f;

    [Tooltip("Also wag while sitting.")]
    public bool wagWhileSitting = true;

    [Header("How")]
    [Tooltip("Wags per second (one wag = left and back).")]
    public float frequency = 2.2f;

    [Tooltip("Side swing at the tip, in degrees (spread over the tail bones).")]
    public float swingAngle = 50f;

    [Tooltip("How much the tail lifts while wagging, in degrees (spread over the tail bones). Negative = lowers it.")]
    public float liftAngle = 30f;

    [Tooltip("Delay of each bone behind the one before it (radians): the wave travels down the tail, so it whips.")]
    [Range(0f, 1.5f)]
    public float waveLag = 0.45f;

    [Tooltip("Slow random change of speed and swing (0 = mechanical, 1 = lively).")]
    [Range(0f, 1f)]
    public float variation = 0.35f;

    [Tooltip("Tail bones from base to tip. Empty = finds tail_C0_0_joint ... tail_C0_4_joint.")]
    public Transform[] tailBones;

    // ============================================================
    // STATE
    // ============================================================
    /// <summary>0..1: how much the tail is wagging right now.</summary>
    public float WagAmount { get; private set; }

    private DogController _dog;
    private DogDrag _drag;
    private DogHiding _hiding;
    private DogEscape _escape;
    private DogBark _bark;
    private DogSmell _smell;
    private DogCrouch _crouch;

    private float _stillTime;
    private float _phase;
    private float _noiseSeed;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _drag = GetComponent<DogDrag>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();
        _bark = GetComponent<DogBark>();
        _smell = GetComponent<DogSmell>();
        _crouch = GetComponent<DogCrouch>();
        _noiseSeed = Random.value * 100f;

        if (tailBones == null || tailBones.Length == 0)
        {
            var found = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < 8; i++)
            {
                Transform bone = FindBone("tail_C0_" + i + "_joint");
                if (bone == null) break;
                found.Add(bone);
            }
            tailBones = found.ToArray();
        }

        if (tailBones.Length == 0)
            Debug.LogWarning("[DogTailWag] No tail bones found (tail_C0_0_joint...). Assign Tail Bones.", this);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        bool idle = wagWhenIdle && IsIdle();
        _stillTime = idle ? _stillTime + dt : 0f;

        float target = _stillTime >= idleDelay ? 1f : 0f;
        float rate = target > WagAmount ? 1f / Mathf.Max(0.01f, fadeTime) : 2f / Mathf.Max(0.01f, fadeTime);
        WagAmount = Mathf.MoveTowards(WagAmount, target, rate * dt);

        // Speed drifts a little so it doesn't look mechanical.
        float drift = 1f + (Mathf.PerlinNoise(_noiseSeed, Time.time * 0.4f) - 0.5f) * variation;
        _phase += dt * frequency * drift * Mathf.PI * 2f;
        if (_phase > 1000f) _phase -= Mathf.PI * 2f * 100f;
    }

    // After the Animator: add the wag on top of whatever the tail is doing.
    private void LateUpdate()
    {
        if (WagAmount <= 0f || tailBones.Length == 0)
            return;

        float weight = Mathf.SmoothStep(0f, 1f, WagAmount);
        float swingScale = 1f + (Mathf.PerlinNoise(_noiseSeed + 50f, Time.time * 0.3f) - 0.5f) * variation;
        int n = tailBones.Length;
        Vector3 up = transform.up, right = transform.right;

        for (int i = 0; i < n; i++)
        {
            Transform bone = tailBones[i];
            if (bone == null) continue;

            float swing = Mathf.Sin(_phase - i * waveLag) * swingAngle * swingScale / n;
            float lift = liftAngle / n;
            // Side swing around the dog's up axis; lift around its right axis (tail points back, so + raises it).
            bone.rotation = Quaternion.AngleAxis(swing * weight, up) * Quaternion.AngleAxis(lift * weight, right) * bone.rotation;
        }
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private bool IsIdle()
    {
        if (Input.anyKey)
            return false;

        if (_dog != null)
        {
            if (_dog.IsDead || _dog.IsPlayingDead || _dog.IsSleeping || !_dog.IsGrounded || _dog.CurrentSpeed > 0.05f)
                return false;
            if (_dog.IsSitting && !wagWhileSitting)
                return false;
            if (_dog.ScriptedMoveInput.sqrMagnitude > 0.0001f)
                return false;
        }

        if (_drag != null && _drag.IsDragging) return false;
        if (_hiding != null && (_hiding.IsHidden || _hiding.IsTransitioning)) return false;
        if (_escape != null && _escape.IsEscaping) return false;
        if (_bark != null && _bark.IsBarking) return false;
        if (_smell != null && _smell.IsSniffing) return false;
        if (_crouch != null && _crouch.enabled && _crouch.IsCrouching) return false; // tense, tail low
        return true;
    }

    private Transform FindBone(string boneName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == boneName)
                return t;
        return null;
    }
}
