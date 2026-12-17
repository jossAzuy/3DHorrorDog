using System.Collections;
using UnityEngine;

/// <summary>
/// A gate that opens only from one side (the wire gate between the front line and the field hospital): the dog
/// walking up to it on the open side (this transform's forward side) swings it open for good; from the other side
/// it stays shut and a hint says so. The panel (<see cref="panel"/>) swings around its parent hinge.
/// </summary>
public class OneWayGate : MonoBehaviour
{
    [Tooltip("The swinging part. Rotated around this object's position. Its colliders block until it opens.")]
    public Transform panel;

    [Tooltip("The dog opens it from within this distance (meters), on the forward side only.")]
    public float openRadius = 3f;

    [Tooltip("Degrees the panel swings when it opens.")]
    public float openAngle = 100f;

    public float openTime = 0.8f;

    [Tooltip("Shown when the dog stands at the closed side.")]
    public string lockedHint = "The wire gate only opens from the other side";

    public bool IsOpen { get; private set; }
    public event System.Action OnOpened;

    private DogController _dog;
    private bool _showHint;
    private GUIStyle _style;

    private void Start() => _dog = FindAnyObjectByType<DogController>();

    private void Update()
    {
        _showHint = false;
        if (IsOpen || _dog == null)
            return;

        Vector3 offset = _dog.transform.position - transform.position;
        offset.y = 0f;
        if (offset.sqrMagnitude > openRadius * openRadius)
            return;

        if (Vector3.Dot(offset, transform.forward) > 0f)
            Open();
        else
            _showHint = true;
    }

    public void Open()
    {
        if (IsOpen)
            return;
        IsOpen = true;
        StartCoroutine(Swing());
        OnOpened?.Invoke();
    }

    private IEnumerator Swing()
    {
        if (panel == null)
            yield break;
        foreach (Collider c in panel.GetComponentsInChildren<Collider>())
            c.enabled = false;
        Quaternion from = panel.localRotation, to = from * Quaternion.Euler(0f, openAngle, 0f);
        for (float t = 0f; t < openTime; t += Time.deltaTime)
        {
            panel.localRotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / openTime));
            yield return null;
        }
        panel.localRotation = to;
    }

    private void OnGUI()
    {
        if (!_showHint || Event.current.type != EventType.Repaint)
            return;
        _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
        Rect rect = new Rect(0f, Screen.height * 0.72f, Screen.width, 30f);
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), lockedHint, _style);
        GUI.color = Color.white;
        GUI.Label(rect, lockedHint, _style);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, openRadius);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 2f);
    }
}
