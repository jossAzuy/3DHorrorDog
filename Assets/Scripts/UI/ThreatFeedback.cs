using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// On-screen feedback about enemies, for a player who is busy looking ahead while running.
///
/// - Chase vignette: red edges while a stalker is chasing the dog, pulsing faster the closer it is. When the chase
///   ends the red fades out, so the player knows the stalker stopped pursuing.
///   An optional faint amber tint means "it's still looking for you" (investigating / searching).
/// - Instinct: when a stalker hears the dog bark, a soft pulse plus a marker over the stalker (or at the screen edge
///   pointing toward it) for a couple of seconds. The dog "senses" it was heard.
///   Optionally also when a stalker spots the dog and starts chasing it (the dog "senses" it was seen).
/// - Chase end: when the last chasing stalker loses the dog, a soft cool flash, a fading marker over it and a sound
///   (the dog "senses" it got away). Not when it saw the dog hide, caught it, or is inspecting a dog playing dead.
///
/// - Sounds: a loop while a stalker chases (fades in and out with the red), and a sting for the instinct.
///
/// Put it on the Dog (or anywhere): it finds the stalkers by itself.
/// </summary>
public class ThreatFeedback : MonoBehaviour
{
    // ============================================================
    // CHASE VIGNETTE
    // ============================================================
    [Header("CHASE VIGNETTE")]
    [Tooltip("Red screen edges while a stalker is chasing.")]
    public bool showChaseVignette = true;

    public Color chaseColor = new Color(0.55f, 0f, 0f, 1f);

    [Range(0f, 1f)]
    [Tooltip("Strength of the edges when the stalker is far.")]
    public float chaseAlphaFar = 0.12f;

    [Range(0f, 1f)]
    [Tooltip("Strength of the edges when the stalker is close.")]
    public float chaseAlphaNear = 0.3f;

    [Range(0f, 1f)]
    [Tooltip("How much the heartbeat pulse changes the strength (0 = steady, 1 = strong throb).")]
    public float pulseStrength = 0.2f;

    [Range(0.2f, 0.9f)]
    [Tooltip("Where the darkening starts, as a fraction of the way from the center to the corners. Higher = only the " +
             "very edges.")]
    public float vignetteStart = 0.55f;

    [Tooltip("Distances (m) for 'close' and 'far': strength and pulse speed blend between them.")]
    public Vector2 nearFarDistance = new Vector2(4f, 18f);

    [Tooltip("Pulses per second when far / when close (like a heartbeat).")]
    public Vector2 pulseRate = new Vector2(1f, 2.6f);

    [Tooltip("Seconds to fade in when a chase starts, and out when it ends.")]
    public Vector2 fadeInOut = new Vector2(0.3f, 1.2f);

    [Tooltip("Faint amber edges while a stalker is investigating or searching (still hunting, but not chasing).")]
    public bool showSearchTint = true;

    public Color searchColor = new Color(0.6f, 0.42f, 0.1f, 1f);

    [Range(0f, 1f)]
    public float searchAlpha = 0.14f;

    // ============================================================
    // INSTINCT
    // ============================================================
    [Header("INSTINCT")]
    [Tooltip("When a stalker hears the bark, show where it is for a moment.")]
    public bool showInstinct = true;

    [Tooltip("How long the instinct marker stays (s).")]
    public float instinctDuration = 2.5f;

    public Color instinctColor = new Color(0.85f, 0.92f, 1f, 1f);

    [Tooltip("Marker size in pixels (at 1080p; scales with the screen).")]
    public float markerSize = 46f;

    [Tooltip("Brief soft flash of the screen edges when the instinct triggers.")]
    public bool instinctFlash = true;

    [Tooltip("Also trigger the instinct when a stalker spots the dog and starts chasing it, so the player knows " +
             "which enemy saw them (even one behind the camera).")]
    public bool instinctOnChaseStart = true;

    [Tooltip("Seconds before the same stalker can trigger the chase instinct again (a chase that drops and resumes " +
             "right away doesn't repeat it).")]
    public float chaseInstinctCooldown = 6f;

    // ============================================================
    // CHASE END
    // ============================================================
    [Header("CHASE END")]
    [Tooltip("When the last chasing stalker loses the dog: soft flash, fading marker over it and the Chase End Sound.")]
    public bool notifyChaseEnd = true;

    [Tooltip("Color of the chase-end flash and marker (calm, to read as relief).")]
    public Color chaseEndColor = new Color(0.55f, 0.75f, 1f, 1f);

    [Tooltip("How long the chase-end marker stays (s).")]
    public float chaseEndDuration = 1.8f;

