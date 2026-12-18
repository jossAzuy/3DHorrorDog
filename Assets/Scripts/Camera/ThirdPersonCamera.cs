using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Third person orbit camera (v1).
/// Orbits a pivot above the dog with mouse/gamepad, zooms with the scroll wheel,
/// smooths follow and rotation, and pulls in when a wall is behind the camera.
/// Put this on the Camera GameObject (NOT a child of the dog).
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    // ============================================================
    // TARGET
    // ============================================================
    [Header("TARGET")]
    [Tooltip("The dog's root transform.")]
    public Transform target;

    [Tooltip("Point the camera orbits around, in world space relative to the dog. Keep it low for a dog.")]
    public Vector3 pivotOffset = new Vector3(0f, 0.6f, 0f);

    [Tooltip("Sideways offset. 0 = centered, positive = over the right shoulder.")]
    public float shoulderOffset = 0f;

    // ============================================================
    // ORBIT
    // ============================================================
    [Header("ORBIT")]
    [Tooltip("Degrees per mouse unit.")]
    public float mouseSensitivity = 2f;

    [Tooltip("Degrees per second at full right-stick deflection.")]
    public float gamepadSensitivity = 180f;

    public bool invertY = false;

    [Tooltip("Lowest angle (negative = camera below the pivot, looking up).")]
    public float minPitch = -20f;

    [Tooltip("Highest angle (camera above, looking down).")]
    public float maxPitch = 60f;

    public float startPitch = 12f;

    // ============================================================
    // DISTANCE / ZOOM
    // ============================================================
    [Header("DISTANCE / ZOOM")]
    public float distance = 3f;
    public float minDistance = 1.2f;
    public float maxDistance = 5f;

    [Tooltip("Lets the mouse wheel zoom between Min and Max Distance. Off = the camera stays at Distance.")]
    public bool enableZoom = true;

    [Tooltip("Meters per scroll notch.")]
    public float zoomStep = 0.5f;

    // ============================================================
    // SMOOTHING
    // ============================================================
    [Header("SMOOTHING")]
    [Tooltip("Seconds the camera takes to catch up with the dog sideways/forwards. 0 = locked to the dog.\n" +
             "Above 0 the camera trails the dog while walking, and turning swings that gap sideways, " +
             "which looks like the dog wobbling on screen when you pan while walking.")]
    public float horizontalFollowSmoothTime = 0f;

    [Tooltip("Seconds the camera takes to catch up with the dog vertically (steps, slopes, jumps, landings).")]
    public float verticalFollowSmoothTime = 0.1f;

    [Tooltip("How fast rotation catches up with input. Higher = snappier, 0 = instant.")]
    public float rotationSharpness = 20f;

    [Tooltip("How fast zoom catches up. Higher = snappier, 0 = instant.")]
    public float zoomSharpness = 10f;

    [Tooltip("Averages mouse movement over this many seconds, so a steady pan turns the camera by the same " +
             "amount every frame (the mouse and the game update at different rates, which makes panning shaky). " +
             "0 = off. 0.03-0.06 is usually invisible as delay.")]
    [Range(0f, 0.15f)]
    public float lookInputAveraging = 0.04f;

    // ============================================================
    // COLLISION
    // ============================================================
    [Header("COLLISION")]
    public bool enableCollision = true;

    [Tooltip("Layers the camera can't go through. The dog's own colliders are ignored automatically.")]
    public LayerMask collisionMask = ~0;

    [Tooltip("Radius of the sphere used to probe for walls. Roughly the near-plane size.")]
    public float collisionRadius = 0.2f;

    [Tooltip("Closest the camera may get to the pivot when squeezed.")]
    public float minCollisionDistance = 0.3f;

    [Tooltip("Meters per second the camera moves back out after an obstacle clears.")]
    public float collisionRecoverySpeed = 4f;

    [Tooltip("Squeeze rise: when a wall pushes the camera close to the dog, it rises and looks down over the dog " +
             "instead of ending up beside its head (like most third-person games).")]
    public bool raiseWhenSqueezed = true;

    [Tooltip("Squeeze rise: the camera starts rising when walls push it closer than this (m).")]
    public float squeezeStartDistance = 1.4f;

    [Tooltip("Squeeze rise: fully raised at this distance (m) or closer.")]
    public float squeezeFullDistance = 0.5f;

    [Tooltip("Squeeze rise: extra degrees of downward look when fully squeezed.")]
    public float squeezePitch = 30f;

    [Tooltip("Squeeze rise: how much (m) the point the camera orbits rises when fully squeezed.")]
    public float squeezeHeight = 0.35f;

    [Tooltip("Squeeze rise: how fast it rises and settles (higher = quicker).")]
    public float squeezeSharpness = 6f;

    [Tooltip("Fade the dog with a dither when the camera gets too close to it, so the view never shows the inside " +
             "of its head. Needs Dither Shader (Assets/Shaders/DitherFade.shader).")]
    public bool fadeTargetWhenClose = true;

    [Tooltip("Dog fade: starts dithering out at this camera distance (m).")]
    public float fadeStartDistance = 0.95f;

    [Tooltip("Dog fade: fully hidden at this camera distance (m) or closer (its shadow stays).")]
    public float fadeHiddenDistance = 0.5f;

    [Tooltip("Dog fade: the dither shader. Assign it so builds include it.")]
    public Shader ditherShader;

    // ============================================================
    // RECENTER
    // ============================================================
    [Header("RECENTER")]
    [Tooltip("Degrees per second the camera swings back behind the dog when it recenters " +
             "(e.g. the dog starts walking while the camera looks at its face).")]
    public float recenterSpeed = 360f;

    [Tooltip("Off: the mouse can't turn the camera sideways during the short swing (about half a second), " +
             "so the dog never has to turn its body.\n" +
             "On: moving the mouse stops the swing, and the dog turns to follow the camera instead.")]
    public bool mouseCanInterruptRecenter = false;

    // ============================================================
    // DYNAMIC: IDLE FRAMING
    // ============================================================
    [Header("DYNAMIC - IDLE FRAMING")]
    [Tooltip("When the dog stands still, the camera slowly moves in, lowers a little and frames where the dog is looking.")]
    public bool enableIdleFraming = true;

    [Tooltip("Seconds the dog has to stand still before the camera starts moving in.")]
    public float idleDelay = 1f;

    [Tooltip("How fast the camera eases in. Low = slow and cinematic.")]
    public float idleEaseInSharpness = 1.2f;

    [Tooltip("How fast the camera goes back when the dog moves again.")]
    public float idleEaseOutSharpness = 5f;

    [Tooltip("Meters the camera moves closer.")]
    public float idleZoomIn = 0.6f;

    [Tooltip("Degrees the field of view narrows, like a gentle lens zoom.")]
    public float idleFovZoom = 5f;

    [Tooltip("Meters the view shifts toward where the dog is looking.")]
    public float idleLookAhead = 0.5f;

    [Tooltip("Degrees the camera lowers toward the dog's eye level.")]
    public float idleLowerPitch = 4f;

    // ============================================================
    // DYNAMIC: RECENTER ARC
    // ============================================================
    [Header("DYNAMIC - RECENTER ARC")]
    [Tooltip("When the camera swings behind the dog, it rises and pulls back in an arc instead of turning flat.")]
    public bool enableRecenterArc = true;

    [Tooltip("Degrees the camera rises at the middle of a half-turn swing.")]
    public float recenterRaise = 12f;

    [Tooltip("Meters the camera pulls back at the middle of a half-turn swing.")]
    public float recenterPullBack = 0.8f;

    [Tooltip("Swing starts and ends slower and is faster in the middle, instead of a constant speed.")]
    public bool easeRecenterSpeed = true;

    // ============================================================
    // DYNAMIC: MOUSE BANK
    // ============================================================
    [Header("DYNAMIC - MOUSE BANK")]
    [Tooltip("The camera tilts slightly into the direction you turn it, like a handheld camera.")]
    public bool enablePanBank = true;

    [Tooltip("Degrees of tilt per degree/second the camera turns.")]
    public float panBankAmount = 0.008f;

    public float maxPanBank = 3f;

    [Tooltip("How fast the tilt follows. Lower = floatier.")]
    public float panBankSharpness = 6f;

    // ============================================================
    // CURSOR
    // ============================================================
    [Header("CURSOR")]
    [Tooltip("Locks the cursor while playing. Esc unlocks, left click locks again.")]
    public bool lockCursor = true;

    // ============================================================
    // PUBLIC READ-ONLY (use these in the dog's movement code)
    // ============================================================
    public float Yaw => _currentYaw;
    public float Pitch => _currentPitch;

    /// <summary>Camera forward flattened on the ground plane.</summary>
    public Vector3 PlanarForward => Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.forward;

    /// <summary>Camera right flattened on the ground plane.</summary>
    public Vector3 PlanarRight => Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.right;

    // ============================================================
    // INTERNAL
    // ============================================================
    private float _targetYaw;
    private float _targetPitch;
    private float _currentYaw;
    private float _currentPitch;

    private bool _recentering;
    private float _recenterStartAngle;  // how far the current swing had to go
    private float _recenterArcTarget;   // 0..1 how high/far the arc should be right now
    private float _recenterArc;         // smoothed

    private Camera _cam;
    private float _baseFov = 60f;

    private Vector3 _lastTargetPos;
    private float _targetSpeed;         // dog's smoothed horizontal speed
    private float _idleTime;
    private float _idleBlend;           // 0 = normal, 1 = full idle framing

    private float _lastCurrentYaw;
    private float _bank;

    private float _zoomDistance;     // smoothed zoom distance (no collision)
    private float _actualDistance;   // distance after collision
    private float _squeeze;          // 0..1 smoothed squeeze rise
    private readonly System.Collections.Generic.List<Renderer> _fadeRenderers = new System.Collections.Generic.List<Renderer>();
    private readonly System.Collections.Generic.List<Material[]> _fadeOriginals = new System.Collections.Generic.List<Material[]>();
    private readonly System.Collections.Generic.Dictionary<Material, Material> _ditherCopies =
        new System.Collections.Generic.Dictionary<Material, Material>();
    private bool _faded;
    private static readonly int DitherFadeId = Shader.PropertyToID("_DitherFade");

    /// <summary>0 = dog fully visible, 1 = fully dithered away (camera too close).</summary>
    public float TargetFade { get; private set; }

    private Vector3 _pivot;
    private Vector3 _pivotVelocity;
    private float _pivotVelocityY;

    private readonly RaycastHit[] _hits = new RaycastHit[16];

    // Recent look input, for averaging (newest at _lookHead).
    private const int LookBufferSize = 64;
    private readonly Vector2[] _lookDeltas = new Vector2[LookBufferSize];
    private readonly float[] _lookFrameTimes = new float[LookBufferSize];
    private int _lookHead;
    private int _lookCount;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Start()
    {
        SnapBehindTarget();

        if (lockCursor)
            SetCursorLocked(true);
    }

    private void Awake()
    {
        _cam = GetComponent<Camera>();
        if (_cam != null)
            _baseFov = _cam.fieldOfView;
    }

    private void LateUpdate()
    {
        if (target == null)
            return;

        float dt = Time.deltaTime;

        HandleCursor();
        HandleOrbitInput(dt);
        HandleRecenter(dt);
        HandleZoomInput();

        // --- Smooth rotation ---
        float rotT = SharpnessToT(rotationSharpness, dt);
        _currentYaw = Mathf.Lerp(_currentYaw, _targetYaw, rotT);
        _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, rotT);

        // --- Smooth zoom ---
        _zoomDistance = Mathf.Lerp(_zoomDistance, distance, SharpnessToT(zoomSharpness, dt));

        // --- Dynamic effects ---
        UpdateIdleFraming(dt);
        _recenterArc = Mathf.Lerp(_recenterArc, _recentering ? _recenterArcTarget : 0f, SharpnessToT(10f, dt));
        UpdatePanBank(dt);

        // --- Smooth follow ---
        Vector3 dogForward = Quaternion.Euler(0f, TargetYaw, 0f) * Vector3.forward;
        Vector3 desiredPivot = target.position + PivotOffset + dogForward * (idleLookAhead * _idleBlend);
        // Horizontal and vertical are smoothed separately: steps and jumps stay soft,
        // while sideways the camera can stay locked to the dog so turning doesn't wobble.
        Vector3 flatPivot = new Vector3(_pivot.x, 0f, _pivot.z);
        Vector3 flatDesired = new Vector3(desiredPivot.x, 0f, desiredPivot.z);

        flatPivot = horizontalFollowSmoothTime > 0f
            ? Vector3.SmoothDamp(flatPivot, flatDesired, ref _pivotVelocity, horizontalFollowSmoothTime)
            : flatDesired;

        float pivotY = verticalFollowSmoothTime > 0f
            ? Mathf.SmoothDamp(_pivot.y, desiredPivot.y, ref _pivotVelocityY, verticalFollowSmoothTime)
            : desiredPivot.y;

        _pivot = new Vector3(flatPivot.x, pivotY, flatPivot.z);

        // --- Build camera position ---
        float pitch = _currentPitch
                      + recenterRaise * _recenterArc
                      - idleLowerPitch * _idleBlend;

        float wanted = _zoomDistance
                       + recenterPullBack * _recenterArc
                       - idleZoomIn * _idleBlend;
        wanted = Mathf.Max(wanted, minCollisionDistance + 0.1f);

        // Squeeze rise: measured at the normal angle (not the raised one, or rising would clear the wall and
        // drop the camera again, back and forth).
        float squeezeTarget = 0f;
        if (raiseWhenSqueezed && enableCollision)
        {
            Quaternion baseOrbit = Quaternion.Euler(pitch, _currentYaw, 0f);
            Vector3 baseOrigin = _pivot + baseOrbit * Vector3.right * shoulderOffset;
            float free = GetCollisionDistance(baseOrigin, baseOrbit * Vector3.back, wanted);
            if (free < wanted - 0.05f)
                squeezeTarget = 1f - Mathf.InverseLerp(squeezeFullDistance, Mathf.Max(squeezeFullDistance + 0.01f, squeezeStartDistance), free);
        }
        _squeeze = Mathf.Lerp(_squeeze, squeezeTarget, SharpnessToT(squeezeSharpness, dt));
        float eased = _squeeze * _squeeze * (3f - 2f * _squeeze);
        pitch = Mathf.Min(pitch + squeezePitch * eased, 85f);

        Quaternion orbit = Quaternion.Euler(pitch, _currentYaw, 0f);         // where the camera sits
        Quaternion rotation = Quaternion.Euler(pitch, _currentYaw, _bank);   // how it's tilted
        Vector3 origin = _pivot + Vector3.up * (squeezeHeight * eased) + orbit * Vector3.right * shoulderOffset;
        Vector3 back = orbit * Vector3.back;

        float allowed = enableCollision
            ? GetCollisionDistance(origin, back, wanted)
            : wanted;

        // Snap in instantly (never clip), ease back out (no popping).
        if (allowed < _actualDistance)
            _actualDistance = allowed;
        else
            _actualDistance = Mathf.MoveTowards(_actualDistance, allowed, collisionRecoverySpeed * dt);

        transform.SetPositionAndRotation(origin + back * _actualDistance, rotation);
        UpdateTargetFade();

        if (_cam != null)
            _cam.fieldOfView = _baseFov - idleFovZoom * _idleBlend;
    }

    // ============================================================
    // DYNAMIC EFFECTS
    // ============================================================

    /// <summary>Eases the camera in toward the dog's view after it has stood still for a moment.</summary>
    private void UpdateIdleFraming(float dt)
    {
        Vector3 pos = target.position;
        Vector3 moved = pos - _lastTargetPos;
        moved.y = 0f;
        _lastTargetPos = pos;

        float rawSpeed = dt > 0f ? moved.magnitude / dt : 0f;
        _targetSpeed = Mathf.Lerp(_targetSpeed, rawSpeed, SharpnessToT(10f, dt));

        _idleTime = _targetSpeed < 0.1f ? _idleTime + dt : 0f;

        bool idle = enableIdleFraming && !_recentering && _idleTime >= idleDelay;
        float sharpness = idle ? idleEaseInSharpness : idleEaseOutSharpness;
        _idleBlend = Mathf.Lerp(_idleBlend, idle ? 1f : 0f, SharpnessToT(sharpness, dt));
    }

    /// <summary>Tilts the camera slightly into the direction it's turning.</summary>
    private void UpdatePanBank(float dt)
    {
        float yawSpeed = dt > 0f ? Mathf.DeltaAngle(_lastCurrentYaw, _currentYaw) / dt : 0f;
        _lastCurrentYaw = _currentYaw;

        float bankTarget = enablePanBank
            ? Mathf.Clamp(-yawSpeed * panBankAmount, -maxPanBank, maxPanBank)
            : 0f;

        _bank = Mathf.Lerp(_bank, bankTarget, SharpnessToT(panBankSharpness, dt));
    }

    // ============================================================
    // PUBLIC API
    // ============================================================

    /// <summary>
    /// Rotates the camera around the dog by this many degrees (smoothed like mouse input).
    /// Used by the dog's A/D turning.
    /// </summary>
    /// <summary>True while the camera is swinging back behind the dog.</summary>
    public bool IsRecentering => _recentering;

    /// <summary>
    /// Added to the dog's yaw wherever the camera means "behind the dog" (recenter, snap, look-ahead).
    /// 180 = the dog walks backward (e.g. dragging): "behind" is then in front of its face.
    /// </summary>
    public float TargetYawOffset { get; set; }

    private float TargetYaw => target.eulerAngles.y + TargetYawOffset;

    /// <summary>Colliders under this object don't push the camera in (e.g. a body the dog drags).</summary>
    public Transform IgnoreCollisionsWith { get; set; }

    /// <summary>Extra height added to the pivot (e.g. negative while the dog crouches). Set it smoothly.</summary>
    public float PivotHeightOffset { get; set; }

    private Vector3 PivotOffset => pivotOffset + Vector3.up * PivotHeightOffset;

    /// <summary>Swings the camera behind the dog at Recenter Speed (follows the dog if it turns meanwhile).</summary>
    public void RecenterBehindTarget()
    {
        if (target != null)
        {
            _recentering = true;
            _recenterStartAngle = Mathf.Max(1f, Mathf.Abs(Mathf.DeltaAngle(_targetYaw, TargetYaw)));
            _lookCount = 0; // drop leftover mouse movement from before the swing
        }
    }

    public void CancelRecenter()
    {
        _recentering = false;
    }

    public void AddYaw(float degrees)
    {
        _targetYaw += degrees;
    }

    /// <summary>Instantly places the camera behind the dog. Call after respawn/teleport.</summary>
    public void SnapBehindTarget()
    {
        if (target == null)
            return;

        _targetYaw = _currentYaw = TargetYaw;
        _targetPitch = _currentPitch = Mathf.Clamp(startPitch, minPitch, maxPitch);

        distance = Mathf.Clamp(distance, minDistance, maxDistance);
        _zoomDistance = _actualDistance = distance;

        _pivot = target.position + PivotOffset;
        _pivotVelocity = Vector3.zero;
        _pivotVelocityY = 0f;

        _lookCount = 0; // forget old mouse input
        _recentering = false;
        _recenterArc = _recenterArcTarget = 0f;

        _lastTargetPos = target.position;
        _targetSpeed = 0f;
        _idleTime = 0f;
        _idleBlend = 0f;
        _lastCurrentYaw = _currentYaw;
        _bank = 0f;
    }

    // ============================================================
    // INPUT
    // ============================================================
    private void HandleOrbitInput(float dt)
    {
        if (lockCursor && Cursor.lockState != CursorLockMode.Locked)
        {
            _lookCount = 0; // don't replay old mouse movement when the cursor locks again
            return;         // don't spin the camera while the cursor is free
        }

        Vector2 look = AverageLook(ReadLookDegrees(dt), dt);

        // During a swing the mouse can't turn the camera sideways (it would make the dog turn),
        // unless interrupting is allowed. Looking up/down still works.
        if (_recentering)
        {
            if (mouseCanInterruptRecenter && look.sqrMagnitude > 0.01f)
                _recentering = false;
            else
                look.x = 0f;
        }

        _targetYaw += look.x;
        _targetPitch += invertY ? look.y : -look.y;
        _targetPitch = Mathf.Clamp(_targetPitch, minPitch, maxPitch);

        // Keep yaw values from growing forever (both shifted together, no visible snap).
        if (Mathf.Abs(_targetYaw) > 3600f)
        {
            float wrap = Mathf.Floor(_targetYaw / 360f) * 360f;
            _targetYaw -= wrap;
            _currentYaw -= wrap;
        }
    }

    private void HandleZoomInput()
    {
        if (!enableZoom || zoomStep <= 0f)
            return;

        float scroll = ReadScroll();
        if (scroll != 0f)
            distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);
    }

    /// <summary>Moves the camera's yaw toward "behind the dog" at a steady speed.</summary>
    private void HandleRecenter(float dt)
    {
        if (!_recentering || target == null)
            return;

        float dogYaw = TargetYaw;
        float delta = Mathf.DeltaAngle(_targetYaw, dogYaw);

        // 0 at the start of the swing, 1 at the end.
        float progress = Mathf.Clamp01(1f - Mathf.Abs(delta) / _recenterStartAngle);
        float middle = Mathf.Sin(progress * Mathf.PI); // 0 -> 1 -> 0

        // Arc: rise and pull back most in the middle. Small swings get a small arc.
        _recenterArcTarget = enableRecenterArc ? middle * Mathf.Clamp01(_recenterStartAngle / 180f) : 0f;

        float speedFactor = easeRecenterSpeed ? Mathf.Lerp(0.5f, 1.5f, middle) : 1f;
        float step = recenterSpeed * speedFactor * dt;

        if (Mathf.Abs(delta) <= step)
        {
            _targetYaw += delta;

            // Only finish once the smoothed camera has caught up too. Otherwise the dog would
            // see a camera still a few degrees off and make a small turn of its own.
            if (Mathf.Abs(Mathf.DeltaAngle(_currentYaw, dogYaw)) < 0.5f)
            {
                _currentYaw = _targetYaw;
                _recentering = false;
            }
        }
        else
        {
            _targetYaw += Mathf.Sign(delta) * step;
        }
    }

    /// <summary>
    /// Turns this frame's raw look input into the average turning speed of the last
    /// Look Input Averaging seconds, times this frame's length. Over a steady pan the total
    /// rotation is the same, but it's spread evenly across frames instead of in uneven steps.
    /// </summary>
    private Vector2 AverageLook(Vector2 raw, float dt)
    {
        if (lookInputAveraging <= 0f || dt <= 0f)
            return raw;

        _lookHead = (_lookHead + 1) % LookBufferSize;
        _lookDeltas[_lookHead] = raw;
        _lookFrameTimes[_lookHead] = dt;
        _lookCount = Mathf.Min(_lookCount + 1, LookBufferSize);

        Vector2 sum = Vector2.zero;
        float time = 0f;

        for (int i = 0; i < _lookCount; i++)
        {
            int index = (_lookHead - i + LookBufferSize) % LookBufferSize;
            sum += _lookDeltas[index];
            time += _lookFrameTimes[index];

            if (time >= lookInputAveraging)
                break;
        }

        return time > 0f ? sum / time * dt : raw;
    }

    /// <summary>Returns look input already converted to degrees for this frame.</summary>
    private Vector2 ReadLookDegrees(float dt)
    {
        Vector2 degrees = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            // 0.1 matches the legacy "Mouse X/Y" axis scale, so sensitivity feels the same in both systems.
            degrees += Mouse.current.delta.ReadValue() * 0.1f * mouseSensitivity;
        }

        if (Gamepad.current != null)
        {
            degrees += Gamepad.current.rightStick.ReadValue() * gamepadSensitivity * dt;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        degrees.x += Input.GetAxis("Mouse X") * mouseSensitivity;
        degrees.y += Input.GetAxis("Mouse Y") * mouseSensitivity;
#endif

        return degrees;
    }

    private float ReadScroll()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetAxis("Mouse ScrollWheel");
