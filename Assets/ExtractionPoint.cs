using UnityEngine;

/// <summary>
/// Extraction zone for the rescue objective: bring a Draggable (the wounded soldier) inside the radius to complete it.
/// The dog lets go, the body can't be grabbed again and a message shows. Also draws a small objective line at the top
/// of the screen (find him -> drag him here -> extracted). Enemies / level scripts can use IsComplete and OnExtracted.
/// </summary>
public class ExtractionPoint : MonoBehaviour
{
    // ============================================================
    // SETTINGS
    // ============================================================
    [Header("Objective")]
    [Tooltip("The body to bring here. Empty = any Draggable.")]
    public Draggable target;

    [Tooltip("The body's grip point must be this close to the center (meters, horizontal).")]
    public float radius = 3f;

    [Tooltip("Must the dog still be dragging the body when it arrives? Off = the body just has to be inside.")]
    public bool mustBeDragged = false;

    [Tooltip("On extraction the dog lets go and the body can't be grabbed again.")]
    public bool lockBodyOnExtract = true;

    [Header("HUD")]
    [Tooltip("Show the objective line at the top of the screen.")]
    public bool showObjective = true;

    public string findText = "Find the wounded soldier";
    public string dragText = "Drag him to the extraction point";
    public string doneText = "Soldier extracted";

    [Tooltip("Show the distance to the extraction point while dragging.")]
    public bool showDistance = true;

    [Tooltip("Seconds the big 'extracted' message stays on screen.")]
    public float messageTime = 4f;

    // ============================================================
    // STATE
    // ============================================================
    public bool IsComplete { get; private set; }
    public event System.Action<Draggable> OnExtracted;
    public static event System.Action<ExtractionPoint, Draggable> OnAnyExtracted;

    private float _completedTime = -100f;
    private bool _everGrabbed;
    private GUIStyle _lineStyle, _bigStyle;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Update()
    {
        if (IsComplete)
            return;

        foreach (Draggable d in Draggable.All)
        {
            if (target != null && d != target)
                continue;
            if (d.IsDragged)
                _everGrabbed = true;
            if (mustBeDragged && !d.IsDragged)
                continue;

            Vector3 offset = d.GripPosition - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= radius * radius)
            {
                Complete(d);
                return;
            }
        }
    }

    private void Complete(Draggable body)
    {
        IsComplete = true;
        _completedTime = Time.time;

        if (lockBodyOnExtract)
        {
            foreach (DogDrag drag in FindObjectsByType<DogDrag>(FindObjectsSortMode.None))
                if (drag.Current == body)
                    drag.Release();
            body.enabled = false; // leaves Draggable.All: can't be grabbed again
        }

        OnExtracted?.Invoke(body);
        OnAnyExtracted?.Invoke(this, body);
    }

    /// <summary>Starts the objective again (tests, checkpoints).</summary>
    public void ResetObjective()
    {
        IsComplete = false;
        _everGrabbed = false;
        _completedTime = -100f;
        if (target != null)
            target.enabled = true;
    }

    // ============================================================
    // HUD
    // ============================================================
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        if (_lineStyle == null)
        {
            _lineStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 18, fontStyle = FontStyle.Bold };
            _bigStyle = new GUIStyle(_lineStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 34 };
        }

        if (showObjective)
        {
            string text;
            if (IsComplete)
                text = doneText;
            else if (IsDragging(out Draggable body))
                text = showDistance ? $"{dragText}  ({Distance(body):0} m)" : dragText;
            else
                text = _everGrabbed ? dragText : findText;

            Shadowed(new Rect(0f, 18f, Screen.width, 30f), text, _lineStyle, 1f);
        }

        float since = Time.time - _completedTime;
        if (since >= 0f && since < messageTime)
        {
            float alpha = Mathf.Clamp01(since / 0.4f) * Mathf.Clamp01((messageTime - since) / 0.8f);
            Shadowed(new Rect(0f, Screen.height * 0.3f, Screen.width, 60f), doneText.ToUpperInvariant(), _bigStyle, alpha);
        }
    }

    private bool IsDragging(out Draggable body)
    {
        foreach (Draggable d in Draggable.All)
            if (d.IsDragged && (target == null || d == target))
            {
                body = d;
                return true;
            }
        body = null;
        return false;
    }

    private float Distance(Draggable body)
    {
        Vector3 offset = body.GripPosition - transform.position;
        offset.y = 0f;
        return Mathf.Max(0f, offset.magnitude - radius);
    }

    private static void Shadowed(Rect rect, string text, GUIStyle style, float alpha)
    {
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.8f * alpha);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.Label(rect, text, style);
        GUI.color = old;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
        const int segments = 32;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            Gizmos.DrawLine(transform.position + new Vector3(Mathf.Cos(a0) * radius, 0.05f, Mathf.Sin(a0) * radius),
                            transform.position + new Vector3(Mathf.Cos(a1) * radius, 0.05f, Mathf.Sin(a1) * radius));
        }
    }
}
