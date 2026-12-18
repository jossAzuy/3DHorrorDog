using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

/// <summary>
/// Stalker enemy: patrols, chases the dog relentlessly on sight, and searches hiding spots when it loses it.
/// Built to test the hiding and escape mechanics.
///
/// States
/// - Patrol: walks between patrol points (or random spots around its home) and pauses to listen.
/// - Investigate: walks to a noise (the dog running nearby).
/// - Chase: runs after the dog. For a short time after losing sight it still "knows" where the dog is,
///   so breaking line of sight alone is not enough: hide or squeeze through a gap.
/// - Search: checks the hiding spots around where it lost the dog. If it SAW the dog hide, it goes straight
///   to that spot and pulls it out. Otherwise each check of the right spot finds the dog only by chance.
/// - Caught: the dog dies, the screen fades, the dog respawns and the stalker goes back to its home.
/// - Inspect: it saw the dog playing dead: walks up, aims/looks at the body for a few seconds. Getting up = chase;
///   staying down = fooled (ignores the body), unless it saw the drop and sees through it (small chance).
///
/// It can't follow through escape gaps (they're narrower than its NavMesh), so it gives up there and searches.
/// Needs no baked NavMesh: if there is none it builds one from the scene's colliders when Play starts.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class Stalker : MonoBehaviour
{
    public enum State { Patrol, Investigate, Chase, Search, Caught, Inspect }

    // ============================================================
    // REFERENCES
    // ============================================================
    [Header("REFERENCES")]
    [Tooltip("The dog. Found automatically if empty.")]
    public DogController target;

    // ============================================================
    // DIFFICULTY
    // ============================================================
    [Header("DIFFICULTY")]
    [Tooltip("Difficulty profile (Assets/Enemies/Profiles). When set, its values replace this enemy's speed, sight, " +
             "hearing, chase, search, play dead and shooting settings when the game starts (the values below for " +
             "those are then ignored). Empty = use the values below.")]
    public StalkerProfile profile;

    // ============================================================
    // MOVEMENT
    // ============================================================
    [Header("MOVEMENT")]
    [Tooltip("Walking speed while patrolling (m/s).")]
    public float patrolSpeed = 1.3f;

    [Tooltip("Speed while investigating a noise or searching (m/s).")]
    public float searchSpeed = 2.2f;

    [Tooltip("Speed while chasing (m/s). The dog runs at 4.5, so it can outrun the stalker slowly.")]
    public float chaseSpeed = 4f;

    [Tooltip("How fast it turns (degrees per second).")]
    public float turnSpeed = 360f;

    // ============================================================
    // PATROL
    // ============================================================
    [Header("PATROL")]
    [Tooltip("Points to patrol in order. Empty = random reachable spots within Patrol Radius of where it starts.")]
    public Transform[] patrolPoints = new Transform[0];

    [Tooltip("Radius around its start position used for random patrol spots.")]
    public float patrolRadius = 25f;

    [Tooltip("Pause at each patrol point (min, max seconds).")]
    public Vector2 patrolPause = new Vector2(1f, 3f);

    // ============================================================
    // SENSES
    // ============================================================
    [Header("SLEEP")]
    [Tooltip("Starts asleep at its spot: it doesn't patrol, see or hear footsteps. Touching it, noise building up nearby (see Use Noise Meter) or " +
             "barking within range wakes it; it gets up, goes to look, and hunts from there.")]
    public bool startAsleep = false;

    [Tooltip("The dog touching it (within this distance, meters) wakes it.")]
    public float wakeTouchDistance = 1.1f;

    [Tooltip("The dog running within this distance wakes it. 0 = running never wakes it. Walking never does. " +
             "Only used when Use Noise Meter is off.")]
    public float wakeRunRadius = 3f;

    [Tooltip("Noise builds up instead of the instant run rule: what the dog does near it fills a disturbance meter " +
             "(closer = faster), quiet lets it drain. It stirs at Stir Threshold (warning) and wakes when full. " +
             "Touch and barks still wake it at once. Off = the old rule (running within Wake Run Radius).")]
    public bool useNoiseMeter = true;

    [Tooltip("Noise meter: the dog's noise reaches it within this distance (m); full strength right next to it, " +
             "nothing at the edge.")]
    public float disturbanceRadius = 7f;

    [Tooltip("Noise meter: meter per second from walking at point-blank range (scaled by distance). Crouch/crawl " +
             "multiply it by DogCrouch's Noise Multiplier.")]
    public float walkNoise = 0.12f;

    [Tooltip("Noise meter: meter per second from running at point-blank range.")]
    public float runNoise = 0.9f;

    [Tooltip("Noise meter: meter per second from dragging a body (moving) at point-blank range.")]
    public float dragNoise = 0.5f;

    [Tooltip("Noise meter: meter added by one jump landing at point-blank range.")]
    public float landingNoise = 0.35f;

    [Tooltip("Noise meter: seconds of quiet before the meter starts draining.")]
    public float drainDelay = 1.5f;

    [Tooltip("Noise meter: meter per second it drains once quiet.")]
    public float drainRate = 0.15f;

    [Tooltip("Noise meter: it stirs (shifts, mumbles, stops snoring) above this; settles again below it - 0.15.")]
    [Range(0.1f, 0.95f)]
    public float stirThreshold = 0.6f;

    [Tooltip("Seconds it takes to get up before it moves.")]
    public float wakeUpTime = 1.2f;

    [Tooltip("After catching the dog it goes back to its spot and falls asleep again (the level resets).")]
    public bool sleepAgainAfterCatch = true;

    [Header("SIGHT")]
    [Tooltip("How far it can see (m).")]
    public float viewDistance = 14f;

    [Tooltip("Field of view (degrees, total).")]
    public float viewAngle = 110f;

    [Tooltip("Height of its eyes above its feet (m).")]
    public float eyeHeight = 1.7f;

    [Tooltip("Within this distance it notices the dog in any direction (m).")]
    public float closeSenseRadius = 1.8f;

    [Tooltip("Seconds of continuous sight needed to start a chase at the edge of its view. Closer = faster.")]
    public float detectionTime = 0.5f;

    [Tooltip("Layers that block its sight.")]
    public LayerMask sightBlockers = ~0;

    [Header("HEARING")]
    [Tooltip("Hears the dog running within this distance, even through walls (m).")]
    public float hearRunRadius = 9f;

    [Tooltip("Hears the dog walking within this distance (m).")]
    public float hearWalkRadius = 2.5f;

    [Tooltip("Multiplies the range of barks (each bark sets its own range). 0 = deaf to barks.")]
    public float barkHearingMultiplier = 1f;

    [Tooltip("Speed when heading to a bark (m/s). Faster than searching: it wants to know what that was.")]
    public float barkInvestigateSpeed = 3f;

    // ============================================================
    // CHASE
    // ============================================================
    [Header("CHASE")]
    [Tooltip("After losing sight it keeps tracking the dog's real position for this long (s). Hiding or escaping " +
             "during this time still works, but it will search near where the dog disappeared.")]
    public float trackingAfterLostSight = 2.5f;

    [Tooltip("If the dog hides within this many seconds of being seen, the stalker knows which spot it used.")]
    public float sawHideWindow = 0.6f;

    [Tooltip("Catches the dog within this distance (m).")]
    public float catchDistance = 1.3f;

    [Tooltip("Seconds stuck at the end of a path that can't reach the dog (e.g. it went through a gap) before searching.")]
    public float giveUpWhenBlocked = 1.5f;

    // ============================================================
    // SEARCH
    // ============================================================
    [Header("SEARCH")]
    [Tooltip("Hiding spots within this distance of where it lost the dog get checked (m).")]
    public float searchRadius = 9f;

    [Tooltip("How many hiding spots it checks per search.")]
    public int spotsToCheck = 2;

    [Tooltip("Seconds spent checking each spot / looking around.")]
    public float checkTime = 1.6f;

    [Range(0f, 1f)]
    [Tooltip("Chance to find the dog when it checks the spot the dog is hiding in (if it didn't see the dog hide).")]
    public float findChance = 0.4f;

    [Tooltip("Gives up and patrols again after searching this long (s).")]
    public float searchDuration = 15f;

    [Tooltip("With no hiding spots near where it searches (e.g. a level without them), it walks to this many points " +
             "around the place instead of looking around once and leaving. 0 = off.")]
    public int sweepPoints = 3;

    [Tooltip("Distance (m) of the sweep points from the search center: min / max.")]
    public Vector2 sweepDistance = new Vector2(3f, 7f);

    // ============================================================
    // CATCH
    // ============================================================
    [Header("CATCH")]
    [Tooltip("Seconds between the catch and the screen going black.")]
    public float caughtHoldTime = 1.2f;

    [Tooltip("Fade to / from black (s).")]
    public float caughtFadeTime = 0.8f;

    [Tooltip("After the dog respawns the stalker ignores it for this long (s).")]
    public float graceAfterRespawn = 4f;

    [Tooltip("Send the stalker back to its start position when it catches the dog.")]
    public bool returnHomeAfterCatch = true;

    // ============================================================
    // PLAY DEAD
    // ============================================================
    [Header("PLAY DEAD")]
    [Tooltip("React to the dog playing dead (DogPlayDead): no catching or shooting a 'dead' dog; it walks up and " +
             "inspects the body instead. Off = it ignores the trick (treats the dog as a normal target).")]
    public bool reactToPlayDead = true;

    [Tooltip("How close it stands to inspect the body (m).")]
    public float inspectDistance = 2f;

    [Tooltip("Seconds it watches the body. Getting up during this time = chase (at this range, usually caught).")]
    public float inspectTime = 3f;

    [Tooltip("If it saw the dog drop, the chance (0..1) it sees through the trick at the end of the inspection " +
             "and kills the dog anyway. A body it finds without seeing the drop always fools it.")]
    [Range(0f, 1f)]
    public float seeThroughChance = 0.25f;

    [Tooltip("The dog counts as 'seen dropping' if it was in sight up to this many seconds before it dropped.")]
    public float sawDropWindow = 0.5f;

    // ============================================================
    // RANGED ATTACK (optional, e.g. armed soldiers)
    // ============================================================
    [Header("RANGED ATTACK")]
    [Tooltip("While chasing, if it sees the dog but can't reach it (no full path, or stuck behind obstacles), " +
             "it stops, aims and shoots. A hit kills the dog like a catch.")]
    public bool canShoot = false;

    [Tooltip("Shoots only within this distance (m).")]
    public float shootRange = 15f;

    [Tooltip("Seconds the dog must be unreachable (while in sight) before it starts aiming.")]
    public float unreachableTime = 0.4f;

    [Tooltip("Seconds standing almost still while chasing a dog in sight (blocked) that count as stuck.")]
    public float stuckTime = 1f;

    [Tooltip("Seconds of aiming before the shot: the warning. Breaking line of sight or hiding cancels it.")]
    public float aimTime = 1f;

    [Tooltip("Chance (0..1) the shot hits.")]
    [Range(0f, 1f)]
    public float hitChance = 1f;

    [Tooltip("Seconds before it can aim again after a miss or a cancelled shot.")]
    public float shootCooldown = 1.5f;

    [Tooltip("Show a red laser from the gun to the dog while aiming (the warning).")]
    public bool showAimLaser = true;

    [Tooltip("The gun's renderer: the shot, flash and laser start at its tip. Empty = from the eyes.")]
    public Renderer gunRenderer;

    [Tooltip("Gunshot sound. Empty = a generated one.")]
    public AudioClip gunshotClip;

    // ============================================================
    // SHOOTING WHILE CHASING (optional, needs canShoot)
    // ============================================================
    [Header("SHOOTING WHILE CHASING")]
    [Tooltip("While chasing a dog in sight, it also fires short, inaccurate bursts every few seconds (on top of the " +
             "aimed shot when the dog is unreachable). Off = it only runs after the dog (the previous behavior).")]
    public bool shootWhileChasing = false;

    [Tooltip("Fires bursts only within this distance (m), and not when the dog is close enough to grab.")]
    public float chaseShootRange = 18f;

    [Tooltip("Seconds after spotting the dog before the first burst (reaction time).")]
    public float firstBurstDelay = 1.2f;

    [Tooltip("Random seconds between bursts (min, max).")]
    public Vector2 burstInterval = new Vector2(2.5f, 4.5f);

    [Tooltip("Seconds it raises and points the rifle before the burst (a faint laser shows it).")]
    public float burstAimTime = 0.5f;

    [Tooltip("Shots per burst.")]
    [Min(1)]
    public int shotsPerBurst = 3;

    [Tooltip("Seconds between the shots of a burst.")]
    public float timeBetweenShots = 0.2f;

    [Tooltip("Chance (0..1) one shot hits a still dog up close. It gets lower with distance and when the dog runs. " +
             "A hit kills the dog, so keep it low.")]
    [Range(0f, 1f)]
    public float chaseHitChance = 0.08f;

    [Tooltip("Hit chance multiplier at the edge of Chase Shoot Range (1 up close).")]
    [Range(0f, 1f)]
    public float farHitFactor = 0.35f;

    [Tooltip("Hit chance multiplier when the dog is running (1 when still; walking is in between).")]
    [Range(0f, 1f)]
    public float movingHitFactor = 0.45f;

    [Tooltip("Stops to fire each burst (the dog gains a little distance). Off = keeps walking slowly while firing.")]
    public bool stopToShoot = true;

    [Tooltip("Show bullet tracers and dust where missed shots land, so near misses are visible.")]
    public bool showTracers = true;

    // ============================================================
    // NAVMESH
    // ============================================================
    [Header("NAVMESH")]
    [Tooltip("If there is no NavMesh when Play starts, build one from the scene's colliders.")]
    public bool buildNavMeshIfMissing = true;

    [Tooltip("Radius used to build the runtime NavMesh. Must be over half the width of an escape gap so it can't follow.")]
    public float navMeshAgentRadius = 0.4f;

    [Tooltip("Highest step it can climb when building the runtime NavMesh (keeps it off tables and cars).")]
    public float navMeshStepHeight = 0.3f;

    // ============================================================
    // DEBUG
    // ============================================================
    [Header("DEBUG")]
    [Tooltip("Shows its status above its head (ASLEEP / STIRRING + noise %, PATROL, CHASE...). " +
             "Tools > Enemies > Toggle Status Labels switches it on every enemy in the open scene.")]
    [FormerlySerializedAs("showDebugState")]
    public bool showStatusLabel = true;

    [Tooltip("Logs state changes to the Console.")]
    public bool logStateChanges = false;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public State CurrentState { get; private set; } = State.Patrol;
    public bool CanSeeTarget { get; private set; }
    public Vector3 LastKnownPosition { get; private set; }

    public event System.Action<State> OnStateChanged;

    /// <summary>True while searching a hiding spot it knows the dog is in (saw it get in, or heard it bark there).</summary>
    public bool KnowsHidingSpot { get; private set; }
    public event System.Action OnCaughtDog;

    /// <summary>Raised when an inspection ends: true = fooled (walks away), false = saw through it (kills the dog).</summary>
    public event System.Action<bool> OnInspectEnded;

    /// <summary>Aiming at the dog (the shot comes after aimTime unless the dog breaks line of sight).</summary>
    public bool IsAiming { get; private set; }

    /// <summary>Raised when it starts aiming, and when it fires (true = hit).</summary>
    public event System.Action OnAim;
    public event System.Action<bool> OnShot;

    /// <summary>Raised when it starts a burst while chasing (shootWhileChasing).</summary>
    public event System.Action OnBurst;

    /// <summary>Raised when it hears a bark (the bark's position). Used for the dog's "instinct" feedback.</summary>
    public event System.Action<Stalker, Vector3> OnHeardBark;

    /// <summary>Asleep at its spot (see startAsleep).</summary>
    public bool IsAsleep { get; private set; }
    /// <summary>Woken up: true = by touch, false = by noise.</summary>
    public event System.Action<bool> OnWoke;
    private bool _waking;

    /// <summary>Noise meter, 0..1 (1 = wakes). See useNoiseMeter.</summary>
    public float Disturbance { get; private set; }
    /// <summary>Asleep but restless (Disturbance above stirThreshold): the warning before it wakes.</summary>
    public bool IsStirring { get; private set; }
    /// <summary>Raised when it starts (true) or stops (false) stirring.</summary>
    public event System.Action<bool> OnStir;
    private float _lastNoiseTime = -99f;
    private DogDrag _drag;

    /// <summary>Every active stalker.</summary>
    public static readonly List<Stalker> All = new List<Stalker>();

    // ============================================================
    // INTERNAL
    // ============================================================
    private NavMeshAgent _agent;
    private DogHiding _hiding;
    private DogEscape _escape;
    private DogCrouch _crouch;
    private DogPlayDead _playDead;
    private int _fooledByDrop = -1;   // DropCount of the play-dead that fooled it (ignored while the dog keeps lying)
    private bool _inspectSawDrop;
    private bool _inspectArrived;
    private float _inspectEnd;
    private float _inspectGiveUp;
    private Vector3 _inspectSpot;

    private Vector3 _home;
    private Quaternion _homeRotation;
    private bool _ready;

    private float _lastSeenTime = -999f;
    private float _awareness;      // 0..1, chase starts at 1
    private float _graceUntil;
    private float _blockedTimer;
    private float _unreachableTimer;
    private float _stuckTimer;
    private float _nextReachCheck;
    private bool _dogUnreachable;
    private float _shootReadyTime;
    private float _nextBurstTime;
    private LineRenderer _tracer;
    private ParticleSystem _impactDust;
    private NavMeshPath _reachPath;
    private LineRenderer _laser;
    private Light _flash;
    private AudioSource _gunAudio;

    private int _patrolIndex;
    private float _waitUntil;
    private bool _waiting;

    private readonly List<(Vector3 position, HidingSpot spot, float chance)> _searchQueue = new List<(Vector3, HidingSpot, float)>();
    private float _searchEndTime;
    private float _lookBaseYaw;

    private float _fade;
    private static NavMeshDataInstance _runtimeNavMesh;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        if (profile != null)
            profile.ApplyTo(this);

        _agent = GetComponent<NavMeshAgent>();
        _agent.enabled = false; // enabled once a NavMesh exists

        if (target == null)
            target = FindFirstObjectByType<DogController>();
        if (target != null)
        {
            _hiding = target.GetComponent<DogHiding>();
            _escape = target.GetComponent<DogEscape>();
            _crouch = target.GetComponent<DogCrouch>();
            _playDead = target.GetComponent<DogPlayDead>();
            _drag = target.GetComponent<DogDrag>();
            target.OnLand += OnDogLanded;
        }

        _home = transform.position;
        _homeRotation = transform.rotation;
    }

    private void OnEnable()
    {
        if (_hiding != null) _hiding.OnHide += HandleDogHid;
        if (_escape != null) _escape.OnEscapeStart += HandleDogEscaping;
        DogBark.OnBark += HandleBark;
        All.Add(this);
    }

    private void OnDisable()
    {
        if (_hiding != null) _hiding.OnHide -= HandleDogHid;
        if (_escape != null) _escape.OnEscapeStart -= HandleDogEscaping;
        DogBark.OnBark -= HandleBark;
        All.Remove(this);
    }

    private void Start()
    {
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            if (buildNavMeshIfMissing)
                BuildRuntimeNavMesh();

            if (!NavMesh.SamplePosition(transform.position, out hit, 3f, NavMesh.AllAreas))
            {
                Debug.LogWarning("[Stalker] No NavMesh near the stalker: it can't move.", this);
                enabled = false;
                return;
            }
        }

        _agent.enabled = true;
        _agent.Warp(hit.position);
        _agent.angularSpeed = turnSpeed;
        _agent.acceleration = 12f;
        _agent.autoBraking = true;
        _home = hit.position;
        _ready = true;

        if (target == null)
            Debug.LogWarning("[Stalker] No DogController in the scene: nothing to chase.", this);

        EnterPatrol();
        if (startAsleep)
            FallAsleep();
    }

    // ============================================================
    // SLEEP
    // ============================================================
    /// <summary>Stops where it is and sleeps until woken (see startAsleep).</summary>
    public void FallAsleep()
    {
        IsAsleep = true;
        _waking = false;
        Disturbance = 0f;
        SetStirring(false);
        _awareness = 0f;
        EndLookAround();
        if (_agent.isOnNavMesh)
        {
            _agent.ResetPath();
            _agent.isStopped = true;
        }
        Log("fell asleep");
    }

    private void UpdateSleep()
    {
        if (target.IsDead || DogHidden || DogEscaping)
            return;
        float flat = FlatDistance(transform.position, target.transform.position);
        if (flat <= wakeTouchDistance)
            WakeUp(target.transform.position, true);
        else if (useNoiseMeter)
            UpdateDisturbance(flat);
        else if (wakeRunRadius > 0f && target.IsRunning && target.CurrentSpeed > 0.1f && flat <= wakeRunRadius)
            WakeUp(target.transform.position, false);
    }

    /// <summary>Fills the noise meter from what the dog is doing nearby, drains it when quiet.</summary>
    private void UpdateDisturbance(float distance)
    {
        float rate = 0f;
        if (!DogPlayingDead && target.CurrentSpeed > 0.1f && target.IsGrounded)
        {
            if (_drag != null && _drag.IsDragging)
                rate = dragNoise;
            else if (target.IsRunning)
                rate = runNoise;
            else
                rate = walkNoise * (_crouch != null && _crouch.enabled ? _crouch.NoiseMultiplier : 1f);
        }
        AddDisturbance(rate * Proximity(distance) * Time.deltaTime);

        if (Time.time - _lastNoiseTime > drainDelay)
            Disturbance = Mathf.Max(0f, Disturbance - drainRate * Time.deltaTime);
        SetStirring(IsStirring ? Disturbance > stirThreshold - 0.15f : Disturbance >= stirThreshold);
    }

    private float Proximity(float distance) => Mathf.Clamp01(1f - distance / Mathf.Max(0.1f, disturbanceRadius));

    private void AddDisturbance(float amount)
    {
        if (amount <= 0f || !IsAsleep)
            return;
        _lastNoiseTime = Time.time;
        Disturbance = Mathf.Min(1f, Disturbance + amount);
        if (Disturbance >= 1f)
            WakeUp(target.transform.position, false);
    }

    private void OnDogLanded()
    {
        // Still subscribed while switched off (e.g. a sleeper in an area that isn't active yet): ignore.
        if (!isActiveAndEnabled || !useNoiseMeter || !IsAsleep || target == null || DogHidden || DogEscaping)
            return;
        AddDisturbance(landingNoise * Proximity(FlatDistance(transform.position, target.transform.position)));
    }

    private void SetStirring(bool stirring)
    {
        if (stirring == IsStirring)
            return;
        IsStirring = stirring;
        Log(stirring ? "stirring" : "settled");
        OnStir?.Invoke(stirring);
    }

    /// <summary>Wakes it: it gets up, then goes to look at 'noise' (and chases if it sees the dog).</summary>
    public void WakeUp(Vector3 noise, bool touched = false)
    {
        if (!IsAsleep)
            return;
        IsAsleep = false;
        SetStirring(false);
        Disturbance = 0f;
        Log(touched ? "woken by touch" : "woken by noise");
        OnWoke?.Invoke(touched);
        StartCoroutine(WakeRoutine(noise));
    }

    private IEnumerator WakeRoutine(Vector3 noise)
    {
        _waking = true;
        yield return new WaitForSeconds(wakeUpTime);
        _waking = false;
        if (IsAsleep || CurrentState == State.Caught)
            yield break;
        _agent.isStopped = false;
        FaceTowards(noise);
        EnterInvestigate(noise, barkInvestigateSpeed, true);
    }

    private void Update()
    {
        if (!_ready || target == null || CurrentState == State.Caught || IsAiming || _waking)
            return;
        if (IsAsleep)
        {
            UpdateSleep();
            return;
        }

        float dt = Time.deltaTime;
        UpdateSenses(dt);

        switch (CurrentState)
        {
            case State.Patrol: UpdatePatrol(); break;
            case State.Investigate: UpdateInvestigate(); break;
            case State.Chase: UpdateChase(dt); break;
            case State.Search: UpdateSearch(); break;
            case State.Inspect: UpdateInspect(dt); break;
        }
    }

    // ============================================================
    // SENSES
    // ============================================================
    private bool DogHidden => _hiding != null && (_hiding.IsHidden || _hiding.IsTransitioning);
    private bool DogEscaping => _escape != null && _escape.IsEscaping;
    private Vector3 DogCenter => target.transform.position + Vector3.up * 0.3f;
    private Vector3 Eye => transform.position + Vector3.up * eyeHeight;
    private bool DogPlayingDead => reactToPlayDead && _playDead != null && _playDead.enabled && _playDead.IsPlayingDead;

    private void UpdateSenses(float dt)
    {
        bool ignore = Time.time < _graceUntil || target.IsDead || DogHidden || DogEscaping;

        // Playing dead: a body it already inspected is ignored; a new one gets inspected. A still body makes no noise.
        if (DogPlayingDead)
        {
            if (_fooledByDrop == _playDead.DropCount)
            {
                CanSeeTarget = false;
                _awareness = 0f;
                return;
            }
            CanSeeTarget = !ignore && SeesDog();
            if (CanSeeTarget && CurrentState != State.Inspect)
                EnterInspect();
            return;
        }

        CanSeeTarget = !ignore && SeesDog();

        if (CanSeeTarget)
        {
            _lastSeenTime = Time.time;
            LastKnownPosition = target.transform.position;

            if (CurrentState != State.Chase)
            {
                // Closer = faster reaction; within the close-sense radius it's instant.
                float distance = Vector3.Distance(transform.position, target.transform.position);
                float speed = distance <= closeSenseRadius ? 100f : Mathf.Lerp(3f, 1f, distance / viewDistance);
                _awareness += dt / Mathf.Max(0.01f, detectionTime) * speed;
                if (_awareness >= 1f)
                    EnterChase();
            }
            return;
        }

        _awareness = Mathf.Max(0f, _awareness - dt * 0.5f);

        // Hearing: only reacts if not already chasing.
        if (ignore || CurrentState == State.Chase || SafeZone.Contains(target.transform.position))
            return;

        float flat = FlatDistance(transform.position, target.transform.position);
        bool moving = target.CurrentSpeed > 0.1f;
        float noise = _crouch != null && _crouch.enabled ? _crouch.NoiseMultiplier : 1f; // crouching = quieter steps
        if ((target.IsRunning && moving && flat <= hearRunRadius) || (moving && flat <= hearWalkRadius * noise))
            EnterInvestigate(target.transform.position, searchSpeed, false);
    }

    private bool SeesDog()
    {
        if (SafeZone.Contains(target.transform.position))
            return false; // the field hospital: enemies leave the dog alone there

        Vector3 toDog = DogCenter - Eye;
        float distance = toDog.magnitude;
        float flat = FlatDistance(transform.position, target.transform.position);

        if (flat > closeSenseRadius)
        {
            float visibility = _crouch != null && _crouch.enabled ? _crouch.VisibilityMultiplier : 1f; // crouching = harder to spot
            if (distance > viewDistance * visibility)
                return false;
            Vector3 flatDir = new Vector3(toDog.x, 0f, toDog.z);
            if (Vector3.Angle(transform.forward, flatDir) > viewAngle * 0.5f)
                return false;
        }

        return HasLineOfSight();
    }

    private bool HasLineOfSight()
    {
        Vector3 toDog = DogCenter - Eye;
        float distance = toDog.magnitude;
        RaycastHit[] hits = Physics.RaycastAll(Eye, toDog / distance, distance, sightBlockers, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            Transform t = hit.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(target.transform))
                continue;
            return false; // something else is in the way
        }
        return true;
    }

    private void HandleDogHid(HidingSpot spot)
    {
        if (IsAsleep || _waking)
            return;
        if (!_ready || spot == null || Time.time < _graceUntil)
            return;

        if (Time.time - _lastSeenTime <= sawHideWindow)
        {
            // It saw the dog get in: go straight there and pull it out.
            LastKnownPosition = spot.transform.position;
            Log($"saw the dog hide in {spot.name}");
            EnterSearch(LastKnownPosition, spot);
        }
    }

    private void HandleBark(Vector3 position, float range)
    {
        if (!_ready || CurrentState == State.Caught || Time.time < _graceUntil)
            return;
        if (FlatDistance(transform.position, position) > range * barkHearingMultiplier)
            return;
        if (IsAsleep || _waking)
        {
            OnHeardBark?.Invoke(this, position);
            WakeUp(position);
            return;
        }

        OnHeardBark?.Invoke(this, position);
        Log("heard a bark");

        // Already chasing and still on the dog's trail: the bark changes nothing.
        if (CurrentState == State.Chase && Time.time - _lastSeenTime <= trackingAfterLostSight)
            return;

        // A bark from inside a hiding spot gives the spot away.
        if (_hiding != null && _hiding.IsHidden && _hiding.CurrentSpot != null)
        {
            LastKnownPosition = position;
            EnterSearch(position, _hiding.CurrentSpot);
            return;
        }

        EnterInvestigate(position, barkInvestigateSpeed, true);
    }

    private void HandleDogEscaping(EscapePassage passage)
    {
        if (IsAsleep || _waking)
            return;
        if (!_ready || passage == null || Time.time - _lastSeenTime > sawHideWindow)
            return;

        // It saw the dog squeeze through: head for the far side if there's a way around, otherwise search here.
        Vector3 dog = target.transform.position;
        Vector3 farEnd = Vector3.Distance(dog, passage.EndAPosition) > Vector3.Distance(dog, passage.EndBPosition)
            ? passage.EndAPosition : passage.EndBPosition;

        var path = new NavMeshPath();
        bool reachable = _agent.CalculatePath(farEnd, path) && path.status == NavMeshPathStatus.PathComplete;
        LastKnownPosition = reachable ? farEnd : dog;
        Log(reachable ? "saw the dog escape, going around" : "saw the dog escape, can't follow");
        EnterSearch(LastKnownPosition, null);
    }

    // ============================================================
    // STATES
    // ============================================================
    private void SetState(State state)
    {
        if (CurrentState == state)
            return;
        CurrentState = state;
        Log("-> " + state);
        OnStateChanged?.Invoke(state);
    }

    private void EnterPatrol()
    {
        SetState(State.Patrol);
        _agent.speed = patrolSpeed;
        _waiting = false;
        GoTo(NextPatrolPoint());
    }

    private void UpdatePatrol()
    {
        if (!Arrived())
            return;

        if (!_waiting)
        {
            _waiting = true;
            _waitUntil = Time.time + Random.Range(patrolPause.x, patrolPause.y);
            BeginLookAround();
        }
        else if (Time.time >= _waitUntil)
        {
            EndLookAround();
            _waiting = false;
            GoTo(NextPatrolPoint());
        }
        else
        {
            LookAround();
        }
    }

    private void EnterInvestigate(Vector3 position, float speed, bool force)
    {
        if (!force && CurrentState == State.Investigate && FlatDistance(position, LastKnownPosition) < 1.5f)
            return;

        LastKnownPosition = position;
        SetState(State.Investigate);
        EndLookAround();
        _waiting = false;
        _agent.speed = speed;
        GoTo(position);
    }

    private void UpdateInvestigate()
    {
        if (Arrived())
            EnterSearch(LastKnownPosition, null);
    }

    private void EnterChase()
    {
        SetState(State.Chase);
        EndLookAround();
        _agent.speed = chaseSpeed;
        _blockedTimer = 0f;
        _unreachableTimer = 0f;
        _stuckTimer = 0f;
        _awareness = 1f;
        _nextBurstTime = Mathf.Max(_nextBurstTime, Time.time + firstBurstDelay);
    }

    private void UpdateChase(float dt)
    {
        bool tracking = Time.time - _lastSeenTime <= trackingAfterLostSight && !DogHidden && !DogEscaping && !target.IsDead;
        if (tracking)
            LastKnownPosition = target.transform.position;

        GoTo(LastKnownPosition);

        // Catch.
        if (tracking && !target.IsDead && !DogPlayingDead && FlatDistance(transform.position, target.transform.position) <= catchDistance && HasLineOfSight())
        {
            StartCoroutine(CatchRoutine());
            return;
        }

        // In sight but out of reach (on a ledge, behind obstacles): shoot.
        if (canShoot && UpdateShootCheck(dt, tracking))
        {
            StartCoroutine(ShootRoutine());
            return;
        }

        // In sight and in range while chasing: fire an inaccurate burst every few seconds.
        if (canShoot && shootWhileChasing && BurstReady(tracking))
        {
            StartCoroutine(BurstRoutine());
            return;
        }

        // The dog is somewhere it can't reach (e.g. through a gap): stand there a moment, then search.
        if (!_agent.pathPending && _agent.pathStatus == NavMeshPathStatus.PathPartial && _agent.remainingDistance < 0.6f)
        {
            _blockedTimer += dt;
            if (_blockedTimer >= giveUpWhenBlocked)
                EnterSearch(transform.position, null);
            return;
        }
        _blockedTimer = 0f;

        // Lost it and reached the last place it was: search.
        if (!tracking && Arrived())
            EnterSearch(LastKnownPosition, null);
    }

    private void EnterSearch(Vector3 center, HidingSpot knownSpot)
    {
        KnowsHidingSpot = knownSpot != null;
        SetState(State.Search);
        EndLookAround();
        _agent.speed = searchSpeed;
        _searchEndTime = Time.time + searchDuration;
        _searchQueue.Clear();
        _waiting = false;

        if (knownSpot != null)
        {
            _searchQueue.Add((SpotCheckPosition(knownSpot), knownSpot, 1f));
        }
        else
        {
            // Look around where it lost the dog, then check the nearest hiding spots.
            _searchQueue.Add((center, null, 0f));

            var spots = new List<HidingSpot>();
            foreach (HidingSpot spot in HidingSpot.All)
            {
                if (spot != null && FlatDistance(spot.transform.position, center) <= searchRadius)
                    spots.Add(spot);
            }
            spots.Sort((a, b) => FlatDistance(a.transform.position, center).CompareTo(FlatDistance(b.transform.position, center)));
            for (int i = 0; i < spots.Count && i < spotsToCheck; i++)
                _searchQueue.Add((SpotCheckPosition(spots[i]), spots[i], findChance));

            if (spots.Count == 0)
                AddSweepPoints(center);
        }

        GoTo(_searchQueue[0].position);
    }

    // Nothing to check nearby: sweep a few reachable points around the center, each one roughly away from the last.
    private void AddSweepPoints(Vector3 center)
    {
        var path = new NavMeshPath();
        float angle = Random.Range(0f, 360f);
        for (int i = 0; i < sweepPoints; i++)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float a = angle + i * (360f / Mathf.Max(1, sweepPoints)) + Random.Range(-35f, 35f) + attempt * 50f;
                Vector3 candidate = center + Quaternion.Euler(0f, a, 0f) * Vector3.forward * Random.Range(sweepDistance.x, sweepDistance.y);
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                    continue;
                if (!NavMesh.CalculatePath(center, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    continue;
                _searchQueue.Add((hit.position, null, 0f));
                break;
            }
        }
    }

    private void UpdateSearch()
    {
        if (_searchQueue.Count == 0 || Time.time >= _searchEndTime)
        {
            EndLookAround();
            EnterPatrol();
            return;
        }

        if (!Arrived())
            return;

        var current = _searchQueue[0];

        if (!_waiting)
        {
            _waiting = true;
            _waitUntil = Time.time + checkTime;
            if (current.spot != null)
                FaceTowards(current.spot.transform.position);
            BeginLookAround();
            return;
        }

        if (current.spot == null)
            LookAround();

        if (Time.time < _waitUntil)
            return;

        EndLookAround();
        _waiting = false;

        // Checked a hiding spot: is the dog in it?
        if (current.spot != null && _hiding != null && _hiding.IsHidden && _hiding.CurrentSpot == current.spot &&
            Random.value <= current.chance)
        {
            Log($"found the dog in {current.spot.name}");
            StartCoroutine(CatchRoutine());
            return;
        }

        _searchQueue.RemoveAt(0);
        if (_searchQueue.Count > 0)
            GoTo(_searchQueue[0].position);
    }

    private IEnumerator CatchRoutine()
    {
        SetState(State.Caught);
        _agent.isStopped = true;
        _agent.ResetPath();
        EndLookAround();

        if (_hiding != null && (_hiding.IsHidden || _hiding.CurrentSpot != null))
            _hiding.ForceExit(); // pulled out of the hiding spot

        FaceTowards(target.transform.position);
        target.Die();
        OnCaughtDog?.Invoke();
        yield return AfterKill();
    }

    /// <summary>Shared by the catch and the shot: hold, fade, respawn the dog, back to patrol.</summary>
    private IEnumerator AfterKill()
    {
        yield return new WaitForSeconds(caughtHoldTime);
        yield return Fade(1f);

        target.Respawn();
        if (returnHomeAfterCatch)
        {
            _agent.Warp(_home);
            transform.rotation = _homeRotation;
        }

        _lastSeenTime = -999f;
        _awareness = 0f;
        _graceUntil = Time.time + graceAfterRespawn;
        _agent.isStopped = false;
        EnterPatrol();
        if (startAsleep && sleepAgainAfterCatch)
            FallAsleep();

        yield return Fade(0f);
    }

    // ============================================================
    // PLAY DEAD: INSPECT
    // ============================================================
    private void EnterInspect()
    {
        // Saw it drop: it was in sight just before the drop (e.g. mid-chase).
        float dropTime = Time.time - _playDead.TimePlayingDead;
        _inspectSawDrop = _lastSeenTime >= dropTime - sawDropWindow;

        if (IsAiming)
            UpdateLaser(-1f);
        SetState(State.Inspect);
        EndLookAround();
        _agent.isStopped = false;
        _agent.speed = searchSpeed;
        _inspectArrived = false;
        _inspectGiveUp = Time.time + 10f;
        LastKnownPosition = target.transform.position;

        // Stand inspectDistance away, on its own side of the body.
        Vector3 away = transform.position - target.transform.position;
        away.y = 0f;
        _inspectSpot = target.transform.position + (away.sqrMagnitude > 0.01f ? away.normalized : -target.transform.forward) * inspectDistance;
        GoTo(_inspectSpot);
    }

    private void UpdateInspect(float dt)
    {
        if (target.IsDead || DogHidden || DogEscaping)
        {
            EnterPatrol();
            return;
        }

        // It got up in front of it.
        if (!DogPlayingDead)
        {
            EndLookAround();
            Log("The dog got up!");
            EnterChase();
            return;
        }

        float distance = FlatDistance(transform.position, target.transform.position);
        if (!_inspectArrived)
        {
            bool cantGetCloser = !_agent.pathPending && _agent.pathStatus != NavMeshPathStatus.PathComplete && _agent.remainingDistance < 0.6f;
            if (Arrived() || distance <= inspectDistance + 0.3f || cantGetCloser || Time.time >= _inspectGiveUp)
            {
                _inspectArrived = true;
                _agent.ResetPath();
                _agent.updateRotation = false;
                _inspectEnd = Time.time + inspectTime;
            }
            return;
        }

        TurnTowards(target.transform.position, dt);
        if (Time.time < _inspectEnd)
            return;

        EndLookAround();
        if (_inspectSawDrop && Random.value < seeThroughChance)
        {
            Log("Not fooled");
            OnInspectEnded?.Invoke(false);
            if (canShoot)
            {
                PlayShotEffects();
                OnShot?.Invoke(true);
            }
            SetState(State.Caught);
            _agent.isStopped = true;
            target.Die();
            OnCaughtDog?.Invoke();
            StartCoroutine(AfterKill());
            return;
        }

        Log("Fooled: the dog looks dead");
        _fooledByDrop = _playDead.DropCount;
        OnInspectEnded?.Invoke(true);
        _awareness = 0f;
        EnterPatrol();
    }

    // ============================================================
    // RANGED ATTACK
    // ============================================================
    /// <summary>True when it should start aiming: dog in sight and range, and unreachable or it is stuck.</summary>
    private bool UpdateShootCheck(float dt, bool tracking)
    {
        float distance = Vector3.Distance(transform.position, target.transform.position);
        if (!tracking || !CanSeeTarget || target.IsDead || DogPlayingDead || Time.time < _shootReadyTime || distance > shootRange)
        {
            _unreachableTimer = 0f;
            _stuckTimer = 0f;
            return false;
        }

        // Can the agent walk right up to the dog? (Checked a few times a second.)
        if (Time.time >= _nextReachCheck)
        {
            _nextReachCheck = Time.time + 0.25f;
            _reachPath ??= new NavMeshPath();
            _dogUnreachable = true;
            if (_agent.isOnNavMesh &&
                NavMesh.SamplePosition(target.transform.position, out NavMeshHit hit, 1f, NavMesh.AllAreas) &&
                FlatDistance(hit.position, target.transform.position) < catchDistance &&
                NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, _reachPath))
                _dogUnreachable = _reachPath.status != NavMeshPathStatus.PathComplete;
        }
        _unreachableTimer = _dogUnreachable ? _unreachableTimer + dt : 0f;

        // Stuck: it barely moves although the dog is out of catch range (blocked by obstacles or other agents).
        // A dog that simply outruns it is not "stuck": it is still running.
        bool barelyMoving = _agent.velocity.sqrMagnitude < 0.3f * 0.3f;
        _stuckTimer = barelyMoving && distance > catchDistance ? _stuckTimer + dt : 0f;

        return _unreachableTimer >= unreachableTime || _stuckTimer >= stuckTime;
    }

    private IEnumerator ShootRoutine()
    {
        IsAiming = true;
        _unreachableTimer = 0f;
        _stuckTimer = 0f;
        _agent.isStopped = true;
        _agent.ResetPath();
        EndLookAround();
        _agent.updateRotation = false;
        OnAim?.Invoke();
        Log("Aiming at the dog");

        bool cancelled = false;
        for (float t = 0f; t < aimTime; t += Time.deltaTime)
        {
            if (target.IsDead || DogHidden || DogEscaping || DogPlayingDead || !HasLineOfSight())
            {
                cancelled = true;
                break;
            }
            TurnTowards(target.transform.position, Time.deltaTime);
            UpdateLaser(Mathf.Clamp01(t / aimTime));
            yield return null;
        }
        UpdateLaser(-1f);

        if (!cancelled)
        {
            bool hit = Random.value <= hitChance && HasLineOfSight();
            PlayShotEffects();
            OnShot?.Invoke(hit);
            Log(hit ? "Shot the dog" : "Missed");
            if (hit)
            {
                IsAiming = false;
                _agent.updateRotation = true;
                SetState(State.Caught);
                target.Die();
                OnCaughtDog?.Invoke();
                yield return AfterKill();
                yield break;
            }
            yield return new WaitForSeconds(0.25f);
        }

        _shootReadyTime = Time.time + shootCooldown;
        IsAiming = false;
        _agent.updateRotation = true;
        _agent.isStopped = false;
    }

    private bool BurstReady(bool tracking)
    {
        if (!tracking || !CanSeeTarget || target.IsDead || DogPlayingDead || Time.time < _nextBurstTime)
            return false;
        float distance = FlatDistance(transform.position, target.transform.position);
        return distance <= chaseShootRange && distance > catchDistance + 1f && HasLineOfSight();
    }

    /// <summary>Chance one chase shot hits: lower far away and against a running dog.</summary>
    private float ChaseShotHitChance()
    {
        float distance = Vector3.Distance(Muzzle(), DogCenter);
        float range = Mathf.Lerp(1f, farHitFactor, Mathf.InverseLerp(catchDistance, chaseShootRange, distance));
        float moving = Mathf.Lerp(1f, movingHitFactor, Mathf.InverseLerp(0.3f, target.runSpeed, target.CurrentSpeed));
        return chaseHitChance * range * moving;
    }

    private bool BurstCancelled()
    {
        return target.IsDead || DogHidden || DogEscaping || DogPlayingDead || CurrentState != State.Chase || !HasLineOfSight();
    }

    private IEnumerator BurstRoutine()
    {
        IsAiming = true;
        EndLookAround();
        _agent.updateRotation = false;
        if (stopToShoot)
            _agent.isStopped = true;
        else
            _agent.speed = Mathf.Min(_agent.speed, patrolSpeed);
        OnBurst?.Invoke();
        Log("Burst");

        bool cancelled = false;
        for (float t = 0f; t < burstAimTime && !cancelled; t += Time.deltaTime)
        {
            cancelled = BurstCancelled();
            TurnTowards(target.transform.position, Time.deltaTime);
            UpdateLaser(Mathf.Clamp01(t / burstAimTime) * 0.4f);
            yield return null;
        }
        UpdateLaser(-1f);

        for (int shot = 0; shot < shotsPerBurst && !cancelled; shot++)
        {
            bool hit = Random.value < ChaseShotHitChance();
            PlayShotEffects();
            FireTracer(hit);
            OnShot?.Invoke(hit);
            if (hit)
            {
                Log("Burst hit the dog");
                IsAiming = false;
                _agent.updateRotation = true;
                _agent.isStopped = true;
                SetState(State.Caught);
                target.Die();
                OnCaughtDog?.Invoke();
                yield return AfterKill();
                yield break;
            }

            // Keep tracking the dog between shots.
            for (float t = 0f; t < timeBetweenShots && !cancelled; t += Time.deltaTime)
            {
                _lastSeenTime = Time.time;
                LastKnownPosition = target.transform.position;
                TurnTowards(target.transform.position, Time.deltaTime);
                cancelled = BurstCancelled();
                yield return null;
            }
        }

        _nextBurstTime = Time.time + Random.Range(burstInterval.x, Mathf.Max(burstInterval.x, burstInterval.y));
        IsAiming = false;
        _agent.updateRotation = true;
        _agent.isStopped = false;
        if (CurrentState == State.Chase)
            _agent.speed = chaseSpeed;
    }

    /// <summary>Tracer from the gun to the dog (hit) or to where a miss lands near it, plus a dust puff there.</summary>
    private void FireTracer(bool hit)
    {
        if (!showTracers)
            return;
        Vector3 from = Muzzle();
        Vector3 end;
        Vector3 normal = Vector3.up;
        if (hit)
        {
            end = DogCenter;
        }
        else
        {
            // Aim off to a random side of the dog (0.5 - 1.6 m), slightly low: the bullet lands on the ground or a wall.
            Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(0.5f, 1.6f);
            Vector3 aimPoint = DogCenter + new Vector3(ring.x, Random.Range(-0.5f, 0.4f), ring.y);
            Vector3 dir = (aimPoint - from).normalized;
            end = from + dir * 40f;
            float best = float.MaxValue;
            foreach (RaycastHit h in Physics.RaycastAll(from, dir, 40f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.distance >= best || h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(target.transform))
                    continue;
                best = h.distance;
                end = h.point;
                normal = h.normal;
            }
            if (best < float.MaxValue)
                ImpactDust(end, normal);
        }
        StartCoroutine(TracerRoutine(from, end));
    }

    private IEnumerator TracerRoutine(Vector3 from, Vector3 to)
    {
        if (_tracer == null)
        {
            var go = new GameObject("BulletTracer");
            go.transform.SetParent(transform, false);
            _tracer = go.AddComponent<LineRenderer>();
            _tracer.positionCount = 2;
            _tracer.useWorldSpace = true;
            _tracer.widthMultiplier = 0.025f;
            _tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tracer.receiveShadows = false;
            _tracer.material = new Material(Shader.Find("Sprites/Default"));
        }
        _tracer.enabled = true;
        _tracer.SetPosition(0, from);
        _tracer.SetPosition(1, to);
        for (float t = 0f; t < 0.08f; t += Time.deltaTime)
        {
            var color = new Color(1f, 0.85f, 0.5f, 1f - t / 0.08f);
            _tracer.startColor = color;
            _tracer.endColor = new Color(color.r, color.g, color.b, color.a * 0.4f);
            yield return null;
        }
        _tracer.enabled = false;
    }

    private void ImpactDust(Vector3 position, Vector3 normal)
    {
        if (_impactDust == null)
        {
            var go = new GameObject("ImpactDust");
            go.transform.SetParent(transform, false);
            _impactDust = go.AddComponent<ParticleSystem>();
            _impactDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _impactDust.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new Color(0.62f, 0.58f, 0.52f, 0.9f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 200;
            var emission = _impactDust.emission;
            emission.enabled = false;
            var shape = _impactDust.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.02f;
            var colorOverLife = _impactDust.colorOverLifetime;
            colorOverLife.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            renderer.material = new Material(shader);
        }
        _impactDust.transform.SetPositionAndRotation(position + normal * 0.02f, Quaternion.LookRotation(normal));
        _impactDust.Emit(10);
    }

    private void TurnTowards(Vector3 position, float dt)
    {
        Vector3 direction = position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeed * dt);
    }

    /// <summary>Tip of the gun: the end of its bounds facing the dog (or the eyes without a gun).</summary>
    private Vector3 Muzzle()
    {
        if (gunRenderer == null)
            return Eye;
        Bounds b = gunRenderer.bounds;
        Vector3 toDog = (DogCenter - b.center).normalized;
        return b.center + toDog * Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
    }

    /// <summary>amount 0..1 fades the laser in; negative hides it.</summary>
    private void UpdateLaser(float amount)
    {
        if (!showAimLaser)
            return;
        if (_laser == null)
        {
            var go = new GameObject("AimLaser");
            go.transform.SetParent(transform, false);
            _laser = go.AddComponent<LineRenderer>();
            _laser.positionCount = 2;
            _laser.useWorldSpace = true;
            _laser.widthMultiplier = 0.012f;
            _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _laser.receiveShadows = false;
            _laser.material = new Material(Shader.Find("Sprites/Default"));
        }

        _laser.enabled = amount >= 0f;
        if (!_laser.enabled)
            return;
        var color = new Color(1f, 0.08f, 0.05f, Mathf.Lerp(0.15f, 0.9f, amount));
        _laser.startColor = color;
        _laser.endColor = color;
        _laser.SetPosition(0, Muzzle());
        _laser.SetPosition(1, DogCenter);
    }

    private void PlayShotEffects()
    {
        Vector3 muzzle = Muzzle();

        if (_flash == null)
        {
            var go = new GameObject("MuzzleFlash");
            go.transform.SetParent(transform, false);
            _flash = go.AddComponent<Light>();
            _flash.type = LightType.Point;
            _flash.color = new Color(1f, 0.75f, 0.4f);
            _flash.range = 6f;
            _flash.intensity = 8f;
            _flash.enabled = false;
        }
        _flash.transform.position = muzzle;
        StartCoroutine(FlashRoutine());

        if (_gunAudio == null)
        {
            _gunAudio = gameObject.AddComponent<AudioSource>();
            _gunAudio.playOnAwake = false;
            _gunAudio.spatialBlend = 0.8f;
            _gunAudio.maxDistance = 60f;
            GameAudio.Route(_gunAudio, AudioCategory.Enemies);
        }
        _gunAudio.PlayOneShot(gunshotClip != null ? gunshotClip : GeneratedGunshot());
    }

    private IEnumerator FlashRoutine()
    {
        _flash.enabled = true;
        yield return new WaitForSeconds(0.06f);
        _flash.enabled = false;
    }

    private static AudioClip _generatedGunshot;

    /// <summary>Short noise burst with a fast decay and a low thump: a placeholder gunshot.</summary>
    private static AudioClip GeneratedGunshot()
    {
        if (_generatedGunshot != null)
            return _generatedGunshot;
        const int rate = 44100;
        int length = (int)(rate * 0.45f);
        var data = new float[length];
        var random = new System.Random(7);
        float low = 0f;
        for (int i = 0; i < length; i++)
        {
            float t = (float)i / rate;
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low = Mathf.Lerp(low, noise, 0.08f);
            float crack = noise * Mathf.Exp(-t * 38f);
            float boom = low * 3f * Mathf.Exp(-t * 9f) + Mathf.Sin(t * 2f * Mathf.PI * 70f) * 0.5f * Mathf.Exp(-t * 14f);
            data[i] = Mathf.Clamp((crack * 0.7f + boom) * 0.8f, -1f, 1f);
        }
        _generatedGunshot = AudioClip.Create("Gunshot_Generated", length, 1, rate, false);
        _generatedGunshot.SetData(data, 0);
        return _generatedGunshot;
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private void GoTo(Vector3 position)
    {
        if (!_agent.isOnNavMesh)
            return;
        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            position = hit.position;
        if (!_agent.hasPath || (_agent.destination - position).sqrMagnitude > 0.04f)
            _agent.SetDestination(position);
    }

    private bool Arrived()
    {
        return !_agent.pathPending && _agent.remainingDistance <= Mathf.Max(_agent.stoppingDistance, 0.35f);
    }

    private Vector3 NextPatrolPoint()
    {
        if (patrolPoints != null && patrolPoints.Length > 0)
        {
            Transform point = patrolPoints[_patrolIndex % patrolPoints.Length];
            _patrolIndex++;
            if (point != null)
                return point.position;
        }

        // A random reachable spot around home.
        var path = new NavMeshPath();
        for (int i = 0; i < 20; i++)
        {
            Vector2 offset = Random.insideUnitCircle * patrolRadius;
            Vector3 candidate = _home + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas) &&
                FlatDistance(hit.position, transform.position) > 4f &&
                _agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
                return hit.position;
        }
        return _home;
    }

    /// <summary>Where it stands to check a hiding spot: the spot's exit side.</summary>
    private static Vector3 SpotCheckPosition(HidingSpot spot)
    {
        return spot.exitPoint != null ? spot.exitPoint.position : spot.transform.position;
    }

    private void BeginLookAround()
    {
        _agent.updateRotation = false;
        _lookBaseYaw = transform.eulerAngles.y;
    }

    private void LookAround()
    {
        float yaw = _lookBaseYaw + Mathf.Sin(Time.time * 1.6f) * 60f;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, yaw, 0f), turnSpeed * 0.5f * Time.deltaTime);
    }

    private void EndLookAround()
    {
        if (_agent != null)
            _agent.updateRotation = true;
    }

    private void FaceTowards(Vector3 position)
    {
        Vector3 direction = position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(direction);
            _lookBaseYaw = transform.eulerAngles.y;
        }
    }

    private IEnumerator Fade(float to)
    {
        float from = _fade, t = 0f;
        while (t < caughtFadeTime)
        {
            t += Time.deltaTime;
            _fade = Mathf.Lerp(from, to, t / caughtFadeTime);
            yield return null;
        }
        _fade = to;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void Log(string message)
    {
        if (logStateChanges)
            Debug.Log($"[Stalker] {message}", this);
    }

    // ============================================================
    // RUNTIME NAVMESH
    // ============================================================
    private void BuildRuntimeNavMesh()
    {
        if (_runtimeNavMesh.valid)
            NavMesh.RemoveNavMeshData(_runtimeNavMesh);

        // Bounds of everything solid in the scene.
        var bounds = new Bounds(transform.position, Vector3.one);
        foreach (Collider c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            bounds.Encapsulate(c.bounds);
        bounds.Expand(2f);

        // Ignore the dog and every stalker (they move).
        var markups = new List<NavMeshBuildMarkup>();
        markups.Add(new NavMeshBuildMarkup { root = transform, overrideIgnore = true, ignoreFromBuild = true, applyToChildren = true });
        if (target != null)
            markups.Add(new NavMeshBuildMarkup { root = target.transform, overrideIgnore = true, ignoreFromBuild = true, applyToChildren = true });
        foreach (Stalker other in FindObjectsByType<Stalker>(FindObjectsSortMode.None))
            markups.Add(new NavMeshBuildMarkup { root = other.transform, overrideIgnore = true, ignoreFromBuild = true, applyToChildren = true });

        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);

        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(_agent.agentTypeID);
        settings.agentRadius = navMeshAgentRadius;
        settings.agentClimb = navMeshStepHeight;
        settings.agentHeight = 2f;
        settings.agentSlope = 40f;

        float started = Time.realtimeSinceStartup;
        NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        _runtimeNavMesh = NavMesh.AddNavMeshData(data);
        Debug.Log($"[Stalker] Built a runtime NavMesh from {sources.Count} colliders in {(Time.realtimeSinceStartup - started) * 1000f:F0} ms.", this);
    }

    private void OnDestroy()
    {
        if (target != null)
            target.OnLand -= OnDogLanded;
        if (_runtimeNavMesh.valid)
            NavMesh.RemoveNavMeshData(_runtimeNavMesh);
    }

    // ============================================================
    // DEBUG DRAWING
    // ============================================================
    /// <summary>Switches difficulty at runtime. Speeds take effect on the next state change.</summary>
    public void ApplyProfile(StalkerProfile newProfile)
    {
        profile = newProfile;
        if (profile != null)
            profile.ApplyTo(this);
    }

#if UNITY_EDITOR
    [ContextMenu("Save Settings To New Profile")]
    private void SaveSettingsToNewProfile()
    {
        const string folder = "Assets/Enemies/Profiles";
        if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
            UnityEditor.AssetDatabase.CreateFolder("Assets/Enemies", "Profiles");
        var asset = ScriptableObject.CreateInstance<StalkerProfile>();
        asset.CopyFrom(this);
        string path = UnityEditor.AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + "_Profile.asset");
        UnityEditor.AssetDatabase.CreateAsset(asset, path);
        UnityEditor.AssetDatabase.SaveAssets();
        UnityEditor.EditorGUIUtility.PingObject(asset);
        Debug.Log("[Stalker] Saved settings to " + path, asset);
    }
