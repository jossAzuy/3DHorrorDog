using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The dog's sense of smell. Hold the sniff key (right mouse by default):
/// - "Smell vision": the world dims and loses its color (a URP Volume made at runtime), with a dark vignette.
/// - Scent trails (<see cref="ScentTrail"/>) show up as glowing wisps near the dog, drifting toward their source,
///   and a plume rises from each source, visible from far away.
/// - Enemy scent: where each Stalker walked in the last seconds shows as red wisps (older = fainter), drifting the
///   way it went.
/// - The dog walks slowly and can't run while sniffing.
/// Reaching the source of a trail "finds" it (a short message on screen, <see cref="ScentTrail.OnAnyFound"/>).
/// Put it on the Dog. Everything it needs (particles, material, sound) is made at runtime.
/// </summary>
[RequireComponent(typeof(DogController))]
[DefaultExecutionOrder(55)] // LateUpdate (sniff pose) after the Animator, slope tilt and crouch pose
public class DogSmell : MonoBehaviour
{
    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Key that makes the dog sniff (Mouse1 = right mouse button).")]
    public KeyCode sniffKey = KeyCode.Mouse1;

    [Tooltip("On: sniff while the key is held. Off: press once to start, again to stop.")]
    public bool holdToSniff = true;

    [Tooltip("The dog can sniff while hidden (e.g. smell where the enemy walked from under a car).")]
    public bool canSniffWhileHidden = true;

    // ============================================================
    // MOVEMENT
    // ============================================================
    [Header("MOVEMENT")]
    [Tooltip("Speed multiplier while sniffing (the nose is on the ground).")]
    [Range(0f, 1f)]
    public float sniffSpeedMultiplier = 0.55f;

    [Tooltip("The dog can't run while sniffing.")]
    public bool noRunWhileSniffing = true;

    [Tooltip("While sniffing, no other mechanic can start (bark, hide, escape, grab, crouch, play dead, listen, sit, " +
             "sleep, dig and other actions) and the dog can't jump: only walking. What it was already doing can still " +
             "be ended (e.g. leaving a hiding spot).")]
    public bool exclusiveWhileSniffing = true;

    // ============================================================
    // SNIFF POSE
    // ============================================================
    [Header("SNIFF POSE")]
    [Tooltip("The dog lowers its head toward the ground while sniffing (the neck bones are bent after the animation; " +
             "the pack has no sniff clip).")]
    public bool sniffPose = true;

    [Tooltip("Height (m) above the ground the jaw is brought down to (the nose tip is a bit lower). The neck pivots " +
             "at its base by whatever angle reaches it each frame, so it follows slopes and the walk's bob.")]
    public float noseHeight = 0.1f;

    [Tooltip("Most the neck may pivot down at its base, in degrees.")]
    [Range(0f, 110f)]
    public float maxHeadDownAngle = 50f;

    [Tooltip("Gentle extra curve of each upper neck bone, in degrees (a natural arch instead of a stiff stick).")]
    [Range(0f, 20f)]
    public float neckCurve = 4f;

    [Tooltip("Extra bend of the head itself, in degrees: positive = nose further down, negative = head tipped back up " +
             "(snout points forward-down instead of curling toward the chest).")]
    [Range(-45f, 45f)]
    public float headTipAngle = -25f;

    [Tooltip("Quick small nods with each sniff sound (degrees). 0 = off.")]
    [Range(0f, 10f)]
    public float sniffNod = 3f;

    [Tooltip("Nods per second during a sniff.")]
    public float sniffNodRate = 7f;

    [Tooltip("Slow side-to-side searching of the head (degrees). 0 = off.")]
    [Range(0f, 30f)]
    public float searchSway = 10f;

    [Tooltip("Speed of the searching sway.")]
    public float searchSwaySpeed = 0.6f;

    [Tooltip("Seconds to lower / raise the head.")]
    public float poseBlendTime = 0.3f;

    [Tooltip("The whole body takes a tracking posture too: chest dipped forward and down (front legs bend, paws stay " +
             "planted by leg IK), tail held low and straight back, the body turning a little with the head's search. " +
             "Off while crouching/crawling (already low).")]
    public bool bodyPose = true;

