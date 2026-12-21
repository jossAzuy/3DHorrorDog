using System.Collections;
using UnityEngine;

/// <summary>
/// The dog barks: a loud noise that enemies hear and walk toward (a lure, like throwing a flare).
/// Bark somewhere, then slip away while the enemy goes to check where the bark came from.
///
/// Enemies listen to the static <see cref="OnBark"/> event (position, range). The bark sound is generated
/// at runtime if no clip is assigned, so it works without any audio asset.
///
/// Animation: by default the dog stops for a moment and plays an attack (bite) from the Polygon Dog animator,
/// which reads as a bark; the sound and the noise happen when the bite starts.
/// </summary>
public class DogBark : MonoBehaviour
{
    public enum BarkAnimation
    {
        [Tooltip("Attack pose + bite/claw/hit (the dog stops to bark).")]
        Attack,
        [Tooltip("The pack's own standing bark (longer).")]
        StandingBark,
        [Tooltip("No animation: just the sound.")]
        None
    }

    /// <summary>Raised on every bark: where it happened and how far it can be heard (m).</summary>
    public static event System.Action<Vector3, float> OnBark;

    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Key that makes the dog bark.")]
    public KeyCode barkKey = KeyCode.Mouse0;

    [Tooltip("Seconds between barks.")]
    public float cooldown = 2f;

    [Tooltip("Allow barking while hidden. A bark from a hiding spot tells enemies exactly where the dog is.")]
    public bool canBarkWhileHidden = false;

    // ============================================================
    // NOISE
    // ============================================================
    [Header("NOISE")]
    [Tooltip("Enemies within this distance hear the bark, even through walls (m).")]
    public float hearingRange = 20f;

    // ============================================================
    // SOUND
    // ============================================================
    [Header("SOUND")]
    [Tooltip("Bark sound. Empty = a placeholder bark is generated at runtime.")]
    public AudioClip barkClip;

    [Range(0f, 1f)]
    [Tooltip("Bark volume.")]
    public float volume = 0.9f;

    [Tooltip("Random pitch range so barks don't all sound the same.")]
    public Vector2 pitchRange = new Vector2(0.92f, 1.08f);

    [Range(0f, 1f)]
    [Tooltip("0 = heard the same everywhere (2D), 1 = fully positional (3D).")]
    public float spatialBlend = 0.3f;

    // ============================================================
    // ANIMATION
    // ============================================================
    [Header("ANIMATION")]
    [Tooltip("Which animation plays when the dog barks.")]
    public BarkAnimation barkAnimation = BarkAnimation.Attack;

    [Tooltip("Attack used for the bark: 1 = bite, 2 = claw, 3 = hit.")]
    [Range(1, 3)]
    public int attackType = 1;

    [Tooltip("Stop the dog while it barks. The animator only starts attacks while the dog stands still, so with this " +
             "off a bark while moving has no animation.")]
    public bool stopToBark = true;

    [Tooltip("Animation speed during the bark (the full attack takes ~2.5 s at 1x).")]
    public float animationSpeed = 1.5f;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public float LastBarkTime { get; private set; } = -999f;
    public bool IsReady => Time.time - LastBarkTime >= cooldown;
    public bool IsBarking { get; private set; }

    // ============================================================
    // INTERNAL
    // ============================================================
    private DogController _dog;
    private DogHiding _hiding;
    private DogEscape _escape;
    private DogDrag _drag;
    private AudioSource _audio;
    private static AudioClip _generatedClip;

    private static readonly int AttackReadyHash = Animator.StringToHash("AttackReady_b");
    private static readonly int AttackTypeHash = Animator.StringToHash("AttackType_int");
    private static readonly int ActionTypeHash = Animator.StringToHash("ActionType_int");
    private static readonly int[] AttackStates =
    {
        Animator.StringToHash("01_Attack_Bite"), Animator.StringToHash("02_Attack_Claw"), Animator.StringToHash("03_Attack_Hit")
    };
    private static readonly int ToReadyState = Animator.StringToHash("ToReady");
    private static readonly int AttackReadyState = Animator.StringToHash("AttackReady");
    private static readonly int ToStandState = Animator.StringToHash("ToStand");
    private static readonly int StandingBarkState = Animator.StringToHash("1_Standing_Bark");

    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();
        _drag = GetComponent<DogDrag>();

        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = spatialBlend;
        _audio.rolloffMode = AudioRolloffMode.Linear;
        _audio.minDistance = 2f;
        _audio.maxDistance = 40f;
        GameAudio.Route(_audio, AudioCategory.Player);