    [Range(0f, 1f)]
    [Tooltip("Strength of the chase-end edge flash.")]
    public float chaseEndFlash = 0.2f;

    // ============================================================
    // SOUNDS
    // ============================================================
    [Header("SOUNDS")]
    [Tooltip("Loops while a stalker is chasing; fades in and out with the chase (Fade In Out times). Empty = silent.")]
    public AudioClip chaseLoop;

    [Range(0f, 1f)]
    public float chaseVolume = 0.8f;

    [Tooltip("Plays when the instinct triggers. Empty = silent.")]
    public AudioClip instinctSound;

    [Range(0f, 1f)]
    public float instinctVolume = 0.8f;

    [Tooltip("Plays when a chase ends (the stalker lost the dog). Empty = silent.")]
    public AudioClip chaseEndSound;

    [Range(0f, 1f)]
    public float chaseEndVolume = 0.7f;

    // ============================================================
    // INTERNAL
    // ============================================================
    private struct Ping
    {
        public Stalker stalker;
        public float time;
        public float duration;
        public Color color;
        public bool pulse;   // expanding ring (instinct) or a steady fading one (chase end)
    }

    private readonly List<Ping> _pings = new List<Ping>();
    private readonly HashSet<Stalker> _subscribed = new HashSet<Stalker>();
    private readonly Dictionary<Stalker, System.Action<Stalker.State>> _stateHandlers = new Dictionary<Stalker, System.Action<Stalker.State>>();
    private readonly Dictionary<Stalker, float> _lastChaseInstinct = new Dictionary<Stalker, float>();
    private readonly Dictionary<Stalker, Stalker.State> _lastState = new Dictionary<Stalker, Stalker.State>();
    private DogController _dogController;
    private Color _flashColor;
    private float _flashStrength;
    private Transform _dog;

    private float _chaseAlpha, _searchAlpha;
    private float _closeness;   // 0 = far, 1 = near
    private float _pulsePhase;
    private float _flash;

    private AudioSource _chaseSource, _instinctSource;
    private float _chaseMix;          // 0..1 volume fade of the chase loop
    private float _lastInstinctSound = -999f;

    private static Texture2D _vignette, _ring, _dot;
    private static float _vignetteBuiltStart = -1f, _vignetteStartWanted = 0.55f;

    private void Awake()
    {
        DogController dog = GetComponent<DogController>();
        if (dog == null)
            dog = FindFirstObjectByType<DogController>();
        _dog = dog != null ? dog.transform : transform;
        _dogController = dog;

        _chaseSource = gameObject.AddComponent<AudioSource>();
        _chaseSource.playOnAwake = false;
        _chaseSource.loop = true;
        _chaseSource.spatialBlend = 0f;
        GameAudio.Route(_chaseSource, AudioCategory.Music); // tension loop

        _instinctSource = gameObject.AddComponent<AudioSource>();
        _instinctSource.playOnAwake = false;
        _instinctSource.spatialBlend = 0f;
        GameAudio.Route(_instinctSource, AudioCategory.UI); // instinct / chase-end cues
    }

    private void OnDisable()
    {
        foreach (Stalker stalker in _subscribed)
        {
            if (stalker == null)
                continue;
            stalker.OnHeardBark -= HandleHeardBark;
            if (_stateHandlers.TryGetValue(stalker, out var handler))
                stalker.OnStateChanged -= handler;
        }
        _subscribed.Clear();
        _stateHandlers.Clear();
    }

    private void Update()
    {
        // Pick up stalkers (also ones spawned later).
        foreach (Stalker stalker in Stalker.All)
        {
            if (_subscribed.Add(stalker))
            {
                stalker.OnHeardBark += HandleHeardBark;
                Stalker s = stalker;
                System.Action<Stalker.State> handler = state => HandleStateChanged(s, state);
                _stateHandlers[stalker] = handler;
                stalker.OnStateChanged += handler;
                _lastState[stalker] = stalker.CurrentState;
            }
        }

        // The most threatening stalker decides the vignette.
        bool chasing = false, hunting = false;
        float nearest = float.MaxValue;
        foreach (Stalker stalker in Stalker.All)
        {
            if (stalker.CurrentState == Stalker.State.Chase)
            {
                chasing = true;
                nearest = Mathf.Min(nearest, Vector3.Distance(stalker.transform.position, _dog.position));
            }
            else if (stalker.CurrentState == Stalker.State.Investigate || stalker.CurrentState == Stalker.State.Search ||
                     stalker.CurrentState == Stalker.State.Inspect)
            {
                hunting = true;
            }
        }

        float dt = Time.deltaTime;
        if (chasing)
            _closeness = Mathf.InverseLerp(nearFarDistance.y, nearFarDistance.x, nearest);

        float chaseTarget = showChaseVignette && chasing ? Mathf.Lerp(chaseAlphaFar, chaseAlphaNear, _closeness) : 0f;
        float rate = chaseTarget > _chaseAlpha ? 1f / Mathf.Max(0.01f, fadeInOut.x) : 1f / Mathf.Max(0.01f, fadeInOut.y);
        _chaseAlpha = Mathf.MoveTowards(_chaseAlpha, chaseTarget, rate * dt);

        float searchTarget = showSearchTint && hunting && !chasing ? searchAlpha : 0f;
        _searchAlpha = Mathf.MoveTowards(_searchAlpha, searchTarget, dt / Mathf.Max(0.01f, fadeInOut.y));

        _pulsePhase += dt * Mathf.Lerp(pulseRate.x, pulseRate.y, _closeness) * Mathf.PI * 2f;
        UpdateChaseLoop(chasing, dt);
        _flash = Mathf.MoveTowards(_flash, 0f, dt / 0.6f);

        _pings.RemoveAll(p => p.stalker == null || Time.time - p.time > p.duration);
    }