    [Tooltip("Body pitch nose-down around the hips, in degrees (lowers the chest).")]
    [Range(0f, 25f)]
    public float bodyPitch = 6f;

    [Tooltip("The whole body lowers this much (m): a slightly crouched, careful stance.")]
    [Range(0f, 0.15f)]
    public float bodyDrop = 0.02f;

    [Tooltip("How much of the head's side-to-side search the chest follows (0 = none, 1 = as much as the head).")]
    [Range(0f, 1f)]
    public float bodyFollowsSway = 0.35f;

    [Tooltip("Tail lowered by this much in total, in degrees (held low and straight back, focused).")]
    [Range(0f, 60f)]
    public float tailDownAngle = 22f;

    // ============================================================
    // RANGE
    // ============================================================
    [Header("RANGE")]
    [Tooltip("Trails and enemy scent show within this distance of the dog (m).")]
    public float smellRadius = 16f;

    [Tooltip("Source plumes show within this distance (m). Lets the player find a trail from far away.")]
    public float plumeRadius = 45f;

    [Tooltip("Seconds to blend smell vision in/out.")]
    public float blendTime = 0.35f;

    // ============================================================
    // ENEMY SCENT
    // ============================================================
    [Header("ENEMY SCENT")]
    [Tooltip("Show where stalkers walked recently.")]
    public bool enemyScent = true;

    [Tooltip("How many seconds an enemy's scent stays.")]
    public float enemyScentDuration = 25f;

    public Color enemyScentColor = new Color(1f, 0.15f, 0.1f);

    // ============================================================
    // SMELL VISION
    // ============================================================
    [Header("SMELL VISION (post-processing)")]
    [Tooltip("Color saturation while sniffing (-100 = black and white).")]
    [Range(-100f, 0f)]
    public float saturation = -65f;

    [Tooltip("Brightness change while sniffing (stops). Darker = the wisps stand out more.")]
    [Range(-3f, 1f)]
    public float exposure = -0.6f;

    [Tooltip("Tint while sniffing.")]
    public Color tint = new Color(0.78f, 0.86f, 1f);

    [Range(0f, 1f)]
    public float vignette = 0.45f;

    // ============================================================
    // WISPS
    // ============================================================
    [Header("WISPS")]
    [Tooltip("Wisps per meter of trail per second (scaled by each trail's strength).")]
    public float wispDensity = 4f;

    [Tooltip("Wisp size range (m).")]
    public Vector2 wispSize = new Vector2(0.07f, 0.16f);

    [Tooltip("Wisp lifetime range (s). They also linger this long after the dog stops sniffing.")]
    public Vector2 wispLifetime = new Vector2(1.2f, 2f);

    [Tooltip("Height of the wisps above the ground (m): around the dog's nose.")]
    public Vector2 wispHeight = new Vector2(0.12f, 0.6f);

    [Tooltip("How fast wisps drift toward the source (m/s).")]
    public float driftSpeed = 0.35f;

    [Tooltip("Glow strength (HDR, values above 1 bloom).")]
    public float glow = 1.6f;

    // ============================================================
    // FEEDBACK
    // ============================================================
    [Header("FEEDBACK")]
    [Tooltip("Message on screen when the dog finds a scent source.")]
    public bool showFoundMessage = true;

    [Tooltip("Sniffing sound. Empty = a sniff sound is generated at runtime.")]
    public AudioClip sniffClip;

    [Range(0f, 1f)]
    public float sniffVolume = 0.5f;

    [Tooltip("Seconds between sniffs while the key is held.")]
    public float sniffInterval = 1.1f;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public bool IsSniffing { get; private set; }

    /// <summary>0..1, blends in and out with smell vision.</summary>
    public float SniffAmount { get; private set; }

    public event System.Action OnSniffStart;
    public event System.Action OnSniffEnd;

    /// <summary>0..1, how far the head is down (sniff pose).</summary>
    public float PoseAmount { get; private set; }

