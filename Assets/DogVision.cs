using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The dog's eyes. Based on how dogs really see:
/// - Color: dogs see blue and yellow, but not red/green (a channel mixer makes reds and greens brownish).
/// - Sharpness: dogs see far things blurry (a distance blur).
/// - Motion: dogs notice movement very well. Moving things in view (<see cref="MotionTarget"/>, every Stalker gets
///   one) light up with a glow; standing still, they fade into the scene. A still enemy is hard to spot.
/// - Focus (hold the focus key): the dog stops and stares. Its eyes adapt to the dark, the blur moves away, and it
///   notices smaller movements from farther away.
/// Put it on the Dog. The post-processing volumes and materials are made at runtime.
/// </summary>
[RequireComponent(typeof(DogController))]
public class DogVision : MonoBehaviour
{
    // ============================================================
    // DOG EYES (always on)
    // ============================================================
    [Header("DOG EYES (always on)")]
    [Tooltip("Dog color vision: reds and greens turn brownish/yellow, blues stay.")]
    public bool dogColors = true;

    [Tooltip("Far things are blurry (dogs see less sharply than people).")]
    public bool distanceBlur = true;

    [Tooltip("Blur starts at this distance (m).")]
    public float blurStart = 12f;

    [Tooltip("Blur is full at this distance (m).")]
    public float blurEnd = 35f;

    // ============================================================
    // MOTION
    // ============================================================
    [Header("MOTION")]
    [Tooltip("Moving things are noticed up to this distance (m).")]
    public float motionRange = 25f;

    [Tooltip("Slower than this (m/s) isn't noticed.")]
    public float motionThreshold = 0.35f;

    [Tooltip("At this speed (m/s) the glow is full.")]
    public float motionFullSpeed = 2.5f;

    [Tooltip("Glow strength (HDR, above 1 blooms).")]
    public float glow = 1.4f;

    [Tooltip("Seconds the glow takes to fade after the target stops (an after-image).")]
    public float afterImage = 0.8f;

    // ============================================================
    // FOCUS
    // ============================================================
    [Header("FOCUS (hold key)")]
    [Tooltip("Hold to focus: the dog stops and stares.")]
    public KeyCode focusKey = KeyCode.V;

    [Tooltip("Speed multiplier while focusing (0 = the dog stands still).")]
    [Range(0f, 1f)]
    public float focusSpeedMultiplier = 0f;

    [Tooltip("Motion range while focusing (m).")]
    public float focusMotionRange = 45f;

    [Tooltip("Motion threshold while focusing (m/s): smaller movements show.")]
    public float focusMotionThreshold = 0.05f;

    [Tooltip("Brightness boost while focusing (stops): the eyes adapt to the dark.")]
    [Range(0f, 3f)]
    public float focusExposure = 0.8f;

    [Tooltip("Blur start while focusing (m).")]
    public float focusBlurStart = 35f;

    [Tooltip("Seconds to blend focus in/out.")]
    public float focusBlendTime = 0.4f;

    // ============================================================
    // PUBLIC STATE
    // ============================================================
    public bool IsFocusing { get; private set; }
    public float FocusAmount { get; private set; }

    /// <summary>Raised when the dog starts noticing a moving target (it wasn't noticed before).</summary>
    public event System.Action<MotionTarget> OnNoticedMotion;

    // ============================================================
    // INTERNAL
    // ============================================================
    private DogController _dog;
    private DogSmell _smell;
    private DogHiding _hiding;
    private DogEscape _escape;
    private Camera _camera;

    private Volume _eyesVolume, _focusVolume;
    private VolumeProfile _eyesProfile, _focusProfile;
    private ChannelMixer _channelMixer;
    private DepthOfField _eyesBlur, _focusBlur;

    private Shader _shellShader;
    private bool _scriptFocus;
    private readonly RaycastHit[] _hits = new RaycastHit[16];

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        _dog = GetComponent<DogController>();
        _smell = GetComponent<DogSmell>();
        _hiding = GetComponent<DogHiding>();
        _escape = GetComponent<DogEscape>();

