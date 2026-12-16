using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>Sound categories = groups of the game mixer (Assets/Audio/GameMixer.mixer).</summary>
public enum AudioCategory { Master, Music, SFX, Player, Enemies, World, Ambience, UI }

/// <summary>
/// One per scene (Tools > Audio > Add Game Audio To Open Scene). Links the game mixer and:
/// - Routes sounds to their category: scripts call GameAudio.Route(source, category) when they create an AudioSource.
///   Without a GameAudio in the scene nothing is routed and sounds play as before.
/// - Volumes per category for the options menu: SetVolume / GetVolume (0..1, saved in PlayerPrefs "Volume_<Category>").
///   Each group's volume is the exposed mixer parameter "<Category>Volume".
/// - Listening boost: while the dog listens (DogListen), the boosted categories (Enemies, World) get louder by
///   Listen Boost Db, faded with DogListen.ListenAmount.
/// </summary>
[DefaultExecutionOrder(-50)] // before the scripts that create (and route) their AudioSources in Awake
public class GameAudio : MonoBehaviour
{
    [Header("MIXER")]
    [Tooltip("The game mixer (Assets/Audio/GameMixer.mixer). Its groups must be named like the categories.")]
    public AudioMixer mixer;

    [Header("LISTENING")]
    [Tooltip("While the dog listens (hold V), the sounds it is listening to get louder.")]
    public bool boostWhileListening = true;

    [Tooltip("Extra volume (dB) at full listen. +6 dB is about twice as loud; 3-5 dB is 'slightly louder'.")]
    [Range(0f, 12f)] public float listenBoostDb = 4f;

    [Tooltip("Categories made louder while listening.")]
    public AudioCategory[] boostedCategories = { AudioCategory.Enemies, AudioCategory.World };

    [Header("OPTIONS")]
    [Tooltip("Save the volumes set with SetVolume in PlayerPrefs and load them at start.")]
    public bool saveVolumes = true;

    /// <summary>The GameAudio of the open scene (null if there is none).</summary>
    public static GameAudio Instance
    {
        get
        {
            if (_instance == null) _instance = FindAnyObjectByType<GameAudio>();
            return _instance;
        }
    }
    private static GameAudio _instance;

    /// <summary>Current listening boost in dB (0 when not listening).</summary>
    public float CurrentListenBoost { get; private set; }

    private static readonly AudioCategory[] AllCategories = (AudioCategory[])Enum.GetValues(typeof(AudioCategory));
    private readonly Dictionary<AudioCategory, AudioMixerGroup> _groups = new Dictionary<AudioCategory, AudioMixerGroup>();
    private readonly Dictionary<AudioCategory, float> _volumes = new Dictionary<AudioCategory, float>();
    private DogListen _listen;
    private bool _started;

    // ============================================================
    // STATIC API
    // ============================================================
    /// <summary>Sends a source to a category's mixer group (does nothing without a GameAudio/mixer).</summary>
    public static void Route(AudioSource source, AudioCategory category)
    {
        if (source == null || Instance == null) return;
        AudioMixerGroup group = Instance.GetGroup(category);
        if (group != null) source.outputAudioMixerGroup = group;
    }

    /// <summary>Sets a category's volume (0..1, linear) and saves it. For the options menu.</summary>
    public static void SetVolume(AudioCategory category, float volume)
    {
        if (Instance == null) return;
        Instance._volumes[category] = Mathf.Clamp01(volume);
        if (Instance.saveVolumes)
            PlayerPrefs.SetFloat(Key(category), Instance._volumes[category]);
        Instance.Apply(category);
    }

    /// <summary>A category's volume (0..1, linear; 1 = as mixed).</summary>
    public static float GetVolume(AudioCategory category)
    {
        if (Instance == null) return 1f;
        return Instance._volumes.TryGetValue(category, out float v) ? v : 1f;
    }

    public AudioMixerGroup GetGroup(AudioCategory category)
    {
        if (_groups.Count == 0) CacheGroups();
        return _groups.TryGetValue(category, out AudioMixerGroup g) ? g : null;
    }

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Debug.LogWarning("[GameAudio] More than one GameAudio in the scene; using the first.", this);
            return;
        }
        _instance = this;
        if (mixer == null)
            Debug.LogWarning("[GameAudio] No mixer assigned: sounds are not routed (Tools > Audio > Add Game Audio To Open Scene).", this);
        CacheGroups();
        foreach (AudioCategory c in AllCategories)
            _volumes[c] = saveVolumes ? PlayerPrefs.GetFloat(Key(c), 1f) : 1f;
    }

    private void Start()
    {
        // Mixer parameters set in Awake can be ignored, so the first apply happens here.
        _listen = FindAnyObjectByType<DogListen>();
        _started = true;
        foreach (AudioCategory c in AllCategories) Apply(c);
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (!_started) return;
        float amount = boostWhileListening && _listen != null && _listen.isActiveAndEnabled ? _listen.ListenAmount : 0f;
        float boost = listenBoostDb * Mathf.Clamp01(amount);
        if (Mathf.Abs(boost - CurrentListenBoost) < 0.01f) return;
        CurrentListenBoost = boost;
        foreach (AudioCategory c in boostedCategories) Apply(c);
    }

    // ============================================================
    // HELPERS
    // ============================================================
    private void CacheGroups()
    {
        _groups.Clear();
        if (mixer == null) return;
        foreach (AudioMixerGroup g in mixer.FindMatchingGroups(string.Empty))
            if (Enum.TryParse(g.name, out AudioCategory c))
                _groups[c] = g;
    }

    private void Apply(AudioCategory category)
    {
        if (mixer == null || !_started) return;
        float db = LinearToDb(GetVolume(category));
        if (Array.IndexOf(boostedCategories, category) >= 0) db += CurrentListenBoost;
        mixer.SetFloat(category + "Volume", Mathf.Clamp(db, -80f, 20f));
    }

    private static float LinearToDb(float v) => v <= 0.0001f ? -80f : 20f * Mathf.Log10(v);

    private static string Key(AudioCategory c) => "Volume_" + c;
}