#else
        return 0f;
#endif
    }

    private bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#else
        return false;
#endif
    }

    private bool ClickPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(0);
#else
        return false;
#endif
    }

    // ============================================================
    // CURSOR
    // ============================================================
    private void HandleCursor()
    {
        if (!lockCursor)
            return;

        if (EscapePressed())
            SetCursorLocked(false);
        else if (ClickPressed() && Cursor.lockState != CursorLockMode.Locked)
            SetCursorLocked(true);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    // ============================================================
    // COLLISION
    // ============================================================
    private float GetCollisionDistance(Vector3 origin, Vector3 direction, float maxDist)
    {
        int count = Physics.SphereCastNonAlloc(
            origin,
            collisionRadius,
            direction,
            _hits,
            maxDist,
            collisionMask,
            QueryTriggerInteraction.Ignore);

        float closest = maxDist;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];

            // Ignore the dog itself (body collider, CharacterController, child props...)
            if (hit.transform == target || hit.transform.IsChildOf(target))
                continue;
            if (IgnoreCollisionsWith != null && hit.transform.IsChildOf(IgnoreCollisionsWith))
                continue;

            if (hit.distance < closest)
                closest = hit.distance;
        }

        return Mathf.Max(closest, minCollisionDistance);
    }

    // ============================================================
    // DOG FADE (dither when the camera is too close)
    // ============================================================
    private void UpdateTargetFade()
    {
        float fade = 0f;
        if (fadeTargetWhenClose && ditherShader != null)
            fade = 1f - Mathf.InverseLerp(fadeHiddenDistance, Mathf.Max(fadeHiddenDistance + 0.01f, fadeStartDistance), _actualDistance);
        TargetFade = fade;

        if (fade <= 0.001f)
        {
            if (_faded)
                RestoreTargetMaterials();
            return;
        }
        if (!_faded)
            SwapToDither();
        foreach (Material m in _ditherCopies.Values)
            m.SetFloat(DitherFadeId, fade);
    }

    private void SwapToDither()
    {
        _faded = true;
        _fadeRenderers.Clear();
        _fadeOriginals.Clear();
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))
                continue;
            Material[] originals = r.sharedMaterials;
            Material[] swapped = new Material[originals.Length];
            for (int i = 0; i < originals.Length; i++)
            {
                Material o = originals[i];
                if (o == null) continue;
                if (!_ditherCopies.TryGetValue(o, out Material copy))
                {
                    copy = new Material(ditherShader) { name = o.name + " (Dither)" };
                    copy.CopyPropertiesFromMaterial(o);
                    _ditherCopies[o] = copy;
                }
                swapped[i] = copy;
            }
            _fadeRenderers.Add(r);
            _fadeOriginals.Add(originals);
            r.sharedMaterials = swapped;
        }
    }

    private void RestoreTargetMaterials()
    {
        _faded = false;
        for (int i = 0; i < _fadeRenderers.Count; i++)
            if (_fadeRenderers[i] != null)
                _fadeRenderers[i].sharedMaterials = _fadeOriginals[i];
        _fadeRenderers.Clear();
        _fadeOriginals.Clear();
    }

    private void OnDisable()
    {
        if (_faded)
            RestoreTargetMaterials();
    }

    // ============================================================
    // HELPERS
    // ============================================================

    /// <summary>Frame-rate independent lerp factor. Sharpness 0 = instant.</summary>
    private static float SharpnessToT(float sharpness, float dt)
    {
        return sharpness <= 0f ? 1f : 1f - Mathf.Exp(-sharpness * dt);
    }

    // ============================================================
    // GIZMOS
    // ============================================================
    private void OnDrawGizmosSelected()
    {
        if (target == null)
            return;

        Vector3 pivot = Application.isPlaying ? _pivot : target.position + pivotOffset;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pivot, 0.1f);
        Gizmos.DrawLine(pivot, transform.position);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, collisionRadius);
    }

    private void OnValidate()
    {
        maxDistance = Mathf.Max(maxDistance, minDistance);
        maxPitch = Mathf.Max(maxPitch, minPitch);
        collisionRadius = Mathf.Max(0.01f, collisionRadius);
        minCollisionDistance = Mathf.Max(0f, minCollisionDistance);
    }
}