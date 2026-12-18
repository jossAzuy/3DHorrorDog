using UnityEngine;

/// <summary>
/// Tilts the dog's body to match the ground (slopes, ramps, stairs) while its
/// CharacterController stays upright, so movement and collisions are unaffected.
///
/// Four short rays (front, back, left, right) measure the ground under the dog.
/// The skeleton's top bone (base_joint) is pitched/rolled to match, and lowered a little
/// so the feet touch the slope (an upright capsule stands slightly above sloped ground).
/// The skinned mesh follows the bones, so the whole visible dog tilts.
///
/// Put this on the Dog object (the one with DogController).
/// </summary>
[DisallowMultipleComponent]
public class DogSlopeAlignment : MonoBehaviour
{
    // ============================================================
    // REFERENCES
    // ============================================================
    [Header("REFERENCES")]
    [Tooltip("Top bone of the skeleton (base_joint). Found automatically if empty.")]
    public Transform bodyRoot;

    [Tooltip("Used to know when the dog is in the air. Found automatically if empty.")]
    public DogController dog;

    // ============================================================
    // GROUND PROBES
    // ============================================================
    [Header("GROUND PROBES")]
    [Tooltip("Distance from the dog's center to its front/back feet.")]
    public float halfLength = 0.4f;

    [Tooltip("Distance from the dog's center to its left/right feet.")]
    public float halfWidth = 0.15f;

    [Tooltip("How high above the dog's feet each ray starts.")]
    public float probeHeight = 0.5f;

    [Tooltip("How far below the dog's feet the rays look. Ground further down (a ledge) is ignored.")]
    public float probeDepth = 0.5f;

    public LayerMask groundMask = ~0;

    /// <summary>Colliders under this object are not ground (e.g. a body the dog drags).</summary>
    public Transform IgnoreGroundUnder { get; set; }

    // ============================================================
    // TILT
    // ============================================================
    [Header("TILT")]
    [Tooltip("How much the body follows the slope front-to-back. 1 = fully.")]
    [Range(0f, 1f)]
    public float pitchAmount = 1f;

    [Tooltip("How much the body leans on side slopes. Dogs mostly keep their back level sideways, so less than 1 looks natural.")]
    [Range(0f, 1f)]
    public float rollAmount = 0.5f;

    public float maxPitch = 35f;
    public float maxRoll = 15f;

    [Tooltip("How fast the body follows changes in the ground. Higher = snappier.")]
    public float tiltSharpness = 10f;

    [Tooltip("Lowers the body so its feet touch the slope.")]
    public bool snapToGround = true;

    [Tooltip("Most the body can be lowered, in meters.")]
    public float maxSnapDown = 0.2f;

    [Tooltip("During jump / fall / landing clips, lifts the body so no paw goes below the ground. The jump clips' " +
             "landing crouches as if the body moved down (vertical root motion, which the dog ignores), which put " +
             "the paws up to 12 cm into the ground.")]
    public bool keepPawsAboveGround = true;

    [Tooltip("Lowest a paw bone may sit above the ground while landing (m). Standing still they sit ~1 cm above.")]
    public float pawClearance = 0.01f;

    [Tooltip("How fast (m/s) the body comes back down once the paws are clear again (the lift itself is instant). " +
             "Slower = the paws float above the ground after landing.")]
    public float pawLiftReleaseSpeed = 3f;

    // ============================================================
    // DEBUG
    // ============================================================
    [Header("DEBUG")]
    [Tooltip("Shows what the rays hit and the tilt being applied, in the top-right corner while playing.")]
    public bool showDebugInfo = true;

    [Tooltip("Test: ignore the ground and force this nose-up angle (degrees). If the dog doesn't tilt with this on, " +
             "something else is overriding the skeleton; if it does, the problem is the ground measurement.")]
    public bool forceTestPitch = false;

    public float testPitch = 20f;

    [Tooltip("Writes the probe hits and tilt values to the Console a few times per second (lines start with [SlopeLog]), " +
             "plus a one-time setup report when play starts. Turn off when done debugging.")]
    public bool logToConsole = true;

    [Tooltip("Seconds between Console log lines.")]
    public float logInterval = 0.5f;

    // ============================================================
    // INTERNAL
    // ============================================================
    private float _pitch;   // degrees, positive = nose up
    private float _roll;    // degrees, positive = right side up
    private float _offsetY; // meters, negative = lowered

