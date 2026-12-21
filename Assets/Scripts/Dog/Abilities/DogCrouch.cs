using UnityEngine;

/// <summary>
/// Low posture for sneaking, two versions to compare (Mode):
///   Crouch - body lowered, legs bent, creeps at half speed.
///   Crawl  - belly almost on the ground, legs folded flat, slow army crawl.
/// Both: no running or jumping, quieter and harder to see (Stalker reads NoiseMultiplier / VisibilityMultiplier),
/// camera lower.
///
/// The dog pack has no crouch/crawl clip, so the pose is built on top of the normal idle/walk animation in LateUpdate:
/// the hip bone (which carries the whole body) is lowered and each leg is re-solved with IK so the paws stay where the
/// animation put them. Crouch keeps the ankle/wrist joint in place; Crawl also lays the lower leg down (hock or wrist
/// close to the ground). Neck, head and tail are bent in code.
/// </summary>
[DefaultExecutionOrder(50)] // LateUpdate after DogSlopeAlignment (tilts base_joint) and the other bone tweaks
public class DogCrouch : MonoBehaviour
{
    public enum Mode { Crouch, Crawl }

    [System.Serializable]
    public class Posture
    {
        [Tooltip("Walk speed multiplier.")]
        [Range(0.1f, 1f)]
        public float speedMultiplier = 0.5f;

        [Tooltip("Play the full walk cycle at the slowed speed (Movement_f = walk) instead of blending toward idle " +
                 "(short steps). Use it with a low Animation Speed so the paws don't slide.")]
        public bool fullStride = false;

        [Tooltip("Walk animation speed (1 = normal). Lower it with the move speed so the paws don't slide.")]
        [Range(0.1f, 1f)]
        public float animationSpeed = 1f;

        [Tooltip("How far the body goes down (meters). The legs fold so the paws stay on the ground.")]
        public float bodyDrop = 0.12f;

        [Tooltip("Crawl only: how flat the lower legs lie (degrees above the ground, from paw to hock/wrist). " +
                 "0 = off: keep the animation's ankle/wrist position (crouch).")]
        [Range(0f, 90f)]
        public float lowerLegAngle = 0f;

        [Tooltip("Neck bends down (degrees, spread over the neck bones).")]
        public float neckDownAngle = 22f;

        [Tooltip("Head tilts back up so the dog still looks ahead (degrees).")]
        public float headUpAngle = 14f;

        [Tooltip("Tail goes down (degrees, spread over the tail bones).")]
        public float tailDownAngle = 30f;

        [Tooltip("Camera pivot goes down this much (meters).")]
        public float cameraDrop = 0.2f;

        [Tooltip("Enemy hearing range multiplier (walking noise).")]
        [Range(0f, 1f)]
        public float noiseMultiplier = 0.3f;

        [Tooltip("Enemy sight range multiplier (smaller, lower shape).")]
        [Range(0f, 1f)]
        public float visibilityMultiplier = 0.6f;
    }

    // ============================================================
    // SETTINGS
    // ============================================================
    [Header("Mode")]
    [Tooltip("Crouch = low creep. Crawl = belly on the ground. Switchable at runtime to compare.")]
    public Mode mode = Mode.Crouch;

    [Header("Input")]
    [Tooltip("Crouch/crawl key (Left Ctrl is Sit).")]
    public KeyCode crouchKey = KeyCode.C;

    [Tooltip("On = only while the key is held. Off = the key toggles.")]
    public bool holdToCrouch = false;

    [Tooltip("No jumping while low.")]
    public bool blockJump = true;

    [Tooltip("Seconds to go down / come back up.")]
    public float transitionTime = 0.25f;

    [Tooltip("Bend the legs with IK so the paws stay planted. Off = the whole dog just sinks (debug).")]
    public bool legIK = true;

    [Header("Postures")]
    public Posture crouch = new Posture();

