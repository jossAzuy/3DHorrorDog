using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Listen mode: hold the key and the dog stops to listen. The world dims and loses its color, and enemies the dog
/// can HEAR show up as glowing silhouettes, even behind walls.
///
/// Based on sound, not sight (a dog's hearing reaches several times farther than ours):
/// - A running enemy is heard far away, a walking one closer, one standing still only very close (breathing).
/// - A gunshot lights the shooter up from much farther away for a moment.
/// - The glow pulses with the enemy's footsteps, and fades with distance.
/// While listening the dog walks slowly (no run/jump) and perks its ears up.
///
/// Put it on the Dog. Needs the Silhouette Material (DogHorror/ListenSilhouette shader) so builds include it.
/// </summary>
[DefaultExecutionOrder(60)] // after the Animator, slope tilt and crouch pose: the ears are layered on top
public class DogListen : MonoBehaviour
{
    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Key to listen.")]
    public KeyCode listenKey = KeyCode.V;

    [Tooltip("On: listen while the key is held. Off: the key toggles listening.")]
    public bool holdToListen = true;

    [Tooltip("Can listen from inside a hiding spot (handy to know when it's safe to come out).")]
    public bool canListenWhileHidden = true;

    // ============================================================
    // MOVEMENT
    // ============================================================
    [Header("MOVEMENT")]
    [Range(0f, 1f)]
    [Tooltip("Walk speed while listening (x normal). 0 = the dog stands still.")]
    public float moveSpeedMultiplier = 0.4f;

    [Tooltip("No running or jumping while listening.")]
    public bool blockRunAndJump = true;

    // ============================================================
    // HEARING
    // ============================================================
    [Header("HEARING")]
    [Tooltip("How far (m) a running enemy can be heard. Walking ones are heard at Walk Loudness x this.")]
    public float hearingRange = 35f;

    [Range(0f, 1f)]
    [Tooltip("Loudness of a walking enemy (a running one = 1). Also scales how far it's heard.")]
    public float walkLoudness = 0.5f;

    [Tooltip("Enemy speeds (m/s) counted as walking and as running.")]
    public Vector2 walkRunSpeed = new Vector2(1.3f, 4f);

    [Tooltip("An enemy standing still is only heard this close (m): breathing, gear rattling.")]
    public float stillHearingRange = 5f;

    [Range(0f, 1f)]
    [Tooltip("Loudness of an enemy standing still within Still Hearing Range.")]
    public float stillLoudness = 0.3f;

    [Tooltip("A gunshot makes the shooter fully loud for this long (s)...")]
    public float shotLoudTime = 1.5f;

    [Tooltip("...and heard this many times farther than Hearing Range.")]
    public float shotRangeMultiplier = 2f;

    [Range(0f, 1f)]
    [Tooltip("How much the glow pulses with the enemy's footsteps (0 = steady).")]
    public float footstepPulse = 0.35f;

    [Tooltip("Length of one enemy step (m): sets the pulse rhythm.")]
    public float stepLength = 0.8f;

    [Tooltip("Seconds for an enemy's glow to fade in/out when it starts or stops being heard.")]
    public float enemyFadeTime = 0.3f;

    // ============================================================
    // SILHOUETTE
    // ============================================================
    [Header("SILHOUETTE")]
    [Tooltip("Material with the DogHorror/ListenSilhouette shader (drawn over walls).")]
    public Material silhouetteMaterial;

    [ColorUsage(false, true)]
    [Tooltip("Glow color (the world is desaturated while listening, so near-white reads best).")]
    public Color silhouetteColor = new Color(1f, 0.9f, 0.75f, 1f);

    [Range(0f, 2f)]
    [Tooltip("Brightness of the loudest, closest enemy.")]
    public float maxIntensity = 1.1f;

    // ============================================================
    // LISTEN VISION
    // ============================================================
    [Header("LISTEN VISION")]
    [Range(-100f, 0f)]
    public float saturation = -85f;

    [Range(-3f, 0f)]
    public float exposure = -1.2f;

