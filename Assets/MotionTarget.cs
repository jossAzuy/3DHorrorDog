using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something the dog's eyes notice when it moves (see <see cref="DogVision"/>). Stalkers get one automatically;
/// add it to anything else that should catch the dog's eye (a swinging door, a rat, a falling box).
/// While it moves in the dog's view, a glowing shell is drawn over its meshes; standing still, it fades away.
/// </summary>
public class MotionTarget : MonoBehaviour
{
    public static readonly List<MotionTarget> All = new List<MotionTarget>();

    [Tooltip("Color of the glow when the dog notices it move. Dogs see yellow and blue best.")]
    public Color color = new Color(1f, 0.92f, 0.6f);

    [Tooltip("How easily it's noticed (multiplies its speed). 2 = small movements already show.")]
    [Range(0.1f, 3f)]
    public float sensitivity = 1f;

    [Tooltip("How much bigger the glow shell is than the meshes (1.05 = 5%).")]
    public float shellScale = 1.05f;

    /// <summary>Smoothed speed (m/s), from how far it moved each frame.</summary>
    public float Speed { get; private set; }

    /// <summary>0..1: how strongly the dog sees it moving right now (set by DogVision).</summary>
    public float Noticed { get; set; }

    /// <summary>Glow shell material (one per target, so its strength can change on its own).</summary>
    public Material ShellMaterial { get; private set; }

    private Vector3 _lastPosition;
    private readonly List<GameObject> _shells = new List<GameObject>();

    private void OnEnable()
    {
        All.Add(this);
        _lastPosition = transform.position;
    }

    private void OnDisable()
    {
        All.Remove(this);
        SetShellsVisible(false);
    }

    private void OnDestroy()
    {
        foreach (GameObject shell in _shells)
            if (shell != null) Destroy(shell);
        if (ShellMaterial != null) Destroy(ShellMaterial);
    }

    private void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 position = transform.position;
        float instant = Vector3.Distance(position, _lastPosition) / dt;
        _lastPosition = position;
        Speed = Mathf.Lerp(Speed, instant, 1f - Mathf.Exp(-10f * dt));
    }

    /// <summary>Builds the glow shells (copies of its meshes, slightly bigger) with the given material.</summary>
    public void BuildShells(Material material)
    {
        if (ShellMaterial != null)
            return;

        ShellMaterial = material;

        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
        {
            var source = filter.GetComponent<MeshRenderer>();
            if (source == null || filter.sharedMesh == null || filter.name == "MotionShell")
                continue;

            var shell = new GameObject("MotionShell");
            shell.transform.SetParent(filter.transform, false);
            shell.transform.localScale = Vector3.one * shellScale;
            shell.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var renderer = shell.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            shell.SetActive(false);
            _shells.Add(shell);
        }
    }

    public void SetShellsVisible(bool visible)
    {
        foreach (GameObject shell in _shells)
            if (shell != null && shell.activeSelf != visible)
                shell.SetActive(visible);
    }
}