    /// <summary>Tests: sniff without the key (like holding it).</summary>
    public bool ScriptedSniff { get; set; }

    // ============================================================
    // INTERNAL
    // ============================================================
    private DogController _dog;
    private DogHiding _hiding;
    private DogListen _listen;
    private DogEscape _escape;
    private AudioSource _audio;
    private float _nextSniffSound;
    private float _lastSniffSound = -100f;
    private bool _toggled;
    private DogDrag _drag;
    private Transform[] _neckBones = new Transform[0];
    private Transform _headBone;
    private Transform _jawBone;
    private Transform _hipBone;
    private Transform[] _tailBones = new Transform[0];
    private DogCrouch _crouch;
    private struct Leg { public Transform upper, lower, end; public Vector3 endTarget; public Quaternion endRotation; }
    private Leg[] _legs = new Leg[0];
    private float _smoothedAngle = -1f;

    // One particle system per scent color: the color lives in the material, boosted so it survives
    // the desaturation of smell vision (vertex colors can't go above 1).
    private class WispSystem
    {
        public ParticleSystem system;
        public Material material;
        public Color color;
    }

    private readonly Dictionary<Color, WispSystem> _wispSystems = new Dictionary<Color, WispSystem>();
    private Texture2D _wispTexture;

    private Volume _volume;
    private VolumeProfile _profile;
    private ColorAdjustments _colorAdjustments;
    private Vignette _vignette;

    private struct ScentMark
    {
        public Vector3 position;
        public float time;
    }

    private readonly Dictionary<Stalker, List<ScentMark>> _enemyMarks = new Dictionary<Stalker, List<ScentMark>>();
    private const float EnemyMarkSpacing = 0.5f;

    private string _message;
    private float _messageTime = -999f;
    private const float MessageDuration = 3f;
    private GUIStyle _messageStyle;

    private static AudioClip _generatedClip;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _hiding = GetComponent<DogHiding>();
        _listen = GetComponent<DogListen>();
        _escape = GetComponent<DogEscape>();
        _drag = GetComponent<DogDrag>();
        _crouch = GetComponent<DogCrouch>();
        FindHeadBones();

        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;
        GameAudio.Route(_audio, AudioCategory.Player);

        if (sniffClip == null)
            sniffClip = GetGeneratedClip();

