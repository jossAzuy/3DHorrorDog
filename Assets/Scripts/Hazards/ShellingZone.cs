using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Telegraphed artillery over an area (the front line). While the dog is inside the box, shells land every
/// <see cref="intervalRange"/> seconds: first a falling whistle and a red ring on the ground that closes in for
/// <see cref="warningTime"/>, then the blast (flash, dust, sound). The dog inside <see cref="killRadius"/> dies and
/// respawns at its checkpoint; within <see cref="knockRadius"/> it is pushed. Some shells aim near the dog, ahead of
/// where it is going, so it has to keep reading the rings. Outside the box, distant booms play now and then.
/// Hiding spots protect the dog. Listening (DogListen) makes the whistle louder through the mixer's World boost.
/// </summary>
public class ShellingZone : MonoBehaviour
{
    // ============================================================
    // AREA
    // ============================================================
    [Header("AREA")]
    [Tooltip("Shells fall inside this box (meters, centered on this object). Height is ignored.")]
    public Vector2 size = new Vector2(40f, 100f);

    [Tooltip("Points shells must not land near (e.g. the survivor's spot, gates): no shell within 'clearRadius'.")]
    public Transform[] keepClear = new Transform[0];
    public float clearRadius = 4f;

    // ============================================================
    // TIMING
    // ============================================================
    [Header("TIMING")]
    [Tooltip("Seconds between shells (random in this range) while the dog is in the area.")]
    public Vector2 intervalRange = new Vector2(2.5f, 5f);

    [Tooltip("Seconds from the whistle and ring to the blast: the dog's time to get clear.")]
    public float warningTime = 2.2f;

    [Tooltip("Chance a shell aims near the dog (otherwise anywhere in the area).")]
    [Range(0f, 1f)] public float aimAtDogChance = 0.45f;

    [Tooltip("An aimed shell lands this far from the dog's predicted position (random in range, meters).")]
    public Vector2 aimOffset = new Vector2(1.5f, 4.5f);

    [Tooltip("Seconds without shells after the dog respawns.")]
    public float graceAfterDeath = 5f;

    // ============================================================
    // DAMAGE
    // ============================================================
    [Header("DAMAGE")]
    [Tooltip("The dog dies within this distance of the blast (meters). Also the ring's size.")]
    public float killRadius = 2.4f;

    [Tooltip("The dog is pushed within this distance.")]
    public float knockRadius = 5.5f;

    public float knockForce = 5f;

    // ============================================================
    // LOOK AND SOUND
    // ============================================================
    [Header("LOOK AND SOUND")]
    [Tooltip("Transparent material for the ring and dust. Empty = made at runtime (assign one for builds).")]
    public Material effectMaterial;

    public Color ringColor = new Color(1f, 0.25f, 0.15f, 0.55f);
    public Color dustColor = new Color(0.45f, 0.4f, 0.33f, 0.75f);

    [Tooltip("Empty = generated sounds.")]
    public AudioClip whistleClip, explosionClip, distantClip;

    [Range(0f, 1f)] public float whistleVolume = 0.55f;
    [Range(0f, 1f)] public float explosionVolume = 1f;

    [Tooltip("Far-away booms while the dog is outside the area (atmosphere from the start of the level).")]
    public bool distantBooms = true;
    public Vector2 distantInterval = new Vector2(6f, 14f);
    [Range(0f, 1f)] public float distantVolume = 0.35f;

    // ============================================================
    // STATE
    // ============================================================
    public static event System.Action<Vector3> OnShellWarning;
    public static event System.Action<Vector3, bool> OnShellImpact; // position, killed the dog
    public int ShellsFired { get; private set; }
    public bool DogInside { get; private set; }

    private DogController _dog;
    private float _nextShell, _nextDistant, _graceUntil;
    private bool _wasDead;
    private readonly List<GameObject> _live = new List<GameObject>();

    private void Start()
    {
        _dog = FindAnyObjectByType<DogController>();
        if (effectMaterial == null)
            effectMaterial = HazardFx.MakeTransparent(Color.white);
        _nextShell = Time.time + 2f;
        _nextDistant = Time.time + Random.Range(2f, distantInterval.y);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        foreach (GameObject go in _live)
            if (go != null) Destroy(go);
        _live.Clear();
    }

    private void Update()
    {
        if (_dog == null)
            return;

        if (_wasDead && !_dog.IsDead)
            _graceUntil = Time.time + graceAfterDeath;
        _wasDead = _dog.IsDead;

        DogInside = Inside(_dog.transform.position, 0f);
        if (DogInside)
        {
            if (Time.time >= _nextShell && Time.time >= _graceUntil && !_dog.IsDead)
            {
                _nextShell = Time.time + Random.Range(intervalRange.x, intervalRange.y);
                if (PickTarget(out Vector3 target))
                    StartCoroutine(Shell(target));
            }
        }
        else
        {
            _nextShell = Mathf.Max(_nextShell, Time.time + 1.5f); // first shell comes a moment after entering
            if (distantBooms && Time.time >= _nextDistant)
            {
                _nextDistant = Time.time + Random.Range(distantInterval.x, distantInterval.y);
                Vector3 far = transform.position + new Vector3(Random.Range(-0.5f, 0.5f) * size.x, 0f, Random.Range(-0.5f, 0.5f) * size.y);
                HazardFx.PlayAt(distantClip != null ? distantClip : HazardFx.DistantBoom, far, distantVolume, AudioCategory.World,
                                0.6f, 20f, 200f, Random.Range(0.85f, 1.1f));
            }
        }
    }