    // What was applied last frame (in the body root's parent space), so it can be undone.
    private bool _applied;
    private Quaternion _appliedTilt = Quaternion.identity;
    private Vector3 _appliedOffset;

    private readonly RaycastHit[] _hits = new RaycastHit[8];

    // Debug readout
    private readonly string[] _probeInfo = new string[5];
    private float _debugTargetPitch;
    private bool _debugGrounded;

    // Console logging
    private float _nextLogTime;
    private bool _haveLastSet;
    private Quaternion _lastSetLocalRotation; // bone rotation as this script left it at the end of LateUpdate
    private Vector3 _lastSetLocalPosition;
    private float _overrideAngle;             // how far the bone moved between our LateUpdate and the next Update
    private float _overrideDistance;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        // Body Root must be the skeleton's top bone, never the Dog object itself: tilting the Dog
        // tilts the CharacterController too, and DogController's turning rewrites that rotation.
        if (bodyRoot == transform)
        {
            Debug.LogWarning("[DogSlopeAlignment] Body Root was set to the Dog object itself; using base_joint instead. " +
                             "Set Body Root to base_joint in the Inspector to remove this warning.", this);
            bodyRoot = null;
        }

        if (bodyRoot == null)
            bodyRoot = FindChildRecursive(transform, "base_joint");

        if (dog == null)
            dog = GetComponent<DogController>();

