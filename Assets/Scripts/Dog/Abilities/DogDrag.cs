using UnityEngine;

/// <summary>
/// The dog grabs a <see cref="Draggable"/> (e.g. a wounded soldier) by the collar and drags it, walking backward
/// like real rescue dogs do.
/// - Near the grip point, in front of the dog: press E. The dog lunges to the collar and bites it.
/// - While dragging: the dog faces the body and walks backward (the walk animation plays in reverse), slower,
///   with its head low and mouth open; no running or jumping. The camera swings around to look over the body
///   toward where the dog is going. Hiding and escaping are off.
/// - E again lets go. The dog also lets go if it dies or the body gets stuck far behind.
/// The body is pulled with physics: a joint from the dog's mouth to the grip point, so it slides and bumps.
/// Reverse walking needs the "LocomotionSpeed_f" parameter on the Locomotion state (Animation_Dog_Game.controller).
/// </summary>
[RequireComponent(typeof(DogController))]
public class DogDrag : MonoBehaviour
{
    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Grab / let go. Shared with hiding and escaping: those win when one is in range.")]
    public KeyCode grabKey = KeyCode.E;

    [Tooltip("The grip point must be within this angle of where the dog faces (degrees).")]
    [Range(10f, 180f)]
    public float maxGrabAngle = 80f;

    // ============================================================
    // MOUTH
    // ============================================================
    [Header("MOUTH")]
    [Tooltip("Bone the body hangs from. Empty = finds the jaw / head bone by name.")]
    public Transform mouthBone;

    [Tooltip("Offset from the mouth bone, in the dog's space (forward = in front of the snout).")]
    public Vector3 mouthOffset = new Vector3(0f, -0.02f, 0.12f);

    [Tooltip("Seconds the dog takes to lunge to the collar when grabbing.")]
    public float grabTime = 0.3f;

    [Tooltip("Let go automatically if the grip point ends up this far from the mouth (stuck on something).")]
    public float breakDistance = 1.2f;

    // ============================================================
    // DRAGGING
    // ============================================================
    [Header("DRAGGING")]
    [Tooltip("Drag force: how fast the dog moves while dragging, as a fraction of its walk speed (1 = walking speed). " +
             "Multiplies each body's own Drag Speed Multiplier (Draggable: lighter/heavier bodies). The walk clip's " +
             "playback follows the real speed, so the steps match at any value.")]
    [Range(0.2f, 1.5f)]
    public float dragForce = 1f;

    [Tooltip("Walk backward while dragging (the dog faces the body). Off = walks forward pulling it.")]
    public bool walkBackward = true;

    [Tooltip("Camera swings around to look over the body toward where the dog goes.")]
    public bool flipCamera = true;

    [Tooltip("How far the neck bends down while dragging, in degrees. Only the neck bones move: the body stays upright.")]
    [Range(0f, 60f)]
    public float headDownAngle = 45f;

    [Tooltip("How open the mouth is while biting (0..1).")]
    [Range(0f, 1f)]
    public float mouthOpen = 0.3f;

    [Tooltip("Turn off hiding and escaping while dragging.")]
    public bool blockHideAndEscape = true;

    [Tooltip("Show the [E] prompt.")]
    public bool showPrompt = true;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public bool IsDragging => Current != null;
    public Draggable Current { get; private set; }
    public Draggable Nearby { get; private set; }

    public event System.Action<Draggable> OnStartDrag;
    public event System.Action<Draggable> OnStopDrag;

    // ============================================================
    // INTERNAL
    // ============================================================
    private DogController _dog;
    private DogHiding _hiding;
    private DogEscape _escape;
    private Animator _animator;

    private Rigidbody _anchor;
    private ConfigurableJoint _joint;
    private Vector3 _grabStart;
    private float _grabTimer;
    private Collider[] _ignored;
    private bool _hidingWasEnabled, _escapeWasEnabled;

