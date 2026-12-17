using UnityEngine;

/// <summary>
/// Shows that a <see cref="Stalker"/> is asleep (the soldier pack has no sleeping clip): head and back slump forward
/// over the idle animation, and a slow "z z" rises above the head. Both ease out when it wakes. Humanoid rigs only.
/// </summary>
[RequireComponent(typeof(Stalker))]
public class EnemySleepVisual : MonoBehaviour
{
    [Tooltip("Degrees the upper back bends forward while asleep.")]
    public float spineBend = 22f;

    [Tooltip("Degrees the head drops while asleep.")]
    public float headDrop = 38f;

    [Tooltip("Seconds to slump or straighten up.")]
    public float blendTime = 0.6f;

    [Tooltip("Slow breathing sway while asleep (degrees).")]
    public float breathSway = 2.5f;

    [Tooltip("Floating 'z z' above the head while asleep.")]
    public bool showZs = true;
    public Color zColor = new Color(0.85f, 0.92f, 1f, 0.9f);

    public float SleepAmount { get; private set; }

    private Stalker _stalker;
    private Transform _spine, _head;
    private TextMesh _zs;

    private void Awake()
    {
        _stalker = GetComponent<Stalker>();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            _spine = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
        }
        SleepAmount = _stalker.startAsleep ? 1f : 0f;

        if (showZs)
        {
            var go = new GameObject("SleepZs");
            go.transform.SetParent(transform, false);
            _zs = go.AddComponent<TextMesh>();
            _zs.text = "z z";
            _zs.fontSize = 48;
            _zs.characterSize = 0.035f;
            _zs.anchor = TextAnchor.MiddleCenter;
            _zs.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            go.GetComponent<MeshRenderer>().sharedMaterial = _zs.font.material;
        }
    }

    private void LateUpdate()
    {
        SleepAmount = Mathf.MoveTowards(SleepAmount, _stalker.IsAsleep ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, blendTime));
        float s = Mathf.SmoothStep(0f, 1f, SleepAmount);

        if (s > 0f)
        {
            float breath = Mathf.Sin(Time.time * 1.4f) * breathSway * s;
            if (_spine != null)
                _spine.rotation = Quaternion.AngleAxis(spineBend * s + breath, transform.right) * _spine.rotation;
            if (_head != null)
                _head.rotation = Quaternion.AngleAxis(headDrop * s, transform.right) * _head.rotation;
        }

        if (_zs != null)
        {
            bool on = s > 0.05f;
            _zs.gameObject.SetActive(on);
            if (on)
            {
                float t = Mathf.Repeat(Time.time * 0.35f, 1f);
                Vector3 top = _head != null ? _head.position : transform.position + Vector3.up * 1.7f;
                _zs.transform.position = top + Vector3.up * (0.35f + t * 0.45f) + transform.right * (t * 0.2f);
                Camera cam = Camera.main;
                if (cam != null)
                    _zs.transform.rotation = Quaternion.LookRotation(_zs.transform.position - cam.transform.position);
                _zs.color = new Color(zColor.r, zColor.g, zColor.b, zColor.a * s * Mathf.Sin(t * Mathf.PI));
            }
        }
    }
}
