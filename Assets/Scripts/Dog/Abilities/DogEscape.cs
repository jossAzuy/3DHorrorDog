using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lets the dog squeeze through EscapePassages (narrow spaces enemies can't follow through).
///
/// Near either end of a passage, press the key. Iris mode (default, made for running away):
/// a black circle closes on the dog as it runs into the opening, the dog is moved to the
/// other end, and the circle opens again with controls back. Crawl mode instead shows the
/// dog walking through the passage.
///
/// Uses the same key as DogHiding: when a hiding spot is in range, hiding wins.
/// Put this on the Dog object (the one with DogController).
/// </summary>
[DisallowMultipleComponent]
public class DogEscape : MonoBehaviour
{
    public enum TraverseMode
    {
        [Tooltip("A black circle closes on the dog, it comes out the other side, and the circle opens again.")]
        Iris,
        [Tooltip("The dog visibly walks through the passage.")]
        Crawl
    }

    // ============================================================
    // REFERENCES
    // ============================================================
    [Header("REFERENCES")]
    [Tooltip("Found automatically if empty.")]
    public DogController dog;

    [Tooltip("Optional: so the shared key doesn't hide and escape at once. Found automatically if empty.")]
    public DogHiding hiding;

    // ============================================================
    // INPUT
    // ============================================================
    [Header("INPUT")]
    [Tooltip("Press near either end of a passage to go through.")]
    public KeyCode escapeKey = KeyCode.E;

    // ============================================================
    // TRAVERSAL
    // ============================================================
    [Header("TRAVERSAL")]
    public TraverseMode mode = TraverseMode.Iris;

    [Tooltip("How fast the dog turns to follow the passage, in degrees per second.")]
    public float turnSpeed = 540f;

    // ============================================================
    // IRIS (circular fade)
    // ============================================================
    [Header("IRIS")]
    [Tooltip("Seconds for the circle to close.")]
    public float irisCloseTime = 0.3f;

    [Tooltip("Seconds the screen stays black while the dog is moved to the other side.")]
    public float irisHoldTime = 0.15f;

    [Tooltip("Seconds for the circle to open again.")]
    public float irisOpenTime = 0.4f;

    [Tooltip("On = the circle closes on the dog and opens around it. Off = on the screen center.")]
    public bool irisCenterOnDog = true;

    [Tooltip("Softness of the circle's edge (0 = hard edge).")]
    [Range(0f, 0.5f)]
    public float irisSoftness = 0.15f;

    [Tooltip("While the circle closes, the dog keeps running into the opening instead of stopping dead.")]
    public bool keepMomentum = true;

    public Color irisColor = Color.black;

    // ============================================================
    // CRAWL
    // ============================================================
    [Header("CRAWL MODE")]
    [Tooltip("Movement_f value while walking through: 0.5 = walk, 1 = run.")]
    [Range(0f, 1f)]
    public float crawlAnimation = 0.5f;

    // ============================================================
    // PROMPT
    // ============================================================
    [Header("PROMPT")]
    [Tooltip("Shows '[E] Squeeze through' near a passage.")]
    public bool showPrompt = true;

    // ============================================================
    // STATE / EVENTS
    // ============================================================
    /// <summary>True while the dog is going through a passage.</summary>
    public bool IsEscaping { get; private set; }

    /// <summary>The passage being used, else null.</summary>
    public EscapePassage CurrentPassage { get; private set; }

    /// <summary>The closest usable passage in range, if any (what the prompt refers to).</summary>
    public EscapePassage NearbyPassage { get; private set; }

    public event System.Action<EscapePassage> OnEscapeStart;
    public event System.Action<EscapePassage> OnEscapeEnd;

    // ============================================================
    // INTERNAL
    // ============================================================
    private static readonly int MovementHash = Animator.StringToHash("Movement_f");

    private CharacterController _controller;
    private bool _nearbyFromEndA;
    private readonly List<Vector3> _path = new List<Vector3>();
    private float _cover; // iris: 0 = open, 1 = fully closed
    private GUIStyle _promptStyle;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Awake()
    {
        if (dog == null)
            dog = GetComponent<DogController>();
        if (hiding == null)
            hiding = GetComponent<DogHiding>();

        _controller = GetComponent<CharacterController>();
    }

    private void OnDisable()
    {
        // Never leave the dog without controls if this gets turned off mid-passage.
        if (IsEscaping)
        {
            StopAllCoroutines();
            Finish(transform.position, transform.rotation);
        }
        _cover = 0f;
    }

    private void Update()
    {
        // Wait until the iris has fully opened before another passage can be used.
        if (IsEscaping || _cover > 0f)
            return;

        NearbyPassage = CanStart() ? FindNearestPassage(out _nearbyFromEndA) : null;

        if (NearbyPassage != null && Input.GetKeyDown(escapeKey))
            StartCoroutine(EscapeRoutine(NearbyPassage, _nearbyFromEndA));
    }

    private bool CanStart()
    {
        // Hiding has priority on the shared key, and nothing starts while hidden.
        if (hiding != null && (hiding.IsHidden || hiding.IsTransitioning ||
                               (hiding.NearbySpot != null && hiding.hideKey == escapeKey)))
            return false;

        if (dog == null)
            return true;

        return dog.enabled && !dog.IsDead && !dog.IsPlayingDead && !dog.ActionsBlocked && dog.IsGrounded;
    }

    private EscapePassage FindNearestPassage(out bool fromEndA)
    {
        EscapePassage best = null;
        float bestDistance = float.MaxValue;
        fromEndA = true;
        Vector3 position = transform.position;

        foreach (EscapePassage passage in EscapePassage.All)
        {
            if (passage == null || passage.IsInUse)
                continue;

            for (int end = 0; end < 2; end++)
            {
                bool atA = end == 0;
                if (!passage.CanEnterFrom(atA))
                    continue;

                float distance = passage.FlatDistanceToEnd(position, atA);
                if (distance <= passage.interactRadius && distance < bestDistance)
                {
                    best = passage;
                    bestDistance = distance;
                    fromEndA = atA;
                }
            }
        }

        return best;
    }

    // ============================================================
    // TRAVERSAL
    // ============================================================
    private IEnumerator EscapeRoutine(EscapePassage passage, bool fromEndA)
    {
        IsEscaping = true;
        CurrentPassage = passage;
        passage.IsInUse = true;
        NearbyPassage = null;
        OnEscapeStart?.Invoke(passage);

        float entrySpeed = dog != null ? dog.CurrentSpeed : 0f;

        // Take control from the player and the CharacterController (the opening is narrower
        // than the controller's capsule, so it couldn't fit through on its own).
        if (dog != null)
            dog.enabled = false;
        if (_controller != null)
            _controller.enabled = false;

        passage.GetPath(fromEndA, _path);

        if (mode == TraverseMode.Iris)
        {
            // The circle closes on the dog while it keeps running into the opening.
            if (!keepMomentum)
                SetMovementAnim(0f);
            float runInSpeed = keepMomentum ? Mathf.Max(entrySpeed, passage.crawlSpeed) : 0f;
            yield return CloseIris(_path[0], runInSpeed);

            // Fully black: come out at the far end with controls back (the camera snaps
            // behind the dog while nobody can see it).
            SetMovementAnim(0f);
            Finish(_path[_path.Count - 1], ExitRotation());

            if (irisHoldTime > 0f)
                yield return new WaitForSeconds(irisHoldTime);
            yield return AnimateCover(0f, irisOpenTime);
        }
        else
        {
            SetMovementAnim(crawlAnimation);

            // Walk to the entrance first, then along every point of the path.
            for (int i = 0; i < _path.Count; i++)
                yield return MoveTo(_path[i], passage.crawlSpeed);

            SetMovementAnim(0f);
            Finish(transform.position, ExitRotation());
        }
    }

    /// <summary>Closes the iris; meanwhile the dog moves toward the entrance at 'speed' (0 = stays put).</summary>
    private IEnumerator CloseIris(Vector3 entrance, float speed)
    {
        float start = _cover;
        float duration = Mathf.Max(0.01f, irisCloseTime);

        for (float time = 0f; time < duration; time += Time.deltaTime)
        {
            _cover = Mathf.Lerp(start, 1f, EaseInOut(time / duration));

            if (speed > 0f)
            {
                Vector3 toEntrance = entrance - transform.position;
                Vector3 flat = Vector3.ProjectOnPlane(toEntrance, Vector3.up);
                if (flat.sqrMagnitude > 0.0001f)
                {
                    Quaternion face = Quaternion.LookRotation(flat.normalized, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * Time.deltaTime);
                }
                transform.position = Vector3.MoveTowards(transform.position, entrance, speed * Time.deltaTime);
            }

            yield return null;
        }

        _cover = 1f;
    }

    private IEnumerator MoveTo(Vector3 target, float speed)
    {
        speed = Mathf.Max(0.05f, speed);

        while (true)
        {
            Vector3 position = transform.position;
            Vector3 toTarget = target - position;
            if (toTarget.sqrMagnitude < 0.0001f)
                break;

            float dt = Time.deltaTime;
            Vector3 flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (flat.sqrMagnitude > 0.0001f)
            {
                Quaternion face = Quaternion.LookRotation(flat.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * dt);
            }

            transform.position = Vector3.MoveTowards(position, target, speed * dt);
            yield return null;
        }

        transform.position = target;
    }

    /// <summary>Facing along the last stretch of the path (out of the passage).</summary>
    private Quaternion ExitRotation()
    {
        if (_path.Count >= 2)
        {
            Vector3 direction = Vector3.ProjectOnPlane(_path[_path.Count - 1] - _path[_path.Count - 2], Vector3.up);
            if (direction.sqrMagnitude > 0.0001f)
                return Quaternion.LookRotation(direction.normalized, Vector3.up);
        }
        return transform.rotation;
    }

    private void Finish(Vector3 position, Quaternion rotation)
    {
        if (dog != null)
        {
            dog.enabled = true;
            dog.Teleport(position, rotation); // turns the CharacterController back on, clears leftover speed
        }
        else
        {
            transform.SetPositionAndRotation(position, rotation);
            if (_controller != null)
                _controller.enabled = true;
        }

        EscapePassage passage = CurrentPassage;
        if (passage != null)
            passage.IsInUse = false;

        IsEscaping = false;
        CurrentPassage = null;

        if (passage != null)
            OnEscapeEnd?.Invoke(passage);
    }

    private void SetMovementAnim(float value)
    {
        if (dog != null && dog.animator != null)
            dog.animator.SetFloat(MovementHash, value);
    }

    /// <summary>Opens (0) or closes (1) the iris over 'duration' seconds.</summary>
    private IEnumerator AnimateCover(float target, float duration)
    {
        float start = _cover;
        if (duration <= 0f)
        {
            _cover = target;
            yield break;
        }

        for (float time = 0f; time < duration; time += Time.deltaTime)
        {
            _cover = Mathf.Lerp(start, target, EaseInOut(time / duration));
            yield return null;
        }

        _cover = target;
    }

    private static float EaseInOut(float t) => Mathf.SmoothStep(0f, 1f, t);

    // ============================================================
    // IRIS DRAWING
    // ============================================================
    private const int IrisTextureSize = 256;
    private const float IrisHoleFraction = 0.25f; // hole radius, as a fraction of the texture's size

    private Texture2D _irisTexture;
    private float _irisTextureSoftness = -1f;

    private void OnDestroy()
    {
        if (_irisTexture != null)
            Destroy(_irisTexture);
    }

    /// <summary>A square texture: color outside, a transparent round hole in the middle.</summary>
    private void EnsureIrisTexture()
    {
        if (_irisTexture != null && Mathf.Approximately(_irisTextureSoftness, irisSoftness))
            return;

        if (_irisTexture == null)
        {
            _irisTexture = new Texture2D(IrisTextureSize, IrisTextureSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        float hole = IrisHoleFraction * IrisTextureSize;
        float soft = Mathf.Max(1f, irisSoftness * hole);
        float center = (IrisTextureSize - 1) * 0.5f;
        var pixels = new Color32[IrisTextureSize * IrisTextureSize];

        for (int y = 0; y < IrisTextureSize; y++)
        {
            for (int x = 0; x < IrisTextureSize; x++)
            {
                float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hole - soft, hole, distance));
                pixels[y * IrisTextureSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        _irisTexture.SetPixels32(pixels);
        _irisTexture.Apply();
        _irisTextureSoftness = irisSoftness;
    }

    private void DrawIris()
    {
        if (_cover <= 0.001f)
            return;

        Color previous = GUI.color;
        GUI.color = irisColor;
        float width = Screen.width;
        float height = Screen.height;

        if (_cover >= 0.999f)
        {
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = previous;
            return;
        }

        // Circle center: on the dog (if it's on screen), else the screen center. GUI y points down.
        Vector2 center = new Vector2(width * 0.5f, height * 0.5f);
        Camera cam = Camera.main;
        if (irisCenterOnDog && cam != null)
        {
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 0.35f);
            if (screen.z > 0f)
                center = new Vector2(Mathf.Clamp(screen.x, 0f, width), Mathf.Clamp(height - screen.y, 0f, height));
        }

        // Fully open = the circle reaches the farthest screen corner (plus its soft edge).
        float farthest = Mathf.Max(
            Mathf.Max(center.magnitude, Vector2.Distance(center, new Vector2(width, 0f))),
            Mathf.Max(Vector2.Distance(center, new Vector2(0f, height)), Vector2.Distance(center, new Vector2(width, height))));
        float radius = farthest * (1f + irisSoftness) * (1f - _cover);

        EnsureIrisTexture();
        float size = radius / IrisHoleFraction;
        Rect hole = new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
        GUI.DrawTexture(hole, _irisTexture);

        // Fill the rest of the screen around the texture.
        Texture fill = Texture2D.whiteTexture;
        if (hole.yMin > 0f) GUI.DrawTexture(new Rect(0f, 0f, width, hole.yMin), fill);
        if (hole.yMax < height) GUI.DrawTexture(new Rect(0f, hole.yMax, width, height - hole.yMax), fill);
        if (hole.xMin > 0f) GUI.DrawTexture(new Rect(0f, hole.yMin, hole.xMin, size), fill);
        if (hole.xMax < width) GUI.DrawTexture(new Rect(hole.xMax, hole.yMin, width - hole.xMax, size), fill);

        GUI.color = previous;
    }

    // ============================================================
    // PROMPT
    // ============================================================
    private void OnGUI()
    {
        GUI.depth = -1000;

        DrawIris();

        if (!showPrompt || IsEscaping || _cover > 0f || NearbyPassage == null)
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

        string text = $"[{escapeKey}] {NearbyPassage.promptText}";
        Rect rect = new Rect(0f, Screen.height * 0.78f, Screen.width, 40f);

        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, _promptStyle);
        GUI.color = old;
        GUI.Label(rect, text, _promptStyle);
    }
}
