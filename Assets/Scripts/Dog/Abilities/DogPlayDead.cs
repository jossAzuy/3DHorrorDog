using UnityEngine;

/// <summary>
/// Play dead: the dog drops with the pack's death animation and lies still, breathing softly, until the player gets up.
/// No moving, jumping, sitting, barking, sniffing, hiding, escaping, dragging, crouching or tail wag meanwhile.
/// Enemies can read IsPlayingDead / TimePlayingDead and the events to decide whether they are fooled (not used yet).
/// The real death (DogController.Die) is separate: IsDead stays false while playing dead.
/// </summary>
public class DogPlayDead : MonoBehaviour
{
    // ============================================================
    // SETTINGS
    // ============================================================
    [Header("Input")]
    [Tooltip("Key to play dead, and to get up again.")]
    public KeyCode playDeadKey = KeyCode.G;

    [Tooltip("Pressing W (forward) also gets the dog up.")]
    public bool getUpWithMoveInput = true;

    [Tooltip("Seconds before the dog can get up (lets the fall animation play).")]
    public float minDuration = 1f;

    [Tooltip("Seconds the dog stays locked while getting up.")]
    public float getUpTime = 0.5f;

    [Header("Breathing")]
    [Tooltip("Soft breathing while lying (the chest rises and falls).")]
    public bool breathe = true;

    [Tooltip("Seconds after dropping before the breathing starts (when the fall animation has settled).")]
    public float breathDelay = 1.6f;

    [Tooltip("Breaths per second (0.35 = about 21 per minute, shallow and slow).")]
    public float breathRate = 0.35f;

    [Tooltip("How far the chest rises (meters).")]
    public float breathDepth = 0.012f;

    [Tooltip("Random variation in rhythm and depth (0 = metronome).")]
    [Range(0f, 1f)]
    public float breathVariation = 0.3f;

    [Tooltip("Seconds to fade the breathing in.")]
    public float breathFadeIn = 1f;

    [Header("Debug")]
    public bool showDebugInfo = false;

    // ============================================================
    // STATE / EVENTS
    // ============================================================
    public bool IsPlayingDead { get; private set; }

    /// <summary>Seconds since the dog dropped (0 when not playing dead).</summary>
    public float TimePlayingDead => IsPlayingDead ? Time.time - _startTime : 0f;

    /// <summary>How many times the dog has dropped: tells enemies one play-dead from the next.</summary>
    public int DropCount { get; private set; }

    /// <summary>The breathing amount right now (0..1), e.g. for a close enemy to notice.</summary>
    public float BreathAmount { get; private set; }

    public event System.Action OnPlayDeadStart;
    public event System.Action OnPlayDeadEnd;

    private static readonly int DeathHash = Animator.StringToHash("Death_b");

    private DogController _dog;
    private Animator _animator;
    private DogHiding _hiding;
    private DogEscape _escape;
    private DogDrag _drag;
    private DogBark _bark;
    private DogSmell _smell;
    private Transform _chest, _chestEnd;
    private float _startTime;
    private float _getUpUntil;
    private bool _getUpLock;
    private float _breathPhase;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _animator = _dog != null && _dog.animator != null ? _dog.animator : GetComponentInChildren<Animator>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();
        _drag = GetComponent<DogDrag>();
        _bark = GetComponent<DogBark>();
        _smell = GetComponent<DogSmell>();