#endif

    private void OnGUI()
    {
        if (_fade > 0f)
        {
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        if (!showStatusLabel || Camera.main == null)
            return;

        Vector3 screen = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 2.4f);
        if (screen.z <= 0f)
            return;

        string text = IsAsleep ? (IsStirring ? "STIRRING" : "ASLEEP") : _waking ? "WAKING" : CurrentState.ToString().ToUpper();
        if (IsAsleep && useNoiseMeter && Disturbance > 0.01f)
            text += $" ({Disturbance * 100f:F0}%)";
        if (CurrentState != State.Chase && _awareness > 0.01f)
            text += $" ({_awareness * 100f:F0}%)";

        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.normal.textColor = CurrentState == State.Chase ? Color.red : CurrentState == State.Patrol ? Color.white : Color.yellow;
        GUI.Label(new Rect(screen.x - 80f, Screen.height - screen.y - 12f, 160f, 24f), text, style);
    }

    /// <summary>Sleepers with the noise meter: a ground ring at Disturbance Radius (always shown, so the level can be
    /// laid out around it), and the touch radius. In Play mode the ring turns from blue to red as the meter fills.</summary>
    private void OnDrawGizmos()
    {
        if (!startAsleep || !useNoiseMeter || (Application.isPlaying && !IsAsleep))
            return;
        float m = Application.isPlaying ? Disturbance : 0f;
        Gizmos.color = Color.Lerp(new Color(0.4f, 0.75f, 1f, 0.9f), new Color(1f, 0.25f, 0.2f, 1f), m);
        DrawGroundCircle(transform.position, disturbanceRadius);
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.9f);
        DrawGroundCircle(transform.position, wakeTouchDistance);
    }

    private static void DrawGroundCircle(Vector3 center, float radius)
    {
        const int segments = 48;
        Vector3 up = Vector3.up * 0.05f, prev = center + up + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 p = center + up + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
        Vector3 left = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward * viewDistance;
        Vector3 right = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward * viewDistance;
        Gizmos.DrawLine(eye, eye + left);
        Gizmos.DrawLine(eye, eye + right);
        Gizmos.DrawWireSphere(transform.position, closeSenseRadius);

        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, hearRunRadius);

        if (Application.isPlaying)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(LastKnownPosition + Vector3.up * 0.1f, 0.25f);
        }
    }
}
