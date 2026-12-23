using System.Collections;
using UnityEngine;

/// <summary>
/// Dog controller (v1) for the Polygon Dog asset.
/// - CharacterController movement: collides with walls, walks up steps and slopes.
/// - Camera-relative input, the dog turns toward where you push (no strafing, like a real dog).
/// - A/D mode: turn the camera and the dog's direction with it, camera-relative, or disabled.
/// - Gravity, jump with coyote time, slides off slopes that are too steep.
/// - Pushes Rigidbodies it walks into, can receive knockback from outside (AddImpulse).
/// - Drives the Polygon Dog animator: Movement_f, Jump_tr, Sit_b, Sleep_b, ActionType_int, Death_b...
///
/// Replaces POLYGON_DogAnimationController (remove that one from the dog).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class DogController : MonoBehaviour
{
    // ============================================================
    // TYPES
    // ============================================================
    [System.Serializable]
    public class DogAction
    {
        public string name = "Action";
        public KeyCode key = KeyCode.None;

        [Tooltip("ActionType_int value in the Polygon Dog animator (1-13).")]
        public int actionType = 1;

        [Tooltip("Seconds before the action is cleared.")]
        public float duration = 1f;

        [Tooltip("The dog can't move while doing this action.")]
        public bool lockMovement = true;
    }

    public enum ADInputMode
    {
        TurnCamera,     // A/D turn the camera, and the dog's direction with it
        CameraRelative, // A/D move the dog toward the camera's left/right
        Disabled        // A/D do nothing: only the mouse steers
    }

    public enum RootMotionMode
    {
        CodeDriven,
        AnimationDriven
    }

    // ============================================================
    // REFERENCES
    // ============================================================
    [Header("REFERENCES")]
    public CharacterController controller;

    [Tooltip("Polygon Dog animator. Found automatically on this object or its children.")]
    public Animator animator;

    [Tooltip("Third person camera. If empty, Camera.main is used for directions.")]
    public ThirdPersonCamera cameraRig;

    // ============================================================
    // MOVEMENT
    // ============================================================
    [Header("MOVEMENT")]
    public float walkSpeed = 1.6f;
    public float runSpeed = 4.5f;

    [Tooltip("Meters/second gained per second.")]
    public float acceleration = 10f;

    [Tooltip("Meters/second lost per second.")]
    public float deceleration = 12f;

    [Tooltip("Degrees per second the dog turns toward the input direction.")]
    public float turnSpeed = 540f;

    [Tooltip("What A/D do.\n" +
             "Turn Camera: turn the camera, and the dog's direction with it.\n" +
             "Camera Relative: the dog heads toward the camera's left/right.\n" +
             "Disabled: A/D do nothing, only the mouse steers.")]
    public ADInputMode adInputMode = ADInputMode.TurnCamera;

    [Tooltip("Turn Camera mode: degrees per second A/D turn the camera and the dog.")]
    public float keyboardTurnSpeed = 90f;

    [Tooltip("When the dog starts walking while the camera looks at it from the front or side, " +
             "the camera swings behind the dog instead of the dog turning around.")]
    public bool recenterCameraOnStart = true;

    [Tooltip("How far (degrees) the camera has to be from behind the dog for it to recenter instead of the dog turning.\n" +
             "0 = always recenter: the dog never turns its body to start walking.\n" +
             "~30 = only side views and wider recenter. ~100 = only views from the front.")]
    [Range(0f, 180f)]
    public float recenterAngle = 0f;

    [Tooltip("Ledge support: the capsule is narrow (0.21 m) and sits under the middle of a ~1 m dog, so it could stand " +
             "on an edge with its front or back half in the air. Standing still with the front or rear paws over a " +
             "drop, the dog steps back onto the surface; balancing on the very edge (nothing under its middle) or " +
             "with both ends over a drop, it slips off and falls.")]
    public bool keepBodyOnLedges = true;

    [Tooltip("Where the front / rear paws are, in meters from the dog's middle (forward / backward).")]
    public Vector2 pawReach = new Vector2(0.27f, 0.23f);

    [Tooltip("A paw counts as unsupported when the ground under it is more than this far below the dog's feet (m). " +
             "Keep it above step height so stairs and curbs don't count.")]
    public float ledgeDropTolerance = 0.25f;

    [Tooltip("How fast (m/s) a still dog steps back from an edge it overhangs.")]
    public float ledgeStepBackSpeed = 0.9f;

    [Tooltip("How fast (m/s) a dog balancing on an edge is pushed off it.")]
    public float ledgeSlipSpeed = 1.8f;

    [Tooltip("Slide along walls: walking into a wall at an angle, the dog turns and walks along it instead of pushing " +
             "into it (its snout used to hit the wall, which pushed it back and played idle: it looked stuck). " +
             "Head-on (see Wall Slide Max Angle) it still stops.")]
    public bool slideAlongWalls = true;

    [Tooltip("Angle into the wall (0 = along it, 90 = head-on) up to which the dog slides along it. Steeper = it stops.")]
    [Range(0f, 90f)] public float wallSlideMaxAngle = 70f;

    [Tooltip("How far ahead of the capsule (m) a wall starts bending the dog's path. The snout sticks out ~0.4 m.")]
    public float wallSlideDistance = 0.5f;

    [Tooltip("Speed along the wall: 0 = full walk/run speed whatever the angle, 1 = only the part of the push that " +
             "goes along the wall (slow at steep angles).")]
    [Range(0f, 1f)] public float wallSlideSpeedLoss = 0.5f;

    [Tooltip("Turn away from obstacles: when something blocks the way ahead (a wall, an enemy, a prop) and the camera " +
             "looks elsewhere, pressing W turns the dog toward the camera's direction instead of swinging the camera " +
             "back and walking into the obstacle. Off = always recenter (old behavior).")]
    public bool turnAwayWhenBlocked = true;

    [Tooltip("Body probes: the CharacterController is a short upright capsule, but the dog's head reaches ~0.4 m past " +
             "it (and its rear ~0.1 m). Spheres on the snout, neck and tail base (they follow the animation) push the " +
             "dog back out of walls, props and enemies, so the head never sinks into them. Off = capsule only.")]
    public bool bodyProbes = true;

    [Tooltip("Body probes: radius (m) of the snout sphere.")]
    public float snoutProbeRadius = 0.09f;

    [Tooltip("Body probes: radius (m) of the neck sphere.")]
    public float neckProbeRadius = 0.12f;

    [Tooltip("Body probes: radius (m) of the rear sphere (tail base; matters when walking backward, e.g. dragging).")]
    public float rearProbeRadius = 0.1f;

    [Tooltip("Body probes: bones the spheres follow. Empty = found by name (Mouth, neck_C0_2_joint, tail_C0_0_joint).")]
    public Transform snoutProbe, neckProbe, rearProbe;

    [Tooltip("Turn away from obstacles: how far ahead (m) an obstacle counts as blocking the way.")]
    public float blockedCheckDistance = 1.2f;

    [Tooltip("Turn away from obstacles: only turn when the camera looks at least this far (degrees) from the dog's " +
             "facing; smaller angles still recenter.")]
    [Range(0f, 180f)]
    public float turnAwayMinAngle = 45f;

    [Tooltip("Turn away from obstacles: share of the walk speed kept while turning away (lower = tighter turn, " +
             "less chance of brushing the obstacle).")]
    [Range(0f, 1f)]
    public float turnAwaySpeed = 0.15f;

    [Tooltip("Share of the walk/run speed the dog keeps while it's still turning toward where it should go.\n" +
             "Above 0 the dog walks in an arc while turning, so the walk animation keeps playing.\n" +
             "0 = the dog stops and turns on the spot first (it can look frozen if the camera keeps moving).")]
    [Range(0f, 1f)]
    public float minSpeedWhileTurning = 0.5f;

    [Tooltip("S / Down makes the dog turn around and walk toward the camera. Off = S does nothing.")]
    public bool enableBackwardInput = false;

    [Tooltip("0 = no steering in the air, 1 = full control.")]
    [Range(0f, 1f)]
    public float airControl = 0.4f;

    // ============================================================
    // JUMP & GRAVITY
    // ============================================================
    [Header("JUMP & GRAVITY")]
    public float jumpHeight = 0.8f;
    public float gravity = -25f;

    [Tooltip("Seconds after leaving a ledge during which jump still works.")]
    public float coyoteTime = 0.12f;

    [Header("JUMP & FALL ANIMATION")]
    [Tooltip("Match the jump clip to the physics jump: it starts at the clip's takeoff (no crouch), the in-air part " +
             "lasts exactly as long as the dog is in the air, and the touchdown plays when the dog really lands. " +
             "Off = the old behavior (Jump_tr trigger, clip plays at its own pace).")]
    public bool syncJumpAnimation = true;

    [Tooltip("Standing jump clip: seconds where the paws leave the ground (x) and touch down again (y).")]
    public Vector2 standingJumpAirborne = new Vector2(0.38f, 1.05f);

    [Tooltip("Walking/running jump clips: seconds where the paws leave the ground (x) and touch down again (y).")]
    public Vector2 movingJumpAirborne = new Vector2(0.42f, 0.9f);

    [Tooltip("Seconds in the air (without jumping) before the falling pose starts. Small drops like curbs stay below it.")]
    public float fallAnimationDelay = 0.15f;

    [Tooltip("No new jump until the landing of the jump/fall animation has played (the dog recovers on its paws first). " +
             "Off = it can jump again the moment it touches the ground.")]
    public bool waitForLandingAnimation = true;

    [Tooltip("The landing ends when the animator blends out of the jump clip back to walking/running. A new jump waits " +
             "until this much of that blend is done (0 = jump as soon as the blend starts, 1 = wait for all of it). " +
             "Matters most for running jumps: their clip blends out right after touchdown.")]
    [Range(0f, 1f)] public float landingBlendOutPortion = 0.6f;

    [Tooltip("Longest wait (s) after touching the ground before a jump is allowed again, whatever the animation does.")]
    public float landingRecoveryMaxTime = 0.5f;

    [Tooltip("Jump buffer: a jump pressed up to this many seconds before the dog can jump again (during the landing, " +
             "or just before touching the ground) happens as soon as it can, so the press isn't lost. 0 = ignored.")]
    public float jumpBufferTime = 0.3f;

    [Tooltip("Falling uses the walking jump clip held at this second (legs tucked), then plays its landing on touchdown. " +
             "The pack's own Falling/Landing clips aren't used: they expect vertical root motion and float/sink here.")]
    public float fallPoseTime = 0.62f;

    public LayerMask groundMask = ~0;

    [Tooltip("Extra distance below the capsule that still counts as ground.")]
    public float groundCheckDistance = 0.15f;

    [Tooltip("Coming down from the air (jump or fall), the dog lands only when the capsule really touches the ground. " +
             "The ground check above reaches ~0.25 m below the dog (it keeps it glued to stairs and slopes while " +
             "walking); used for landings too, the landing started that high and the body slid down into it.")]
    public bool landOnContact = true;

    [Tooltip("Speed at which the dog slides down slopes steeper than the controller's Slope Limit.")]
    public float slideSpeed = 6f;

    // ============================================================
    // PHYSICS INTERACTION
    // ============================================================
    [Header("PHYSICS INTERACTION")]
    public bool canPush = true;

    [Tooltip("Objects at or below this mass move at the dog's speed. Heavier ones move slower.")]
    public float pushStrength = 5f;

    [Tooltip("Objects heavier than this can't be pushed at all.")]
    public float maxPushMass = 40f;

    [Tooltip("How fast knockback from AddImpulse fades out.")]
    public float knockbackDamping = 6f;

    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    public KeyCode runKey = KeyCode.LeftShift;
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode sitKey = KeyCode.LeftControl;
    public KeyCode sleepKey = KeyCode.Q;
    public KeyCode respawnKey = KeyCode.R;

    public DogAction[] actions =
    {
        new DogAction { name = "Dig", key = KeyCode.F, actionType = 4, duration = 1f, lockMovement = true },
    };

    // ============================================================
    // ANIMATION
    // ============================================================
    [Header("ANIMATION")]
    [Tooltip("Plays the Polygon turn animations when turning sharply from a standstill.")]
    public bool useTurnInPlaceAnimations = false;

    [Tooltip("Smoothing for Movement_f so the blend tree doesn't flicker.")]
    public float movementAnimDamp = 0.1f;

    [Tooltip("CodeDriven: the dog moves at Walk/Run Speed; the animation's own movement is ignored.\n" +
             "AnimationDriven: the dog moves exactly as far as the animation steps, so the feet never slide.")]
    public RootMotionMode rootMotionMode = RootMotionMode.CodeDriven;

    [Tooltip("AnimationDriven only: scales the animation's movement (1 = exactly as authored).")]
    public float rootMotionSpeedMultiplier = 1f;

    [Tooltip("AnimationDriven only: evens out the animation's speed, which rises and falls within every step " +
             "and makes the dog (and the camera following it) surge. Higher = follows the animation more closely, " +
             "0 = raw animation speed.")]
    public float rootMotionSmoothing = 8f;

    // ============================================================
    // DEBUG
    // ============================================================
    [Header("DEBUG")]
    [Tooltip("Shows the dog's movement state in the top-left corner while playing.")]
    public bool showDebugInfo = false;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public bool IsGrounded => _isGrounded;
    public bool IsDead => _isDead;
    public bool IsSitting => _isSitting;
    public bool IsSleeping => _isSleeping;
    /// <summary>Run key held and running allowed (not blocked by sniffing, dragging, crouching...).</summary>
    public bool IsRunning => _isRunning && !ExternalBlockRunning && !ModifierBlocks(false);
    public float CurrentSpeed => _currentSpeed;

    /// <summary>Other scripts can hold the dog in place (e.g. while it barks). Cleared on Respawn.</summary>
    public bool ExternalMovementLock { get; set; }

    /// <summary>Faking death (set by DogPlayDead): no moving, jumping, sitting, actions or blinking.
    /// Not the same as IsDead: enemies should read it to decide whether they are fooled.</summary>
    public bool IsPlayingDead { get; set; }

    /// <summary>Other scripts can slow the dog (e.g. while it sniffs). 1 = normal. Reset on Respawn.</summary>
    public float ExternalSpeedMultiplier { get; set; } = 1f;

    /// <summary>Other scripts can stop the dog from running (it walks instead). Reset on Respawn.</summary>
    public bool ExternalBlockRunning { get; set; }

    /// <summary>Other scripts can stop the dog from jumping (e.g. while it drags something). Reset on Respawn.</summary>
    public bool ExternalBlockJump { get; set; }

    /// <summary>
    /// Movement modifiers from other scripts (crouch, ...), combined instead of overwriting each other: speeds multiply,
    /// any block wins. Set while active, clear when done (or call every frame). Cleared on Respawn.
    /// </summary>
    /// fullStride: the slowed walk still plays the full walk gait (Movement_f 0.5) instead of blending toward idle;
    /// the owner slows the clip itself (e.g. LocomotionSpeed_f) so the paws don't slide.
    public void SetMoveModifier(Object owner, float speedMultiplier, bool blockRunning = false, bool blockJump = false,
                                bool fullStride = false)
    {
        _moveModifiers[owner] = new MoveModifier
        {
            speed = speedMultiplier, blockRunning = blockRunning, blockJump = blockJump, fullStride = fullStride
        };
    }

    public void ClearMoveModifier(Object owner) => _moveModifiers.Remove(owner);

    /// <summary>
    /// Another mechanic owns the dog for now (e.g. sniffing): no other mechanic may START while any owner blocks
    /// (bark, hide, escape, grab, crouch, play dead, sit, sleep, actions). Walking still works; ending what the dog is
    /// already doing (leaving a hiding spot...) too. Jumping/running are blocked through the owner's move modifier.
    /// </summary>
    public void BlockActions(Object owner, bool block)
    {
        if (block) _actionBlockers.Add(owner);
        else _actionBlockers.Remove(owner);
    }

    public bool ActionsBlocked
    {
        get
        {
            _actionBlockers.RemoveWhere(o => o == null);
            return _actionBlockers.Count > 0;
        }
    }

    private readonly System.Collections.Generic.HashSet<Object> _actionBlockers = new System.Collections.Generic.HashSet<Object>();

    private struct MoveModifier { public float speed; public bool blockRunning, blockJump, fullStride; }
    private readonly System.Collections.Generic.Dictionary<Object, MoveModifier> _moveModifiers =
        new System.Collections.Generic.Dictionary<Object, MoveModifier>();

    private float ModifierSpeed()
    {
        float m = 1f;
        foreach (MoveModifier mod in _moveModifiers.Values) m *= Mathf.Max(0f, mod.speed);
        return m;
    }

    private bool ModifierFullStride()
    {
        foreach (MoveModifier mod in _moveModifiers.Values)
            if (mod.fullStride) return true;
        return false;
    }

    private bool ModifierBlocks(bool jump)
    {
        foreach (MoveModifier mod in _moveModifiers.Values)
            if (jump ? mod.blockJump : mod.blockRunning) return true;
        return false;
    }

    /// <summary>Jump next frame as if the jump key was pressed (same rules: grounded / coyote time, not blocked).</summary>
    public void RequestJump() => _jumpRequested = true;

    /// <summary>
    /// The dog walks backward: it faces away from where it moves (e.g. dragging something with its mouth).
    /// Steering, recentering and the camera use the direction of travel. Reset on Respawn.
    /// </summary>
    public bool ExternalReverseFacing { get; set; }

    /// <summary>
    /// Scripted movement (cutscenes, tests): a world-space direction, length up to 1. While it's not zero it
    /// replaces the keyboard input.
    /// </summary>
    public Vector3 ScriptedMoveInput { get; set; }

    /// <summary>Run as if the run key was held (tests, cutscenes).</summary>
    public bool ScriptedRun { get; set; }

    /// <summary>The direction the dog travels when it moves: its forward, or its back when walking backward.</summary>
    public Vector3 TravelForward => ExternalReverseFacing ? -transform.forward : transform.forward;

    public event System.Action OnJump;
    public event System.Action OnLand;

    // ============================================================
    // INTERNAL
    // ============================================================
    private static readonly int MovementHash = Animator.StringToHash("Movement_f");
    private static readonly int TurnAngleHash = Animator.StringToHash("TurnAngle_int");
    private static readonly int JumpHash = Animator.StringToHash("Jump_tr");
    private static readonly int SitHash = Animator.StringToHash("Sit_b");
    private static readonly int SleepHash = Animator.StringToHash("Sleep_b");
    private static readonly int ActionHash = Animator.StringToHash("ActionType_int");
    private static readonly int DeathHash = Animator.StringToHash("Death_b");
    private static readonly int BlinkHash = Animator.StringToHash("Blink_tr");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded_b");
    private static readonly int JumpSpeedHash = Animator.StringToHash("JumpSpeed_f");

    // Jump / fall animation sync
    private bool _jumpAnimActive;     // a synced jump clip is playing
    private int _jumpStateHash;
    private float _jumpLandTime;      // clip seconds of the touchdown
    private float _jumpStartTime;     // Time.time of the jump
    private float _jumpExpectedAir;   // physics seconds in the air on flat ground
    private bool _fallAnimActive;     // in the Falling state, waiting to land
    private float _airTime;           // seconds since the dog left the ground
    private bool _hasGroundedParam, _hasJumpSpeedParam;
    private bool _jumpRequested;
    private float _lastLandTime = -999f;
    private float _jumpBufferedUntil = -999f;
    private int[] _jumpStateHashes;

    private Vector3 _faceDirection; // where the dog should face this frame, even if it isn't moving
    private bool _forwardWasHeld;   // W held last frame (recenter only starts on a fresh press)
    private bool _turningAway;      // turning away from an obstacle instead of recentering (until facing the new way)

    private float _currentSpeed;
    private float _verticalVelocity;
    private Vector3 _knockback;

    private float _rootMotionSpeed;     // horizontal speed the animation moved at last frame
    private bool _wallAhead;
    private float _noRootMotionTimer;
    private bool _warnedNoRootMotion;
    private readonly RaycastHit[] _wallHits = new RaycastHit[8];

    private bool _isGrounded;
    private bool _wasGrounded;
    private bool _onSteepSlope;
    private Vector3 _groundNormal = Vector3.up;
    private float _lastGroundedTime = -999f;

    private bool _isRunning;
    private bool _isSitting;
    private bool _isSleeping;
    private bool _isDead;
    private bool _movementLocked;
    private Coroutine _actionRoutine;

    private Vector3 _spawnPosition;
    private Quaternion _spawnRotation;

    private readonly RaycastHit[] _groundHits = new RaycastHit[8];
    private readonly RaycastHit[] _edgeHits = new RaycastHit[8];

    // ============================================================
    // SETUP
    // ============================================================

    // Called when the component is first added: sensible capsule for a medium dog.
    private void Reset()
    {
        controller = GetComponent<CharacterController>();
        controller.height = 0.8f;
        controller.radius = 0.3f;
        controller.center = new Vector3(0f, 0.42f, 0f);
        controller.stepOffset = 0.25f;
        controller.slopeLimit = 45f;
        controller.skinWidth = 0.03f;
    }

    private void Awake()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        // Apply Root Motion is left exactly as you set it on the Animator (it should be ON).
        // With it on, Unity takes the movement out of the walk/run clips (no snapping back each loop)
        // and hands it to OnAnimatorMove below instead of moving the dog by itself, so all movement
        // still goes through the CharacterController and collisions keep working.
        if (animator != null && animator.gameObject != gameObject)
        {
            // OnAnimatorMove only runs on the Animator's own GameObject, so forward it from there.
            DogRootMotionRelay relay = animator.GetComponent<DogRootMotionRelay>();
            if (relay == null)
                relay = animator.gameObject.AddComponent<DogRootMotionRelay>();
            relay.owner = this;
        }

        if (animator != null && !animator.applyRootMotion)
            Debug.LogWarning("[DogController] 'Apply Root Motion' is off on the Animator. Turn it on, or the walk cycle will snap back every loop.", animator);

        // With 'Animate Physics' the model animates in FixedUpdate while the dog moves in Update,
        // so the model jitters against the camera while walking.
        if (animator != null && animator.updateMode == AnimatorUpdateMode.Fixed)
            Debug.LogWarning("[DogController] The Animator's Update Mode is 'Animate Physics'. Set it to 'Normal', or the dog will jitter while walking.", animator);

        _spawnPosition = transform.position;
        _spawnRotation = transform.rotation;

        if (animator != null)
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.nameHash == GroundedHash) _hasGroundedParam = true;
                if (p.nameHash == JumpSpeedHash) _hasJumpSpeedParam = true;
            }
    }

    // ============================================================
    // UPDATE
    // ============================================================
    private void Update()
    {
        float dt = Time.deltaTime;

        if (Input.GetKeyDown(respawnKey))
            Respawn();

        UpdateGrounding();

        if (ScriptedRun)
            _isRunning = true;
        Vector3 wishDir = _isDead ? Vector3.zero
            : ScriptedMoveInput.sqrMagnitude > 0.0001f ? Vector3.ClampMagnitude(Vector3.ProjectOnPlane(ScriptedMoveInput, Vector3.up), 1f)
            : ReadMoveDirection();

        if (!_isDead && !IsPlayingDead)
        {
            HandleSitAndSleep(wishDir);
            HandleActions();
        }

        bool canMove = !_isDead && !IsPlayingDead && !_isSitting && !_isSleeping && !_movementLocked && !ExternalMovementLock;
        if (!canMove)
        {
            wishDir = Vector3.zero;
            _faceDirection = Vector3.zero;
        }

        wishDir = SlideAlongWalls(wishDir);
        HandleRotation(wishDir, dt);
        HandleSpeed(wishDir, dt);
        HandleJumpAndGravity(canMove, dt);
        Move(dt);
        bool probeBlocked = ResolveBodyProbes();
        KeepBodyOnLedge(wishDir, dt);
        _wallAhead = CheckWallAhead() || probeBlocked;
        UpdateAnimator(wishDir, dt);
        UpdateAirAnimation(dt);
    }

    // ============================================================
    // INPUT
    // ============================================================
    private Vector3 ReadMoveDirection()
    {
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");

        // S / Down disabled: only forward input counts.
        if (!enableBackwardInput)
            v = Mathf.Max(v, 0f);

        Vector3 forward, right;

        if (cameraRig != null)
        {
            forward = cameraRig.PlanarForward;
            right = cameraRig.PlanarRight;
        }
        else if (Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            forward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        }
        else
        {
            forward = Vector3.forward;
            right = Vector3.right;
        }

        _isRunning = Input.GetKey(runKey);

        // Starting to walk while the camera faces the dog's front/side: swing the camera
        // behind the dog and keep walking the way the dog already faces.
        if (recenterCameraOnStart && cameraRig != null)
        {
            Vector3 dogForward = Vector3.ProjectOnPlane(TravelForward, Vector3.up).normalized;
            // On every fresh press of W, even if the dog is still slowing down from the last walk.
            // (Not while W stays held: then the mouse is steering, and the dog follows it.)
            bool forwardHeld = v > 0.1f;
            bool startingToWalk = forwardHeld && !_forwardWasHeld;
            _forwardWasHeld = forwardHeld;

            // (Half a degree minimum, so an already-aligned camera doesn't start a pointless swing.)
            float offAngle = Vector3.Angle(dogForward, forward);
            if (startingToWalk && !cameraRig.IsRecentering && offAngle > Mathf.Max(recenterAngle, 0.5f))
            {
                // Something right in front and the player looks away from it: turn toward the camera instead.
                if (turnAwayWhenBlocked && offAngle >= turnAwayMinAngle && IsWayAheadBlocked(dogForward))
                    _turningAway = true;
                else
                    cameraRig.RecenterBehindTarget();
            }
            if (_turningAway && (!forwardHeld || offAngle < 20f))
                _turningAway = false;

            if (cameraRig.IsRecentering)
            {
                forward = dogForward;
                right = Vector3.Cross(Vector3.up, dogForward);
                h = 0f; // A/D wait until the swing is done (about half a second)
            }
        }

        _faceDirection = Vector3.zero;

        // Disabled: ignore A/D completely, only W/S and the mouse steer.
        if (adInputMode == ADInputMode.Disabled)
            return Vector3.ClampMagnitude(forward * v, 1f);

        // Turn Camera: A/D turn the camera; the dog heads wherever the camera now points.
        // (Needs the Camera Rig; without it, falls back to Camera Relative.)
        if (adInputMode == ADInputMode.TurnCamera && cameraRig != null)
        {
            if (Mathf.Abs(h) > 0.1f)
                cameraRig.AddYaw(h * keyboardTurnSpeed * Time.deltaTime);

            // Use the rotated direction right away (the camera applies it in LateUpdate).
            forward = Quaternion.Euler(0f, h * keyboardTurnSpeed * Time.deltaTime, 0f) * forward;

            // A/D only turn now, so the dog faces the new direction even while standing still.
            _faceDirection = Mathf.Abs(h) > 0.1f ? forward : Vector3.zero;

            return Vector3.ClampMagnitude(forward * v, 1f);
        }

        // Camera Relative: A/D head toward the camera's left/right.
        return Vector3.ClampMagnitude(forward * v + right * h, 1f);
    }

    // ============================================================
    // GROUND CHECK
    // ============================================================
    private void UpdateGrounding()
    {
        _wasGrounded = _isGrounded;

        float radius = controller.radius * 0.9f;
        Vector3 origin = transform.TransformPoint(controller.center);
        float castDistance = controller.height * 0.5f - radius + controller.skinWidth + groundCheckDistance;

        int count = Physics.SphereCastNonAlloc(
            origin, radius, Vector3.down, _groundHits, castDistance,
            groundMask, QueryTriggerInteraction.Ignore);

        bool hitGround = false;
        float closest = float.MaxValue;
        Vector3 closestPoint = Vector3.zero;
        _groundNormal = Vector3.up;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _groundHits[i];

            if (hit.collider == controller || hit.transform.IsChildOf(transform))
                continue;

            if (hit.distance < closest)
            {
                closest = hit.distance;
                closestPoint = hit.point;
                _groundNormal = hit.normal;
                hitGround = true;
            }
        }

        // A sphere touching the corner of a step (e.g. a curb) gets a tilted normal, which looks like a steep
        // slope and would make the dog slide back off the step. Check the surface itself before calling it steep.
        if (hitGround && Vector3.Angle(_groundNormal, Vector3.up) > controller.slopeLimit
            && IsStepEdge(closestPoint, _groundNormal, out Vector3 surfaceNormal))
        {
            _groundNormal = surfaceNormal;
        }

        _onSteepSlope = hitGround && Vector3.Angle(_groundNormal, Vector3.up) > controller.slopeLimit;
        _isGrounded = (hitGround || controller.isGrounded) && !_onSteepSlope;
        if (landOnContact && !_wasGrounded && _verticalVelocity < 0f)
            _isGrounded = controller.isGrounded && !_onSteepSlope;
        // Balancing on an edge (see KeepBodyOnLedge): not standing, so gravity takes the dog off it.
        if (_slippingOffEdge)
            _isGrounded = false;

        if (_isGrounded)
            _lastGroundedTime = Time.time;

        if (_isGrounded && !_wasGrounded)
        {
            _lastLandTime = Time.time;
            OnLand?.Invoke();
        }
    }

    /// <summary>
    /// True if a tilted ground contact is really the edge of a walkable step: just past the edge
    /// (away from the dog) the surface underneath is flat enough to stand on.
    /// </summary>
    private bool IsStepEdge(Vector3 point, Vector3 normal, out Vector3 surfaceNormal)
    {
        surfaceNormal = normal;

        Vector3 away = Vector3.ProjectOnPlane(-normal, Vector3.up);
        if (away.sqrMagnitude < 0.0001f)
            return false;

        const float probeHeight = 0.1f;
        Vector3 origin = point + away.normalized * 0.03f + Vector3.up * probeHeight;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, _edgeHits, probeHeight + 0.05f,
                                            groundMask, QueryTriggerInteraction.Ignore);

        float closest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _edgeHits[i];
            if (hit.collider == controller || hit.transform.IsChildOf(transform))
                continue;

            if (hit.distance < closest)
            {
                closest = hit.distance;
                surfaceNormal = hit.normal;
                found = true;
            }
        }

        return found && Vector3.Angle(surfaceNormal, Vector3.up) <= controller.slopeLimit;
    }

    // ============================================================
    // MOVEMENT
    // ============================================================
    // ============================================================
    // BODY PROBES (head / rear outside the capsule)
    // ============================================================
    private void FindBodyProbes()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (snoutProbe == null && t.name == "Mouth") snoutProbe = t;
            else if (neckProbe == null && t.name == "neck_C0_2_joint") neckProbe = t;
            else if (rearProbe == null && t.name == "tail_C0_0_joint") rearProbe = t;
        }
    }

    /// <summary>Pushes the dog back if its snout, neck or rear would be inside something solid. Each probe is swept
    /// out from the capsule's axis (always free, the controller sees to that) to the bone. Returns true if the push
    /// works against the way the dog is going (it walked its head into something).</summary>
    private bool ResolveBodyProbes()
    {
        if (!bodyProbes || controller == null || !controller.enabled || !_isGrounded)
            return false;
        if (snoutProbe == null && neckProbe == null && rearProbe == null)
            FindBodyProbes();

        Vector3 push = Vector3.zero;
        PushOut(snoutProbe, snoutProbeRadius, ref push);
        PushOut(neckProbe, neckProbeRadius, ref push);
        PushOut(rearProbe, rearProbeRadius, ref push);
        if (push.sqrMagnitude < 1e-8f)
            return false;

        controller.Move(push);
        Vector3 travel = Vector3.ProjectOnPlane(TravelForward, Vector3.up).normalized;
        return _currentSpeed > 0.05f && Vector3.Dot(push.normalized, travel) < -0.3f;
    }

    private void PushOut(Transform probe, float radius, ref Vector3 push)
    {
        if (probe == null || radius <= 0f)
            return;
        Vector3 target = probe.position;
        // Start on the capsule's axis at the probe's height (inside the capsule, so never inside a wall).
        Vector3 origin = new Vector3(transform.position.x, target.y, transform.position.z);
        Vector3 toProbe = target - origin;
        toProbe.y = 0f;
        float length = toProbe.magnitude;
        if (length < 0.01f)
            return;
        Vector3 dir = toProbe / length;

        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir, length, ~0, QueryTriggerInteraction.Ignore);
        float deepest = 0f;
        foreach (RaycastHit hit in hits)
        {
            Collider c = hit.collider;
            if (c == controller || c.transform.IsChildOf(transform) || hit.distance <= 0f)
                continue;
            if (Physics.GetIgnoreCollision(controller, c))
                continue; // the dragged body
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic && hit.rigidbody.mass < 20f)
                continue; // loose props get pushed
            if (hit.normal.y > 0.6f)
                continue; // ground, ramps, tops of steps
            deepest = Mathf.Max(deepest, length - hit.distance);
        }
        if (deepest <= 0f)
            return;
        Vector3 p = -dir * (deepest + 0.005f);
        // Keep the larger push per axis (several probes can hit the same wall).
        if (Mathf.Abs(p.x) > Mathf.Abs(push.x)) push.x = p.x;
        if (Mathf.Abs(p.z) > Mathf.Abs(push.z)) push.z = p.z;
    }

    /// <summary>
    /// Walking into a wall at an angle: bends the wanted direction along the wall (more the closer the wall), so the
    /// dog turns and walks beside it instead of pushing its snout into it. Head-on walls are left alone (it stops).
    /// </summary>
    private Vector3 SlideAlongWalls(Vector3 wishDir)
    {
        WallSlideAmount = 0f;
        if (!slideAlongWalls || !_isGrounded || ExternalReverseFacing || controller == null || wishDir.sqrMagnitude < 0.0001f)
            return wishDir;

        Vector3 dir = wishDir.normalized;
        float scale = transform.lossyScale.y;
        float radius = controller.radius * scale * 0.9f;
        Vector3 center = transform.position + controller.center * scale;
        float half = Mathf.Max(0f, controller.height * scale * 0.5f - radius);
        Vector3 top = center + Vector3.up * half;
        Vector3 bottom = center - Vector3.up * half + Vector3.up * controller.stepOffset * scale; // steps aren't walls
        if (bottom.y > top.y)
            bottom = top;

        RaycastHit[] hits = Physics.CapsuleCastAll(top, bottom, radius, dir, wallSlideDistance, groundMask,
                                                   QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        Vector3 wallNormal = Vector3.zero;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == controller || hit.collider.transform.IsChildOf(transform) || hit.distance <= 0f)
                continue;
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic && hit.rigidbody.mass < 20f)
                continue; // small loose props get pushed
            if (Vector3.Angle(hit.normal, Vector3.up) <= controller.slopeLimit)
                continue; // ground, ramps
            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                wallNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            }
        }
        if (wallNormal.sqrMagnitude < 0.5f)
            return wishDir;

        float into = -Vector3.Dot(dir, wallNormal);        // 1 = head-on
        if (into <= 0.01f)
            return wishDir;                                   // already going along / away
        float angle = Mathf.Asin(Mathf.Clamp01(into)) * Mathf.Rad2Deg; // 0 = along the wall, 90 = head-on
        if (angle > wallSlideMaxAngle)
            return wishDir;                                   // head-on: stop as before

        Vector3 along = Vector3.ProjectOnPlane(dir, wallNormal);
        float alongLength = along.magnitude;
        if (alongLength < 0.001f)
            return wishDir;
        along /= alongLength;

        // Full effect within the first third of the distance, none at its end (no snap when the wall comes up).
        float weight = 1f - Mathf.InverseLerp(wallSlideDistance * 0.33f, wallSlideDistance, nearest);
        WallSlideAmount = weight;
        Vector3 bent = Vector3.Slerp(dir, along, weight);
        float speed = Mathf.Lerp(1f, Mathf.Lerp(1f, alongLength, wallSlideSpeedLoss), weight);
        return bent * (wishDir.magnitude * speed);
    }

    /// <summary>What the dog stands on at its front paws, middle and rear paws (ledge support).</summary>
    public bool FrontSupported { get; private set; } = true;
    public bool MiddleSupported { get; private set; } = true;
    public bool RearSupported { get; private set; } = true;

    /// <summary>
    /// Keeps the dog from standing with half its body over a drop: a still dog steps back onto the surface; one
    /// balancing on the edge (nothing under its middle, or both ends over a drop) is pushed off and falls.
    /// </summary>
    private void KeepBodyOnLedge(Vector3 wishDir, float dt)
    {
        FrontSupported = MiddleSupported = RearSupported = true;
        _ledgePush = Vector3.zero;
        bool slipping = _slippingOffEdge;
        _slippingOffEdge = false;
        if (!keepBodyOnLedges || controller == null || !controller.enabled || _isDead || IsPlayingDead)
            return;
        if (slipping && transform.position.y < _slipStartY - 0.15f)
            return; // off the edge: falling normally now
        if (!slipping && (!_isGrounded || _verticalVelocity > 0f))
            return;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 feet = transform.position;
        FrontSupported = HasGroundUnder(feet + forward * pawReach.x, feet.y);
        RearSupported = HasGroundUnder(feet - forward * pawReach.y, feet.y);
        MiddleSupported = HasGroundUnder(feet, feet.y);

        if (slipping && !(FrontSupported && MiddleSupported && RearSupported) && Time.time - _slipStartTime < 1f)
        {
            // Already slipping: carry on the same way until off (else it would flip to stepping back halfway).
            _ledgePush = _slipDirection * ledgeSlipSpeed;
            _slippingOffEdge = true;
        }
        else if (!MiddleSupported || (!FrontSupported && !RearSupported))
        {
            // Balancing on the edge: off it goes, toward the open side (the end over the drop, else forward).
            if (!slipping)
            {
                _slipStartY = transform.position.y;
                _slipStartTime = Time.time;
                _slipDirection = !FrontSupported && RearSupported ? forward
                               : !RearSupported && FrontSupported ? -forward
                               : EdgeAwayDirection(feet, forward); // kept until off (no flip-flopping)
            }
            _ledgePush = _slipDirection * ledgeSlipSpeed;
            _slippingOffEdge = true; // next frame counts as airborne
        }
        else if ((!FrontSupported || !RearSupported) && wishDir.sqrMagnitude < 0.01f && _currentSpeed < 0.3f)
        {
            // Standing still with one end hanging over the drop: step back onto the surface.
            _ledgePush = (FrontSupported ? forward : -forward) * ledgeStepBackSpeed;
        }
        // Applied in the next Move, together with gravity (a separate tiny Move can't get the capsule off a rim).
    }

    /// <summary>True if there is something to stand on under 'point' within ledgeDropTolerance below feetY.</summary>
    private bool HasGroundUnder(Vector3 point, float feetY)
    {
        Vector3 origin = new Vector3(point.x, feetY + 0.3f, point.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, _ledgeHits, 0.3f + ledgeDropTolerance, groundMask,
                                            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = _ledgeHits[i].collider;
            if (c == controller || c.transform.IsChildOf(transform))
                continue;
            return true;
        }
        return false;
    }

    /// <summary>Horizontal direction toward the nearest side with nothing to stand on (for slipping off an edge).</summary>
    private Vector3 EdgeAwayDirection(Vector3 feet, Vector3 forward)
    {
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3[] dirs = { right, -right, forward, -forward };
        for (float d = 0.1f; d <= 0.6f; d += 0.1f)
            foreach (Vector3 dir in dirs)
                if (!HasGroundUnder(feet + dir * d, feet.y))
                    return dir;
        return forward;
    }

    private readonly RaycastHit[] _ledgeHits = new RaycastHit[8];
    private bool _slippingOffEdge;
    private Vector3 _ledgePush;
    private float _slipStartY;
    private Vector3 _slipDirection;
    private float _slipStartTime;

    /// <summary>0..1: how much a wall is bending the dog's path this frame (slide along walls).</summary>
    public float WallSlideAmount { get; private set; }

    /// <summary>True if the dog's capsule would hit a solid collider (not a trigger, not itself or what it drags)
    /// within blockedCheckDistance along 'direction'.</summary>
    private bool IsWayAheadBlocked(Vector3 direction)
    {
        if (controller == null || direction.sqrMagnitude < 0.0001f)
            return false;
        float scale = transform.lossyScale.y;
        float radius = controller.radius * scale * 0.9f;
        Vector3 center = transform.position + controller.center * scale;
        float half = Mathf.Max(0f, controller.height * scale * 0.5f - radius);
        Vector3 top = center + Vector3.up * half, bottom = center - Vector3.up * half + Vector3.up * controller.stepOffset * scale;
        RaycastHit[] hits = Physics.CapsuleCastAll(top, bottom, radius, direction.normalized, blockedCheckDistance,
                                                   ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == controller || hit.collider.transform.IsChildOf(transform))
                continue;
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic && hit.rigidbody.mass < 20f)
                continue; // small loose props get pushed, they don't block
            if (hit.normal.y > 0.7f)
                continue; // ground / something to step onto
            return true;
        }
        return false;
    }

    private void HandleRotation(Vector3 wishDir, float dt)
    {
        // Face the movement direction, or, when only A/D are held, the camera's new direction.
        Vector3 face = wishDir.sqrMagnitude > 0.0001f ? wishDir : _faceDirection;
        if (face.sqrMagnitude < 0.0001f)
            return;
        if (ExternalReverseFacing)
            face = -face; // walking backward: the dog's back points where it goes

        float control = _isGrounded ? 1f : airControl;
        Quaternion targetRotation = Quaternion.LookRotation(face, Vector3.up);

        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, targetRotation, turnSpeed * control * dt);
    }

    private void HandleSpeed(Vector3 wishDir, float dt)
    {
        bool running = _isRunning && !ExternalBlockRunning && !ModifierBlocks(false);
        float targetSpeed = wishDir.magnitude * (running ? runSpeed : walkSpeed) * Mathf.Max(0f, ExternalSpeedMultiplier) * ModifierSpeed();

        // Slow down while the dog is still facing away from where it should go, so it turns in a
        // tight arc. Never below Min Speed While Turning: stopping completely makes the dog look
        // frozen (idle animation while its body rotates), especially if the camera keeps moving.
        if (wishDir.sqrMagnitude > 0.0001f)
        {
            float facing = Vector3.Dot(TravelForward, wishDir.normalized);
            float facingFactor = Mathf.Clamp01((facing + 0.2f) / 1.2f);
            targetSpeed *= Mathf.Lerp(_turningAway ? turnAwaySpeed : minSpeedWhileTurning, 1f, facingFactor);
        }

        float control = _isGrounded ? 1f : airControl;
        float rate = (targetSpeed > _currentSpeed ? acceleration : deceleration) * control;

        _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, rate * dt);
    }

    private void HandleJumpAndGravity(bool canMove, float dt)
    {
        bool canJump = canMove && Time.time - _lastGroundedTime <= coyoteTime && _verticalVelocity <= 0f;

        bool wantsJump = Input.GetKeyDown(jumpKey) || _jumpRequested;
        _jumpRequested = false;

        // Let the landing play out before the next jump; a press during it is kept and used when it ends.
        if (wantsJump)
            _jumpBufferedUntil = Time.time + jumpBufferTime;
        if (IsRecoveringFromLanding())
            wantsJump = false;
        else if (Time.time <= _jumpBufferedUntil)
            wantsJump = true;

        if (canJump && !ExternalBlockJump && !ModifierBlocks(true) && wantsJump)
        {
            _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            _lastGroundedTime = -999f; // consume coyote time
            _jumpBufferedUntil = -999f;

            if (animator != null && !(syncJumpAnimation && PlaySyncedJump()))
                animator.SetTrigger(JumpHash);

            OnJump?.Invoke();
            return;
        }

        if (_isGrounded && _verticalVelocity < 0f)
            _verticalVelocity = -2f; // keeps the controller glued to slopes and stairs
        else
            _verticalVelocity += gravity * dt;
    }

    // ============================================================
    // JUMP & FALL ANIMATION
    // ============================================================

    /// <summary>
    /// Starts the jump clip that fits the current speed at its takeoff frame and scales it so its in-air part lasts
    /// as long as the physics jump. False if the animator has no such state (then the old trigger is used).
    /// </summary>
    private bool PlaySyncedJump()
    {
        float move = animator.GetFloat(MovementHash);
        string state = move < 0.25f ? "Standing_Jump" : move < 0.75f ? "Walking_Jump" : "Running_Jump";
        Vector2 airborne = move < 0.25f ? standingJumpAirborne : movingJumpAirborne;

        int hash = Animator.StringToHash(animator.GetLayerName(0) + ".Jump." + state);
        if (!animator.HasState(0, hash))
            return false;

        // Physics time in the air on flat ground: up and down again.
        float airTime = 2f * _verticalVelocity / -gravity;
        float clipAir = Mathf.Max(0.05f, airborne.y - airborne.x);
        if (_hasJumpSpeedParam)
            animator.SetFloat(JumpSpeedHash, Mathf.Clamp(clipAir / Mathf.Max(0.05f, airTime), 0.5f, 2.5f));
        _jumpExpectedAir = airTime;

        animator.CrossFadeInFixedTime(hash, 0.06f, 0, airborne.x);

        _jumpAnimActive = true;
        _jumpStateHash = hash;
        _jumpLandTime = airborne.y;
        _jumpStartTime = Time.time;
        _fallAnimActive = false;
        return true;
    }

    /// <summary>
    /// True while the dog is on the ground but the jump/fall animation is still playing its landing (the animator is
    /// in, or blending into, one of the Jump states), up to landingRecoveryMaxTime after touchdown.
    /// </summary>
    private bool IsRecoveringFromLanding()
    {
        if (!waitForLandingAnimation || animator == null || !_isGrounded)
            return false;
        if (Time.time - _lastLandTime > landingRecoveryMaxTime)
            return false;

        if (!animator.IsInTransition(0))
            return IsJumpState(animator.GetCurrentAnimatorStateInfo(0).fullPathHash);

        if (IsJumpState(animator.GetNextAnimatorStateInfo(0).fullPathHash))
            return true; // blending into a jump clip (e.g. skipping to the touchdown)
        // Blending out of the jump clip: the landing is over once enough of the blend is done.
        return IsJumpState(animator.GetCurrentAnimatorStateInfo(0).fullPathHash)
               && animator.GetAnimatorTransitionInfo(0).normalizedTime < landingBlendOutPortion;
    }

    /// <summary>True while the animator plays (or blends into or out of) a jump / fall / landing clip.</summary>
    public bool InJumpAnimation
    {
        get
        {
            if (animator == null || !animator.isActiveAndEnabled)
                return false;
            if (IsJumpState(animator.GetCurrentAnimatorStateInfo(0).fullPathHash))
                return true;
            return animator.IsInTransition(0) && IsJumpState(animator.GetNextAnimatorStateInfo(0).fullPathHash);
        }
    }

    private bool IsJumpState(int fullPathHash)
    {
        if (_jumpStateHashes == null)
        {
            string layer = animator.GetLayerName(0);
            _jumpStateHashes = new[]
            {
                Animator.StringToHash(layer + ".Jump.Standing_Jump"),
                Animator.StringToHash(layer + ".Jump.Walking_Jump"),
                Animator.StringToHash(layer + ".Jump.Running_Jump"),
            };
        }
        return System.Array.IndexOf(_jumpStateHashes, fullPathHash) >= 0;
    }

    /// <summary>Clip seconds of the jump state if it's playing (or being blended in), else -1.</summary>
    private float JumpClipTime()
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        if (info.fullPathHash != _jumpStateHash)
            return -1f;

        AnimatorClipInfo[] clips = animator.IsInTransition(0) ? animator.GetNextAnimatorClipInfo(0) : animator.GetCurrentAnimatorClipInfo(0);
        float length = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.length : 1f;
        return info.normalizedTime * length;
    }

    /// <summary>Keeps the jump clip in step with the physics and plays Falling / Landing for drops.</summary>
    private void UpdateAirAnimation(float dt)
    {
        if (!_isGrounded)
            _airTime += dt;

        if (animator == null || !syncJumpAnimation)
            return;

        if (_jumpAnimActive)
        {
            float clipTime = JumpClipTime();
            bool landed = _isGrounded && _verticalVelocity <= 0f && Time.time - _jumpStartTime > 0.1f;

            if (clipTime < 0f && Time.time - _jumpStartTime > 0.2f)
            {
                _jumpAnimActive = false; // something else took over (death, hiding...)
            }
            else if (landed)
            {
                // Landed earlier than the clip (jumped onto something): skip to the touchdown.
                if (clipTime >= 0f && clipTime < _jumpLandTime - 0.03f)
                    animator.CrossFadeInFixedTime(_jumpStateHash, 0.05f, 0, _jumpLandTime);
                if (_hasJumpSpeedParam)
                    animator.SetFloat(JumpSpeedHash, 1f); // recover at the clip's own pace
                _jumpAnimActive = false;
            }
            else if (clipTime >= _jumpLandTime - 0.04f)
            {
                if (Time.time - _jumpStartTime > _jumpExpectedAir + 0.15f)
                {
                    // Clearly still in the air (jumped off a ledge): fall.
                    _jumpAnimActive = false;
                    if (_hasJumpSpeedParam)
                        animator.SetFloat(JumpSpeedHash, 1f);
                    StartFallAnimation(0.15f);
                }
                else if (_hasJumpSpeedParam)
                {
                    animator.SetFloat(JumpSpeedHash, 0f); // hold just before touchdown until the paws really land
                }
            }
        }
        else if (!_fallAnimActive && !_isGrounded && _airTime > fallAnimationDelay && _verticalVelocity < 0f
                 && !_isDead && !_isSitting && !_isSleeping)
        {
            StartFallAnimation(0.1f);
        }

        if (_fallAnimActive && _isGrounded)
        {
            // Touchdown: play the walking jump's landing at its own pace.
            if (_hasJumpSpeedParam)
                animator.SetFloat(JumpSpeedHash, 1f);
            animator.CrossFadeInFixedTime(FallStateHash(), 0.06f, 0, movingJumpAirborne.y);
            _fallAnimActive = false;
        }

        // The pack's Falling/Landing states are never wanted (see fallPoseTime): keep their trigger off.
        if (_hasGroundedParam)
            animator.SetBool(GroundedHash, true);

        if (_isGrounded)
            _airTime = 0f;
    }

    private int FallStateHash() => Animator.StringToHash(animator.GetLayerName(0) + ".Jump.Walking_Jump");

    /// <summary>Holds the walking jump clip on its legs-tucked frame until the dog lands. Needs the JumpSpeed_f parameter.</summary>
    private void StartFallAnimation(float blend)
    {
        int hash = FallStateHash();
        if (!_hasJumpSpeedParam || !animator.HasState(0, hash))
            return;

        _fallAnimActive = true;
        animator.SetFloat(JumpSpeedHash, 0f);
        animator.CrossFadeInFixedTime(hash, blend, 0, fallPoseTime);
    }

    private void Move(float dt)
    {
        // Horizontal speed: from code, or from the animation's root motion.
        float horizontalSpeed = _currentSpeed;

        if (rootMotionMode == RootMotionMode.AnimationDriven && _isGrounded && _currentSpeed > 0f)
        {
            // Safety net: if the walk is playing but the clips report no root motion
            // (e.g. the model's Root Node isn't set), fall back to the code speed.
            bool walkPlaying = _currentSpeed > 0.3f && !_wallAhead;
            _noRootMotionTimer = walkPlaying && _rootMotionSpeed < 0.01f ? _noRootMotionTimer + dt : 0f;

            if (_noRootMotionTimer > 0.5f)
            {
                if (!_warnedNoRootMotion)
                {
                    _warnedNoRootMotion = true;
                    Debug.LogWarning("[DogController] Animation Driven mode: the walk/run clips report no root motion, " +
                                     "so the dog is using Walk/Run Speed instead. Check 'Root node' in the model's Rig import settings.", this);
                }
            }
            else
            {
                horizontalSpeed = _rootMotionSpeed * rootMotionSpeedMultiplier;
            }
        }

        Vector3 velocity = TravelForward * horizontalSpeed;
        velocity.y = _verticalVelocity;

        // Slide down slopes that are too steep to stand on.
        if (_onSteepSlope)
        {
            Vector3 slideDir = Vector3.ProjectOnPlane(Vector3.down, _groundNormal).normalized;
            velocity += slideDir * slideSpeed;
        }

        // Stepping back from / slipping off an edge (KeepBodyOnLedge).
        velocity += _ledgePush;

        // Knockback from AddImpulse, fading out over time.
        velocity += _knockback;
        _knockback = Vector3.Lerp(_knockback, Vector3.zero, 1f - Mathf.Exp(-knockbackDamping * dt));

        CollisionFlags flags = controller.Move(velocity * dt);

        // Bumped head on a ceiling: stop going up.
        if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            _verticalVelocity = 0f;
    }

    // ============================================================
    // ROOT MOTION
    // ============================================================

    // Unity calls this instead of moving the dog itself when Apply Root Motion is on.
    // (Only on the Animator's GameObject; DogRootMotionRelay forwards it if that's a child.)
    private void OnAnimatorMove()
    {
        HandleAnimatorMove();
    }

    /// <summary>Reads how far the animation stepped this frame, without letting it move the dog.</summary>
    public void HandleAnimatorMove()
    {
        if (animator == null)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        Vector3 delta = animator.deltaPosition;
        delta.y = 0f;
        float rawSpeed = delta.magnitude / dt;
        _rootMotionSpeed = rootMotionSmoothing > 0f
            ? Mathf.Lerp(_rootMotionSpeed, rawSpeed, 1f - Mathf.Exp(-rootMotionSmoothing * dt))
            : rawSpeed;
    }

    // ============================================================
    // WALL CHECK
    // ============================================================

    /// <summary>
    /// True if there's a wall right in front of the dog (head-on, not a ramp, not a pushable object).
    /// Used to switch the walk animation to idle when walking into a wall.
    /// </summary>
    private bool CheckWallAhead()
    {
        if (_currentSpeed < 0.05f)
            return false;

        float radius = controller.radius * 0.9f;
        Vector3 origin = transform.TransformPoint(controller.center);
        Vector3 direction = TravelForward;
        float distance = controller.radius - radius + controller.skinWidth + 0.08f;
        float feetY = origin.y - controller.height * 0.5f;

        int count = Physics.SphereCastNonAlloc(origin, radius, direction, _wallHits, distance,
                                               groundMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _wallHits[i];

            if (hit.collider == controller || hit.transform.IsChildOf(transform))
                continue;

            if (hit.distance <= 0f)
                continue; // overlapping at the start: no useful normal

            if (Vector3.Angle(hit.normal, Vector3.up) <= controller.slopeLimit)
                continue; // ramps and stairs aren't walls

            if (hit.point.y - feetY <= controller.stepOffset + 0.02f)
                continue; // low edges (curbs, steps, ramp sides) the dog can step over aren't walls

            Rigidbody body = hit.rigidbody;
            if (canPush && body != null && !body.isKinematic && body.mass <= maxPushMass)
                continue; // pushable objects aren't walls

            Vector3 flatNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            if (Vector3.Dot(flatNormal, direction) < -0.7f)
                return true; // head-on; at a glancing angle the dog slides along and keeps walking
        }

        return false;
    }

    // ============================================================
    // PHYSICS: PUSHING RIGIDBODIES
    // ============================================================
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (!canPush || _currentSpeed < 0.05f)
            return;

        Rigidbody body = hit.collider.attachedRigidbody;
        if (body == null || body.isKinematic)
            return;

        // Standing on top of it, not pushing it.
        if (hit.moveDirection.y < -0.3f)
            return;

        if (body.mass > maxPushMass)
            return;

        Vector3 pushDir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z).normalized;
        float massFactor = Mathf.Clamp01(pushStrength / Mathf.Max(body.mass, 0.01f));
        Vector3 push = pushDir * (_currentSpeed * massFactor);

        Vector3 current = body.linearVelocity;
        body.linearVelocity = new Vector3(push.x, current.y, push.z);
    }

    // ============================================================
    // SIT / SLEEP / ACTIONS
    // ============================================================
    private void HandleSitAndSleep(Vector3 wishDir)
    {
        if (Input.GetKeyDown(sitKey) && !ActionsBlocked)
        {
            SetSitting(!_isSitting);
            SetSleeping(false);
        }

        if (Input.GetKeyDown(sleepKey) && !ActionsBlocked)
        {
            SetSleeping(!_isSleeping);
            SetSitting(false);
        }

        // Pressing a direction makes the dog get up.
        if ((_isSitting || _isSleeping) && wishDir.sqrMagnitude > 0.04f)
        {
            SetSitting(false);
            SetSleeping(false);
        }
    }

    private void SetSitting(bool value)
    {
        _isSitting = value;
        if (animator != null)
            animator.SetBool(SitHash, value);
    }

    private void SetSleeping(bool value)
    {
        _isSleeping = value;
        if (animator != null)
            animator.SetBool(SleepHash, value);
    }

    private void HandleActions()
    {
        if (_actionRoutine != null || !_isGrounded || ActionsBlocked)
            return;

        foreach (DogAction a in actions)
        {
            if (a.key != KeyCode.None && Input.GetKeyDown(a.key))
            {
                PlayAction(a);
                break;
            }
        }
    }

    /// <summary>Plays a Polygon Dog action (dig, bark, shake...). Can be called from other scripts.</summary>
    public void PlayAction(DogAction action)
    {
        if (_isDead || _actionRoutine != null)
            return;

        _actionRoutine = StartCoroutine(ActionRoutine(action));
    }

    private IEnumerator ActionRoutine(DogAction action)
    {
        SetSitting(false);
        SetSleeping(false);

        _movementLocked = action.lockMovement;
        if (_movementLocked)
            _currentSpeed = 0f;

        if (animator != null)
            animator.SetInteger(ActionHash, action.actionType);

        yield return new WaitForSeconds(action.duration);

        if (animator != null)
            animator.SetInteger(ActionHash, 0);

        _movementLocked = false;
        _actionRoutine = null;
    }

    // ============================================================
    // ANIMATION
    // ============================================================
    private void UpdateAnimator(Vector3 wishDir, float dt)
    {
        if (animator == null)
            return;

        // Animation follows the speed the dog WANTS to move at. (Using the speed it actually moved
        // would deadlock AnimationDriven mode: no walk animation -> no movement -> no walk animation.)
        // Walking head-on into a wall goes back to idle instead.
        float speed = _currentSpeed;
        if (_wallAhead)
            speed = 0f;

        // Polygon blend tree: 0 = idle, 0.5 = walk, 1 = run.
        // A full-stride modifier (crawl) counts its slowed top speed as a full walk.
        float gaitWalk = ModifierFullStride() ? walkSpeed * ModifierSpeed() : walkSpeed;
        float movement = speed <= gaitWalk
            ? 0.5f * speed / Mathf.Max(gaitWalk, 0.01f)
            : 0.5f + 0.5f * (speed - walkSpeed) / Mathf.Max(runSpeed - walkSpeed, 0.01f);

        animator.SetFloat(MovementHash, Mathf.Clamp01(movement), movementAnimDamp, dt);

        int turnAngle = 0;
        if (useTurnInPlaceAnimations && _isGrounded && _currentSpeed < 0.3f && wishDir.sqrMagnitude > 0.04f)
        {
            float angle = Vector3.SignedAngle(TravelForward, wishDir, Vector3.up);
            if (Mathf.Abs(angle) > 135f) turnAngle = 180;
            else if (angle > 45f) turnAngle = 90;
            else if (angle < -45f) turnAngle = -90;
        }
        animator.SetInteger(TurnAngleHash, turnAngle);

        if (!_isDead && !_isSleeping && !IsPlayingDead)
            animator.SetTrigger(BlinkHash);
    }

    // ============================================================
    // PUBLIC API
    // ============================================================

    /// <summary>Pushes the dog (enemy hit, explosion, car...). Horizontal part fades out, vertical part becomes a hop.</summary>
    public void AddImpulse(Vector3 impulse)
    {
        _knockback += new Vector3(impulse.x, 0f, impulse.z);

        if (impulse.y > 0f)
            _verticalVelocity = Mathf.Max(_verticalVelocity, 0f) + impulse.y;
    }

    public void Die()
    {
        if (_isDead)
            return;

        _isDead = true;
        _currentSpeed = 0f;

        if (animator != null)
            animator.SetBool(DeathHash, true);
    }

    /// <summary>Teleports the dog safely (CharacterController must be disabled to teleport).</summary>
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        controller.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = true;

        _currentSpeed = 0f;
        _verticalVelocity = 0f;
        _knockback = Vector3.zero;
        _rootMotionSpeed = 0f;
        _ledgePush = Vector3.zero;
        _slippingOffEdge = false;

        if (cameraRig != null)
            cameraRig.SnapBehindTarget();
    }

    public void SetSpawnPoint(Vector3 position, Quaternion rotation)
    {
        _spawnPosition = position;
        _spawnRotation = rotation;
    }

    public void Respawn()
    {
        if (_actionRoutine != null)
        {
            StopCoroutine(_actionRoutine);
            _actionRoutine = null;
        }

        _isDead = false;
        IsPlayingDead = false;
        _isSitting = false;
        _isSleeping = false;
        _movementLocked = false;
        ExternalMovementLock = false;
        ExternalSpeedMultiplier = 1f;
        ExternalBlockRunning = false;
        ExternalBlockJump = false;
        ExternalReverseFacing = false;
        _moveModifiers.Clear();
        _jumpAnimActive = false;
        _fallAnimActive = false;
        _airTime = 0f;

        if (animator != null)
        {
            animator.Rebind();
            animator.Update(0f);
        }

        Teleport(_spawnPosition, _spawnRotation);
    }

    // ============================================================
    // DEBUG OVERLAY
    // ============================================================
    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        float movementParam = animator != null ? animator.GetFloat(MovementHash) : -1f;
        string state = animator != null
            ? (animator.GetCurrentAnimatorClipInfoCount(0) > 0 ? animator.GetCurrentAnimatorClipInfo(0)[0].clip.name : "(no clip)")
            : "(no animator)";

        string text =
            $"Speed (wanted): {_currentSpeed:0.00}\n" +
            $"Root motion speed: {_rootMotionSpeed:0.00}   mode: {rootMotionMode}\n" +
            $"Movement_f: {movementParam:0.00}\n" +
            $"Clip: {state}\n" +
            $"Grounded: {_isGrounded}   Wall ahead: {_wallAhead}\n" +
            $"Sitting: {_isSitting}   Sleeping: {_isSleeping}   Locked: {_movementLocked}   Dead: {_isDead}\n" +
            $"Camera recentering: {(cameraRig != null && cameraRig.IsRecentering)}\n" +
            $"Animator: {(animator == null ? "missing" : animator.isActiveAndEnabled ? "active" : "DISABLED")}";

        GUI.Box(new Rect(10, 10, 430, 150), GUIContent.none);
        GUI.Label(new Rect(18, 14, 420, 145), text);
    }

    // ============================================================
    // GIZMOS
    // ============================================================
    private void OnDrawGizmosSelected()
    {
        CharacterController cc = controller != null ? controller : GetComponent<CharacterController>();
        if (cc == null)
            return;

        float radius = cc.radius * 0.9f;
        Vector3 origin = transform.TransformPoint(cc.center);
        float castDistance = cc.height * 0.5f - radius + cc.skinWidth + groundCheckDistance;

        Gizmos.color = Application.isPlaying && _isGrounded ? Color.green : Color.red;
        Gizmos.DrawWireSphere(origin + Vector3.down * castDistance, radius);
    }
}