        // Mid torso: spine_C0_2 is moved up and spine_C0_4 back down, so only the ribs bulge
        // (neck, head and front legs, under spine_C0_4, stay put).
        _chest = FindBone("spine_C0_2_joint");
        _chestEnd = FindBone("spine_C0_4_joint");
    }

    private void OnDisable()
    {
        if (IsPlayingDead)
            GetUp(true);
    }

    private void Update()
    {
        if (_dog == null)
            return;

        // The real death takes over.
        if (IsPlayingDead && _dog.IsDead)
        {
            IsPlayingDead = false;
            _dog.IsPlayingDead = false;
            OnPlayDeadEnd?.Invoke();
            return;
        }

        if (!IsPlayingDead)
        {
            if (_getUpLock)
            {
                if (Time.time < _getUpUntil)
                    return;
                _getUpLock = false;
                _dog.ExternalMovementLock = false;
            }
            if (Input.GetKeyDown(playDeadKey) && CanPlayDead())
                Drop();
            return;
        }

        if (TimePlayingDead >= minDuration)
        {
            bool move = getUpWithMoveInput && Input.GetAxisRaw("Vertical") > 0.1f; // W (S is disabled)
            if (Input.GetKeyDown(playDeadKey) || move)
                GetUp(false);
        }

        // Breathing rhythm (slow Perlin drift so it isn't a metronome).
        float t = TimePlayingDead;
        float drift = 1f + (Mathf.PerlinNoise(t * 0.3f, 7.1f) - 0.5f) * 2f * breathVariation;
        _breathPhase += Time.deltaTime * breathRate * drift * Mathf.PI * 2f;
        float fade = breathe ? Mathf.Clamp01((t - breathDelay) / Mathf.Max(0.01f, breathFadeIn)) : 0f;
        BreathAmount = fade * (0.5f - 0.5f * Mathf.Cos(_breathPhase));
    }

    public bool CanPlayDead()
    {
        if (!enabled || _dog == null || !_dog.enabled)
            return false;
        if (_dog.IsDead || _dog.IsSitting || _dog.IsSleeping || !_dog.IsGrounded || _dog.ActionsBlocked)
            return false;
        if (_hiding != null && (_hiding.IsHidden || _hiding.IsTransitioning))
            return false;
        if (_escape != null && _escape.IsEscaping)
            return false;
        if (_drag != null && _drag.IsDragging)
            return false;
        if (_bark != null && _bark.IsBarking)
            return false;
        if (_smell != null && _smell.IsSniffing)
            return false;
        return true;
    }

    /// <summary>Drops and plays dead (also from scripts).</summary>
    public void Drop()
    {
        if (IsPlayingDead)
            return;

        IsPlayingDead = true;
        _dog.IsPlayingDead = true;
        _startTime = Time.time;
        DropCount++;
        _breathPhase = 0f;
        BreathAmount = 0f;
        if (_animator != null)
            _animator.SetBool(DeathHash, true);
        OnPlayDeadStart?.Invoke();
    }

    /// <summary>Gets up (also from scripts). immediate = no get-up lock.</summary>
    public void GetUp(bool immediate)
    {
        if (!IsPlayingDead)
            return;

        IsPlayingDead = false;
        _dog.IsPlayingDead = false;
        BreathAmount = 0f;
        if (_animator != null && !_dog.IsDead)
            _animator.SetBool(DeathHash, false);

        // Short lock while the stand-up blend plays, so the dog doesn't slide away lying down.
        if (!immediate && getUpTime > 0f)
        {
            _getUpUntil = Time.time + getUpTime;
            _getUpLock = true;
            _dog.ExternalMovementLock = true;
        }
        OnPlayDeadEnd?.Invoke();
    }

    // ============================================================
    // BREATHING (after the Animator)
    // ============================================================
    private void LateUpdate()
    {
        if (!IsPlayingDead || BreathAmount <= 0f || _chest == null || _chestEnd == null)
            return;

        // World up = away from the ground, whichever side the dog lies on.
        Vector3 lift = Vector3.up * (breathDepth * BreathAmount *
                       (1f + (Mathf.PerlinNoise(TimePlayingDead * 0.2f, 3.3f) - 0.5f) * breathVariation));
        _chest.position += lift;
        _chestEnd.position -= lift;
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

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;
        GUI.Label(new Rect(10f, Screen.height - 70f, 500f, 40f),
                  $"Play dead: {IsPlayingDead}  time {TimePlayingDead:0.0}s  breath {BreathAmount:0.00}");
    }
}