    private void HandleHeardBark(Stalker stalker, Vector3 barkPosition)
    {
        TriggerInstinct(stalker);
    }

    private void HandleStateChanged(Stalker stalker, Stalker.State state)
    {
        _lastState.TryGetValue(stalker, out Stalker.State previous);
        _lastState[stalker] = state;

        if (previous == Stalker.State.Chase && state != Stalker.State.Chase)
            HandleChaseEnded(stalker, state);

        if (!instinctOnChaseStart || state != Stalker.State.Chase)
            return;
        if (_lastChaseInstinct.TryGetValue(stalker, out float last) && Time.time - last < chaseInstinctCooldown)
            return;
        _lastChaseInstinct[stalker] = Time.time;
        TriggerInstinct(stalker);
    }

    private void HandleChaseEnded(Stalker stalker, Stalker.State state)
    {
        if (!notifyChaseEnd)
            return;
        // Not an escape: it caught the dog, is checking a dog playing dead, or saw where the dog hid.
        if (state == Stalker.State.Caught || state == Stalker.State.Inspect)
            return;
        if (state == Stalker.State.Search && stalker.KnowsHidingSpot)
            return;
        if (_dogController != null && (_dogController.IsDead || _dogController.IsPlayingDead))
            return;
        // Another stalker is still chasing: not safe yet.
        foreach (Stalker other in Stalker.All)
        {
            if (other != stalker && other.CurrentState == Stalker.State.Chase)
                return;
        }

        _pings.RemoveAll(p => p.stalker == stalker);
        _pings.Add(new Ping { stalker = stalker, time = Time.time, duration = chaseEndDuration, color = chaseEndColor, pulse = false });
        _flashColor = chaseEndColor;
        _flashStrength = chaseEndFlash;
        _flash = 1f;

        if (chaseEndSound != null)
            _instinctSource.PlayOneShot(chaseEndSound, chaseEndVolume);
    }

    /// <summary>The dog "senses" this stalker: marker over it, edge flash and sting.</summary>
    public void TriggerInstinct(Stalker stalker)
    {
        if (!showInstinct || stalker == null)
            return;

        _pings.RemoveAll(p => p.stalker == stalker);
        _pings.Add(new Ping { stalker = stalker, time = Time.time, duration = instinctDuration, color = instinctColor, pulse = true });
        if (instinctFlash)
        {
            _flashColor = instinctColor;
            _flashStrength = 0.35f;
            _flash = 1f;
        }

        // One sting per event, even if several stalkers react at once.
        if (instinctSound != null && Time.time - _lastInstinctSound > 0.3f)
        {
            _lastInstinctSound = Time.time;
            _instinctSource.PlayOneShot(instinctSound, instinctVolume);
        }
    }

    private void UpdateChaseLoop(bool chasing, float dt)
    {
        if (chaseLoop == null)
            return;

        float target = chasing ? 1f : 0f;
        float time = chasing ? fadeInOut.x : fadeInOut.y;
        _chaseMix = Mathf.MoveTowards(_chaseMix, target, dt / Mathf.Max(0.01f, time));
        _chaseSource.volume = chaseVolume * _chaseMix;

        if (_chaseMix > 0f && !_chaseSource.isPlaying)
        {
            _chaseSource.clip = chaseLoop;
            _chaseSource.Play();
        }
        else if (_chaseMix <= 0f && _chaseSource.isPlaying)
        {
            _chaseSource.Stop();
        }
    }