    private bool Inside(Vector3 p, float margin)
    {
        Vector3 local = Quaternion.Inverse(transform.rotation) * (p - transform.position);
        return Mathf.Abs(local.x) <= size.x * 0.5f - margin && Mathf.Abs(local.z) <= size.y * 0.5f - margin;
    }

    private bool PickTarget(out Vector3 target)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (Random.value < aimAtDogChance)
            {
                Vector3 ahead = _dog.transform.position + _dog.transform.forward * _dog.CurrentSpeed * warningTime * 0.6f;
                Vector2 off = Random.insideUnitCircle.normalized * Random.Range(aimOffset.x, aimOffset.y);
                target = ahead + new Vector3(off.x, 0f, off.y);
            }
            else
                target = transform.position + transform.rotation * new Vector3(Random.Range(-0.5f, 0.5f) * size.x, 0f, Random.Range(-0.5f, 0.5f) * size.y);

            if (!Inside(target, 1f) || NearKeepClear(target) || SafeZone.Contains(target))
                continue;
            if (Physics.Raycast(target + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                target = hit.point;
            return true;
        }
        target = default;
        return false;
    }

    private bool NearKeepClear(Vector3 p)
    {
        foreach (Transform t in keepClear)
            if (t != null && (t.position - p).sqrMagnitude < clearRadius * clearRadius)
                return true;
        return false;
    }

    private IEnumerator Shell(Vector3 target)
    {
        ShellsFired++;
        OnShellWarning?.Invoke(target);

        // Warning: whistle + a ring that closes in to the kill radius.
        HazardFx.PlayAt(whistleClip != null ? whistleClip : HazardFx.Whistle, target + Vector3.up * 12f, whistleVolume,
                        AudioCategory.World, 0.7f, 8f, 90f, (whistleClip != null ? whistleClip : HazardFx.Whistle).length / warningTime);
        GameObject ring = HazardFx.EffectPrimitive(PrimitiveType.Cylinder, "ShellMarker", effectMaterial);
        GameObject core = HazardFx.EffectPrimitive(PrimitiveType.Cylinder, "ShellMarkerCore", effectMaterial);
        ring.transform.position = target + Vector3.up * 0.03f;
        core.transform.position = target + Vector3.up * 0.04f;
        _live.Add(ring); _live.Add(core);
        Renderer ringR = ring.GetComponent<Renderer>(), coreR = core.GetComponent<Renderer>();

        for (float t = 0f; t < warningTime; t += Time.deltaTime)
        {
            float k = t / warningTime;
            float pulse = 0.75f + 0.25f * Mathf.Sin(t * Mathf.Lerp(8f, 26f, k));
            ring.transform.localScale = new Vector3(killRadius * 2f, 0.01f, killRadius * 2f);
            HazardFx.SetColor(ringR, new Color(ringColor.r, ringColor.g, ringColor.b, ringColor.a * 0.45f * pulse));
            float inner = Mathf.Lerp(0.2f, killRadius * 2f, k);
            core.transform.localScale = new Vector3(inner, 0.012f, inner);
            HazardFx.SetColor(coreR, new Color(ringColor.r, ringColor.g, ringColor.b, ringColor.a * pulse));
            yield return null;
        }
        Destroy(ring); Destroy(core);

        // Blast.
        bool killed = false;
        if (_dog != null && !_dog.IsDead && !IsProtected())
        {
            Vector3 offset = _dog.transform.position - target;
            offset.y = 0f;
            float d = offset.magnitude;
            if (d <= killRadius)
            {
                killed = true;
                DogDeath.Kill(_dog, "shell");
            }
            else if (d <= knockRadius)
                _dog.AddImpulse((offset / Mathf.Max(0.01f, d) + Vector3.up * 0.3f) * knockForce * (1f - d / knockRadius));
        }
        OnShellImpact?.Invoke(target, killed);
        HazardFx.PlayAt(explosionClip != null ? explosionClip : HazardFx.Explosion, target, explosionVolume, AudioCategory.World,
                        0.85f, 6f, 140f, Random.Range(0.9f, 1.08f));
        StartCoroutine(Blast(target));
    }

    private bool IsProtected()
    {
        if (_dog.TryGetComponent(out DogHiding hiding) && hiding.IsHidden)
            return true;
        if (_dog.TryGetComponent(out DogEscape escape) && escape.IsEscaping)
            return true;
        return false;
    }

    private IEnumerator Blast(Vector3 at)
    {
        var lightGo = new GameObject("ShellFlash");
        lightGo.transform.position = at + Vector3.up * 1.5f;
        Light flash = lightGo.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(1f, 0.7f, 0.4f);
        flash.range = 18f;
        GameObject dust = HazardFx.EffectPrimitive(PrimitiveType.Sphere, "ShellDust", effectMaterial);
        Renderer dustR = dust.GetComponent<Renderer>();
        _live.Add(lightGo); _live.Add(dust);

        const float life = 1.6f;
        for (float t = 0f; t < life; t += Time.deltaTime)
        {
            float k = t / life;
            flash.intensity = Mathf.Lerp(9f, 0f, Mathf.Clamp01(t / 0.35f));
            float r = Mathf.Lerp(1.2f, killRadius * 2.6f, 1f - (1f - k) * (1f - k));
            dust.transform.position = at + Vector3.up * (r * 0.25f + k * 1.5f);
            dust.transform.localScale = new Vector3(r, r * 0.8f, r);
            HazardFx.SetColor(dustR, new Color(dustColor.r, dustColor.g, dustColor.b, dustColor.a * (1f - k)));
            yield return null;
        }
        Destroy(lightGo); Destroy(dust);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, 0.2f, size.y));
    }
}