    public Color tint = new Color(0.85f, 0.9f, 1f, 1f);

    [Range(0f, 1f)]
    public float vignette = 0.45f;

    [Tooltip("Seconds to fade listen vision in and out.")]
    public float visionFadeTime = 0.35f;

    // ============================================================
    // EARS
    // ============================================================
    [Header("EARS")]
    [Tooltip("Lift the ears while listening.")]
    public bool perkEars = true;

    [Range(0f, 60f)]
    [Tooltip("How far the ears lift (degrees). The direction is found from the rest pose.")]
    public float earLift = 25f;

    [Tooltip("Ear root bones (all ear styles of the dog pack; missing ones are skipped).")]
    public string[] earBones =
    {
        "ear_L0_0_joint", "ear_R0_0_joint", "earFloppy_L0_0_joint", "earFloppy_R0_0_joint",
        "earWide_L0_0_joint", "earWide_R0_0_joint",
    };

    // ============================================================
    // DEBUG
    // ============================================================
    [Header("DEBUG")]
    [Tooltip("Shows each enemy's loudness and glow on screen.")]
    public bool showDebugInfo = false;

    // ============================================================
    // STATE / HOOKS
    // ============================================================
    public bool IsListening { get; private set; }

    /// <summary>0..1, fades in/out with the listen vision.</summary>
    public float ListenAmount { get; private set; }

    /// <summary>Lets a script listen without the key (tests, tutorials).</summary>
    public bool ScriptedListen { get; set; }

    public event System.Action OnListenStart;
    public event System.Action OnListenEnd;

    // ============================================================
    // INTERNAL
    // ============================================================
    private class Heard
    {
        public Stalker stalker;
        public NavMeshAgent agent;
        public Renderer[] renderers;
        public Material material;
        public bool attached;
        public float glow;        // smoothed, before the footstep pulse
        public float shown;       // what is drawn
        public float loudness;    // for debug
        public float stepPhase;
        public float lastShot = -999f;
        public System.Action<bool> shotHandler;
    }

    private struct Ear
    {
        public Transform bone;
        public Vector3 axis;
    }

    private readonly Dictionary<Stalker, Heard> _heard = new Dictionary<Stalker, Heard>();
    private readonly List<Ear> _ears = new List<Ear>();
    private DogController _dog;
    private DogHiding _hiding;
    private DogEscape _escape;
    private DogSmell _smell;
    private bool _toggled;

