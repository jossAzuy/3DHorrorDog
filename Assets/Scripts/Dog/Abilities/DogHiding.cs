using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lets the dog hide in HidingSpots (under cars, beds...).
///
/// Near a spot, press the hide key: the screen fades to black, the dog is moved to the spot's
/// Hide Point, and the camera looks out from the spot's View Point (the player can look around
/// a little). Press the key again to fade back out and leave through the Exit Point.
///
/// The dog has no crouch animation, so the fade hides the moment it gets in or out.
/// Enemies can check IsHidden (or listen to OnHide / OnUnhide).
///
/// Put this on the Dog object (the one with DogController).
/// </summary>
[DisallowMultipleComponent]
public class DogHiding : MonoBehaviour
{
    // ============================================================
    // REFERENCES
    // ============================================================
    [Header("REFERENCES")]
    [Tooltip("Found automatically if empty.")]
    public DogController dog;

    [Tooltip("The follow camera; turned off while hidden. Found automatically if empty (DogController's Camera Rig, or the main camera).")]
    public ThirdPersonCamera cameraRig;

    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Press near a hiding spot to hide; press again to come out.")]
    public KeyCode hideKey = KeyCode.E;

    // ============================================================
    // FADE
    // ============================================================
    [Header("FADE")]
    [Tooltip("Seconds to fade to black before getting in or out.")]
    public float fadeOutTime = 0.35f;

    [Tooltip("Seconds the screen stays fully black while the dog and camera are moved.")]
    public float blackHoldTime = 0.2f;

    [Tooltip("Seconds to fade back in.")]
    public float fadeInTime = 0.45f;

    public Color fadeColor = Color.black;

    // ============================================================
    // WHILE HIDDEN
    // ============================================================
    [Header("WHILE HIDDEN")]
    [Tooltip("Hides the dog's model while hidden, so the camera at its head doesn't see the inside of the head.")]
    public bool hideDogModel = true;

    [Tooltip("Mouse sensitivity for looking around while hidden.")]
    public float lookSensitivity = 1.5f;

    [Tooltip("How quickly the hidden view follows the mouse. Higher = snappier.")]
    public float lookSharpness = 10f;

    [Tooltip("Camera near clip plane while hidden, so nearby parts (car underside, wheels) don't get cut off.")]
    public float hiddenNearClipPlane = 0.05f;

    // ============================================================
    // PROMPT
    // ============================================================
    [Header("PROMPT")]
    [Tooltip("Shows '[E] Hide' near a spot and '[E] Leave' while hidden.")]
    public bool showPrompt = true;

    // ============================================================
    // STATE / EVENTS
    // ============================================================
    /// <summary>True while the dog is hidden (fully inside a spot).</summary>
    public bool IsHidden { get; private set; }

    /// <summary>True while fading in or out of a spot.</summary>
    public bool IsTransitioning { get; private set; }

    /// <summary>The spot the dog is in (or getting into), else null.</summary>
    public HidingSpot CurrentSpot { get; private set; }

    /// <summary>The closest free spot in range, if any (what the prompt refers to).</summary>
    public HidingSpot NearbySpot { get; private set; }

    public event System.Action<HidingSpot> OnHide;
    public event System.Action<HidingSpot> OnUnhide;

    // ============================================================
    // INTERNAL
    // ============================================================
    private static readonly int MovementHash = Animator.StringToHash("Movement_f");

    private Camera _cam;
    private CharacterController _controller;
    private Renderer[] _renderers;
    private bool[] _rendererWasEnabled;

    private float _fade; // 0 = clear, 1 = fully covered

    private Vector3 _entryPosition;
    private Quaternion _entryRotation;

    private bool _cameraOverride;
    private Vector3 _viewPosition;
    private Quaternion _viewRotation;
    private float _targetLookYaw, _targetLookPitch;
    private float _lookYaw, _lookPitch;

    private float _savedFov;
    private float _savedNearClip;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        if (dog == null)
            dog = GetComponent<DogController>();

        _controller = GetComponent<CharacterController>();

        if (cameraRig == null && dog != null)
            cameraRig = dog.cameraRig;
        if (cameraRig == null && Camera.main != null)
            cameraRig = Camera.main.GetComponent<ThirdPersonCamera>();

        _cam = cameraRig != null ? cameraRig.GetComponent<Camera>() : Camera.main;