    public Posture crawl = new Posture
    {
        speedMultiplier = 0.3f,
        fullStride = true,
        animationSpeed = 0.3f,
        bodyDrop = 0.26f,
        lowerLegAngle = 20f,
        neckDownAngle = 30f,
        headUpAngle = 30f,
        tailDownAngle = 40f,
        cameraDrop = 0.32f,
        noiseMultiplier = 0.15f,
        visibilityMultiplier = 0.35f,
    };

    [Header("Debug")]
    public bool showDebugInfo = false;

    // ============================================================
    // STATE
    // ============================================================
    public bool IsCrouching { get; private set; }

    /// <summary>0 = standing, 1 = fully down (smoothed).</summary>
    public float CrouchAmount { get; private set; }

    /// <summary>Settings of the current mode.</summary>
    public Posture Current => mode == Mode.Crawl ? crawl : crouch;

    /// <summary>Multiplier for enemies' hearing: 1 standing, the posture's noiseMultiplier when down.</summary>
    public float NoiseMultiplier => Mathf.Lerp(1f, Current.noiseMultiplier, CrouchAmount);

    /// <summary>Multiplier for enemies' sight range: 1 standing, the posture's visibilityMultiplier when down.</summary>
    public float VisibilityMultiplier => Mathf.Lerp(1f, Current.visibilityMultiplier, CrouchAmount);

    public event System.Action<bool> OnCrouchChanged;

    private struct Leg
    {
        public Transform upper, lower, end, foot; // hip/shoulder joint, knee/elbow, hock/wrist, ankle/paw joint
        public Vector3 endTarget, footTarget;     // where the animation put 'end' and 'foot' this frame
        public Quaternion endRotation, footRotation;
    }

    private static readonly int LocomotionSpeedHash = Animator.StringToHash("LocomotionSpeed_f");

    private DogController _dog;
    private Animator _animator;
    private bool _hasSpeedParam;
    private bool _wroteSpeed;
    private DogDrag _drag;
    private DogHiding _hiding;
    private DogEscape _escape;
    private Transform _hip;
    private Transform _head;
    private Transform[] _neck = new Transform[0];
    private Transform[] _tail = new Transform[0];
    private Leg[] _legs = new Leg[0];
    private bool _toggled;
    private float _lastCameraOffset;
    private float _ikError;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _animator = GetComponentInChildren<Animator>();
        if (_animator != null)
            foreach (AnimatorControllerParameter p in _animator.parameters)
                if (p.nameHash == LocomotionSpeedHash)
                    _hasSpeedParam = true;
        _drag = GetComponent<DogDrag>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();

        _hip = FindBone("spine_C0_hip_joint");
        _head = FindBone("neck_C0_head_joint");
        _neck = FindChain("neck_C0_{0}_joint");
        _tail = FindChain("tail_C0_{0}_joint");

        var legs = new System.Collections.Generic.List<Leg>();
        foreach (string chain in new[] { "frontLeg_L0", "frontLeg_R0", "backLeg_L0", "backLeg_R0" })
        {
            Transform a = FindBone(chain + "_0_joint"), b = FindBone(chain + "_1_joint"),
                      c = FindBone(chain + "_2_joint"), d = FindBone(chain + "_3_joint");
            if (a != null && b != null && c != null && d != null)
                legs.Add(new Leg { upper = a, lower = b, end = c, foot = d });
        }
        _legs = legs.ToArray();

