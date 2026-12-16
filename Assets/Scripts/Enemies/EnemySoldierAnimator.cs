using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Drives the enemy soldier's animator from its NavMeshAgent and Stalker AI:
/// - "Speed" (idle 0 / walk / run in the blend tree) from the agent's actual speed,
/// - "AnimRate" slows the walk cycle below the clip's natural walking speed so the feet don't slide,
/// - the "Aim" layer raises the rifle while chasing, catching or inspecting a dog playing dead, and lowers it otherwise;
///   each shot plays its "Shoot" state (recoil) from the start.
/// The AI moves the agent; root motion is off.
/// </summary>
public class EnemySoldierAnimator : MonoBehaviour
{
    [Tooltip("Animator on the model (found in children if empty).")]
    public Animator animator;

    [Tooltip("Speed (m/s) the walk clip covers at normal playback. Slower moves slow the clip down.")]
    public float clipWalkSpeed = 1.9f;

    [Tooltip("Speed (m/s) the run clip covers at normal playback.")]
    public float clipRunSpeed = 3.8f;

    [Tooltip("Slowest walk playback rate (slower than this looks like slow motion).")]
    [Range(0.1f, 1f)]
    public float minWalkRate = 0.45f;

    [Tooltip("Smoothing of the Speed parameter (seconds).")]
    public float speedDamp = 0.12f;

    [Tooltip("Raise the rifle while chasing (it is always raised while aiming a shot).")]
    public bool aimWhileChasing = true;

    [Tooltip("Seconds to raise / lower the rifle.")]
    public float aimBlendTime = 0.3f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int AnimRateHash = Animator.StringToHash("AnimRate");
    private static readonly int ShootStateHash = Animator.StringToHash("Shoot");

    private NavMeshAgent _agent;
    private Stalker _ai;
    private int _aimLayer = -1;
    private float _aimWeight;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        _agent = GetComponent<NavMeshAgent>();
        _ai = GetComponent<Stalker>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            _aimLayer = animator.GetLayerIndex("Aim");
        }
    }

    private void OnEnable()
    {
        if (_ai != null)
            _ai.OnShot += PlayRecoil;
    }

    private void OnDisable()
    {
        if (_ai != null)
            _ai.OnShot -= PlayRecoil;
    }

    private void PlayRecoil(bool hit)
    {
        if (animator != null && _aimLayer >= 0 && animator.HasState(_aimLayer, ShootStateHash))
            animator.Play(ShootStateHash, _aimLayer, 0f);
    }

    private void Update()
    {
        if (animator == null)
            return;

        float dt = Time.deltaTime;
        Vector3 velocity = _agent != null && _agent.enabled ? _agent.velocity : Vector3.zero;
        float speed = new Vector3(velocity.x, 0f, velocity.z).magnitude;

        // Below the clip's walking speed: show a full walk, played slower (instead of half idle / half walk).
        bool moving = speed > 0.1f;
        float blend = moving ? Mathf.Max(speed, clipWalkSpeed) : 0f;
        float rate = moving && speed < clipWalkSpeed ? Mathf.Max(minWalkRate, speed / clipWalkSpeed) : 1f;
        if (speed > clipWalkSpeed)
            rate = Mathf.Lerp(1f, Mathf.Max(1f, speed / clipRunSpeed), Mathf.InverseLerp(clipWalkSpeed, clipRunSpeed, speed));

        animator.SetFloat(SpeedHash, blend, speedDamp, dt);
        animator.SetFloat(AnimRateHash, rate);

        if (_aimLayer >= 0)
        {
            bool aim = _ai != null && (_ai.IsAiming || _ai.CurrentState == Stalker.State.Inspect || (aimWhileChasing &&
                       (_ai.CurrentState == Stalker.State.Chase || _ai.CurrentState == Stalker.State.Caught)));
            _aimWeight = Mathf.MoveTowards(_aimWeight, aim ? 1f : 0f, dt / Mathf.Max(0.01f, aimBlendTime));
            animator.SetLayerWeight(_aimLayer, _aimWeight);
        }
    }
}
