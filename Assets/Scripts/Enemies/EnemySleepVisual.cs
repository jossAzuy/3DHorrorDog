using UnityEngine;

/// <summary>
/// Shows that a <see cref="Stalker"/> is asleep (the soldier pack has no sleeping clip): head and back slump forward
/// over the idle animation, a "z z" rises above the head (faster the closer it is to waking), it snores, mumbles when
/// it stirs and growls when it wakes. Humanoid rigs only.
/// </summary>
[RequireComponent(typeof(Stalker))]
public class EnemySleepVisual : MonoBehaviour
{
    [Tooltip("Degrees the upper back bends forward while asleep.")]
    public float spineBend = 22f;

    [Tooltip("Degrees the head drops while asleep.")]
    public float headDrop = 38f;

    [Tooltip("Seconds to slump or straighten up.")]
    public float blendTime = 0.6f;

    [Tooltip("Degrees the whole body leans back while asleep (0 = standing; ~10 = slumped against a wall behind it).")]
    public float leanBack = 0f;

    [Tooltip("Slow breathing sway while asleep (degrees).")]
    public float breathSway = 2.5f;

    [Tooltip("Floating 'z z' above the head while asleep.")]
    public bool showZs = true;

    [Tooltip("Color of the 'z z'.")]
    public Color zColor = new Color(0.85f, 0.92f, 1f, 0.9f);

    [Tooltip("Rises per second of the 'z z' while deeply asleep (noise meter empty).")]
    public float zSpeedAsleep = 0.35f;

    [Tooltip("Rises per second of the 'z z' when the noise meter is almost full: they speed up as it wakes, so the " +
             "player can read how close it is to waking.")]
    public float zSpeedAwake = 1.8f;

    [Header("SOUNDS")]
    [Tooltip("Looping snore while asleep (Assets/Audio/Enemy/snore_loop.wav). Empty = silent.")]
    public AudioClip snoreClip;

    [Tooltip("Snore volume.")]
    [Range(0f, 1f)]
    public float snoreVolume = 0.7f;

    [Tooltip("The snore can be heard up to this distance (m).")]
    public float snoreMaxDistance = 14f;

    [Tooltip("Keep snoring while it stirs. Off = the snore stops while it's restless (another warning).")]
    public bool snoreWhileStirring = false;

    [Tooltip("Played once when it wakes up (Assets/Audio/Enemy/growl.wav). Empty = silent.")]
    public AudioClip growlClip;

    [Tooltip("Growl volume.")]
    [Range(0f, 1f)]
    public float growlVolume = 1f;

    [Header("STIRRING (noise meter warning)")]
    [Tooltip("While the sleeper stirs (Stalker noise meter above its Stir Threshold) the head lifts this fraction " +
             "of the way up (0 = stays down, 1 = fully up).")]
    [Range(0f, 1f)]
    public float stirHeadLift = 0.55f;

    [Tooltip("Restless twitching while stirring (degrees).")]
    public float stirTwitch = 4f;

    [Header("RESTLESS (noise building up)")]
    [Tooltip("Body movement grows with the noise meter (before it stirs): shifting weight, rolling shoulders, " +
             "faster breathing, the head rising a little. Degrees of sway at a full meter.")]
    public float restlessSway = 12f;

    [Tooltip("Head lift at a full meter, as a fraction of the way up (added to the stir lift).")]
    [Range(0f, 1f)]
    public float restlessHeadLift = 0.35f;

    [Tooltip("Small flinch each time noise reaches it (degrees at full strength).")]
    public float flinchAngle = 10f;

    [Tooltip("Breaths per second: deeply asleep -> meter full.")]
    public Vector2 breathRate = new Vector2(0.22f, 0.55f);

    [Tooltip("Sound played when it starts stirring (Assets/Audio/Enemy/snore_loud.wav, the loudest snore of the " +
             "user's recording). Empty = a generated sleepy mumble.")]
    public AudioClip stirClip;

    [Tooltip("Volume of the stir sound.")]
    [Range(0f, 1f)]
    public float stirVolume = 0.8f;

    public float SleepAmount { get; private set; }
    /// <summary>0..1, how restless it looks (follows Stalker.IsStirring).</summary>
    public float StirAmount { get; private set; }