        if (_hip == null || _legs.Length < 4)
            Debug.LogWarning($"[DogCrouch] Bones not found (hip: {_hip != null}, legs: {_legs.Length}/4). The pose won't work.", this);
    }

    private void OnDisable()
    {
        SetCrouching(false);
        CrouchAmount = 0f;
        ApplyCamera();
        ApplyAnimationSpeed();
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        // Input
        if (holdToCrouch)
            _toggled = Input.GetKey(crouchKey);
        else if (Input.GetKeyDown(crouchKey))
            _toggled = !_toggled;

        bool blocked = (_dog != null && (_dog.IsDead || _dog.IsPlayingDead || _dog.IsSitting || _dog.IsSleeping))
                       || (_drag != null && _drag.IsDragging)
                       || (_hiding != null && (_hiding.IsHidden || _hiding.IsTransitioning))
                       || (_escape != null && _escape.IsEscaping);
        if (blocked || (_dog != null && _dog.ActionsBlocked && !IsCrouching))
            _toggled = false; // can't START crouching while another mechanic owns the dog (sniffing)

        SetCrouching(_toggled);

        // Keep the movement modifier while down (Respawn clears all modifiers; the mode can change at runtime).
        if (_dog != null && IsCrouching)
            _dog.SetMoveModifier(this, Current.speedMultiplier, true, blockJump, Current.fullStride);

        CrouchAmount = Mathf.MoveTowards(CrouchAmount, IsCrouching ? 1f : 0f, dt / Mathf.Max(0.01f, transitionTime));
        ApplyCamera();
        ApplyAnimationSpeed();
    }

    /// <summary>Go down or stand up from other scripts (cutscenes, tests).</summary>
    public void SetCrouching(bool down)
    {
        _toggled = down;
        if (down == IsCrouching)
            return;

        IsCrouching = down;
        if (_dog != null && !down)
            _dog.ClearMoveModifier(this);
        OnCrouchChanged?.Invoke(down);
    }

    private void ApplyCamera()
    {
        if (_dog == null || _dog.cameraRig == null)
            return;

        float offset = -Current.cameraDrop * Mathf.SmoothStep(0f, 1f, CrouchAmount);
        if (Mathf.Approximately(offset, _lastCameraOffset))
            return;

        // Only change our own share, in case something else also moves the pivot.
        _dog.cameraRig.PivotHeightOffset += offset - _lastCameraOffset;
        _lastCameraOffset = offset;
    }

    private void ApplyAnimationSpeed()
    {
        if (!_hasSpeedParam || (_drag != null && _drag.IsDragging))
            return;

        bool active = CrouchAmount > 0f && !Mathf.Approximately(Current.animationSpeed, 1f);
        if (!active && !_wroteSpeed)
            return;

        _animator.SetFloat(LocomotionSpeedHash, Mathf.Lerp(1f, Current.animationSpeed, CrouchAmount));
        _wroteSpeed = active;
    }

    // ============================================================
    // POSE (after the Animator)
    // ============================================================
    private void LateUpdate()
    {
        float w = Mathf.SmoothStep(0f, 1f, CrouchAmount);
        if (w <= 0.001f || _hip == null)
            return;

        Posture pose = Current;
        Vector3 up = transform.up, forward = transform.forward, right = transform.right;

        // 1) Where the animation put the joints we keep.
        for (int i = 0; i < _legs.Length; i++)
        {
            _legs[i].endTarget = _legs[i].end.position;
            _legs[i].endRotation = _legs[i].end.rotation;
            _legs[i].footTarget = _legs[i].foot.position;
            _legs[i].footRotation = _legs[i].foot.rotation;
        }

        // 2) Lower the body (the hip carries spine, legs, neck and tail).
        _hip.position += Vector3.down * (pose.bodyDrop * w);

        // 3) Legs.
        _ikError = 0f;
        if (legIK)
        {
            for (int i = 0; i < _legs.Length; i++)
            {
                Leg leg = _legs[i];
                if (pose.lowerLegAngle <= 0f)
                {
                    // Crouch: put the hock/wrist back where it was, keep its rotation (the paw follows).
                    SolveTwoBone(leg.upper, leg.lower, leg.end, leg.endTarget);
                    leg.end.rotation = leg.endRotation;
                    _ikError = Mathf.Max(_ikError, Vector3.Distance(leg.end.position, leg.endTarget));
                }
                else
                {
                    // Crawl: lay the lower leg down. The hock/wrist goes to a point near the ground behind the paw
                    // (the lower leg lies at lowerLegAngle), blended from the animated pose by w; then the lower leg
                    // is aimed at the paw joint, whose animated rotation is kept.
                    float lowerLength = Vector3.Distance(leg.endTarget, leg.footTarget);
                    float a = pose.lowerLegAngle * Mathf.Deg2Rad;
                    Vector3 lying = leg.footTarget + (-forward * Mathf.Cos(a) + up * Mathf.Sin(a)) * lowerLength;
                    Vector3 endGoal = Vector3.Lerp(leg.endTarget, lying, w);

                    SolveTwoBone(leg.upper, leg.lower, leg.end, endGoal);
                    leg.end.rotation = leg.endRotation;
                    Aim(leg.end, leg.foot.position, leg.footTarget);
                    leg.foot.rotation = leg.footRotation;
                    _ikError = Mathf.Max(_ikError, Vector3.Distance(leg.foot.position, leg.footTarget));
                }
            }
        }

        // 4) Neck down, head back up (looks ahead), tail down.
        if (_neck.Length > 0)
        {
            Quaternion bend = Quaternion.AngleAxis(pose.neckDownAngle * w / _neck.Length, right);
            foreach (Transform bone in _neck)
                bone.rotation = bend * bone.rotation;
        }
        if (_head != null)
            _head.rotation = Quaternion.AngleAxis(-pose.headUpAngle * w, right) * _head.rotation;
        if (_tail.Length > 0)
        {
            // The tail points backward, so a negative angle around the dog's right lowers it.
            Quaternion down = Quaternion.AngleAxis(-pose.tailDownAngle * w / _tail.Length, right);
            foreach (Transform bone in _tail)
                bone.rotation = down * bone.rotation;
        }
    }

    /// <summary>Rotates 'bone' so the point 'current' (a child joint) points toward 'target'.</summary>
    private static void Aim(Transform bone, Vector3 current, Vector3 target)
    {
        Vector3 from = current - bone.position, to = target - bone.position;
        if (from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f)
            return;
        bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
    }

    /// <summary>
    /// Rotates 'upper' and 'lower' so 'end' reaches 'target', bending in the plane the leg already bends in
    /// (the knee keeps pointing the way the animation points it).
    /// </summary>
    internal static void SolveTwoBone(Transform upper, Transform lower, Transform end, Vector3 target) // also DogSmell's sniff posture
    {
        Vector3 a = upper.position, b = lower.position, c = end.position;
        float lab = Vector3.Distance(a, b), lcb = Vector3.Distance(b, c);
        float lat = Mathf.Clamp(Vector3.Distance(a, target), 0.001f, lab + lcb - 0.001f);

        // Current and wanted inner angles (law of cosines).
        float acAb0 = Vector3.Angle(c - a, b - a);
        float baBc0 = Vector3.Angle(a - b, c - b);
        float acAb1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f)) * Mathf.Rad2Deg;
        float baBc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f)) * Mathf.Rad2Deg;

        Vector3 axis = Vector3.Cross(c - a, b - a);
        if (axis.sqrMagnitude < 1e-8f)
            return; // leg perfectly straight: no bend plane, leave it
        axis.Normalize();

        // Open/close the knee, then swing the whole leg so the end points at the target.
        upper.rotation = Quaternion.AngleAxis(acAb1 - acAb0, axis) * upper.rotation;
        lower.rotation = Quaternion.AngleAxis(baBc1 - baBc0, axis) * lower.rotation;

        Vector3 c2 = end.position;
        Vector3 swingAxis = Vector3.Cross(c2 - a, target - a);
        if (swingAxis.sqrMagnitude > 1e-10f)
            upper.rotation = Quaternion.AngleAxis(Vector3.Angle(c2 - a, target - a), swingAxis.normalized) * upper.rotation;
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private Transform FindBone(string boneName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == boneName)
                return t;
        return null;
    }

    private Transform[] FindChain(string format)
    {
        var list = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < 8; i++)
        {
            Transform bone = FindBone(string.Format(format, i));
            if (bone == null) break;
            list.Add(bone);
        }
        return list.ToArray();
    }

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;
        GUI.Label(new Rect(10f, Screen.height - 50f, 500f, 40f),
                  $"{mode}: {IsCrouching}  amount {CrouchAmount:0.00}  IK error {_ikError * 100f:0.0} cm");
    }
}
