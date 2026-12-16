using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Footstep sounds synced to the animation: each foot bone's height is tracked and a step plays when the foot comes
/// back down. Works for the dog (4 paws, found by name) and humanoid enemies (left/right foot bones).
/// - Volume goes from Walk Volume to Run Volume with the movement speed; random clip, pitch and volume per step.
/// - Dog: quieter while crouching/crawling, no steps while airborne, hidden, dead or playing dead; a landing thud.
/// - No foot bones found: falls back to one step every Fallback Step Distance meters.
/// Sounds: Assets/Audio/Footsteps (generated).
/// </summary>
[DefaultExecutionOrder(70)] // LateUpdate after the Animator, slope tilt and crouch pose: reads the final feet
public class Footsteps : MonoBehaviour
{
    [Header("SOUNDS")]
    [Tooltip("Step clips; one is picked at random each step (never the same twice in a row).")]
    public AudioClip[] clips;

    [Tooltip("Optional: clips used when running (from halfway between Walk Speed and Run Speed). Empty = Clips.")]
    public AudioClip[] runClips;

    [Tooltip("Optional: clips for the landing thud. Empty = Clips (two quick steps).")]
    public AudioClip[] landingClips;

    [Tooltip("Pitch of every step (1 = as recorded). Above 1 sounds lighter/smaller, e.g. human steps on a dog.")]
    [Range(0.5f, 2f)] public float basePitch = 1f;

    [Tooltip("Volume when walking slowly (at Walk Speed or below).")]
    [Range(0f, 1f)] public float walkVolume = 0.35f;

    [Tooltip("Volume when running (at Run Speed or above).")]
    [Range(0f, 1f)] public float runVolume = 0.7f;

    [Tooltip("Speed (m/s) that uses Walk Volume.")]
    public float walkSpeed = 1.6f;

    [Tooltip("Speed (m/s) that uses Run Volume.")]
    public float runSpeed = 4.5f;

    [Tooltip("Random pitch change per step (+/-).")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.08f;

    [Tooltip("Random volume change per step (+/-, fraction).")]
    [Range(0f, 0.5f)] public float volumeVariation = 0.15f;

    [Tooltip("Mixer category (GameAudio): Player for the dog, Enemies for enemies (louder while the dog listens).")]
    public AudioCategory category = AudioCategory.Player;

    [Header("3D SOUND")]
    [Tooltip("0 = plain 2D, 1 = fully positioned in 3D (enemies: 1, so you can tell where they are).")]
    [Range(0f, 1f)] public float spatialBlend = 1f;

    [Tooltip("Full volume within this distance (m).")]
    public float minDistance = 1.5f;

    [Tooltip("Fades out up to this distance (m).")]
    public float maxDistance = 30f;

    [Header("STEP DETECTION")]
    [Tooltip("Foot bones. Empty = found automatically (humanoid feet, or bones named '...Foot...' not starting with IK_).")]
    public Transform[] feet;

    [Tooltip("A step plays when the foot drops into the lowest part of its swing (fraction of the swing height).")]
    [Range(0.05f, 0.5f)] public float contactThreshold = 0.25f;

    [Tooltip("Feet that rise less than this (m) aren't stepping (idle shuffles make no sound).")]
    public float minStepHeight = 0.02f;

    [Tooltip("Below this speed (m/s) there are no steps.")]
    public float minMoveSpeed = 0.15f;

    [Tooltip("How fast the remembered swing range adapts to a new gait (per second).")]
    public float rangeForgetRate = 1f;

    [Tooltip("Minimum time between two step sounds (s): paws landing together make one sound.")]
    public float minInterval = 0.06f;

    [Tooltip("Used only when no foot bones are found: one step every this many meters.")]
    public float fallbackStepDistance = 0.7f;

    [Header("DOG")]
    [Tooltip("Volume multiplier while crouching or crawling (DogCrouch).")]
    [Range(0f, 1f)] public float lowPostureVolume = 0.45f;

    [Tooltip("Play a thud (two quick steps) when landing from a jump or fall.")]
    public bool playLanding = true;

    [Tooltip("Landing thud volume.")]
    [Range(0f, 1f)] public float landingVolume = 0.8f;

    [Tooltip("Shortest time in the air (s) that makes a landing sound.")]
    public float minAirTime = 0.2f;

    /// <summary>Steps played so far.</summary>
    public int StepCount { get; private set; }
    /// <summary>Raised on every step with its volume.</summary>
    public event Action<float> OnStep;

    private class Foot { public Transform bone; public float min, max; public bool down = true; }

    private readonly List<Foot> _feet = new List<Foot>();
    private AudioSource _audio;
    private DogController _dog;
    private DogCrouch _crouch;
    private Vector3 _lastPosition;
    private float _speed;
    private float _distance;
    private float _lastStepTime = -1f;
    private AudioClip _lastClip;
    private float _airTime;
    private float _secondThudTime = -1f;
    private bool _warned;

    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _crouch = GetComponent<DogCrouch>();
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = spatialBlend;
        _audio.rolloffMode = AudioRolloffMode.Logarithmic;
        _audio.minDistance = minDistance;
        _audio.maxDistance = maxDistance;
        _audio.dopplerLevel = 0f;
        GameAudio.Route(_audio, category);
        FindFeet();
        _lastPosition = transform.position;
    }

