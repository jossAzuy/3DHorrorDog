using UnityEngine;
using Unity.Cinemachine;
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

    [Tooltip("Walls beside the dog shrink the shoulder offset (and the rise offsets) so the camera can't start inside " +
             "them. Only the part that would really reach into the wall is removed at once; the rest (keeping " +
             "offsetWallMargin away) shrinks at this speed (offset fraction per second). Instant shrinking made the " +
             "view jerk sideways when the dog ran into a narrow opening.")]
    public float offsetShrinkSpeed = 3f;

    [Tooltip("Room (m) the offset point keeps from walls beside the dog, so the camera's cast doesn't scrape them.")]
    public float offsetWallMargin = 0.25f;

    [Tooltip("Seconds ahead along the dog's movement the camera checks for walls beside it, so the shoulder offset " +
             "starts shrinking before the dog reaches a narrow opening instead of when it gets there. 0 = off.")]
    public float offsetLookAhead = 0.3f;

    [Tooltip("The shoulder offset grows back only while that doesn't bring something between the dog and the camera. " +
             "Off: past a narrow gap it grew back while the camera was still in the gap, so the camera's view hit the " +
             "gap's side and the climb tilted the camera down suddenly.")]
    public bool holdOffsetWhileBlocked = true;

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

    [Tooltip("Cinemachine (prototype): this script still decides where the camera wants to be (orbit, recenter, drag " +
             "and crouch offsets, idle framing, climb over low obstacles, squeeze rise), and a Cinemachine camera with " +
             "a Deoccluder resolves what's still in the way, smoothly. Off = our own collision (instant snap in, " +
             "eased out). Switchable in Play mode.")]
    public bool useCinemachine = true;

    [Tooltip("Cinemachine: how the camera gets around what the climb didn't clear. Pull Camera Forward (default) " +
             "moves in toward the dog, smoothly; Preserve Camera Height / Distance slide around the obstacle, but in " +
             "tight corners they swing the camera wildly (tested).")]
    public CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy cmStrategy =
        CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;

    [Tooltip("Cinemachine: an obstacle has to block the view at least this long (s) before the camera reacts " +
             "(ignores corners flashing past).")]
    public float cmMinimumOcclusionTime = 0.1f;

    [Tooltip("Cinemachine: seconds the camera holds its closest position in cluttered places (less back and forth).")]
    public float cmSmoothingTime = 0.4f;

    [Tooltip("Cinemachine: how fast (s) the camera returns to its normal distance after an obstacle clears.")]
    public float cmDamping = 0.6f;

    [Tooltip("Cinemachine: how fast (s) the camera moves to get around an obstacle (0 = instantly; higher = " +
             "smoother but it can briefly see through the obstacle).")]
    public float cmDampingWhenOccluded = 0.05f;

    [Tooltip("Seconds the camera waits after an obstacle clears before moving back out. Stops it pumping in and out " +
             "while it sweeps past edges in tight corners.")]
    public float collisionRecoveryDelay = 0.3f;

    [Tooltip("Climb over low obstacles: when something low (a wreck, a low wall, sandbags) blocks the camera, it tilts " +
             "up just enough to look over it instead of diving in close to the dog. Tall walls still pull it in.")]
    public bool climbOverObstacles = true;

    [Tooltip("Climb over low obstacles: only climb when what blocks the camera is lower than the camera could rise " +
             "to. Off = it also tilts up against tall walls (e.g. when turning into a hallway it tilted to ~60 deg and " +
             "stayed there), where pulling the camera in is better.")]
    public bool climbOnlyOverLowObstacles = true;

    [Tooltip("Climb over low obstacles: highest pitch (degrees) it may tilt up to.")]
    public float climbMaxPitch = 65f;

    [Tooltip("Climb over low obstacles: meters the point the camera orbits rises per degree of pitch above 10 while " +
             "climbing (0.012 = ~0.5 m at 50 deg), so it can see over obstacles taller than the dog that are right next to it.")]
    public float climbLiftPerDegree = 0.012f;

    [Tooltip("Climb over low obstacles: the camera has to fit at least this far (m) from the dog at the new angle.")]
    public float climbMinDistance = 1.1f;

    [Tooltip("Climb over low obstacles: how fast it tilts up (higher = quicker; too slow and the camera gets pushed " +
             "in close to the dog for a moment before it has climbed).")]
    public float climbSharpness = 20f;

    [Tooltip("Climb over low obstacles: seconds it keeps the climbed angle after the obstacle clears, then settles slowly.")]
    public float climbReleaseDelay = 0.5f;

    [Tooltip("Ignore brief blocks: while the dog moves, something that gets between the camera and the dog only for " +
             "a moment (running through a short gap, past a pillar) doesn't make the camera climb or pull in: it keeps " +
             "its angle and lets it pass. Only blocks lasting longer than briefBlockTime count. A still dog reacts as before.")]
    public bool ignoreBriefBlocks = true;

    [Tooltip("Ignore brief blocks: seconds a block has to last, while the dog moves, before the camera reacts.")]
    public float briefBlockTime = 0.6f;

    [Tooltip("Ignore brief blocks: the dog counts as moving above this speed (m/s).")]
    public float briefBlockMinSpeed = 0.8f;

    [Tooltip("Camera near clip plane (m), set on start. The default 0.3 is wider than the collision sphere, so close " +
             "to a wall the screen corners cut into it and show the inside of the geometry. 0 = leave the camera's own.")]
    public float nearClipPlane = 0.05f;

    [Tooltip("Squeeze rise never tilts the camera further down than this (degrees); a pitch you set higher yourself stays.")]
    public float squeezeMaxPitch = 55f;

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

    [Tooltip("Squeeze rise: only while the dog moves slower than this (m/s). Running or walking past walls and " +
             "corners just pulls the camera in; the rise is for standing close to a wall and looking around.")]
    public float squeezeMaxDogSpeed = 0.8f;

    [Tooltip("Squeeze rise: seconds the camera has to stay squeezed before it starts rising (ignores brief squeezes).")]
    public float squeezeDelay = 0.3f;

    [Tooltip("Fade the dog with a dither when the camera gets too close to it, so the view never shows the inside " +
             "of its head. Needs Dither Shader (Assets/Shaders/DitherFade.shader).")]
    public bool fadeTargetWhenClose = true;

    [Tooltip("Dog fade: starts dithering out at this camera distance (m).")]
    public float fadeStartDistance = 0.75f;

    [Tooltip("Dog fade: fully hidden at this camera distance (m) or closer (its shadow stays).")]
    public float fadeHiddenDistance = 0.4f;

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
    private float _squeezedTime;     // seconds the camera has been squeezed (for squeezeDelay)
    private float _climb;            // degrees of pitch added to look over a low obstacle (smoothed)
    private float _climbHold;        // seconds the climb target has been lower than the current climb
    private float _baseBlockedTime;  // seconds the normal angle has been blocked (ignoreBriefBlocks)
    private float _lastBlockedTime = -10f;
    private float _offsetScale = 1f; // 0..1 of the shoulder/rise offset that fits (walls beside the dog shrink it)
    private Vector3 _pivotVelocity2D; // smoothed horizontal speed of the pivot (for the offset look-ahead)
    private Vector3 _lastPivot;
    private bool _hasLastPivot;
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
    private readonly Collider[] _overlaps = new Collider[16];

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
        if (_cam != null && nearClipPlane > 0f)
            _cam.nearClipPlane = nearClipPlane;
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
        if (_hasLastPivot && dt > 0f)
        {
            Vector3 v = (_pivot - _lastPivot) / dt;
            v.y = 0f;
            if (v.sqrMagnitude > 100f)
                v = Vector3.zero; // a teleport, not movement
            _pivotVelocity2D = Vector3.Lerp(_pivotVelocity2D, v, SharpnessToT(10f, dt));
        }
        _lastPivot = _pivot;
        _hasLastPivot = true;

        // --- Build camera position ---
        float pitch = _currentPitch
                      + recenterRaise * _recenterArc
                      - idleLowerPitch * _idleBlend;

        float wanted = _zoomDistance
                       + recenterPullBack * _recenterArc
                       - idleZoomIn * _idleBlend;
        wanted = Mathf.Max(wanted, minCollisionDistance + 0.1f);

        // Climb over low obstacles: if the camera doesn't fit at this angle, or the dog is hidden from there, try
        // tilting up (with the orbit point rising) and take the angle that gives the most room and a clear view.
        float climbTarget = 0f;
        if (climbOverObstacles && enableCollision)
        {
            float need = Mathf.Min(wanted, climbMinDistance);
            float baseScore = ClimbScore(pitch, 0f, wanted, need, out bool baseGood);
            _baseBlockedTime = baseGood ? 0f : _baseBlockedTime + dt;
            if (!baseGood && !IgnoringBriefBlock && !(climbOnlyOverLowObstacles && BlockersAreTall(pitch, wanted, need)))
            {
                float best = baseScore;
                for (float add = 8f; pitch + add <= climbMaxPitch + 0.01f; add += 8f)
                {
                    float score = ClimbScore(pitch + add, ClimbLift(pitch + add), wanted, need, out bool good) - add * 0.004f;
                    if (score > best + 0.05f)
                    {
                        best = score;
                        climbTarget = add;
                    }
                    if (good)
                        break; // smallest tilt that works fully
                }
            }
        }
        if (climbTarget >= _climb)
        {
            _climbHold = 0f;
            _climb = Mathf.Lerp(_climb, climbTarget, SharpnessToT(climbSharpness, dt));
        }
        else
        {
            _climbHold += dt;
            if (_climbHold > climbReleaseDelay)
                _climb = Mathf.Lerp(_climb, climbTarget, SharpnessToT(2f, dt));
        }
        pitch += _climb;
        float climbLift = ClimbLift(pitch) * Mathf.Clamp01(_climb / 8f); // eases in with the first degrees of climb

        // Squeeze rise: measured at the normal angle (not the raised one, or rising would clear the wall and
        // drop the camera again, back and forth).
        float squeezeTarget = 0f;
        if (raiseWhenSqueezed && enableCollision)
        {
            Quaternion baseOrbit = Quaternion.Euler(pitch, _currentYaw, 0f);
            Vector3 baseOrigin = _pivot + baseOrbit * Vector3.right * (shoulderOffset * _offsetScale);
            float free = GetCollisionDistance(baseOrigin + Vector3.up * climbLift, baseOrbit * Vector3.back, wanted);
            if (free < wanted - 0.05f)
                squeezeTarget = 1f - Mathf.InverseLerp(squeezeFullDistance, Mathf.Max(squeezeFullDistance + 0.01f, squeezeStartDistance), free);
        }
        // Only for a (nearly) still dog, and not for brief squeezes (passing a corner).
        bool slow = _targetSpeed < squeezeMaxDogSpeed;
        _squeezedTime = squeezeTarget > 0f && slow ? _squeezedTime + dt : 0f;
        if (!slow || _squeezedTime < squeezeDelay)
            squeezeTarget = 0f;
        _squeeze = Mathf.Lerp(_squeeze, squeezeTarget, SharpnessToT(squeezeSharpness, dt));
        float eased = _squeeze * _squeeze * (3f - 2f * _squeeze);
        pitch = Mathf.Max(pitch, Mathf.Min(pitch + squeezePitch * eased, squeezeMaxPitch));

        Quaternion orbit = Quaternion.Euler(pitch, _currentYaw, 0f);         // where the camera sits
        Quaternion rotation = Quaternion.Euler(pitch, _currentYaw, _bank);   // how it's tilted

        // The shoulder offset and the squeeze rise move the cast's start away from the pivot. Next to a wall that
        // start would be inside or touching the wall, the cast would miss it and the camera would end up in it:
        // shrink the offset to what fits (instantly), let it grow back slowly.
        Vector3 offset = Vector3.up * (squeezeHeight * eased + climbLift) + orbit * Vector3.right * shoulderOffset;
        float hardFits = 1f, softFits = 1f;
        if (enableCollision && offset.sqrMagnitude > 0.0001f)
        {
            float len = offset.magnitude;
            Vector3 dir = offset / len;
            float margin = Mathf.Max(0f, offsetWallMargin);
            float clear = GetClearance(_pivot, dir, len + margin);
            hardFits = Mathf.Clamp01(clear / len);                      // never start the camera inside a wall
            softFits = Mathf.Clamp01((clear - margin) / len);           // keep a margin, so the cast doesn't scrape it
            // Look ahead along the dog's movement: start shrinking before a narrow opening, not in it.
            Vector3 ahead = _pivotVelocity2D * offsetLookAhead;
            float aheadLen = ahead.magnitude;
            if (offsetLookAhead > 0f && aheadLen > 0.05f)
            {
                Vector3 aheadDir = ahead / aheadLen;
                Vector3 aheadPivot = _pivot + aheadDir * GetClearance(_pivot, aheadDir, aheadLen);
                softFits = Mathf.Min(softFits, Mathf.Clamp01((GetClearance(aheadPivot, dir, len + margin) - margin) / len));
            }
        }
        float nextScale = Mathf.MoveTowards(_offsetScale, softFits, (softFits < _offsetScale ? offsetShrinkSpeed : 2f) * dt);
        // Growing back: only while it doesn't push the camera's view into something. Past a narrow gap the pivot is
        // clear again but the camera is still in the gap: growing then aimed the cast at the gap's side and set off
        // the climb (a sudden tilt down).
        if (holdOffsetWhileBlocked && enableCollision && nextScale > _offsetScale &&
            GetClearance(_pivot + offset * nextScale, orbit * Vector3.back, wanted) <
            GetClearance(_pivot + offset * _offsetScale, orbit * Vector3.back, wanted) - 0.02f)
            nextScale = _offsetScale;
        _offsetScale = Mathf.Min(nextScale, hardFits);
        Vector3 origin = _pivot + offset * _offsetScale;
        Vector3 back = orbit * Vector3.back;

        // Cinemachine: our climb / squeeze rise chose the angle; its Deoccluder resolves what's still in the way.
        if (useCinemachine && SetUpCinemachine())
        {
            DriveCinemachine(origin, back * wanted, rotation);
            return;
        }
        if (_brain != null && _brain.enabled)
            _brain.enabled = false; // switched back to our own collision

        float allowed = enableCollision
            ? GetCollisionDistance(origin, back, wanted)
            : wanted;

        // Snap in instantly (never clip), ease back out (no popping) after a short wait.
        if (allowed < wanted - 0.05f)
            _lastBlockedTime = Time.time;
        if (allowed < _actualDistance)
            _actualDistance = allowed;
        else if (Time.time - _lastBlockedTime >= collisionRecoveryDelay)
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
    public Transform IgnoreCollisionsWith
    {
        get => _ignoreCollisionsWith;
        set
        {
            if (_ignoreCollisionsWith == value)
                return;
            RetagIgnored(_ignoreCollisionsWith, false);
            _ignoreCollisionsWith = value;
            RetagIgnored(_ignoreCollisionsWith, true);
        }
    }
    private Transform _ignoreCollisionsWith;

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
        _hasLastPivot = false;
        _pivotVelocity2D = Vector3.zero;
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

        if (_cmCamera != null)
            _cmCamera.PreviousStateIsValid = false; // jump, don't damp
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
    /// <summary>How far the orbit point rises when the camera climbs to this pitch.</summary>
    private float ClimbLift(float pitch) => climbLiftPerDegree * Mathf.Max(0f, pitch - 10f);

    /// <summary>Rates a camera angle: how far back it fits (up to need) plus 1 if the dog's body is in view from
    /// there. good = fits fully and sees the dog.</summary>
    private float ClimbScore(float pitch, float lift, float maxDist, float need, out bool good)
    {
        float free = FreeAtPitch(pitch, lift, maxDist, out Vector3 camPos);
        bool visible = CanSeeTarget(camPos);
        good = free >= need && visible;
        return Mathf.Min(free, need) + (visible ? 1f : 0f);
    }

    /// <summary>True if everything blocking the camera at this pitch (the cast back from the orbit point, and the
    /// line of sight to the dog's chest) is too tall to climb over: it still fills the spot above where it was hit
    /// at the highest the camera could rise to.</summary>
    // Moving dog, block not lasting yet, not already climbing: leave the angle alone.
    private bool IgnoringBriefBlock => ignoreBriefBlocks && _targetSpeed > briefBlockMinSpeed &&
                                       _baseBlockedTime < briefBlockTime && _climb < 1f;

    private bool BlockersAreTall(float pitch, float maxDist, float need)
    {
        float topY = _pivot.y + ClimbLift(climbMaxPitch) + need * Mathf.Sin(climbMaxPitch * Mathf.Deg2Rad);
        bool any = false;

        Quaternion orbit = Quaternion.Euler(pitch, _currentYaw, 0f);
        Vector3 origin = _pivot + orbit * Vector3.right * (shoulderOffset * _offsetScale);
        Vector3 back = orbit * Vector3.back;
        if (FirstBlocker(Physics.SphereCastNonAlloc(origin, collisionRadius, back, _hits, maxDist, collisionMask,
                QueryTriggerInteraction.Ignore), out RaycastHit castHit))
        {
            // A cast that starts touching a wall reports no point: probe above the start instead.
            Vector3 point = castHit.distance > 0f ? castHit.point - castHit.normal * 0.06f : origin;
            if (!ReachesHeight(castHit.collider, point, topY))
                return false;
            any = true;
        }

        Vector3 camPos = origin + back * FreeAtPitch(pitch, 0f, maxDist);
        Vector3 to = target.position + Vector3.up * 0.45f - camPos;
        if (FirstBlocker(Physics.RaycastNonAlloc(camPos, to.normalized, _hits, to.magnitude, collisionMask,
                QueryTriggerInteraction.Ignore), out RaycastHit sightHit))
        {
            Vector3 point = sightHit.distance > 0f ? sightHit.point - sightHit.normal * 0.06f : camPos;
            if (!ReachesHeight(sightHit.collider, point, topY))
                return false;
            any = true;
        }
        return any;
    }

    /// <summary>The nearest hit in _hits that isn't the dog or what it drags.</summary>
    private bool FirstBlocker(int count, out RaycastHit first)
    {
        first = default;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.transform == target || hit.transform.IsChildOf(target))
                continue;
            if (IgnoreCollisionsWith != null && hit.transform.IsChildOf(IgnoreCollisionsWith))
                continue;
            if (!found || hit.distance < first.distance)
            {
                first = hit;
                found = true;
            }
        }
        return found;
    }

    /// <summary>True if the collider is still there above this point (just inside it) at height y.</summary>
    private bool ReachesHeight(Collider collider, Vector3 point, float y)
    {
        if (point.y >= y)
            return true;
        point.y = y;
        int count = Physics.OverlapSphereNonAlloc(point, collisionRadius, _overlaps, collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (_overlaps[i] == collider)
                return true;
        return false;
    }

    /// <summary>True if nothing (but the dog itself and what it drags) is between this point and the dog's chest.</summary>
    private bool CanSeeTarget(Vector3 from)
    {
        Vector3 chest = target.position + Vector3.up * 0.45f;
        Vector3 to = chest - from;
        int count = Physics.RaycastNonAlloc(from, to.normalized, _hits, to.magnitude, collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform t = _hits[i].transform;
            if (t == target || t.IsChildOf(target))
                continue;
            if (IgnoreCollisionsWith != null && t.IsChildOf(IgnoreCollisionsWith))
                continue;
            return false;
        }
        return true;
    }

    /// <summary>How far back the camera fits at this pitch (current yaw and shoulder offset).</summary>
    private float FreeAtPitch(float pitch, float lift, float maxDist) => FreeAtPitch(pitch, lift, maxDist, out _);

    private float FreeAtPitch(float pitch, float lift, float maxDist, out Vector3 camPos)
    {
        Quaternion orbit = Quaternion.Euler(pitch, _currentYaw, 0f);
        if (lift > 0f)
            lift = Mathf.Max(0f, Mathf.Min(lift, GetClearance(_pivot, Vector3.up, lift + 0.05f) - 0.05f)); // low ceilings
        Vector3 origin = _pivot + Vector3.up * lift + orbit * Vector3.right * (shoulderOffset * _offsetScale);
        float free = Mathf.Max(GetClearance(origin, orbit * Vector3.back, maxDist), minCollisionDistance);
        camPos = origin + orbit * Vector3.back * free;
        return free;
    }

    private float GetCollisionDistance(Vector3 origin, Vector3 direction, float maxDist)
    {
        return Mathf.Max(GetClearance(origin, direction, maxDist), minCollisionDistance);
    }

    /// <summary>How far the collision sphere can travel from origin along direction (max maxDist), ignoring the dog.</summary>
    private float GetClearance(Vector3 origin, Vector3 direction, float maxDist)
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

        return closest;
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

    // ============================================================
    // CINEMACHINE (prototype)
    // ============================================================
    private CinemachineBrain _brain;
    private CinemachineCamera _cmCamera;
    private CinemachineDeoccluder _deoccluder;
    private Transform _cmLookTarget;
    private const string IgnoreTagName = "Player";
    private readonly System.Collections.Generic.List<GameObject> _retagged = new System.Collections.Generic.List<GameObject>();
    private readonly System.Collections.Generic.List<string> _retaggedOld = new System.Collections.Generic.List<string>();

    /// <summary>Creates the brain on this camera and a Cinemachine camera with a Deoccluder (first use only).</summary>
    private bool SetUpCinemachine()
    {
        if (_cmCamera == null)
        {
            _brain = GetComponent<CinemachineBrain>();
            if (_brain == null)
                _brain = gameObject.AddComponent<CinemachineBrain>();
            _brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate; // we call it right after our pose
            _brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            _brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

            _cmLookTarget = new GameObject("CM Look Target (runtime)").transform;
            var go = new GameObject("CM Dog Camera (runtime)");
            _cmCamera = go.AddComponent<CinemachineCamera>();
            _cmCamera.LookAt = _cmLookTarget;
            _cmCamera.Lens = LensSettings.FromCamera(_cam);
            _deoccluder = go.AddComponent<CinemachineDeoccluder>();
            _deoccluder.CollideAgainst = collisionMask;
            _deoccluder.IgnoreTag = IgnoreTagName;
            _deoccluder.MinimumDistanceFromTarget = 0.2f;
            TagTarget();
        }
        if (!_brain.enabled)
        {
            _brain.enabled = true;
            _cmCamera.PreviousStateIsValid = false;
        }

        var avoid = _deoccluder.AvoidObstacles;
        avoid.Enabled = enableCollision;
        avoid.CameraRadius = collisionRadius;
        avoid.Strategy = cmStrategy;
        avoid.MinimumOcclusionTime = ignoreBriefBlocks && _targetSpeed > briefBlockMinSpeed
            ? Mathf.Max(cmMinimumOcclusionTime, briefBlockTime) : cmMinimumOcclusionTime;
        avoid.SmoothingTime = cmSmoothingTime;
        avoid.Damping = cmDamping;
        avoid.DampingWhenOccluded = cmDampingWhenOccluded;
        avoid.MaximumEffort = 4;
        avoid.DistanceLimit = 0f;
        _deoccluder.AvoidObstacles = avoid;
        return true;
    }

    /// <summary>Hands this frame's wanted pose (no collision) to the Cinemachine camera and lets it resolve obstacles.</summary>
    private void DriveCinemachine(Vector3 origin, Vector3 toCamera, Quaternion rotation)
    {
        _cmLookTarget.position = origin;
        _cmCamera.transform.SetPositionAndRotation(origin + toCamera, rotation);
        var lens = _cmCamera.Lens;
        lens.FieldOfView = _baseFov - idleFovZoom * _idleBlend;
        lens.NearClipPlane = _cam != null ? _cam.nearClipPlane : lens.NearClipPlane;
        _cmCamera.Lens = lens;

        _brain.ManualUpdate();

        _actualDistance = Vector3.Distance(transform.position, origin);
        UpdateTargetFade();
    }

    /// <summary>Tags the dog's colliders so the Deoccluder ignores them.</summary>
    private void TagTarget()
    {
        foreach (Collider c in target.GetComponentsInChildren<Collider>(true))
            if (c.CompareTag("Untagged"))
                c.tag = IgnoreTagName;
    }

    /// <summary>The dragged body (IgnoreCollisionsWith) gets the ignore tag while dragged, its own tags after.</summary>
    private void RetagIgnored(Transform root, bool ignore)
    {
        if (root == null)
            return;
        if (ignore)
        {
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                _retagged.Add(c.gameObject);
                _retaggedOld.Add(c.tag);
                c.tag = IgnoreTagName;
            }
        }
        else
        {
            for (int i = 0; i < _retagged.Count; i++)
                if (_retagged[i] != null)
                    _retagged[i].tag = _retaggedOld[i];
            _retagged.Clear();
            _retaggedOld.Clear();
        }
    }

    private void OnEnable()
    {
        if (_cmCamera != null)
            _cmCamera.PreviousStateIsValid = false; // e.g. back from a hiding view: no damping from the old pose
    }

    private void OnDisable()
    {
        if (_brain != null)
            _brain.enabled = false; // hiding and others move the camera themselves while this script is off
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