        if (_cam == null)
            Debug.LogWarning("[DogHiding] No camera found: hiding will work but the view won't move.", this);
    }

    private void OnDisable()
    {
        // Never leave the dog stuck hidden (or the screen black) if this gets turned off.
        StopAllCoroutines();
        if (IsHidden || IsTransitioning)
            ExitImmediately();
        _fade = 0f;
    }

    private void Update()
    {
        if (IsTransitioning)
            return;

        if (IsHidden)
        {
            NearbySpot = null;
            if (Input.GetKeyDown(hideKey))
                StartCoroutine(ExitRoutine());
            return;
        }

        NearbySpot = CanHide() ? FindNearestSpot() : null;

        if (NearbySpot != null && Input.GetKeyDown(hideKey))
            StartCoroutine(HideRoutine(NearbySpot));
    }

    private void LateUpdate()
    {
        if (_cameraOverride)
            UpdateHiddenView(Time.deltaTime);
    }

    // ============================================================
    // FINDING SPOTS
    // ============================================================
    private bool CanHide()
    {
        if (dog == null)
            return true;

        return dog.enabled && !dog.IsDead && !dog.IsPlayingDead && !dog.ActionsBlocked && dog.IsGrounded;
    }

    private HidingSpot FindNearestSpot()
    {
        HidingSpot best = null;
        float bestDistance = float.MaxValue;
        Vector3 position = transform.position;

        foreach (HidingSpot spot in HidingSpot.All)
        {
            if (spot == null || spot.IsOccupied)
                continue;

            float distance = spot.FlatDistanceTo(position);
            if (distance <= spot.interactRadius && distance < bestDistance)
            {
                best = spot;
                bestDistance = distance;
            }
        }

        return best;
    }

    // ============================================================
    // HIDE / EXIT
    // ============================================================
    private IEnumerator HideRoutine(HidingSpot spot)
    {
        IsTransitioning = true;
        CurrentSpot = spot;
        spot.IsOccupied = true;

        // Stop the dog where it is while the screen goes dark.
        SetDogControl(false);

        yield return FadeTo(1f, fadeOutTime);

        // --- Fully black: move everything ---
        _entryPosition = transform.position;
        _entryRotation = transform.rotation;

        Transform hide = spot.HideTransform;
        PlaceDog(hide.position, FlatRotation(hide.forward), keepControllerOff: true);

        if (hideDogModel)
            SetModelVisible(false);

        BeginCameraOverride(spot);

        IsHidden = true;
        OnHide?.Invoke(spot);

        yield return Hold(blackHoldTime);
        yield return FadeTo(0f, fadeInTime);

        IsTransitioning = false;
    }

    private IEnumerator ExitRoutine()
    {
        IsTransitioning = true;

        yield return FadeTo(1f, fadeOutTime);

        // --- Fully black: put everything back ---
        HidingSpot spot = CurrentSpot;
        LeaveSpot(spot);

        yield return Hold(blackHoldTime);
        yield return FadeTo(0f, fadeInTime);

        IsTransitioning = false;
    }

    /// <summary>Leaves the hiding spot at once (no fade), e.g. when an enemy pulls the dog out.</summary>
    public void ForceExit()
    {
        if (CurrentSpot == null && !IsHidden && !IsTransitioning)
            return;

        StopAllCoroutines();
        _fade = 0f;
        ExitImmediately();
    }

    /// <summary>Restores the dog, model and camera without any fade.</summary>
    private void ExitImmediately()
    {
        LeaveSpot(CurrentSpot);
        IsTransitioning = false;
    }

    private void LeaveSpot(HidingSpot spot)
    {
        bool wasMoved = IsHidden;

        Vector3 exitPosition = _entryPosition;
        Quaternion exitRotation = _entryRotation;
        if (spot != null && spot.exitPoint != null)
        {
            exitPosition = spot.exitPoint.position;
            exitRotation = FlatRotation(spot.exitPoint.forward);
        }

        SetModelVisible(true);
        EndCameraOverride();

        if (wasMoved)
            PlaceDog(exitPosition, exitRotation, keepControllerOff: false);

        SetDogControl(true);

        // The follow camera was off while hidden: put it straight behind the dog.
        if (cameraRig != null)
            cameraRig.SnapBehindTarget();

        if (spot != null)
            spot.IsOccupied = false;

        IsHidden = false;
        CurrentSpot = null;

        if (spot != null)
            OnUnhide?.Invoke(spot);
    }

    private void PlaceDog(Vector3 position, Quaternion rotation, bool keepControllerOff)
    {
        // The CharacterController must be off to teleport; while hidden it stays off so the
        // dog doesn't collide with (or get pushed out of) the car it's under.
        if (_controller != null)
            _controller.enabled = false;

        transform.SetPositionAndRotation(position, rotation);

        if (_controller != null && !keepControllerOff)
            _controller.enabled = true;
    }

    private void SetDogControl(bool active)
    {
        if (dog == null)
            return;

        if (!active && dog.animator != null)
            dog.animator.SetFloat(MovementHash, 0f); // idle instead of walking in place

        if (active && !dog.enabled)
        {
            dog.enabled = true;
            dog.Teleport(transform.position, transform.rotation); // clears leftover speed/fall
        }
        else if (!active)
        {
            dog.enabled = false;
        }
    }

    private void SetModelVisible(bool visible)
    {
        if (!visible)
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _rendererWasEnabled = new bool[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _rendererWasEnabled[i] = _renderers[i].enabled;
                _renderers[i].enabled = false;
            }
        }
        else if (_renderers != null)
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    _renderers[i].enabled = _rendererWasEnabled[i];
            }
            _renderers = null;
        }
    }

    // ============================================================
    // CAMERA
    // ============================================================
    private void BeginCameraOverride(HidingSpot spot)
    {
        if (_cam == null)
            return;

        if (cameraRig != null)
            cameraRig.enabled = false;

        spot.GetView(out _viewPosition, out _viewRotation);
        _targetLookYaw = _targetLookPitch = _lookYaw = _lookPitch = 0f;

        _savedFov = _cam.fieldOfView;
        _savedNearClip = _cam.nearClipPlane;
        if (spot.hiddenFieldOfView > 0f)
            _cam.fieldOfView = spot.hiddenFieldOfView;
        if (hiddenNearClipPlane > 0f)
            _cam.nearClipPlane = hiddenNearClipPlane;

        _cameraOverride = true;
        UpdateHiddenView(0f);
    }

    private void EndCameraOverride()
    {
        if (!_cameraOverride)
            return;

        _cameraOverride = false;

        if (_cam != null)
        {
            _cam.fieldOfView = _savedFov;
            _cam.nearClipPlane = _savedNearClip;
        }

        if (cameraRig != null)
            cameraRig.enabled = true;
    }

    private void UpdateHiddenView(float dt)
    {
        if (_cam == null)
            return;

        HidingSpot spot = CurrentSpot;
        float yawLimit = spot != null ? spot.lookYawLimit : 0f;
        float pitchLimit = spot != null ? spot.lookPitchLimit : 0f;

        // No looking around while the screen is fading.
        if (!IsTransitioning)
        {
            Vector2 look = ReadLookDegrees();
            _targetLookYaw = Mathf.Clamp(_targetLookYaw + look.x, -yawLimit, yawLimit);
            _targetLookPitch = Mathf.Clamp(_targetLookPitch - look.y, -pitchLimit, pitchLimit);
        }

        float t = dt <= 0f || lookSharpness <= 0f ? 1f : 1f - Mathf.Exp(-lookSharpness * dt);
        _lookYaw = Mathf.Lerp(_lookYaw, _targetLookYaw, t);
        _lookPitch = Mathf.Lerp(_lookPitch, _targetLookPitch, t);

        // Yaw around world up, pitch around the camera's own right axis (no roll).
        Quaternion rotation = Quaternion.AngleAxis(_lookYaw, Vector3.up) * _viewRotation *
                              Quaternion.AngleAxis(_lookPitch, Vector3.right);

        _cam.transform.SetPositionAndRotation(_viewPosition, rotation);
    }

    /// <summary>Mouse movement this frame, in degrees (same scale as ThirdPersonCamera).</summary>
    private Vector2 ReadLookDegrees()
    {
        Vector2 degrees = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
            degrees += Mouse.current.delta.ReadValue() * 0.1f * lookSensitivity;
#elif ENABLE_LEGACY_INPUT_MANAGER
        degrees.x += Input.GetAxis("Mouse X") * lookSensitivity;
        degrees.y += Input.GetAxis("Mouse Y") * lookSensitivity;
#endif

        return degrees;
    }

    // ============================================================
    // FADE
    // ============================================================
    private IEnumerator FadeTo(float target, float duration)
    {
        float start = _fade;
        if (duration <= 0f)
        {
            _fade = target;
            yield break;
        }

        for (float time = 0f; time < duration; time += Time.deltaTime)
        {
            _fade = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, time / duration));
            yield return null;
        }

        _fade = target;
    }

    private static IEnumerator Hold(float seconds)
    {
        if (seconds > 0f)
            yield return new WaitForSeconds(seconds);
    }

    private static Quaternion FlatRotation(Vector3 forward)
    {
        forward = Vector3.ProjectOnPlane(forward, Vector3.up);
        return forward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(forward.normalized, Vector3.up)
            : Quaternion.identity;
    }

    // ============================================================
    // PROMPT + FADE DRAWING
    // ============================================================
    private GUIStyle _promptStyle;

    private void OnGUI()
    {
        GUI.depth = -1000; // on top of other OnGUI overlays

        if (_fade > 0.001f)
        {
            Color previous = GUI.color;
            GUI.color = new Color(fadeColor.r, fadeColor.g, fadeColor.b, _fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        if (!showPrompt || IsTransitioning)
            return;

        string text = null;
        if (IsHidden)
            text = $"[{hideKey}] Leave";
        else if (NearbySpot != null)
            text = $"[{hideKey}] {NearbySpot.promptText}";

        if (text == null)
            return;

        if (_promptStyle == null)
        {
            _promptStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20,
                fontStyle = FontStyle.Bold
            };
        }

        Rect rect = new Rect(0f, Screen.height * 0.78f, Screen.width, 40f);

        // Simple shadow so it reads on any background.
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, _promptStyle);
        GUI.color = old;
        GUI.Label(rect, text, _promptStyle);
    }
}
