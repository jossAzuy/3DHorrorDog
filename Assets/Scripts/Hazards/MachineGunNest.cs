using System.Collections;
using UnityEngine;

/// <summary>
/// A fixed machine-gun nest that sweeps a fire lane in bursts (the front line). Each burst sweeps the gun once across
/// its cone (alternating direction) for <see cref="burstTime"/>, then it pauses for <see cref="pauseTime"/>: the
/// rhythm is the warning. Tracers show where the gun points. The dog dies if the sweeping beam (within
/// <see cref="hitAngle"/>) crosses it with a clear line of fire for <see cref="exposureToHit"/> s: crossing during a
/// pause or behind cover (sandbags, wrecks, trench walls) is safe. A slow red glint at the muzzle warns ~1 s before
/// each burst. Ignores a dog that is hidden, escaping, playing dead or in a safe zone.
/// </summary>
public class MachineGunNest : MonoBehaviour
{
    [Header("FIRE LANE")]
    [Tooltip("Where the bullets come from (the muzzle). Empty = 1.2 m above this object. The cone is centered on this object's forward.")]
    public Transform muzzle;

    [Tooltip("Full width of the swept cone (degrees).")]
    public float coneAngle = 36f;

    [Tooltip("Bullets reach this far (meters).")]
    public float range = 60f;

    [Tooltip("The dog is in the beam when it is within this angle of where the gun points (degrees).")]
    public float hitAngle = 4f;

    [Tooltip("Seconds in the beam with a clear line of fire before the dog is hit.")]
    public float exposureToHit = 0.12f;

    [Tooltip("What blocks bullets (cover).")]
    public LayerMask coverMask = ~0;

    [Header("RHYTHM")]
    [Tooltip("Seconds of one burst (one sweep across the cone).")]
    public float burstTime = 2.6f;

    [Tooltip("Seconds of silence between bursts: the window to move.")]
    public float pauseTime = 3.6f;

    [Tooltip("The muzzle glints this long before a burst.")]
    public float warnTime = 1f;

    [Tooltip("Seconds between rounds during a burst.")]
    public float fireInterval = 0.09f;

    [Tooltip("Only fires while the dog is within this distance (meters). 0 = always.")]
    public float activeDistance = 75f;

    [Header("LOOK AND SOUND")]
    [Tooltip("Transparent material for tracers. Empty = made at runtime (assign one for builds).")]
    public Material tracerMaterial;
    public Color tracerColor = new Color(1f, 0.85f, 0.45f, 0.9f);

    [Tooltip("Empty = generated shot.")]
    public AudioClip shotClip;
    [Range(0f, 1f)] public float shotVolume = 0.7f;

    // ============================================================
    // STATE
    // ============================================================
    public bool IsFiring { get; private set; }
    public float AimYaw { get; private set; } // relative to forward, degrees
    public event System.Action<bool> OnBurst; // true = start
    public static event System.Action<MachineGunNest> OnDogHit;

    private DogController _dog;
    private Light _flash, _glint;
    private LineRenderer _tracer;
    private float _exposure;
    private int _sweepDir = 1;

    private Vector3 Muzzle => muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.2f;

    private void Start()
    {
        _dog = FindAnyObjectByType<DogController>();
        if (tracerMaterial == null)
            tracerMaterial = HazardFx.MakeTransparent(Color.white);

        _flash = MakeLight("MuzzleFlash", new Color(1f, 0.75f, 0.35f), 10f);
        _glint = MakeLight("WarningGlint", new Color(1f, 0.2f, 0.1f), 6f);

        var tracerGo = new GameObject("Tracer");
        tracerGo.transform.SetParent(transform, false);
        _tracer = tracerGo.AddComponent<LineRenderer>();
        _tracer.sharedMaterial = tracerMaterial;
        _tracer.positionCount = 2;
        _tracer.widthMultiplier = 0.06f;
        _tracer.startColor = tracerColor;
        _tracer.endColor = new Color(tracerColor.r, tracerColor.g, tracerColor.b, 0.15f);
        _tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _tracer.enabled = false;

        StartCoroutine(Loop());
    }

