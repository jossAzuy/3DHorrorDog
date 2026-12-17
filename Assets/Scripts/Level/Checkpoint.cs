using UnityEngine;

/// <summary>
/// Respawn point. When the dog comes within <see cref="radius"/> (or a script calls <see cref="Activate"/>), the dog's
/// spawn point moves here: every later death (caught, shot, shelled) restarts at this point. A short "Checkpoint"
/// note shows. Each checkpoint only fires once.
/// </summary>
public class Checkpoint : MonoBehaviour
{
    [Tooltip("The dog activates it by walking within this distance (meters). Off with triggerOnEnter.")]
    public float radius = 4f;

    [Tooltip("Walking in activates it. Off = only a script (e.g. the MissionDirector) activates it.")]
    public bool triggerOnEnter = true;

    [Tooltip("Show 'Checkpoint' on screen when it activates.")]
    public bool showMessage = true;

    public string message = "Checkpoint";

    public bool IsActivated { get; private set; }
    public static event System.Action<Checkpoint> OnAnyActivated;

    private DogController _dog;
    private float _shownAt = -100f;
    private GUIStyle _style;

    private void Start() => _dog = FindAnyObjectByType<DogController>();

    private void Update()
    {
        if (IsActivated || !triggerOnEnter || _dog == null || _dog.IsDead)
            return;
        Vector3 offset = _dog.transform.position - transform.position;
        offset.y = 0f;
        if (offset.sqrMagnitude <= radius * radius)
            Activate();
    }

    /// <summary>Makes this the dog's respawn point.</summary>
    public void Activate()
    {
        if (IsActivated)
            return;
        if (_dog == null)
            _dog = FindAnyObjectByType<DogController>();
        if (_dog == null)
            return;

        IsActivated = true;
        _dog.SetSpawnPoint(transform.position, transform.rotation);
        _shownAt = Time.time;
        OnAnyActivated?.Invoke(this);
    }

    private void OnGUI()
    {
        float t = Time.time - _shownAt;
        if (!showMessage || t < 0f || t > 2.5f || Event.current.type != EventType.Repaint)
            return;
        _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, fontSize = 20, fontStyle = FontStyle.Bold };
        float alpha = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((2.5f - t) / 0.6f);
        Rect rect = new Rect(0f, 0f, Screen.width - 30f, Screen.height - 30f);
        GUI.color = new Color(0f, 0f, 0f, 0.8f * alpha);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), message, _style);
        GUI.color = new Color(0.62f, 0.89f, 0.84f, alpha);
        GUI.Label(rect, message, _style);
        GUI.color = Color.white;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.62f, 0.89f, 0.84f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 1.5f);
    }
}