    private Volume _volume;
    private VolumeProfile _profile;
    private ColorAdjustments _colorAdjustments;
    private Vignette _vignette;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();
        _smell = GetComponent<DogSmell>();
        CreateVision();
    }

    private void Start()
    {
        FindEars();
    }

    private void OnDisable()
    {
        SetListeningState(false);
        ListenAmount = 0f;
        if (_volume != null)
            _volume.weight = 0f;
        foreach (Heard h in _heard.Values)
        {
            h.glow = h.shown = 0f;
            Detach(h);
            if (h.stalker != null)
                h.stalker.OnShot -= h.shotHandler;
        }
        _heard.Clear();
    }

    private void OnDestroy()
    {
        if (_volume != null)
            Destroy(_volume.gameObject);
        if (_profile != null)
            Destroy(_profile);
    }

    // ============================================================
    // LISTENING
    // ============================================================
    private void Update()
    {
        bool allowed = CanListen();
        bool wants;
        if (holdToListen)
        {
            wants = Input.GetKey(listenKey);
        }
        else
        {
            if (Input.GetKeyDown(listenKey))
                _toggled = !_toggled;
            if (!allowed)
                _toggled = false;
            wants = _toggled;
        }
        SetListeningState((wants || ScriptedListen) && allowed);

        float dt = Time.deltaTime;
        ListenAmount = Mathf.MoveTowards(ListenAmount, IsListening ? 1f : 0f, dt / Mathf.Max(0.01f, visionFadeTime));
        if (_volume != null)
            _volume.weight = ListenAmount;

        UpdateEnemies(dt);
    }

    public bool CanListen()
    {
        if (_dog != null && (_dog.IsDead || _dog.IsPlayingDead || (_dog.ActionsBlocked && !IsListening)))
            return false;
        if (_escape != null && _escape.IsEscaping)
            return false;
        if (_hiding != null && (_hiding.IsTransitioning || (_hiding.IsHidden && !canListenWhileHidden)))
            return false;
        if (_smell != null && _smell.enabled && _smell.IsSniffing)
            return false; // one sense at a time
        return true;
    }

    private void SetListeningState(bool value)
    {
        if (IsListening == value)
            return;
        IsListening = value;

        if (_dog != null)
        {
            if (value)
                _dog.SetMoveModifier(this, moveSpeedMultiplier, blockRunAndJump, blockRunAndJump);
            else
                _dog.ClearMoveModifier(this);
        }

        if (value)
            OnListenStart?.Invoke();
        else
            OnListenEnd?.Invoke();
    }

    // ============================================================
    // ENEMIES
    // ============================================================
    private void UpdateEnemies(float dt)
    {
        foreach (Stalker stalker in Stalker.All)
        {
            if (stalker != null && !_heard.ContainsKey(stalker))
                Register(stalker);
        }

        Vector3 dogPos = transform.position;
        foreach (Heard h in _heard.Values)
        {
            if (h.stalker == null)
                continue;

            float target = 0f;
            if (h.stalker.isActiveAndEnabled && ListenAmount > 0f)
            {
                float speed = 0f;
                if (h.agent != null && h.agent.enabled)
                {
                    Vector3 v = h.agent.velocity;
                    speed = new Vector2(v.x, v.z).magnitude;
                }
                h.stepPhase += dt * speed / Mathf.Max(0.1f, stepLength) * Mathf.PI;

                float loudness, range;
                if (Time.time - h.lastShot < shotLoudTime)
                {
                    loudness = 1f;
                    range = hearingRange * shotRangeMultiplier;
                }
                else if (speed > 0.15f)
                {
                    loudness = Mathf.Lerp(walkLoudness, 1f, Mathf.InverseLerp(walkRunSpeed.x, walkRunSpeed.y, speed));
                    range = hearingRange * loudness;
                }
                else
                {
                    loudness = stillLoudness;
                    range = stillHearingRange;
                }

                float distance = Vector3.Distance(dogPos, h.stalker.transform.position);
                float falloff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range, range * 0.6f, distance));
                h.loudness = loudness * falloff;
                target = h.loudness;
            }

            h.glow = Mathf.MoveTowards(h.glow, target, dt / Mathf.Max(0.01f, enemyFadeTime));
            float pulse = 1f - footstepPulse + footstepPulse * Mathf.Pow(Mathf.Abs(Mathf.Sin(h.stepPhase)), 2f);
            h.shown = h.glow * ListenAmount * maxIntensity * pulse;

            if (h.shown > 0.002f)
            {
                Attach(h);
                h.material.SetFloat(IntensityId, h.shown);
                h.material.SetColor(ColorId, silhouetteColor);
            }
            else
            {
                Detach(h);
            }
        }
    }

    private void Register(Stalker stalker)
    {
        var h = new Heard
        {
            stalker = stalker,
            agent = stalker.GetComponent<NavMeshAgent>(),
            renderers = GetSilhouetteRenderers(stalker),
        };
        h.shotHandler = _ => h.lastShot = Time.time;
        stalker.OnShot += h.shotHandler;
        if (silhouetteMaterial != null)
        {
            h.material = new Material(silhouetteMaterial) { name = "ListenSilhouette (" + stalker.name + ")" };
        }
        else
        {
            Debug.LogWarning("[DogListen] No Silhouette Material assigned: enemies won't glow.", this);
        }
        _heard[stalker] = h;
    }

    private static Renderer[] GetSilhouetteRenderers(Stalker stalker)
    {
        var list = new List<Renderer>();
        foreach (Renderer r in stalker.GetComponentsInChildren<Renderer>(true))
        {
            // Body meshes only: no lines (laser, tracers), particles or trails.
            if (r is SkinnedMeshRenderer || r is MeshRenderer)
                list.Add(r);
        }
        return list.ToArray();
    }

    // The silhouette is an extra material slot: Unity draws the mesh again with it (meshes with one part).
    private static void Attach(Heard h)
    {
        if (h.attached || h.material == null)
            return;
        foreach (Renderer r in h.renderers)
        {
            if (r == null)
                continue;
            Material[] mats = r.sharedMaterials;
            var extended = new Material[mats.Length + 1];
            mats.CopyTo(extended, 0);
            extended[mats.Length] = h.material;
            r.sharedMaterials = extended;
        }
        h.attached = true;
    }

    private static void Detach(Heard h)
    {
        if (!h.attached)
            return;
        foreach (Renderer r in h.renderers)
        {
            if (r == null)
                continue;
            var kept = new List<Material>(r.sharedMaterials);
            kept.Remove(h.material);
            r.sharedMaterials = kept.ToArray();
        }
        h.attached = false;
    }

    /// <summary>How loud this enemy currently sounds to the dog (0..1, distance included).</summary>
    public float GetLoudness(Stalker stalker)
    {
        return stalker != null && _heard.TryGetValue(stalker, out Heard h) ? h.loudness : 0f;
    }

    // ============================================================
    // EARS
    // ============================================================
    private void FindEars()
    {
        _ears.Clear();
        var all = GetComponentsInChildren<Transform>(true);
        foreach (string boneName in earBones)
        {
            foreach (Transform t in all)
            {
                if (t.name != boneName)
                    continue;
                _ears.Add(new Ear { bone = t, axis = FindLiftAxis(t) });
                break;
            }
        }
    }

    // Tries the six local axes and keeps the one that raises the ear tip the most (and a bit forward).
    private Vector3 FindLiftAxis(Transform root)
    {
        Transform tip = root;
        while (tip.childCount > 0)
            tip = tip.GetChild(0);
        if (tip == root)
            return Vector3.right;

        Vector3[] axes = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        Quaternion rest = root.localRotation;
        Vector3 start = tip.position;
        Vector3 best = Vector3.right;
        float bestScore = float.MinValue;
        foreach (Vector3 axis in axes)
        {
            root.localRotation = rest * Quaternion.AngleAxis(20f, axis);
            Vector3 delta = tip.position - start;
            float score = delta.y + 0.3f * Vector3.Dot(delta, transform.forward);
            if (score > bestScore)
            {
                bestScore = score;
                best = axis;
            }
        }
        root.localRotation = rest;
        return best;
    }

    private void LateUpdate()
    {
        if (!perkEars || ListenAmount <= 0f)
            return;
        float angle = earLift * Mathf.SmoothStep(0f, 1f, ListenAmount);
        foreach (Ear ear in _ears)
        {
            if (ear.bone != null)
                ear.bone.localRotation *= Quaternion.AngleAxis(angle, ear.axis);
        }
    }

    // ============================================================
    // LISTEN VISION
    // ============================================================
    private void CreateVision()
    {
        var go = new GameObject("ListenVision (DogListen)");
        _volume = go.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 101f;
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
        // Live-tune listen vision from the Inspector in Play mode.
        if (_colorAdjustments == null)
            return;
        _colorAdjustments.saturation.value = saturation;
        _colorAdjustments.postExposure.value = exposure;
        _colorAdjustments.colorFilter.value = tint;
        _vignette.intensity.value = vignette;
    }

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;
        var lines = new System.Text.StringBuilder("LISTEN " + (IsListening ? "ON" : "off") + " " + ListenAmount.ToString("F2"));
        foreach (Heard h in _heard.Values)
        {
            if (h.stalker != null)
                lines.Append("\n" + h.stalker.name + ": loud " + h.loudness.ToString("F2") + " glow " + h.shown.ToString("F2"));
        }
        GUI.Label(new Rect(10f, Screen.height - 120f, 400f, 110f), lines.ToString());
    }
}