    private Light MakeLight(string name, Color color, float rangeMeters)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = Muzzle;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = rangeMeters;
        l.intensity = 0f;
        return l;
    }

    private void OnDisable()
    {
        IsFiring = false;
        if (_tracer != null) _tracer.enabled = false;
        if (_flash != null) _flash.intensity = 0f;
        if (_glint != null) _glint.intensity = 0f;
    }

    private void OnEnable()
    {
        if (_dog != null)
            StartCoroutine(Loop());
    }

    private IEnumerator Loop()
    {
        AimYaw = -coneAngle * 0.5f;
        yield return new WaitForSeconds(Random.Range(0.5f, pauseTime));
        while (true)
        {
            if (activeDistance > 0f && _dog != null && Vector3.Distance(_dog.transform.position, transform.position) > activeDistance)
            {
                yield return new WaitForSeconds(0.5f);
                continue;
            }

            // Warning glint.
            for (float t = 0f; t < warnTime; t += Time.deltaTime)
            {
                _glint.intensity = (Mathf.Sin(t * 18f) * 0.5f + 0.5f) * 4f;
                yield return null;
            }
            _glint.intensity = 0f;

            // Burst: one sweep across the cone.
            IsFiring = true;
            OnBurst?.Invoke(true);
            _exposure = 0f;
            float from = -coneAngle * 0.5f * _sweepDir, to = coneAngle * 0.5f * _sweepDir;
            float nextRound = 0f;
            for (float t = 0f; t < burstTime; t += Time.deltaTime)
            {
                AimYaw = Mathf.Lerp(from, to, t / burstTime);
                if (t >= nextRound)
                {
                    nextRound += fireInterval;
                    FireRound();
                }
                else
                    _flash.intensity *= 0.6f;
                CheckHit();
                yield return null;
            }
            _sweepDir = -_sweepDir;
            IsFiring = false;
            _tracer.enabled = false;
            _flash.intensity = 0f;
            OnBurst?.Invoke(false);

            yield return new WaitForSeconds(pauseTime);
        }
    }

    private Vector3 AimDirection(float jitter = 0f)
    {
        return Quaternion.AngleAxis(AimYaw + Random.Range(-jitter, jitter), Vector3.up) * Quaternion.AngleAxis(Random.Range(-jitter, jitter) * 0.3f + 0.8f, transform.right) * transform.forward;
    }

    private void FireRound()
    {
        Vector3 start = Muzzle;
        Vector3 dir = AimDirection(1.2f);
        Vector3 end = Physics.Raycast(start, dir, out RaycastHit hit, range, coverMask, QueryTriggerInteraction.Ignore) ? hit.point : start + dir * range;
        _tracer.enabled = true;
        _tracer.SetPosition(0, start);
        _tracer.SetPosition(1, end);
        _flash.intensity = 6f;
        HazardFx.PlayAt(shotClip != null ? shotClip : HazardFx.Shot, start, shotVolume, AudioCategory.Enemies, 0.8f, 6f, 120f, Random.Range(0.92f, 1.08f));
    }

    private void CheckHit()
    {
        if (_dog == null || _dog.IsDead || _dog.IsPlayingDead || SafeZone.Contains(_dog.transform.position))
            return;
        if (_dog.TryGetComponent(out DogHiding hiding) && hiding.IsHidden)
            return;
        if (_dog.TryGetComponent(out DogEscape escape) && escape.IsEscaping)
            return;

        Vector3 target = _dog.transform.position + Vector3.up * 0.35f;
        Vector3 toDog = target - Muzzle;
        Vector3 flat = new Vector3(toDog.x, 0f, toDog.z);
        bool inBeam = toDog.magnitude <= range &&
                      Mathf.Abs(Mathf.DeltaAngle(AimYaw, Vector3.SignedAngle(transform.forward, flat, Vector3.up))) <= hitAngle &&
                      ClearShot(Muzzle, target);
        _exposure = inBeam ? _exposure + Time.deltaTime : 0f;
        if (_exposure >= exposureToHit)
        {
            _exposure = 0f;
            OnDogHit?.Invoke(this);
            DogDeath.Kill(_dog, "machine gun");
        }
    }

    private bool ClearShot(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        foreach (RaycastHit hit in Physics.RaycastAll(from, d.normalized, d.magnitude, coverMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(_dog.transform))
                continue;
            if (hit.collider.GetComponentInParent<Draggable>() != null)
                continue; // the body being dragged is not cover
            return false;
        }
        return true;
    }

    private void OnDrawGizmos()
    {
        Vector3 o = Muzzle;
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.7f);
        Vector3 l = Quaternion.AngleAxis(-coneAngle * 0.5f, Vector3.up) * transform.forward * range;
        Vector3 r = Quaternion.AngleAxis(coneAngle * 0.5f, Vector3.up) * transform.forward * range;
        Gizmos.DrawLine(o, o + l);
        Gizmos.DrawLine(o, o + r);
        Gizmos.DrawLine(o + l, o + r);
    }
}
