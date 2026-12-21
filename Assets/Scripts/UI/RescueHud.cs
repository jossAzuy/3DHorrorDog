using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Demo objective HUD: a "SOLDIERS RESCUED" panel with one icon per survivor (green = rescued, grey = pending) and a
/// "Progress x/y" line, plus a confirmation chime and an icon pop when a soldier is extracted.
/// Survivors = the MissionDirector's Extract steps in order, or every ExtractionPoint in the scene if there is no
/// MissionDirector. Adds itself at runtime to scenes that have ExtractionPoints (autoInstall), so no scene setup is
/// needed; add it to an object by hand to change its settings.
/// </summary>
public class RescueHud : MonoBehaviour
{
    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
    public enum Style { Compact, Full }

    // ============================================================
    // LAYOUT
    // ============================================================
    [Header("Layout")]
    [Tooltip("Show the panel.")]
    public bool showHud = true;

    [Tooltip("Compact = a slim translucent bar (\"RESCUED\", small icons, count); Full = the bigger panel with " +
             "Rescued / Pending labels and a Progress line.")]
    public Style style = Style.Compact;

    [Tooltip("Screen corner the panel sits in.")]
    public Corner corner = Corner.TopLeft;

    [Tooltip("Distance (px at 1080p) from the screen edges.")]
    public float margin = 20f;

    [Tooltip("Panel size multiplier. Sizes are in pixels at 1080p and scale with the screen height.")]
    public float scale = 1f;

    [Tooltip("Panel width (px at 1080p).")]
    public float panelWidth = 330f;

    [Tooltip("Full style: panel background opacity (0..1).")]
    [Range(0f, 1f)] public float opacity = 0.9f;

    [Tooltip("Compact style: bar background opacity (0..1).")]
    [Range(0f, 1f)] public float compactOpacity = 0.45f;

    [Tooltip("Compact style: the bar's label.")]
    public string compactTitle = "RESCUED";

    [Tooltip("Fade the HUD back after idleDelay seconds without a rescue; it lights up fully again on each rescue.")]
    public bool fadeWhenIdle = true;

    [Tooltip("Seconds after the start or the last rescue before it fades back.")]
    public float idleDelay = 6f;

    [Tooltip("How visible it stays when faded back (0 = hidden, 1 = no fade).")]
    [Range(0f, 1f)] public float idleAlpha = 0.45f;

    [Tooltip("Panel title.")]
    public string title = "SOLDIERS RESCUED";

    [Tooltip("Label under a rescued soldier's icon.")]
    public string rescuedLabel = "Rescued";

    [Tooltip("Label under a soldier who hasn't been rescued yet.")]
    public string pendingLabel = "Pending";

    [Tooltip("Label of the progress line.")]
    public string progressLabel = "Progress";

    [Tooltip("Hide the panel this many seconds after the mission ends (the end card takes over). Negative = keep it.")]
    public float hideAfterMissionEnd = 1.5f;

    // ============================================================
    // COLORS
    // ============================================================
    [Header("Colors")]
    public Color panelColor = new Color(0.14f, 0.16f, 0.18f, 1f);
    public Color rescuedColor = new Color(0.22f, 0.43f, 0.31f, 1f);
    public Color pendingColor = new Color(0.29f, 0.31f, 0.34f, 1f);
    public Color textColor = new Color(0.95f, 0.95f, 0.95f, 1f);
    public Color dividerColor = new Color(1f, 1f, 1f, 0.25f);

    // ============================================================
    // FEEDBACK
    // ============================================================
    [Header("Rescue feedback")]
    [Tooltip("Play a confirmation sound when a soldier is rescued.")]
    public bool playSound = true;

    [Tooltip("Confirmation sound. Empty = a soft two-note chime generated at runtime.")]
    public AudioClip rescueClip;

    [Tooltip("Volume of the confirmation sound.")]
    [Range(0f, 1f)] public float soundVolume = 0.7f;

    [Tooltip("Seconds the rescued icon pops and glows after a rescue (also briefly brightens the whole panel).")]
    public float popTime = 0.8f;

    [Tooltip("Adds this HUD at runtime to any scene with ExtractionPoints that doesn't have one yet.")]
    public bool autoInstall = true;

    // ============================================================
    // RUNTIME
    // ============================================================
    /// <summary>Soldiers rescued so far / in total.</summary>
    public int RescuedCount { get; private set; }
    public int TotalCount => _points.Count;
    public event System.Action<int, int> OnRescueCounted;