    // ============================================================
    // DRAWING
    // ============================================================
    private void OnGUI()
    {
        GUI.depth = 10; // under the hiding / escape / catch fades
        if (Event.current.type != EventType.Repaint)
            return;

        _vignetteStartWanted = vignetteStart;
        EnsureTextures();
        var screen = new Rect(0f, 0f, Screen.width, Screen.height);
        Color old = GUI.color;

        if (_searchAlpha > 0.001f)
        {
            GUI.color = WithAlpha(searchColor, _searchAlpha);
            GUI.DrawTexture(screen, _vignette);
        }

        if (_chaseAlpha > 0.001f)
        {
            // Heartbeat: a quick double bump per beat.
            float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(_pulsePhase)), 6f) + 0.5f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(_pulsePhase - 0.9f)), 6f);
            GUI.color = WithAlpha(chaseColor, Mathf.Clamp01(_chaseAlpha * (1f - 0.5f * pulseStrength + pulseStrength * beat)));
            GUI.DrawTexture(screen, _vignette);
        }

        if (_flash > 0.001f)
        {
            GUI.color = WithAlpha(_flashColor, _flashStrength * _flash);
            GUI.DrawTexture(screen, _vignette);
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            foreach (Ping ping in _pings)
                DrawMarker(cam, ping);
        }

        GUI.color = old;
    }

    private void DrawMarker(Camera cam, Ping ping)
    {
        float age = (Time.time - ping.time) / ping.duration;
        float alpha = age < 0.1f ? age / 0.1f : 1f - Mathf.InverseLerp(0.6f, 1f, age);
        float scale = Screen.height / 1080f;
        float size = markerSize * scale;
        float margin = size;

        // Where the stalker's head is on screen; behind the camera = mirror it to the edge.
        Vector3 p = cam.WorldToScreenPoint(ping.stalker.transform.position + Vector3.up * 1.9f);
        var point = new Vector2(p.x, Screen.height - p.y);
        var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool offScreen = p.z < 0f || point.x < margin || point.x > Screen.width - margin || point.y < margin || point.y > Screen.height - margin;
        if (p.z < 0f)
            point = center - (point - center);
        if (offScreen)
        {
            Vector2 dir = point - center;
            if (dir.sqrMagnitude < 1f)
                dir = Vector2.down;
            float sx = (Screen.width * 0.5f - margin) / Mathf.Max(0.001f, Mathf.Abs(dir.x));
            float sy = (Screen.height * 0.5f - margin) / Mathf.Max(0.001f, Mathf.Abs(dir.y));
            point = center + dir * Mathf.Min(sx, sy);
        }

        // Instinct: expanding ring (repeats) around a steady dot. Chase end: one ring slowly widening and fading.
        float ringT = ping.pulse ? (Time.time - ping.time) * 1.4f % 1f : age;
        float ringSize = size * (ping.pulse ? Mathf.Lerp(0.6f, 1.6f, ringT) : Mathf.Lerp(0.8f, 2f, ringT));
        GUI.color = WithAlpha(ping.color, alpha * (1f - ringT) * 0.9f);
        GUI.DrawTexture(new Rect(point.x - ringSize * 0.5f, point.y - ringSize * 0.5f, ringSize, ringSize), _ring);

        float dotSize = size * 0.35f;
        GUI.color = WithAlpha(ping.color, alpha * (ping.pulse ? 1f : 0.6f));
        GUI.DrawTexture(new Rect(point.x - dotSize * 0.5f, point.y - dotSize * 0.5f, dotSize, dotSize), _dot);
    }

    private static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    private static void EnsureTextures()
    {
        if (_vignette != null && !Mathf.Approximately(_vignetteBuiltStart, _vignetteStartWanted))
        {
            Object.DestroyImmediate(_vignette);
            _vignette = null;
        }
        if (_vignette == null)
        {
            _vignetteBuiltStart = _vignetteStartWanted;
            const int n = 128;
            _vignette = NewTexture(n);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_vignetteStartWanted, 1f, d));
                    _vignette.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            _vignette.Apply();
        }

        if (_ring == null || _dot == null)
        {
            const int n = 64;
            _ring = NewTexture(n);
            _dot = NewTexture(n);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.1f);
                    float dot = Mathf.Clamp01((1f - d) * 6f);
                    _ring.SetPixel(x, y, new Color(1f, 1f, 1f, ring));
                    _dot.SetPixel(x, y, new Color(1f, 1f, 1f, dot));
                }
            }
            _ring.Apply();
            _dot.Apply();
        }
    }

    private static Texture2D NewTexture(int size)
    {
        return new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
    }
}