        if (barkClip == null)
            barkClip = GetGeneratedClip();
    }

    private void Update()
    {
        if (Input.GetKeyDown(barkKey) && CanBark())
            Bark();
    }

    public bool CanBark()
    {
        if (!IsReady || IsBarking)
            return false;
        if (_dog != null && (_dog.IsDead || _dog.IsPlayingDead || _dog.ActionsBlocked))
            return false;
        if (_escape != null && _escape.IsEscaping)
            return false;
        if (_drag != null && _drag.IsDragging)
            return false; // mouth full: it's holding the collar
        if (_hiding != null && _hiding.IsTransitioning)
            return false;
        if (_hiding != null && _hiding.IsHidden)
            return canBarkWhileHidden;
        return true;
    }

    /// <summary>Barks now, with the animation (ignores the key and cooldown checks).</summary>
    public void Bark()
    {
        LastBarkTime = Time.time;
        StopAllCoroutines();
        StartCoroutine(BarkRoutine());
    }

    private IEnumerator BarkRoutine()
    {
        Animator anim = _dog != null ? _dog.animator : GetComponentInChildren<Animator>();
        bool moving = _dog != null && _dog.CurrentSpeed > 0.3f;

        if (barkAnimation == BarkAnimation.None || anim == null || (moving && !stopToBark))
        {
            EmitBark();
            yield break;
        }

        IsBarking = true;
        if (_dog != null)
            _dog.ExternalMovementLock = true;
        float oldSpeed = anim.speed;
        anim.speed = animationSpeed;

        if (barkAnimation == BarkAnimation.Attack)
        {
            int attackState = AttackStates[Mathf.Clamp(attackType, 1, 3) - 1];
            anim.SetInteger(AttackTypeHash, attackType);
            anim.SetBool(AttackReadyHash, true);

            // Ready pose -> attack starts: that's the bark.
            yield return WaitFor(anim, () => State(anim) == attackState, 1.5f);
            if (!IsBarking) yield break; // the dog died

            EmitBark();
            anim.SetInteger(AttackTypeHash, 0); // don't repeat it

            yield return WaitFor(anim, () => State(anim) != attackState, 1.5f);
            if (!IsBarking) yield break; // the dog died

            anim.SetBool(AttackReadyHash, false);

            yield return WaitFor(anim, () => { int s = State(anim); return s != ToReadyState && s != AttackReadyState && s != ToStandState; }, 1.5f);
            if (!IsBarking) yield break; // the dog died
        }
        else
        {
            anim.SetInteger(ActionTypeHash, 1);
            yield return WaitFor(anim, () => State(anim) == StandingBarkState, 1f);
            if (!IsBarking) yield break; // the dog died

            EmitBark();
            anim.SetInteger(ActionTypeHash, 0);
            yield return WaitFor(anim, () => State(anim) != StandingBarkState, 3f);
            if (!IsBarking) yield break; // the dog died
        }

        EndBark(anim, oldSpeed);
    }

    /// <summary>Waits for a condition (or a timeout); stops early if the dog dies.</summary>
    private IEnumerator WaitFor(Animator anim, System.Func<bool> done, float timeout)
    {
        float end = Time.time + timeout;
        while (Time.time < end && !done())
        {
            if (_dog != null && _dog.IsDead)
            {
                EndBark(anim, 1f);
                yield break;
            }
            yield return null;
        }
    }

    private static int State(Animator anim) => anim.GetCurrentAnimatorStateInfo(0).shortNameHash;

    private void EndBark(Animator anim, float speed)
    {
        if (!IsBarking)
            return;

        if (anim != null)
        {
            anim.speed = speed;
            anim.SetBool(AttackReadyHash, false);
            anim.SetInteger(AttackTypeHash, 0);
        }
        if (_dog != null)
            _dog.ExternalMovementLock = false;
        IsBarking = false;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        EndBark(_dog != null ? _dog.animator : null, 1f);
    }

    private void EmitBark()
    {
        if (barkClip != null)
        {
            _audio.pitch = Random.Range(pitchRange.x, pitchRange.y);
            _audio.spatialBlend = spatialBlend;
            _audio.PlayOneShot(barkClip, volume);
        }

        OnBark?.Invoke(transform.position, hearingRange);
    }

    // ============================================================
    // PLACEHOLDER SOUND
    // ============================================================

    /// <summary>
    /// A double "woof": two short bursts with a falling pitch, a few harmonics and a bit of breathy noise.
    /// </summary>
    public static AudioClip GetGeneratedClip()
    {
        if (_generatedClip != null)
            return _generatedClip;

        const int rate = 44100;
        float[] woofs = { 0f, 0.24f };      // start times (s)
        const float woofLength = 0.17f;
        int length = Mathf.CeilToInt((woofs[woofs.Length - 1] + woofLength + 0.05f) * rate);
        var data = new float[length];
        var random = new System.Random(7);

        for (int w = 0; w < woofs.Length; w++)
        {
            int start = Mathf.RoundToInt(woofs[w] * rate);
            int count = Mathf.RoundToInt(woofLength * rate);
            float startHz = w == 0 ? 560f : 520f, endHz = 280f;
            double phase = 0;
            float noise = 0f;

            for (int i = 0; i < count && start + i < length; i++)
            {
                float t = i / (float)rate;
                float k = t / woofLength;

                float hz = Mathf.Lerp(startHz, endHz, Mathf.Sqrt(k));
                phase += 2.0 * System.Math.PI * hz / rate;

                // Harmonics give it a throaty sound.
                float tone = (float)(System.Math.Sin(phase) + 0.6 * System.Math.Sin(2 * phase) +
                                     0.35 * System.Math.Sin(3 * phase) + 0.2 * System.Math.Sin(5 * phase));

                // Low-passed noise for the breath.
                noise += ((float)random.NextDouble() * 2f - 1f - noise) * 0.25f;

                // Fast attack, quick decay.
                float envelope = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-k * 4.5f);
                data[start + i] += (tone * 0.32f + noise * 0.45f) * envelope;
            }
        }

        // Soft clip to keep it punchy without distortion.
        for (int i = 0; i < length; i++)
            data[i] = (float)System.Math.Tanh(data[i] * 1.6f) * 0.85f;

        _generatedClip = AudioClip.Create("Bark (generated)", length, 1, rate, false);
        _generatedClip.SetData(data, 0);
        return _generatedClip;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, hearingRange);
    }
}