        CreateWispTexture();
        CreateVision();
    }

    private void OnEnable()
    {
        ScentTrail.OnAnyFound += HandleFound;
    }

    private void OnDisable()
    {
        ScentTrail.OnAnyFound -= HandleFound;
        _toggled = false;
        ApplySniffing(false);
        SniffAmount = 0f;
        if (_volume != null)
            _volume.weight = 0f;
    }

    private void OnDestroy()
    {
        foreach (WispSystem w in _wispSystems.Values)
        {
            if (w.system != null) Destroy(w.system.gameObject);
            if (w.material != null) Destroy(w.material);
        }
        if (_volume != null) Destroy(_volume.gameObject);
        if (_wispTexture != null) Destroy(_wispTexture);
        if (_profile != null) Destroy(_profile);
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        UpdateInput();

        SniffAmount = Mathf.MoveTowards(SniffAmount, IsSniffing ? 1f : 0f, dt / Mathf.Max(0.01f, blendTime));
        _volume.weight = SniffAmount;

        RecordEnemyScent();
        CheckSources();

        if (_dog != null)
        {
            if (IsSniffing)
                _dog.SetMoveModifier(this, sniffSpeedMultiplier, noRunWhileSniffing, exclusiveWhileSniffing);
            _dog.BlockActions(this, IsSniffing && exclusiveWhileSniffing);
        }

        if (IsSniffing)
        {
            EmitTrails(dt);
            if (enemyScent)
                EmitEnemyScent(dt);
            PlaySniffSound();
        }
    }

    // ============================================================
    // INPUT
    // ============================================================
    private void UpdateInput()
    {
        bool allowed = CanSniff();

        bool wants;
        if (holdToSniff)
        {
            wants = Input.GetKey(sniffKey) || ScriptedSniff;
        }
        else
        {
            if (Input.GetKeyDown(sniffKey))
                _toggled = !_toggled;
            wants = _toggled;
        }

        if (!allowed)
            _toggled = false;

        ApplySniffing(wants && allowed);
    }

    public bool CanSniff()
    {
        if (_dog != null && (_dog.IsDead || _dog.IsPlayingDead))
            return false;
        if (_escape != null && _escape.IsEscaping)
            return false;
        if (_hiding != null && (_hiding.IsTransitioning || (_hiding.IsHidden && !canSniffWhileHidden)))
            return false;
        if (_listen != null && _listen.enabled && _listen.IsListening)
            return false; // one sense at a time
        return true;
    }

    /// <summary>
    /// Starts or stops sniffing from another script. With Hold To Sniff on, the key still decides on the
    /// next frame; with it off, this acts like pressing the key.
    /// </summary>
    public void SetSniffing(bool value)
    {
        _toggled = value;
        ApplySniffing(value && CanSniff());
    }

    private void ApplySniffing(bool value)
    {
        if (IsSniffing == value)
            return;

        IsSniffing = value;

        if (_dog != null)
        {
            // Stacks with other modifiers (drag, crouch) instead of overwriting them.
            if (value)
                _dog.SetMoveModifier(this, sniffSpeedMultiplier, noRunWhileSniffing, exclusiveWhileSniffing);
            else
                _dog.ClearMoveModifier(this);
            _dog.BlockActions(this, value && exclusiveWhileSniffing);
        }

        if (value)
        {
            _nextSniffSound = 0f;
            OnSniffStart?.Invoke();
        }
        else
        {
            OnSniffEnd?.Invoke();
        }
    }

    // ============================================================
    // SNIFF POSE
    // ============================================================
    private void FindHeadBones()
    {
        var neck = new List<Transform>();
        for (int i = 0; i < 4; i++)
        {
            Transform b = FindBone(transform, "neck_C0_" + i + "_joint");
            if (b != null) neck.Add(b);
        }
        _neckBones = neck.ToArray();
        _headBone = FindBone(transform, "neck_C0_head_joint");
        _jawBone = FindBone(transform, "jaw_C0_0_joint");
        _hipBone = FindBone(transform, "spine_C0_hip_joint");
        var tail = new List<Transform>();
        for (int i = 0; i < 8; i++)
        {
            Transform b = FindBone(transform, "tail_C0_" + i + "_joint");
            if (b == null) break;
            tail.Add(b);
        }
        _tailBones = tail.ToArray();
        var legs = new List<Leg>();
        foreach (string chain in new[] { "frontLeg_L0", "frontLeg_R0", "backLeg_L0", "backLeg_R0" })
        {
            Transform a = FindBone(transform, chain + "_0_joint"), b = FindBone(transform, chain + "_1_joint"),
                      c = FindBone(transform, chain + "_2_joint");
            if (a != null && b != null && c != null)
                legs.Add(new Leg { upper = a, lower = b, end = c });
        }
        _legs = legs.ToArray();
    }

    private static Transform FindBone(Transform root, string name)
    {
        if (root.name == name)
            return root;
        foreach (Transform child in root)
        {
            Transform found = FindBone(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    // After the Animator (and slope tilt / crouch): bend the neck down, tip the head, nod with each sniff.
    private void LateUpdate()
    {
        bool posed = sniffPose && IsSniffing
                     && !(_drag != null && _drag.IsDragging)              // dragging bends the neck its own way
                     && !(_hiding != null && (_hiding.IsHidden || _hiding.IsTransitioning))
                     && !(_escape != null && _escape.IsEscaping)
                     && !(_dog != null && (_dog.IsDead || _dog.IsPlayingDead));
        float target = posed ? 1f : 0f;
        PoseAmount = Mathf.MoveTowards(PoseAmount, target, Time.deltaTime / Mathf.Max(0.01f, poseBlendTime));
        if (PoseAmount <= 0f || _neckBones.Length == 0)
        {
            _smoothedAngle = -1f;
            return;
        }

        float w = PoseAmount * PoseAmount * (3f - 2f * PoseAmount); // smooth
        float t = Time.time;

        // A few quick nods right after each sniff sound (the generated clip is three sniffs in ~0.4 s).
        float since = t - _lastSniffSound;
        float nod = 0f;
        if (sniffNod > 0f && since >= 0f && since < 0.45f)
            nod = sniffNod * Mathf.Max(0f, Mathf.Sin(since * sniffNodRate * 2f * Mathf.PI)) * (1f - since / 0.45f);

        float sway = searchSway > 0f ? (Mathf.PerlinNoise(t * searchSwaySpeed, 3.7f) * 2f - 1f) * searchSway : 0f;

        Vector3 right = transform.right, up = transform.up;

        // 0) Body: chest dips forward-down around the hips, follows the search a little; paws stay planted (IK).
        if (bodyPose && _hipBone != null && _legs.Length == 4 && !(_crouch != null && _crouch.IsCrouching))
        {
            for (int i = 0; i < _legs.Length; i++)
            {
                _legs[i].endTarget = _legs[i].end.position;
                _legs[i].endRotation = _legs[i].end.rotation;
            }
            Quaternion body = Quaternion.AngleAxis(sway * bodyFollowsSway * w, up) * Quaternion.AngleAxis(bodyPitch * w, right);
            _hipBone.rotation = body * _hipBone.rotation;
            _hipBone.position += Vector3.down * (bodyDrop * w);
            foreach (Leg leg in _legs)
            {
                DogCrouch.SolveTwoBone(leg.upper, leg.lower, leg.end, leg.endTarget);
                leg.end.rotation = leg.endRotation;
            }
            // The hip pitch tipped the tail up: bring it down past that, low and straight back.
            if (_tailBones.Length > 0)
            {
                Quaternion down = Quaternion.AngleAxis(-(tailDownAngle + bodyPitch) * w / _tailBones.Length, right);
                foreach (Transform bone in _tailBones)
                    bone.rotation = down * bone.rotation;
            }
        }

        // 1) Gentle arch on the upper neck bones, head tipped down.
        for (int i = 1; i < _neckBones.Length; i++)
            _neckBones[i].rotation = Quaternion.AngleAxis(neckCurve * w, right) * _neckBones[i].rotation;
        if (_headBone != null && headTipAngle != 0f)
            _headBone.rotation = Quaternion.AngleAxis(headTipAngle * w, right) * _headBone.rotation;

        // 2) Pivot the whole neck at its base by the angle that brings the jaw to noseHeight above the ground.
        Transform neckBase = _neckBones[0];
        Transform tip = _jawBone != null ? _jawBone : (_headBone != null ? _headBone : _neckBones[_neckBones.Length - 1]);
        Vector3 pivot = neckBase.position;
        Vector3 v = tip.position - pivot;
        v -= right * Vector3.Dot(v, right);                 // in the dog's side plane
        Vector3 fwdFlat = Vector3.Cross(right, up);          // forward
        float f = Vector3.Dot(v, fwdFlat), u = Vector3.Dot(v, up);
        float groundY = tip.position.y - 1f;
        if (Physics.Raycast(tip.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 2f, ~0, QueryTriggerInteraction.Ignore))
            groundY = hit.point.y;
        float wantedU = (groundY + noseHeight) - pivot.y;   // jaw height wanted, relative to the pivot
        // Rotating nose-down by a: u' = u cos a - f sin a = R cos(a + phi)
        float r = Mathf.Sqrt(f * f + u * u);
        float phi = Mathf.Atan2(f, u);
        float angle = r > 0.001f ? Mathf.Acos(Mathf.Clamp(wantedU / r, -1f, 1f)) - phi : 0f;
        angle = Mathf.Clamp(angle * Mathf.Rad2Deg, 0f, maxHeadDownAngle);
        _smoothedAngle = _smoothedAngle < 0f ? angle : Mathf.Lerp(_smoothedAngle, angle, 1f - Mathf.Exp(-12f * Time.deltaTime));

        Quaternion bend = Quaternion.AngleAxis((_smoothedAngle + nod) * w, right);
        Quaternion turn = Quaternion.AngleAxis(sway * w, up);
        neckBase.rotation = turn * bend * neckBase.rotation;
    }

    // ============================================================
    // SCENT TRAILS
    // ============================================================
    private void EmitTrails(float dt)
    {
        Vector3 dog = transform.position;

        foreach (ScentTrail trail in ScentTrail.All)
        {
            if (trail.requireDiscovery && !trail.Discovered && !(trail.Found && trail.hideWhenFound) && trail.Samples.Count > 0)
            {
                // Hidden trail: sniffing at its start picks it up; nearby, a faint puff marks the start.
                float toStart = FlatDistance(trail.StartPosition, dog);
                if (toStart <= trail.discoverRadius)
                {
                    trail.Discover();
                    if (showFoundMessage)
                    {
                        _message = "Picked up a scent: " + trail.scentName;
                        _messageTime = Time.time;
                    }
                }
                else
                {
                    if (trail.showStartHint && toStart <= smellRadius && Random.value < 3f * dt)
                        EmitWisp(trail.StartPosition + Flat(Random.insideUnitCircle * 0.4f), Vector3.up * 0.25f, trail.color,
                                 Mathf.Lerp(0.35f, 0.8f, 1f - toStart / smellRadius), 1f);
                    continue;
                }
            }

            if (!trail.IsVisible || trail.Samples.Count == 0)
                continue;

            IReadOnlyList<Vector3> samples = trail.Samples;
            IReadOnlyList<Vector3> dirs = trail.Directions;
            float chance = wispDensity * ScentTrail.SampleSpacing * trail.strength * dt;

            for (int i = 0; i < samples.Count; i++)
            {
                float distance = FlatDistance(samples[i], dog);
                if (distance > smellRadius)
                    continue;

                float closeness = 1f - distance / smellRadius;
                if (Random.value > chance * Mathf.Lerp(0.5f, 1f, closeness))
                    continue;

                Vector3 drift = trail.showDirection ? dirs[i] * driftSpeed : Vector3.zero;
                EmitWisp(samples[i], drift, trail.color, Mathf.Lerp(0.25f, 1f, closeness), 1f);
            }

            if (trail.showSourcePlume && FlatDistance(trail.SourcePosition, dog) <= plumeRadius)
                EmitPlume(trail.SourcePosition, trail.color, dt);
        }
    }

    private void EmitPlume(Vector3 source, Color color, float dt)
    {
        int count = RandomCount(14f * dt);
        for (int i = 0; i < count; i++)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = source + Flat(Random.insideUnitCircle * 0.25f) + Vector3.up * Random.Range(0f, 0.3f),
                velocity = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(0.6f, 1f), Random.Range(-0.05f, 0.05f)),
                startColor = new Color(1f, 1f, 1f, 0.7f),
                startSize = Random.Range(0.3f, 0.5f),
                startLifetime = Random.Range(2.2f, 3f)
            };
            GetWispSystem(color).Emit(p, 1);
        }
    }

    private void CheckSources()
    {
        Vector3 dog = transform.position;
        foreach (ScentTrail trail in ScentTrail.All)
        {
            if (!trail.Found && trail.findRadius > 0f && trail.Samples.Count > 0
                && Vector3.Distance(trail.SourcePosition, dog) <= trail.findRadius)
            {
                trail.MarkFound();
            }
        }
    }

    private void HandleFound(ScentTrail trail)
    {
        if (!showFoundMessage)
            return;

        _message = "Found: " + trail.scentName;
        _messageTime = Time.time;
    }

    // ============================================================
    // ENEMY SCENT
    // ============================================================
    private void RecordEnemyScent()
    {
        float now = Time.time;

        foreach (Stalker stalker in Stalker.All)
        {
            if (!_enemyMarks.TryGetValue(stalker, out List<ScentMark> marks))
            {
                marks = new List<ScentMark>();
                _enemyMarks[stalker] = marks;
            }

            Vector3 position = stalker.transform.position;
            if (marks.Count == 0 || FlatDistance(marks[marks.Count - 1].position, position) >= EnemyMarkSpacing)
                marks.Add(new ScentMark { position = position, time = now });
        }

        foreach (List<ScentMark> marks in _enemyMarks.Values)
        {
            int old = 0;
            while (old < marks.Count && now - marks[old].time > enemyScentDuration)
                old++;
            if (old > 0)
                marks.RemoveRange(0, old);
        }
    }

    private void EmitEnemyScent(float dt)
    {
        Vector3 dog = transform.position;
        float now = Time.time;
        float chance = wispDensity * EnemyMarkSpacing * dt;

        foreach (List<ScentMark> marks in _enemyMarks.Values)
        {
            for (int i = 0; i < marks.Count; i++)
            {
                float distance = FlatDistance(marks[i].position, dog);
                if (distance > smellRadius)
                    continue;

                float freshness = 1f - (now - marks[i].time) / enemyScentDuration;
                float closeness = 1f - distance / smellRadius;
                if (Random.value > chance * Mathf.Lerp(0.3f, 1f, freshness))
                    continue;

                // Drift the way the enemy went (toward the newer mark).
                Vector3 next = i + 1 < marks.Count ? marks[i + 1].position : marks[i].position;
                Vector3 drift = Flat(next - marks[i].position).normalized * driftSpeed;

                EmitWisp(marks[i].position, drift, enemyScentColor, Mathf.Lerp(0.25f, 1f, closeness) * freshness, 1.2f);
            }
        }
    }

    // ============================================================
    // WISPS
    // ============================================================
    private void EmitWisp(Vector3 groundPoint, Vector3 drift, Color color, float alpha, float sizeScale)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = groundPoint + Flat(Random.insideUnitCircle * 0.2f) + Vector3.up * Random.Range(wispHeight.x, wispHeight.y),
            velocity = drift + new Vector3(0f, Random.Range(0.02f, 0.08f), 0f),
            startColor = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)),
            startSize = Random.Range(wispSize.x, wispSize.y) * sizeScale,
            startLifetime = Random.Range(wispLifetime.x, wispLifetime.y)
        };
        GetWispSystem(color).Emit(p, 1);
    }

    private ParticleSystem GetWispSystem(Color color)
    {
        color.a = 1f;
        if (_wispSystems.TryGetValue(color, out WispSystem existing))
            return existing.system;

        // Not a child of the dog: DogHiding hides every renderer under the dog.
        var go = new GameObject("ScentWisps (DogSmell)");
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 4000;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;

        // Fade in, hold, fade out.
        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = system.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0.7f)));

        // Gentle wobble, like scent carried by air.
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.15f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.3f;

        var wisp = new WispSystem { system = system, color = color, material = CreateWispMaterial() };
        ApplyWispColor(wisp);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.material = wisp.material;

        system.Play();
        _wispSystems[color] = wisp;
        return system;
    }

    /// <summary>
    /// Sets the material color: pushed away from gray by as much as smell vision desaturates, so the scent
    /// keeps its color on screen, then multiplied by Glow.
    /// </summary>
    private void ApplyWispColor(WispSystem wisp)
    {
        if (wisp.material == null || !wisp.material.HasProperty("_BaseColor"))
            return;

        Color c = wisp.color;
        float gray = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
        float boost = 1f / Mathf.Max(0.25f, 1f + saturation / 100f);
        var boosted = new Color(
            Mathf.Max(0f, gray + (c.r - gray) * boost),
            Mathf.Max(0f, gray + (c.g - gray) * boost),
            Mathf.Max(0f, gray + (c.b - gray) * boost));
        wisp.material.SetColor("_BaseColor", boosted * glow);
    }

    private void CreateWispTexture()
    {
        _wispTexture = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[64 * 64];
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) / 32f;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a); // soft dot
                pixels[y * 64 + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        _wispTexture.SetPixels32(pixels);
        _wispTexture.Apply();
    }

    private Material CreateWispMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");

        var material = new Material(shader) { name = "ScentWisp (runtime)", hideFlags = HideFlags.HideAndDontSave };
        material.mainTexture = _wispTexture;
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", _wispTexture);

        // Additive transparent: wisps glow and bloom.
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        return material;
    }

    // ============================================================
    // SMELL VISION
    // ============================================================
    private void CreateVision()
    {
        var go = new GameObject("SmellVision (DogSmell)");
        _volume = go.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 100f;
        _volume.weight = 0f;

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.hideFlags = HideFlags.HideAndDontSave;

        _colorAdjustments = _profile.Add<ColorAdjustments>(true);
        _colorAdjustments.saturation.Override(saturation);
        _colorAdjustments.postExposure.Override(exposure);
        _colorAdjustments.colorFilter.Override(tint);

        _vignette = _profile.Add<Vignette>(true);
        _vignette.intensity.Override(vignette);
        _vignette.smoothness.Override(0.6f);
        _vignette.color.Override(Color.black);

        _volume.sharedProfile = _profile;
    }

    private void OnValidate()
    {
        // Live-tune smell vision from the Inspector in Play mode.
        if (_colorAdjustments == null)
            return;
        _colorAdjustments.saturation.value = saturation;
        _colorAdjustments.postExposure.value = exposure;
        _colorAdjustments.colorFilter.value = tint;
        _vignette.intensity.value = vignette;
        foreach (WispSystem w in _wispSystems.Values)
            ApplyWispColor(w);
    }

    // ============================================================
    // SOUND
    // ============================================================
    private void PlaySniffSound()
    {
        if (sniffClip == null || Time.time < _nextSniffSound)
            return;

        _nextSniffSound = Time.time + sniffInterval;
        _lastSniffSound = Time.time;
        _audio.pitch = Random.Range(0.92f, 1.08f);
        _audio.PlayOneShot(sniffClip, sniffVolume);
    }

    /// <summary>Three quick sniffs made of filtered noise (used when no clip is assigned).</summary>
    public static AudioClip GetGeneratedClip()
    {
        if (_generatedClip != null)
            return _generatedClip;

        const int rate = 44100;
        const float length = 0.42f;
        int samples = Mathf.CeilToInt(rate * length);
        var data = new float[samples];
        var random = new System.Random(7);

        float[] starts = { 0f, 0.13f, 0.26f };
        const float burst = 0.085f;
        float low = 0f, lowSlow = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float envelope = 0f;
            foreach (float s in starts)
            {
                float u = (t - s) / burst;
                if (u >= 0f && u <= 1f)
                    envelope = Mathf.Max(envelope, Mathf.Sin(u * Mathf.PI) * (1f - 0.3f * u));
            }

            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.35f;          // soften the hiss
            lowSlow += (noise - lowSlow) * 0.04f;  // remove the rumble (band-pass = low - lowSlow)
            data[i] = (low - lowSlow) * envelope * 0.9f;
        }

        _generatedClip = AudioClip.Create("Sniff (generated)", samples, 1, rate, false);
        _generatedClip.SetData(data, 0);
        return _generatedClip;
    }

    // ============================================================
    // GUI
    // ============================================================
    private void OnGUI()
    {
        if (string.IsNullOrEmpty(_message) || Event.current.type != EventType.Repaint)
            return;

        float age = Time.time - _messageTime;
        if (age > MessageDuration)
            return;

        if (_messageStyle == null)
        {
            _messageStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
        }
        _messageStyle.fontSize = Mathf.RoundToInt(Screen.height / 30f);

        float alpha = Mathf.Clamp01(age / 0.3f) * Mathf.Clamp01((MessageDuration - age) / 0.6f);
        var rect = new Rect(0f, Screen.height * 0.72f, Screen.width, Screen.height * 0.08f);

        GUI.color = new Color(0f, 0f, 0f, alpha * 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), _message, _messageStyle);
        GUI.color = new Color(1f, 0.85f, 0.55f, alpha);
        GUI.Label(rect, _message, _messageStyle);
        GUI.color = Color.white;
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private static Vector3 Flat(Vector2 v) => new Vector3(v.x, 0f, v.y);

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private static int RandomCount(float expected)
    {
        int count = Mathf.FloorToInt(expected);
        if (Random.value < expected - count)
            count++;
        return count;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.4f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, smellRadius);
    }
}