    private readonly List<ExtractionPoint> _points = new List<ExtractionPoint>();
    private readonly List<float> _poppedAt = new List<float>();
    private MissionDirector _mission;
    private float _missionEndAt = -1f;
    private float _lastChangeAt;
    private AudioSource _audio;
    private Texture2D _round, _person, _white;
    private GUIStyle _titleStyle, _labelStyle, _progressStyle, _countStyle, _compactLabelStyle, _compactCountStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallOnFirstScene()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        AutoInstall();
    }

    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => AutoInstall();

    private static void AutoInstall()
    {
        if (FindAnyObjectByType<RescueHud>(FindObjectsInactive.Include) != null)
            return;
        if (FindAnyObjectByType<ExtractionPoint>() == null)
            return;
        var host = FindAnyObjectByType<MissionDirector>();
        GameObject go = host != null ? host.gameObject : new GameObject("RescueHud");
        go.AddComponent<RescueHud>();
    }

    private void Start()
    {
        _mission = FindAnyObjectByType<MissionDirector>();
        CollectSurvivors();
        foreach (ExtractionPoint p in _points)
            _poppedAt.Add(-100f);
        RescuedCount = CountRescued();
        _lastChangeAt = Time.time;
        ExtractionPoint.OnAnyExtracted += HandleExtracted;
        if (_mission != null)
            _mission.OnMissionComplete += HandleMissionComplete;
    }

    private void OnDestroy()
    {
        ExtractionPoint.OnAnyExtracted -= HandleExtracted;
        if (_mission != null)
            _mission.OnMissionComplete -= HandleMissionComplete;
        if (_round != null) Destroy(_round);
        if (_person != null) Destroy(_person);
        if (_white != null) Destroy(_white);
    }

    private void CollectSurvivors()
    {
        _points.Clear();
        if (_mission != null)
            foreach (MissionDirector.Step s in _mission.steps)
                if (s.goal == MissionDirector.Goal.Extract && s.extraction != null && !_points.Contains(s.extraction))
                    _points.Add(s.extraction);
        if (_points.Count == 0)
        {
            _points.AddRange(FindObjectsByType<ExtractionPoint>(FindObjectsSortMode.None));
            _points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }
    }

    private int CountRescued()
    {
        int n = 0;
        foreach (ExtractionPoint p in _points)
            if (p != null && p.IsComplete)
                n++;
        return n;
    }

    private void HandleExtracted(ExtractionPoint point, Draggable body)
    {
        int i = _points.IndexOf(point);
        if (i < 0)
            return;
        _poppedAt[i] = Time.time;
        _lastChangeAt = Time.time;
        RescuedCount = CountRescued();
        OnRescueCounted?.Invoke(RescuedCount, TotalCount);
        if (playSound)
            PlayConfirm();
    }

    private void HandleMissionComplete() => _missionEndAt = Time.time;

    private void Update()
    {
        // Objectives can be reset (ExtractionPoint.ResetObjective): keep the count true without an event.
        int n = CountRescued();
        if (n != RescuedCount)
            RescuedCount = n;
    }

    // ============================================================
    // SOUND
    // ============================================================
    /// <summary>Plays the rescue confirmation (also for tests).</summary>
    public void PlayConfirm()
    {
        if (_audio == null)
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            GameAudio.Route(_audio, AudioCategory.UI);
        }
        if (rescueClip == null)
            rescueClip = MakeChime();
        _audio.PlayOneShot(rescueClip, soundVolume);
    }

    /// <summary>Soft rising two-note bell (G5 then D6) with a quiet octave shimmer: "done, good".</summary>
    private static AudioClip MakeChime()
    {
        const int rate = 44100;
        const float length = 1.3f;
        int samples = Mathf.CeilToInt(rate * length);
        var data = new float[samples];
        AddBell(data, rate, 0.00f, 783.99f, 0.55f);
        AddBell(data, rate, 0.14f, 1174.66f, 0.6f);
        float peak = 0f;
        foreach (float v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
        if (peak > 0f)
            for (int i = 0; i < samples; i++) data[i] *= 0.85f / peak;
        AudioClip clip = AudioClip.Create("rescue_confirm", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static void AddBell(float[] data, int rate, float start, float freq, float amp)
    {
        int s0 = Mathf.RoundToInt(start * rate);
        for (int i = s0; i < data.Length; i++)
        {
            float t = (i - s0) / (float)rate;
            float attack = Mathf.Clamp01(t / 0.006f);
            float env = attack * Mathf.Exp(-t * 4.2f);
            float w = 2f * Mathf.PI * freq * t;
            float v = Mathf.Sin(w) + 0.35f * Mathf.Sin(2f * w) * Mathf.Exp(-t * 6f) + 0.12f * Mathf.Sin(3.01f * w) * Mathf.Exp(-t * 9f);
            data[i] += amp * env * v;
        }
    }

    // ============================================================
    // DRAWING
    // ============================================================
    private void OnGUI()
    {
        if (!showHud || _points.Count == 0 || Event.current.type != EventType.Repaint)
            return;

        // fade = everything (mission end, idle); the panel background also gets its own opacity.
        float fade = 1f;
        if (_missionEndAt >= 0f && hideAfterMissionEnd >= 0f)
            fade *= Mathf.Clamp01(1f - (Time.time - _missionEndAt - hideAfterMissionEnd) / 0.6f);
        if (fadeWhenIdle)
        {
            float idle = Time.time - _lastChangeAt - idleDelay;
            fade *= Mathf.Lerp(1f, idleAlpha, Mathf.Clamp01(idle / 1.2f));
        }
        if (fade <= 0.001f)
            return;

        EnsureAssets();
        float k = Screen.height / 1080f * Mathf.Max(0.1f, scale);
        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));

        // Brief glow after a rescue.
        float glow = 0f;
        for (int i = 0; i < _poppedAt.Count; i++)
            glow = Mathf.Max(glow, 1f - Mathf.Clamp01((Time.time - _poppedAt[i]) / Mathf.Max(0.01f, popTime * 1.5f)));

        if (style == Style.Compact)
            DrawCompact(k, fade, glow);
        else
            DrawFull(k, fade, glow);

        GUI.color = oldColor;
        GUI.matrix = oldMatrix;
    }

    private Vector2 Place(float k, float w, float h)
    {
        float sw = Screen.width / k, sh = Screen.height / k;
        float x = corner == Corner.TopLeft || corner == Corner.BottomLeft ? margin : sw - margin - w;
        float y = corner == Corner.TopLeft || corner == Corner.TopRight ? margin : sh - margin - h;
        return new Vector2(x, y);
    }

    private float Pop(int i, bool done)
    {
        float since = Time.time - _poppedAt[i];
        return done && since >= 0f && since < popTime ? Mathf.Sin(Mathf.Clamp01(since / popTime) * Mathf.PI) : 0f;
    }

    private void DrawIcon(float cx, float cy, float icon, bool done, float pop, float fade, float radius)
    {
        float size = icon * (1f + 0.25f * pop);
        Rect r = new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size);
        Color c = done ? Color.Lerp(rescuedColor, new Color(0.45f, 0.8f, 0.55f, 1f), pop) : pendingColor;
        DrawRound(r, c, fade, radius * size / icon);
        GUI.color = new Color(textColor.r, textColor.g, textColor.b, fade * (done ? 1f : 0.7f));
        float g = size * 0.66f;
        GUI.DrawTexture(new Rect(cx - g * 0.5f, cy - g * 0.5f, g, g), _person);
    }

    /// <summary>Slim one-row bar: "RESCUED" + small icons + count.</summary>
    private void DrawCompact(float k, float fade, float glow)
    {
        const float pad = 10f, icon = 22f, iconGap = 5f, h = 38f;
        int count = _points.Count;
        string countText = $"{RescuedCount}/{count}";
        float labelW = _compactLabelStyle.CalcSize(new GUIContent(compactTitle)).x;
        float countW = _compactCountStyle.CalcSize(new GUIContent(countText)).x;
        float w = pad + labelW + 10f + count * icon + (count - 1) * iconGap + 10f + countW + pad;
        Vector2 p = Place(k, w, h);
        Color panel = Color.Lerp(panelColor * 0.55f, rescuedColor, glow * 0.5f); // darker: it's translucent
        panel.a = Mathf.Lerp(compactOpacity, Mathf.Max(compactOpacity, 0.85f), glow);
        DrawRound(new Rect(p.x, p.y, w, h), panel, fade, h * 0.5f);

        float cx = p.x + pad;
        Text(new Rect(cx, p.y, labelW + 2f, h), compactTitle, _compactLabelStyle, fade * 0.8f);
        cx += labelW + 10f;
        for (int i = 0; i < count; i++)
        {
            bool done = _points[i] != null && _points[i].IsComplete;
            DrawIcon(cx + icon * 0.5f, p.y + h * 0.5f, icon, done, Pop(i, done), fade, 6f);
            cx += icon + iconGap;
        }
        cx += 10f - iconGap;
        Text(new Rect(cx, p.y, countW + 2f, h), countText, _compactCountStyle, fade);
    }

    /// <summary>The bigger panel from the reference: title, icons with Rescued/Pending, divider, Progress x/y.</summary>
    private void DrawFull(float k, float fade, float glow)
    {
        const float pad = 18f, titleH = 24f, icon = 58f, labelH = 22f, gap = 10f, progressH = 30f;
        float w = panelWidth;
        float h = pad + titleH + gap + icon + 6f + labelH + gap + 1f + gap + progressH + pad - 6f;
        Vector2 p = Place(k, w, h);
        Color panel = Color.Lerp(panelColor, rescuedColor, glow * 0.35f);
        panel.a = opacity;
        DrawRound(new Rect(p.x, p.y, w, h), panel, fade, 10f);

        float cy = p.y + pad;
        Text(new Rect(p.x + pad, cy, w - 2f * pad, titleH), title, _titleStyle, fade);
        cy += titleH + gap;

        int count = _points.Count;
        float colW = (w - 2f * pad) / count;
        for (int i = 0; i < count; i++)
        {
            bool done = _points[i] != null && _points[i].IsComplete;
            float cx = p.x + pad + colW * (i + 0.5f);
            DrawIcon(cx, cy + icon * 0.5f, icon, done, Pop(i, done), fade, 8f);
            Text(new Rect(cx - colW * 0.5f, cy + icon + 6f, colW, labelH), done ? rescuedLabel : pendingLabel, _labelStyle, fade);
        }
        cy += icon + 6f + labelH + gap;

        GUI.color = new Color(dividerColor.r, dividerColor.g, dividerColor.b, dividerColor.a * fade);
        GUI.DrawTexture(new Rect(p.x + pad, cy, w - 2f * pad, 1f), _white);
        cy += 1f + gap;

        Text(new Rect(p.x + pad, cy, w - 2f * pad, progressH), progressLabel, _progressStyle, fade);
        Text(new Rect(p.x + pad, cy, w - 2f * pad, progressH), $"{RescuedCount}/{count}", _countStyle, fade);
    }

    private void Text(Rect r, string text, GUIStyle style, float fade)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.5f * fade);
        GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, style);
        GUI.color = new Color(textColor.r, textColor.g, textColor.b, fade);
        GUI.Label(r, text, style);
    }

    private void DrawRound(Rect r, Color c, float fade, float radius)
    {
        GUI.color = new Color(c.r, c.g, c.b, c.a * fade);
        // 9-slice the rounded texture so corners keep their radius at any size.
        GUI.DrawTexture(r, _round, ScaleMode.StretchToFill, true, 0f, GUI.color, Vector4.zero, radius);
    }

    private void EnsureAssets()
    {
        if (_white == null)
        {
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
        }
        if (_round == null)
            _round = _white; // DrawTexture's borderRadius rounds the corners
        if (_person == null)
            _person = MakePersonIcon(96);
        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            _progressStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _countStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _compactLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _compactCountStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            foreach (GUIStyle s in new[] { _titleStyle, _labelStyle, _progressStyle, _countStyle, _compactLabelStyle, _compactCountStyle })
            {
                s.normal.textColor = Color.white;
                s.wordWrap = false;
                s.clipping = TextClipping.Overflow;
            }
        }
    }

    /// <summary>Outline "person" glyph (head ring + shoulders), anti-aliased, white on transparent.</summary>
    private static Texture2D MakePersonIcon(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; // mipmaps: drawn small in the compact bar
        float s = size;
        Vector2 head = new Vector2(0.5f, 0.66f) * s;
        float headR = 0.15f * s, stroke = 0.055f * s;
        Vector2 body = new Vector2(0.5f, 0.12f) * s;
        float bodyR = 0.27f * s;
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float dHead = Mathf.Abs(Vector2.Distance(p, head) - headR) - stroke * 0.5f;
                float dBody = Mathf.Abs(Vector2.Distance(p, body) - bodyR) - stroke * 0.5f;
                if (p.y < body.y + stroke * 0.2f)
                    dBody = float.MaxValue; // shoulders only: the arc above the body's center
                float d = Mathf.Min(dHead, dBody);
                float a = Mathf.Clamp01(0.5f - d);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}