    private void FindFeet()
    {
        _feet.Clear();
        var bones = new List<Transform>();
        if (feet != null)
            foreach (Transform t in feet) if (t != null) bones.Add(t);

        if (bones.Count == 0)
        {
            Animator animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                Transform l = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform r = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                if (l != null) bones.Add(l);
                if (r != null) bones.Add(r);
            }
            else
            {
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0 && !t.name.StartsWith("IK_"))
                        bones.Add(t);
            }
        }

        foreach (Transform b in bones)
        {
            float h = Height(b);
            _feet.Add(new Foot { bone = b, min = h, max = h });
        }
    }

    private float Height(Transform bone) => Vector3.Dot(bone.position - transform.position, transform.up);

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Speed from the actual movement; a teleport (respawn, hiding, escape) resets the feet.
        Vector3 delta = Vector3.ProjectOnPlane(transform.position - _lastPosition, Vector3.up);
        _lastPosition = transform.position;
        if (delta.magnitude / dt > 20f)
        {
            ResetFeet();
            return;
        }
        _speed = Mathf.Lerp(_speed, delta.magnitude / dt, 1f - Mathf.Exp(-12f * dt));

        if (_secondThudTime > 0f && Time.time >= _secondThudTime)
        {
            _secondThudTime = -1f;
            Play(landingVolume * 0.6f, true, clips);
        }

        bool grounded = true;
        if (_dog != null)
        {
            if (!_dog.enabled || _dog.IsDead || _dog.IsPlayingDead)
            {
                _airTime = 0f;
                ResetFeet();
                return;
            }
            grounded = _dog.IsGrounded;
            if (!grounded)
            {
                _airTime += dt;
                return;
            }
            if (_airTime >= minAirTime && playLanding)
            {
                bool ownLanding = landingClips != null && landingClips.Length > 0;
                Play(landingVolume, true, ownLanding ? landingClips : clips);
                if (!ownLanding) _secondThudTime = Time.time + 0.05f;
                ResetFeet();
            }
            _airTime = 0f;
        }

        bool moving = _speed >= minMoveSpeed;
        if (_feet.Count == 0)
        {
            if (!moving) { _distance = 0f; return; }
            _distance += delta.magnitude;
            if (_distance >= fallbackStepDistance)
            {
                _distance = 0f;
                Play(StepVolume(), false, StepClips());
            }
            return;
        }

        // The swing range slowly forgets old extremes (in proportion to their distance), so it follows gait changes
        // (walk -> run -> crawl) while each stride refreshes it.
        float forget = 1f - Mathf.Exp(-rangeForgetRate * dt);
        foreach (Foot f in _feet)
        {
            if (f.bone == null) continue;
            float h = Height(f.bone);
            f.min = h < f.min ? h : f.min + (h - f.min) * forget;
            f.max = h > f.max ? h : f.max - (f.max - h) * forget;
            float range = f.max - f.min;
            if (range < minStepHeight)
            {
                f.down = true;
                continue;
            }
            float rel = (h - f.min) / range;
            if (f.down && rel > 0.5f)
                f.down = false;
            else if (!f.down && rel < contactThreshold)
            {
                f.down = true;
                if (moving) Play(StepVolume(), false, StepClips());
            }
        }
    }

    private void ResetFeet()
    {
        _speed = 0f;
        _lastPosition = transform.position;
        foreach (Foot f in _feet)
        {
            if (f.bone == null) continue;
            float h = Height(f.bone);
            f.min = f.max = h;
            f.down = true;
        }
    }

    private float StepVolume()
    {
        float t = Mathf.InverseLerp(walkSpeed, runSpeed, _speed);
        float volume = Mathf.Lerp(walkVolume, runVolume, t);
        if (_crouch != null && _crouch.enabled && _crouch.IsCrouching)
            volume *= lowPostureVolume;
        return volume;
    }

    private AudioClip[] StepClips()
    {
        bool running = _speed >= (walkSpeed + runSpeed) * 0.5f;
        return running && runClips != null && runClips.Length > 0 ? runClips : clips;
    }

    private void Play(float volume, bool ignoreInterval, AudioClip[] set)
    {
        if (set == null || set.Length == 0)
        {
            if (!_warned) Debug.LogWarning("[Footsteps] No clips assigned on " + name + ".", this);
            _warned = true;
            return;
        }
        if (!ignoreInterval && Time.time - _lastStepTime < minInterval) return;
        _lastStepTime = Time.time;

        int i = UnityEngine.Random.Range(0, set.Length);
        if (set.Length > 1 && set[i] == _lastClip) i = (i + 1) % set.Length;
        _lastClip = set[i];

        _audio.spatialBlend = spatialBlend;
        _audio.minDistance = minDistance;
        _audio.maxDistance = maxDistance;
        _audio.pitch = basePitch * (1f + UnityEngine.Random.Range(-pitchVariation, pitchVariation));
        float v = volume * (1f + UnityEngine.Random.Range(-volumeVariation, volumeVariation));
        if (set[i] != null) _audio.PlayOneShot(set[i], Mathf.Clamp01(v));
        StepCount++;
        OnStep?.Invoke(v);
    }
}