    private Stalker _stalker;
    private Transform _hips, _spine, _head;
    private TextMesh _zs;
    private AudioSource _audio, _snore;
    private float _zPhase, _breathPhase, _restless, _flinch, _lastDisturbance;

    private void Awake()
    {
        _stalker = GetComponent<Stalker>();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            _spine = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        }
        SleepAmount = _stalker.startAsleep ? 1f : 0f;
        _stalker.OnStir += OnStir;
        _stalker.OnWoke += OnWoke;
        _zPhase = Random.value; // sleepers don't snore or float their z's in sync

        if (snoreClip != null)
        {
            _snore = MakeSource(snoreMaxDistance);
            _snore.clip = snoreClip;
            _snore.loop = true;
            _snore.volume = 0f;
        }

        if (showZs)
        {
            var go = new GameObject("SleepZs");
            go.transform.SetParent(transform, false);
            _zs = go.AddComponent<TextMesh>();
            _zs.text = "z z";
            _zs.fontSize = 48;
            _zs.characterSize = 0.035f;
            _zs.anchor = TextAnchor.MiddleCenter;
            _zs.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            go.GetComponent<MeshRenderer>().sharedMaterial = _zs.font.material;
        }
    }

    private void LateUpdate()
    {
        SleepAmount = Mathf.MoveTowards(SleepAmount, _stalker.IsAsleep ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, blendTime));
        float s = Mathf.SmoothStep(0f, 1f, SleepAmount);
        StirAmount = Mathf.MoveTowards(StirAmount, _stalker.IsAsleep && _stalker.IsStirring ? 1f : 0f, Time.deltaTime / 0.4f);
        float stir = Mathf.SmoothStep(0f, 1f, StirAmount);

        // Restlessness follows the noise meter; each rise of the meter (noise reaching it) adds a small flinch.
        float d = _stalker.IsAsleep ? _stalker.Disturbance : 0f;
        _restless = Mathf.MoveTowards(_restless, d, Time.deltaTime * 1.5f);
        if (d > _lastDisturbance + 0.0001f)
            _flinch = Mathf.Min(1f, _flinch + (d - _lastDisturbance) * 12f);
        _lastDisturbance = d;
        _flinch = Mathf.MoveTowards(_flinch, 0f, Time.deltaTime * 2.5f);

        if (s > 0f)
        {
            _breathPhase += Time.deltaTime * Mathf.Lerp(breathRate.x, breathRate.y, Mathf.Max(_restless, stir)) * 2f * Mathf.PI;
            float breath = Mathf.Sin(_breathPhase) * breathSway * s * (1f + _restless);
            float twitch = (Mathf.PerlinNoise(Time.time * 3f, 0.3f) - 0.5f) * 2f * stirTwitch * stir;
            // weight shifts / shoulder rolls: slow noise, amplitude grows with the meter
            float sway = (Mathf.PerlinNoise(Time.time * 0.9f, 4.2f) - 0.5f) * 2f * restlessSway * _restless * s;
            float roll = (Mathf.PerlinNoise(Time.time * 1.3f, 9.7f) - 0.5f) * 2f * restlessSway * _restless * s;
            float flinch = Mathf.Sin(_flinch * Mathf.PI) * flinchAngle * s;
            if (_hips != null)
                _hips.rotation = Quaternion.AngleAxis(sway * 0.5f, transform.forward) * _hips.rotation;
            if (_hips != null && leanBack != 0f)
                _hips.rotation = Quaternion.AngleAxis(-leanBack * s, transform.right) * _hips.rotation;
            if (_spine != null)
                _spine.rotation = Quaternion.AngleAxis(roll, transform.forward) *
                                  Quaternion.AngleAxis(spineBend * s + breath - flinch, transform.right) * _spine.rotation;
            if (_head != null)
                _head.rotation = Quaternion.AngleAxis(twitch * 1.5f, transform.up) *
                                 Quaternion.AngleAxis(sway, transform.forward) *
                                 Quaternion.AngleAxis(headDrop * s * (1f - Mathf.Clamp01(stirHeadLift * stir + restlessHeadLift * _restless)) + twitch - flinch * 1.5f, transform.right) * _head.rotation;
        }

        if (_snore != null)
        {
            float want = _stalker.IsAsleep && (snoreWhileStirring || !_stalker.IsStirring) ? snoreVolume : 0f;
            _snore.volume = Mathf.MoveTowards(_snore.volume, want, Time.deltaTime * snoreVolume / 0.4f);
            if (_snore.volume > 0f && !_snore.isPlaying)
            {
                _snore.time = Random.Range(0f, snoreClip.length * 0.9f);
                _snore.Play();
            }
            else if (_snore.volume <= 0f && _snore.isPlaying && !_stalker.IsAsleep)
                _snore.Stop();
        }

        if (_zs != null)
        {
            bool on = s > 0.05f;
            float speed = Mathf.Lerp(zSpeedAsleep, zSpeedAwake, _stalker.IsAsleep ? _stalker.Disturbance : 0f);
            _zPhase += Time.deltaTime * speed;
            _zs.gameObject.SetActive(on);
            if (on)
            {
                float t = Mathf.Repeat(_zPhase, 1f);
                Vector3 top = _head != null ? _head.position : transform.position + Vector3.up * 1.7f;
                _zs.transform.position = top + Vector3.up * (0.35f + t * 0.45f) + transform.right * (t * 0.2f);
                Camera cam = Camera.main;
                if (cam != null)
                    _zs.transform.rotation = Quaternion.LookRotation(_zs.transform.position - cam.transform.position);
                _zs.color = new Color(zColor.r, zColor.g, zColor.b, zColor.a * s * Mathf.Sin(t * Mathf.PI));
            }
        }
    }

    private void OnDestroy()
    {
        if (_stalker != null)
        {
            _stalker.OnStir -= OnStir;
            _stalker.OnWoke -= OnWoke;
        }
    }

    private void OnStir(bool stirring)
    {
        if (!stirring || stirVolume <= 0f)
            return;
        if (_audio == null)
            _audio = MakeSource(20f);
        if (stirClip == null)
            stirClip = MakeMumble();
        _audio.pitch = Random.Range(0.92f, 1.06f);
        _audio.PlayOneShot(stirClip, stirVolume);
    }

    private void OnWoke(bool touched)
    {
        if (growlClip == null || growlVolume <= 0f)
            return;
        if (_audio == null)
            _audio = MakeSource(20f);
        _audio.pitch = Random.Range(0.95f, 1.05f);
        _audio.PlayOneShot(growlClip, growlVolume);
    }

    private AudioSource MakeSource(float maxDistance)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = 2f;
        source.maxDistance = maxDistance;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.playOnAwake = false;
        GameAudio.Route(source, AudioCategory.Enemies);
        return source;
    }

    /// <summary>Generated sleepy mumble: a low voiced "mmh-hm" (two hums with a vowel-like formant) over breath.</summary>
    private static AudioClip MakeMumble()
    {
        const int rate = 44100;
        float length = 1.1f;
        var data = new float[(int)(rate * length)];
        var rng = new System.Random(7);
        float phase = 0f, low = 0f, breathLp = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate;
            // two syllables: 0.05-0.45 s and 0.55-1.0 s, the second falling in pitch
            float syl1 = Envelope(t, 0.05f, 0.45f), syl2 = Envelope(t, 0.55f, 1.0f);
            float pitch = t < 0.5f ? 118f + 8f * Mathf.Sin(t * 9f) : Mathf.Lerp(124f, 96f, (t - 0.55f) / 0.45f);
            phase += pitch / rate;
            float saw = 2f * (phase - Mathf.Floor(phase)) - 1f;
            low += (saw - low) * 0.08f;                              // muffled, closed-mouth hum
            float formant = Mathf.Sin(2f * Mathf.PI * 380f * t) * 0.25f * low;
            float voice = (low * 0.8f + formant) * Mathf.Max(syl1, syl2 * 0.85f);
            breathLp += (((float)rng.NextDouble() * 2f - 1f) - breathLp) * 0.05f;
            float breath = breathLp * 0.35f * Envelope(t, 0f, length);
            data[i] = (voice * 0.9f + breath) * 0.8f;
        }
        var clip = AudioClip.Create("SleeperMumble", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static float Envelope(float t, float start, float end)
    {
        if (t < start || t > end) return 0f;
        float x = (t - start) / (end - start);
        return Mathf.Sin(x * Mathf.PI);
    }
}