    private int _headLayer = -1, _mouthLayer = -1;
    private Transform[] _neckBones;
    private DogSlopeAlignment _slope;
    private float _poseBlend;
    private bool _hasSpeedParam;
    private bool _warnedSpeedParam;

    private bool _wroteSpeed;
    private static readonly int LocomotionSpeedHash = Animator.StringToHash("LocomotionSpeed_f");
    private static readonly int MouthOpenHash = Animator.StringToHash("Advanced_Mouth_Open_f");

    private GUIStyle _promptStyle;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();
        _animator = _dog.animator != null ? _dog.animator : GetComponentInChildren<Animator>();

        if (mouthBone == null)
            mouthBone = FindBone("jaw_C0_0_joint") ?? FindBone("neck_C0_head_joint");

        _slope = GetComponent<DogSlopeAlignment>();
        var neck = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < 4; i++)
        {
            Transform b = FindBone("neck_C0_" + i + "_joint");
            if (b != null) neck.Add(b);
        }
        _neckBones = neck.ToArray();

        if (_animator != null)
        {
            _headLayer = _animator.GetLayerIndex("Advanced_Head");
            _mouthLayer = _animator.GetLayerIndex("Advanced_Mouth");
            foreach (AnimatorControllerParameter p in _animator.parameters)
                if (p.nameHash == LocomotionSpeedHash)
                    _hasSpeedParam = true;
        }

        // Kinematic body at the dog's mouth that the dragged body hangs from.
        // Not a child of the dog: DogHiding hides every renderer under it, and the physics stays clean.
        var anchor = new GameObject("DogDragAnchor (DogDrag)");
        _anchor = anchor.AddComponent<Rigidbody>();
        _anchor.isKinematic = true;
        _anchor.interpolation = RigidbodyInterpolation.Interpolate;
        anchor.transform.position = MouthPosition;
    }

    private void OnDisable()
    {
        Release();
    }

    private void OnDestroy()
    {
        if (_anchor != null)
            Destroy(_anchor.gameObject);
    }

    private Transform FindBone(string boneName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>())
            if (t.name == boneName)
                return t;
        return null;
    }

    private Vector3 MouthPosition =>
        mouthBone != null
            ? mouthBone.position + transform.rotation * mouthOffset
            : transform.position + transform.rotation * new Vector3(0f, 0.35f, 0.45f);

    // ============================================================
    // UPDATE
    // ============================================================
    private void Update()
    {
        if (IsDragging)
        {
            if (_dog.IsDead || Input.GetKeyDown(grabKey) || GripTooFar())
                Release();
        }
        else
        {
            Nearby = FindNearby();
            if (Nearby != null && Input.GetKeyDown(grabKey) && !OtherActionInRange() && !_dog.ActionsBlocked)
                Grab(Nearby);
        }

        UpdateAnimation(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        if (_anchor == null)
            return;

        Vector3 mouth = MouthPosition;
        if (IsDragging && _grabTimer < grabTime)
        {
            // Lunge: the bite point moves from the collar to the mouth, pulling the body up.
            _grabTimer += Time.fixedDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, _grabTimer / Mathf.Max(0.01f, grabTime));
            mouth = Vector3.Lerp(_grabStart, mouth, t);
        }

        _anchor.MovePosition(mouth);
    }

    private bool GripTooFar()
    {
        return _grabTimer >= grabTime && Vector3.Distance(Current.GripPosition, MouthPosition) > breakDistance;
    }

    private bool OtherActionInRange()
    {
        return (_hiding != null && _hiding.enabled && (_hiding.NearbySpot != null || _hiding.IsHidden))
               || (_escape != null && _escape.enabled && (_escape.NearbyPassage != null || _escape.IsEscaping));
    }

    private Draggable FindNearby()
    {
        if (_dog.IsDead || _dog.IsPlayingDead)
            return null;

        Draggable best = null;
        float bestDistance = float.MaxValue;
        Vector3 mouth = MouthPosition;

        foreach (Draggable d in Draggable.All)
        {
            if (d.IsDragged)
                continue;

            float distance = Vector3.Distance(d.GripPosition, mouth);
            if (distance > d.grabRadius || distance >= bestDistance)
                continue;

            Vector3 toGrip = Vector3.ProjectOnPlane(d.GripPosition - transform.position, Vector3.up);
            if (toGrip.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, toGrip) > maxGrabAngle)
                continue;

            best = d;
            bestDistance = distance;
        }

        return best;
    }

    // ============================================================
    // GRAB / RELEASE
    // ============================================================
    /// <summary>Starts dragging (also usable from scripts).</summary>
    public void Grab(Draggable target)
    {
        if (target == null || IsDragging || target.gripBody == null)
            return;

        Current = target;
        Current.IsDragged = true;
        Nearby = null;

        // Face the collar, then walk away from it.
        Vector3 toGrip = Vector3.ProjectOnPlane(target.GripPosition - transform.position, Vector3.up);
        if (toGrip.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(toGrip.normalized, Vector3.up);

        // Joint: the grip point is held at the anchor (the mouth); the body can swing freely around it.
        _grabStart = target.GripPosition;
        _grabTimer = 0f;
        _anchor.position = _grabStart;
        _anchor.transform.position = _grabStart;

        Rigidbody body = target.gripBody;
        body.WakeUp();
        _joint = body.gameObject.AddComponent<ConfigurableJoint>();
        _joint.autoConfigureConnectedAnchor = false;
        _joint.connectedBody = _anchor;
        _joint.anchor = body.transform.InverseTransformPoint(target.GripPosition);
        _joint.connectedAnchor = Vector3.zero;
        _joint.xMotion = _joint.yMotion = _joint.zMotion = ConfigurableJointMotion.Locked;
        _joint.angularXMotion = _joint.angularYMotion = _joint.angularZMotion = ConfigurableJointMotion.Free;
        _joint.projectionMode = JointProjectionMode.PositionAndRotation;
        _joint.projectionDistance = 0.05f;

        // The dog shouldn't bump into what it's carrying.
        _ignored = target.GetColliders();
        var cc = GetComponent<CharacterController>();
        foreach (Collider c in _ignored)
            if (cc != null) Physics.IgnoreCollision(cc, c, true);

        _dog.ExternalReverseFacing = walkBackward;
        // A move modifier (not ExternalSpeedMultiplier): sniffing used to overwrite that value, so stopping a sniff
        // mid-drag reset the dog to full speed and allowed running.
        // fullStride: the walk gait plays at any drag speed (slowed or sped up through LocomotionSpeed_f below).
        _dog.SetMoveModifier(this, target.dragSpeedMultiplier * dragForce, true, true, true);
        _dog.ExternalBlockJump = true;
        if (_slope != null)
            _slope.IgnoreGroundUnder = target.transform;

        if (blockHideAndEscape)
        {
            if (_hiding != null) { _hidingWasEnabled = _hiding.enabled; _hiding.enabled = false; }
            if (_escape != null) { _escapeWasEnabled = _escape.enabled; _escape.enabled = false; }
        }

        if (_dog.cameraRig != null)
            _dog.cameraRig.IgnoreCollisionsWith = target.transform;

        if (flipCamera && walkBackward && _dog.cameraRig != null)
        {
            _dog.cameraRig.TargetYawOffset = 180f;
            _dog.cameraRig.RecenterBehindTarget();
        }

        if (walkBackward && !_hasSpeedParam && !_warnedSpeedParam)
        {
            _warnedSpeedParam = true;
            Debug.LogWarning("[DogDrag] The Animator has no 'LocomotionSpeed_f' parameter, so the walk plays forward " +
                             "while the dog moves backward. Use Animation_Dog_Game.controller.", this);
        }

        target.RaiseGrabbed();
        OnStartDrag?.Invoke(target);
    }

    /// <summary>Lets go (also usable from scripts).</summary>
    public void Release()
    {
        if (!IsDragging)
            return;

        Draggable target = Current;
        Current = null;
        target.IsDragged = false;

        if (_joint != null)
            Destroy(_joint);
        _joint = null;

        var cc = GetComponent<CharacterController>();
        if (_ignored != null && cc != null)
            foreach (Collider c in _ignored)
                if (c != null) Physics.IgnoreCollision(cc, c, false);
        _ignored = null;

        if (_dog != null)
        {
            _dog.ExternalReverseFacing = false;
            _dog.ClearMoveModifier(this);
            _dog.ExternalBlockJump = false;

            if (_dog.cameraRig != null)
                _dog.cameraRig.IgnoreCollisionsWith = null;

            if (_dog.cameraRig != null && _dog.cameraRig.TargetYawOffset != 0f)
            {
                _dog.cameraRig.TargetYawOffset = 0f;
                if (!_dog.IsDead)
                    _dog.cameraRig.RecenterBehindTarget();
            }
        }

        if (_slope != null)
            _slope.IgnoreGroundUnder = null;

        if (blockHideAndEscape)
        {
            if (_hiding != null && _hidingWasEnabled) _hiding.enabled = true;
            if (_escape != null && _escapeWasEnabled) _escape.enabled = true;
        }

        target.RaiseReleased();
        OnStopDrag?.Invoke(target);
    }

    // ============================================================
    // ANIMATION
    // ============================================================
    private void UpdateAnimation(float dt)
    {
        if (_animator == null)
            return;

        _poseBlend = Mathf.MoveTowards(_poseBlend, IsDragging ? 1f : 0f, dt / 0.25f);

        // Only while dragging (and once when letting go), so other scripts (crawl) can slow the walk too.
        if (_hasSpeedParam && (IsDragging || _wroteSpeed))
        {
            // Step rate follows the real speed (drag force, body weight, sniffing) so the paws don't slide.
            float rate = IsDragging && _dog != null && _dog.walkSpeed > 0.01f && _dog.CurrentSpeed > 0.05f
                ? Mathf.Clamp(_dog.CurrentSpeed / _dog.walkSpeed, 0.3f, 1.5f) : 1f;
            _animator.SetFloat(LocomotionSpeedHash, IsDragging && walkBackward ? -rate : rate);
            _wroteSpeed = IsDragging;
        }

        // The pack's head layer bends the spine and legs too (the dog leaned forward): keep it off,
        // the neck is bent in LateUpdate instead.
        if (_headLayer >= 0 && _poseBlend > 0f)
            _animator.SetLayerWeight(_headLayer, 0f);

        if (_mouthLayer >= 0)
        {
            _animator.SetLayerWeight(_mouthLayer, _poseBlend);
            _animator.SetFloat(MouthOpenHash, mouthOpen);
        }
    }

    // Runs after the Animator: bend only the neck bones down, spread over them.
    private void LateUpdate()
    {
        if (_poseBlend <= 0f || _neckBones.Length == 0 || headDownAngle <= 0f)
            return;

        Quaternion bend = Quaternion.AngleAxis(headDownAngle * _poseBlend / _neckBones.Length, transform.right);
        foreach (Transform bone in _neckBones)
            bone.rotation = bend * bone.rotation;
    }

    // ============================================================
    // GUI
    // ============================================================
    private void OnGUI()
    {
        if (!showPrompt || Event.current.type != EventType.Repaint)
            return;

        string text = null;
        if (IsDragging)
            text = $"[{grabKey}] Let go";
        else if (Nearby != null && !OtherActionInRange())
            text = $"[{grabKey}] Drag the {Nearby.displayName}";

        if (text == null)
            return;

        if (_promptStyle == null)
        {
            _promptStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20,
                fontStyle = FontStyle.Bold
            };
        }

        Rect rect = new Rect(0f, Screen.height * 0.78f, Screen.width, 40f);
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, _promptStyle);
        GUI.color = old;
        GUI.Label(rect, text, _promptStyle);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(MouthPosition, 0.05f);
    }
}