        if (bodyRoot == null)
        {
            Debug.LogWarning("[DogSlopeAlignment] Assign Body Root (the skeleton's top bone, e.g. base_joint).", this);
            enabled = false;
        }
    }

    private void Start()
    {
        if (logToConsole)
            LogSetup();
    }

    private void OnDisable()
    {
        Undo();
    }

    // Update runs before the Animator: remove last frame's tilt so it never piles up
    // (if the Animator animates this bone it overwrites it anyway, which is also fine).
    private void Update()
    {
        // Nothing should touch the bone between our LateUpdate and this Update. If it moved,
        // another script (or a late Animator pass) is overriding the tilt.
        if (_haveLastSet && bodyRoot != null)
        {
            _overrideAngle = Quaternion.Angle(bodyRoot.localRotation, _lastSetLocalRotation);
            _overrideDistance = Vector3.Distance(bodyRoot.localPosition, _lastSetLocalPosition);
        }

        Undo();
    }

    // LateUpdate runs after the Animator: tilt the final animated pose.
    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        // Measure the ground every frame. Whether the dog stands on something is decided by
        // the center ray itself, not by the controller (so a ramp never counts as "in the air").
        bool grounded = MeasureGround(out float targetPitch, out float targetRoll, out float targetOffset);
        if (!grounded)
            targetPitch = targetRoll = targetOffset = 0f;

        if (forceTestPitch)
        {
            targetPitch = testPitch;
            targetRoll = 0f;
            targetOffset = 0f;
        }

        _debugTargetPitch = targetPitch;
        _debugGrounded = grounded;

        float t = tiltSharpness <= 0f ? 1f : 1f - Mathf.Exp(-tiltSharpness * dt);
        _pitch = Mathf.Lerp(_pitch, targetPitch, t);
        _roll = Mathf.Lerp(_roll, targetRoll, t);
        _offsetY = Mathf.Lerp(_offsetY, targetOffset, t);

        Apply();
        ApplyPawLift(grounded, dt);

        _lastSetLocalRotation = bodyRoot.localRotation;
        _lastSetLocalPosition = bodyRoot.localPosition;
        _haveLastSet = true;

        if (logToConsole && Time.time >= _nextLogTime)
        {
            _nextLogTime = Time.time + Mathf.Max(0.05f, logInterval);
            LogFrame();
        }
    }

    // ============================================================
    // GROUND
    // ============================================================
    /// <returns>True if there is ground under the dog's center.</returns>
    private bool MeasureGround(out float pitch, out float roll, out float offset)
    {
        Vector3 center = transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        // A probe that finds no ground uses the dog's own height (counts as flat).
        float centerY = Probe(center, center.y, out bool centerHit, 0);
        float frontY = Probe(center + forward * halfLength, centerY, out _, 1);
        float backY = Probe(center - forward * halfLength, centerY, out _, 2);
        float rightY = Probe(center + right * halfWidth, centerY, out _, 3);
        float leftY = Probe(center - right * halfWidth, centerY, out _, 4);

        pitch = Mathf.Atan2(frontY - backY, halfLength * 2f) * Mathf.Rad2Deg * pitchAmount;
        roll = Mathf.Atan2(rightY - leftY, halfWidth * 2f) * Mathf.Rad2Deg * rollAmount;

        pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
        roll = Mathf.Clamp(roll, -maxRoll, maxRoll);

        offset = snapToGround && centerHit
            ? Mathf.Clamp(centerY - center.y, -maxSnapDown, 0f)
            : 0f;

        return centerHit;
    }

    /// <summary>Height of the ground under a point, ignoring the dog itself.</summary>
    private float Probe(Vector3 point, float fallbackY, out bool hitGround, int debugIndex)
    {
        Vector3 origin = point + Vector3.up * probeHeight;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, probeHeight + probeDepth,
                                            groundMask, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        float y = fallbackY;
        hitGround = false;
        string hitName = "nothing";

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];

            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;
            if (IgnoreGroundUnder != null && hit.transform.IsChildOf(IgnoreGroundUnder))
                continue;

            if (hit.distance < best)
            {
                best = hit.distance;
                y = hit.point.y;
                hitGround = true;
                hitName = hit.collider.name;
            }
        }

        _probeInfo[debugIndex] = hitGround
            ? $"{hitName}  (height {y - transform.position.y:+0.00;-0.00} m)"
            : "nothing (counts as flat)";

        return y;
    }

    // ============================================================
    // APPLY / UNDO (in the body root's parent space, so moving the dog doesn't matter)
    // ============================================================
    private void Apply()
    {
        // Tilt around the Dog object's origin (its feet, under the body center).
        // Local X = the dog's right, local Z = its forward.
        Quaternion tilt = Quaternion.AngleAxis(-_pitch, Vector3.right) *
                          Quaternion.AngleAxis(_roll, Vector3.forward);

        Vector3 pivot = bodyRoot.parent != null
            ? bodyRoot.parent.InverseTransformPoint(transform.position)
            : transform.position;

        Vector3 offset = bodyRoot.parent != null
            ? bodyRoot.parent.InverseTransformVector(new Vector3(0f, _offsetY, 0f))
            : new Vector3(0f, _offsetY, 0f);

        bodyRoot.localPosition = pivot + tilt * (bodyRoot.localPosition - pivot) + offset;
        bodyRoot.localRotation = tilt * bodyRoot.localRotation;

        _appliedTilt = tilt;
        _appliedOffset = offset;
        _applied = true;
    }

    private Transform[] _paws;
    private float _pawLift;

    /// <summary>Raises the body by however much the lowest paw is below the ground (jump clips only).</summary>
    private void ApplyPawLift(bool grounded, float dt)
    {
        float target = 0f;
        if (keepPawsAboveGround && grounded && dog != null && dog.InJumpAnimation && !forceTestPitch)
        {
            if (_paws == null)
                _paws = FindPaws();
            foreach (Transform paw in _paws)
            {
                float groundY = Probe(new Vector3(paw.position.x, transform.position.y, paw.position.z), float.NaN, out bool hit, 0);
                if (hit)
                    target = Mathf.Max(target, groundY + pawClearance - paw.position.y);
            }
        }
        // Up at once (never visibly in the ground), down smoothly.
        _pawLift = target >= _pawLift ? target : Mathf.MoveTowards(_pawLift, target, pawLiftReleaseSpeed * dt);
        if (_pawLift < 0.0005f)
        {
            _pawLift = 0f;
            return;
        }

        Vector3 lift = bodyRoot.parent != null
            ? bodyRoot.parent.InverseTransformVector(new Vector3(0f, _pawLift, 0f))
            : new Vector3(0f, _pawLift, 0f);
        bodyRoot.localPosition += lift;
        _appliedOffset += lift; // undone with the rest next Update
    }

    /// <summary>The 4 paw bones: the last bone of each leg named foot/paw/toe (not IK helpers).</summary>
    private Transform[] FindPaws()
    {
        var list = new System.Collections.Generic.List<Transform>();
        foreach (Transform t in bodyRoot.GetComponentsInChildren<Transform>())
        {
            string n = t.name.ToLowerInvariant();
            if (t.childCount == 0 && !n.StartsWith("ik_") && (n.Contains("foot") || n.Contains("paw") || n.Contains("toe")))
                list.Add(t);
        }
        return list.ToArray();
    }

    private void Undo()
    {
        if (!_applied || bodyRoot == null)
            return;

        Vector3 pivot = bodyRoot.parent != null
            ? bodyRoot.parent.InverseTransformPoint(transform.position)
            : transform.position;

        Quaternion inverse = Quaternion.Inverse(_appliedTilt);

        bodyRoot.localPosition = pivot + inverse * (bodyRoot.localPosition - _appliedOffset - pivot);
        bodyRoot.localRotation = inverse * bodyRoot.localRotation;

        _applied = false;
    }

    // ============================================================
    // CONSOLE LOGGING
    // ============================================================
    private void LogFrame()
    {
        Debug.Log(
            $"[SlopeLog] t={Time.time:0.00} grounded={_debugGrounded} test={forceTestPitch} " +
            $"pitch target/applied={_debugTargetPitch:0.0}/{_pitch:0.0} roll={_roll:0.0} lowered={-_offsetY:0.00} | " +
            $"C: {_probeInfo[0]} | F: {_probeInfo[1]} | B: {_probeInfo[2]} | R: {_probeInfo[3]} | L: {_probeInfo[4]} | " +
            $"bone moved after LateUpdate: {_overrideAngle:0.0} deg, {_overrideDistance:0.000} m | " +
            $"dogPos={transform.position.ToString("F2")} dogYaw={transform.eulerAngles.y:0}", this);
    }

    private void LogSetup()
    {
        var sb = new System.Text.StringBuilder("[SlopeLog] SETUP\n");

        sb.Append($"Body root: {(bodyRoot != null ? GetPath(bodyRoot) : "MISSING")}\n");
        sb.Append($"Ground mask: {groundMask.value}  probes: halfLength={halfLength} halfWidth={halfWidth} " +
                  $"height={probeHeight} depth={probeDepth}\n");

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        foreach (Animator a in animators)
        {
            sb.Append($"Animator on {GetPath(a.transform)}: enabled={a.enabled} rootMotion={a.applyRootMotion} " +
                      $"updateMode={a.updateMode} culling={a.cullingMode} " +
                      $"controller={(a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : "none")} " +
                      $"avatar={(a.avatar != null ? a.avatar.name + (a.avatar.isHuman ? " (humanoid)" : " (generic)") : "none")}\n");
        }

        sb.Append("Components on Dog and children (scripts that could also move the skeleton):\n");
        foreach (MonoBehaviour mb in GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb != null)
                sb.Append($"  {mb.GetType().Name} on {GetPath(mb.transform)} (enabled={mb.enabled})\n");
        }

        Debug.Log(sb.ToString(), this);
    }

    private static Transform FindChildRecursive(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName)
                return child;

            Transform found = FindChildRecursive(child, childName);
            if (found != null)
                return found;
        }
        return null;
    }

    private string GetPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null && t != transform)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }

    // ============================================================
    // DEBUG OVERLAY
    // ============================================================
    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        string text =
            "SLOPE ALIGNMENT\n" +
            $"Body root: {(bodyRoot != null ? bodyRoot.name : "MISSING")}\n" +
            $"Ground under center: {_debugGrounded}   {(forceTestPitch ? "[TEST PITCH ON]" : "")}\n" +
            $"Center: {_probeInfo[0]}\n" +
            $"Front:  {_probeInfo[1]}\n" +
            $"Back:   {_probeInfo[2]}\n" +
            $"Right:  {_probeInfo[3]}\n" +
            $"Left:   {_probeInfo[4]}\n" +
            $"Pitch target / applied: {_debugTargetPitch:0.0} / {_pitch:0.0} deg\n" +
            $"Roll applied: {_roll:0.0} deg   Lowered: {-_offsetY:0.00} m";

        float width = 460f;
        Rect box = new Rect(Screen.width - width - 10f, 10f, width, 175f);
        GUI.Box(box, GUIContent.none);
        GUI.Label(new Rect(box.x + 8f, box.y + 4f, width - 16f, 170f), text);
    }

    // ============================================================
    // GIZMOS
    // ============================================================
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Gizmos.color = Color.cyan;
        foreach (Vector3 p in new[]
                 {
                     center,
                     center + forward * halfLength, center - forward * halfLength,
                     center + right * halfWidth, center - right * halfWidth
                 })
        {
            Gizmos.DrawLine(p + Vector3.up * probeHeight, p + Vector3.down * probeDepth);
        }
    }
}