        _shellShader = Shader.Find("Universal Render Pipeline/Unlit");
        CreateVolumes();
    }

    private void OnDisable()
    {
        ApplyFocus(false);
        FocusAmount = 0f;
        if (_focusVolume != null) _focusVolume.weight = 0f;
        if (_eyesVolume != null) _eyesVolume.weight = 0f;
        foreach (MotionTarget target in MotionTarget.All)
            target.SetShellsVisible(false);
    }

    private void OnEnable()
    {
        if (_eyesVolume != null)
            _eyesVolume.weight = 1f;
    }

    private void OnDestroy()
    {
        if (_eyesVolume != null) Destroy(_eyesVolume.gameObject);
        if (_focusVolume != null) Destroy(_focusVolume.gameObject);
        if (_eyesProfile != null) Destroy(_eyesProfile);
        if (_focusProfile != null) Destroy(_focusProfile);
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        bool wantsFocus = (Input.GetKey(focusKey) || _scriptFocus) && CanFocus();
        ApplyFocus(wantsFocus);
        FocusAmount = Mathf.MoveTowards(FocusAmount, IsFocusing ? 1f : 0f, dt / Mathf.Max(0.01f, focusBlendTime));
        _focusVolume.weight = FocusAmount;

        UpdateEyesSettings();
        TagStalkers();
        UpdateMotion(dt);
    }

    // ============================================================
    // FOCUS
    // ============================================================
    /// <summary>Focuses from another script (e.g. a cutscene), on top of the key.</summary>
    public void SetFocus(bool value)
    {
        _scriptFocus = value;
    }

    public bool CanFocus()
    {
        if (_dog != null && _dog.IsDead)
            return false;
        if (_escape != null && _escape.IsEscaping)
            return false;
        if (_hiding != null && _hiding.IsTransitioning)
            return false;
        return true;
    }

    private void ApplyFocus(bool value)
    {
        if (IsFocusing == value)
            return;

        IsFocusing = value;
        if (_dog == null)
            return;

        if (value)
        {
            _dog.ExternalSpeedMultiplier = focusSpeedMultiplier;
            _dog.ExternalBlockRunning = true;
        }
        else
        {
            // Give the speed back to smell if the dog is still sniffing.
            bool sniffing = _smell != null && _smell.IsSniffing;
            _dog.ExternalSpeedMultiplier = sniffing ? _smell.sniffSpeedMultiplier : 1f;
            _dog.ExternalBlockRunning = sniffing && _smell.noRunWhileSniffing;
        }
    }

    // ============================================================
    // MOTION
    // ============================================================
    private void TagStalkers()
    {
        foreach (Stalker stalker in Stalker.All)
            if (stalker.GetComponent<MotionTarget>() == null)
                stalker.gameObject.AddComponent<MotionTarget>();
    }

    private void UpdateMotion(float dt)
    {
        if (_camera == null || !_camera.isActiveAndEnabled)
            _camera = Camera.main;

        float range = Mathf.Lerp(motionRange, focusMotionRange, FocusAmount);
        float threshold = Mathf.Lerp(motionThreshold, focusMotionThreshold, FocusAmount);
        float fullSpeed = Mathf.Lerp(motionFullSpeed, motionFullSpeed * 0.5f, FocusAmount);
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 9f);

        foreach (MotionTarget target in MotionTarget.All)
        {
            if (target.ShellMaterial == null)
                target.BuildShells(CreateShellMaterial());

            float wanted = 0f;
            if (_camera != null && enabled)
            {
                float speedFactor = Mathf.Clamp01((target.Speed * target.sensitivity - threshold) / Mathf.Max(0.01f, fullSpeed - threshold));
                if (speedFactor > 0f && IsInView(target, range, out float distance))
                {
                    float distanceFactor = 1f - Mathf.Clamp01((distance - range * 0.6f) / (range * 0.4f));
                    wanted = speedFactor * distanceFactor;
                }
            }

            bool wasNoticed = target.Noticed > 0.05f;
            float rate = wanted > target.Noticed ? 1f / 0.15f : 1f / Mathf.Max(0.05f, afterImage);
            target.Noticed = Mathf.MoveTowards(target.Noticed, wanted, rate * dt);

            if (!wasNoticed && target.Noticed > 0.05f)
                OnNoticedMotion?.Invoke(target);

            bool visible = target.Noticed > 0.01f;
            target.SetShellsVisible(visible);
            if (visible)
            {
                Color c = target.color * (glow * pulse);
                c.a = target.Noticed;
                target.ShellMaterial.SetColor("_BaseColor", c);
            }
        }
    }

    /// <summary>In front of the camera, within range of the dog, and not behind a wall.</summary>
    private bool IsInView(MotionTarget target, float range, out float distance)
    {
        Vector3 center = target.transform.position + Vector3.up * 1f;
        distance = Vector3.Distance(transform.position, center);
        if (distance > range)
            return false;

        Vector3 viewport = _camera.WorldToViewportPoint(center);
        if (viewport.z <= 0f || viewport.x < -0.1f || viewport.x > 1.1f || viewport.y < -0.1f || viewport.y > 1.1f)
            return false;

        // Line of sight from the camera; the dog and the target itself don't block it.
        Vector3 from = _camera.transform.position;
        Vector3 to = center - from;
        int count = Physics.RaycastNonAlloc(from, to.normalized, _hits, to.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = _hits[i].transform;
            if (hit.IsChildOf(transform) || hit.IsChildOf(target.transform))
                continue;
            return false;
        }

        return true;
    }

    private Material CreateShellMaterial()
    {
        var material = new Material(_shellShader != null ? _shellShader : Shader.Find("Sprites/Default"))
        {
            name = "MotionShell (runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };

        // Additive transparent: the glow adds light on top of the target.
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        return material;
    }

    // ============================================================
    // POST-PROCESSING
    // ============================================================
    private void CreateVolumes()
    {
        // Always-on dog eyes.
        _eyesVolume = CreateVolume("DogEyes (DogVision)", 90f, out _eyesProfile);
        _eyesVolume.weight = 1f;

        _channelMixer = _eyesProfile.Add<ChannelMixer>(true);
        _eyesBlur = _eyesProfile.Add<DepthOfField>(true);
        _eyesBlur.mode.Override(DepthOfFieldMode.Gaussian);
        _eyesBlur.gaussianMaxRadius.Override(1f);
        _eyesBlur.highQualitySampling.Override(false);

        // Focus: brighter, sharper, slightly tighter vignette.
        _focusVolume = CreateVolume("DogFocus (DogVision)", 95f, out _focusProfile);
        _focusVolume.weight = 0f;

        _focusBlur = _focusProfile.Add<DepthOfField>(true);
        _focusBlur.mode.Override(DepthOfFieldMode.Gaussian);

        var focusColor = _focusProfile.Add<ColorAdjustments>(true);
        focusColor.postExposure.Override(focusExposure);
        focusColor.contrast.Override(10f);

        var focusVignette = _focusProfile.Add<Vignette>(true);
        focusVignette.intensity.Override(0.35f);
        focusVignette.smoothness.Override(0.5f);

        UpdateEyesSettings();
    }

    private static Volume CreateVolume(string name, float priority, out VolumeProfile profile)
    {
        var go = new GameObject(name);
        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.hideFlags = HideFlags.HideAndDontSave;
        volume.sharedProfile = profile;
        return volume;
    }

    /// <summary>Applies the Inspector settings (also live in Play mode).</summary>
    private void UpdateEyesSettings()
    {
        if (_channelMixer == null)
            return;

        // Dichromatic (blue/yellow) dog vision, red and green mixed together.
        _channelMixer.active = dogColors;
        _channelMixer.redOutRedIn.Override(62.5f);
        _channelMixer.redOutGreenIn.Override(37.5f);
        _channelMixer.redOutBlueIn.Override(0f);
        _channelMixer.greenOutRedIn.Override(70f);
        _channelMixer.greenOutGreenIn.Override(30f);
        _channelMixer.greenOutBlueIn.Override(0f);
        _channelMixer.blueOutRedIn.Override(0f);
        _channelMixer.blueOutGreenIn.Override(30f);
        _channelMixer.blueOutBlueIn.Override(70f);

        _eyesBlur.active = distanceBlur;
        _eyesBlur.gaussianStart.Override(blurStart);
        _eyesBlur.gaussianEnd.Override(blurEnd);

        _focusBlur.active = distanceBlur;
        _focusBlur.gaussianStart.Override(focusBlurStart);
        _focusBlur.gaussianEnd.Override(focusBlurStart + (blurEnd - blurStart));

        if (_focusProfile.TryGet(out ColorAdjustments focusColor))
            focusColor.postExposure.Override(focusExposure);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.9f, 0.5f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, motionRange);
    }
}
