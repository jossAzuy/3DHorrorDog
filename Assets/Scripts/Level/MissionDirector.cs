using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Runs a level's objectives in order (the vertical slice's rescue mission). Each step has a goal (reach a place,
/// find a scent source, extract a body), an objective line shown at the top of the screen, and objects to switch on
/// or off when it starts or ends (open a gate, wake an enemy, set a checkpoint). When the last step ends, the
/// hazards listed in <see cref="silenceOnFinish"/> stop, a quiet moment plays, then the end screen shows the time,
/// survivors and deaths; Enter plays again.
/// </summary>
public class MissionDirector : MonoBehaviour
{
    public enum Goal { Reach, FindScent, Extract }

    [System.Serializable]
    public class Step
    {
        [Tooltip("Shown at the top of the screen while this step is active.")]
        public string objective = "Objective";

        public Goal goal = Goal.Reach;

        [Tooltip("Reach: the dog must come within 'radius' of this point.")]
        public Transform place;
        public float radius = 4f;

        [Tooltip("FindScent: the trail whose source must be found.")]
        public ScentTrail trail;

        [Tooltip("FindScent: grabbing this body also completes the step (the player found him without sniffing). " +
                 "Extract: shows the distance while he is dragged.")]
        public Draggable body;

        [Tooltip("Extract: the extraction point that must be completed.")]
        public ExtractionPoint extraction;

        [Tooltip("Switched on when the step starts (e.g. the scent trail to follow).")]
        public GameObject[] activateOnStart = new GameObject[0];

        [Tooltip("Switched on when the step ends (e.g. the next area's enemy).")]
        public GameObject[] activateOnComplete = new GameObject[0];

        [Tooltip("Switched off when the step ends (e.g. a barrier: the next area opens).")]
        public GameObject[] deactivateOnComplete = new GameObject[0];

        [Tooltip("Becomes the respawn point when the step ends.")]
        public Checkpoint checkpointOnComplete;
    }

    // ============================================================
    // SETTINGS
    // ============================================================
    [Header("STEPS (in order)")]
    public Step[] steps = new Step[0];

    [Header("HUD")]
    [Tooltip("Objective line at the top of the screen.")]
    public bool showObjective = true;

    [Tooltip("Small 'Objective complete' note when a step ends.")]
    public bool showStepComplete = true;

    [Header("END")]
    [Tooltip("Switched off when the last step ends: the shelling and gunfire stop for the quiet ending.")]
    public GameObject[] silenceOnFinish = new GameObject[0];

    [Tooltip("Seconds of calm after the last rescue before the screen fades to the end card.")]
    public float quietMomentTime = 4f;

    public string quietMomentText = "The guns fall silent.";
    public string endTitle = "RESCUE OPERATION";
    public string endSubtitle = "Demo complete. Thanks for playing.";

    [Tooltip("Pressed on the end screen: reload the scene.")]
    public KeyCode restartKey = KeyCode.Return;

    // ============================================================
    // STATE
    // ============================================================
    public int CurrentStep { get; private set; } = -1;
    public bool IsFinished { get; private set; }
    public int Deaths { get; private set; }
    public float ElapsedTime => (IsFinished ? _finishTime : Time.time) - _startTime;
    public event System.Action<int> OnStepStarted;
    public event System.Action<int> OnStepCompleted;
    public event System.Action OnMissionComplete;

    private DogController _dog;
    private bool _dogWasDead;
    private float _startTime, _finishTime, _stepDoneAt = -100f, _quietAt = -100f, _endFade;
    private GUIStyle _line, _small, _big, _mid;
    private Texture2D _black;

    // ============================================================
    // LIFECYCLE
    // ============================================================
    private void Start()
    {
        _dog = FindAnyObjectByType<DogController>();
        _startTime = Time.time;
        foreach (Step s in steps)
            SetActive(s.activateOnStart, false);
        StartStep(0);
    }

    private void Update()
    {
        if (_dog != null)
        {
            if (_dog.IsDead && !_dogWasDead)
                Deaths++;
            _dogWasDead = _dog.IsDead;
        }

        if (IsFinished)
        {
            if (_endFade >= 1f && Input.GetKeyDown(restartKey))
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex >= 0 ? SceneManager.GetActiveScene().name : SceneManager.GetActiveScene().path);
            return;
        }

        if (CurrentStep >= 0 && CurrentStep < steps.Length && IsDone(steps[CurrentStep]))
            CompleteStep();
    }

    private bool IsDone(Step s)
    {
        switch (s.goal)
        {
            case Goal.Reach:
                if (s.place == null || _dog == null || _dog.IsDead)
                    return false;
                Vector3 offset = _dog.transform.position - s.place.position;
                offset.y = 0f;
                return offset.sqrMagnitude <= s.radius * s.radius;
            case Goal.FindScent:
                return (s.trail != null && s.trail.Found) || (s.body != null && s.body.IsDragged);
            case Goal.Extract:
                return s.extraction != null && s.extraction.IsComplete;
        }
        return false;
    }

    private void StartStep(int index)
    {
        CurrentStep = index;
        if (index >= steps.Length)
        {
            Finish();
            return;
        }
        SetActive(steps[index].activateOnStart, true);
        OnStepStarted?.Invoke(index);
    }

    private void CompleteStep()
    {
        Step s = steps[CurrentStep];
        SetActive(s.activateOnComplete, true);
        SetActive(s.deactivateOnComplete, false);
        if (s.checkpointOnComplete != null)
            s.checkpointOnComplete.Activate();
        if (s.trail != null && !s.trail.Found)
            s.trail.MarkFound(); // grabbed without sniffing: the trail is no longer needed
        _stepDoneAt = Time.time;
        OnStepCompleted?.Invoke(CurrentStep);
        StartStep(CurrentStep + 1);
    }

    /// <summary>Skips the current step (tests).</summary>
    public void ForceCompleteStep()
    {
        if (!IsFinished && CurrentStep >= 0 && CurrentStep < steps.Length)
            CompleteStep();
    }

    private void Finish()
    {
        if (IsFinished)
            return;
        IsFinished = true;
        _finishTime = Time.time;
        SetActive(silenceOnFinish, false);
        OnMissionComplete?.Invoke();
        StartCoroutine(EndRoutine());
    }

    private IEnumerator EndRoutine()
    {
        _quietAt = Time.time;
        yield return new WaitForSeconds(quietMomentTime);
        for (float t = 0f; t < 1.5f; t += Time.deltaTime) { _endFade = t / 1.5f; yield return null; }
        _endFade = 1f;
        if (_dog != null)
            _dog.ExternalMovementLock = true;
    }

    private static void SetActive(GameObject[] objects, bool active)
    {
        if (objects == null)
            return;
        foreach (GameObject go in objects)
            if (go != null)
                go.SetActive(active);
    }

    // ============================================================
    // HUD
    // ============================================================
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (_line == null)
        {
            _line = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 18, fontStyle = FontStyle.Bold };
            _small = new GUIStyle(_line) { fontSize = 15, fontStyle = FontStyle.Normal };
            _mid = new GUIStyle(_line) { alignment = TextAnchor.MiddleCenter, fontSize = 20, fontStyle = FontStyle.Normal };
            _big = new GUIStyle(_line) { alignment = TextAnchor.MiddleCenter, fontSize = 44 };
            _black = new Texture2D(1, 1);
            _black.SetPixel(0, 0, Color.black);
            _black.Apply();
        }

        if (IsFinished)
        {
            float q = Time.time - _quietAt;
            if (_endFade < 1f && q < quietMomentTime)
                Shadowed(new Rect(0f, Screen.height * 0.62f, Screen.width, 30f), quietMomentText, _mid, Mathf.Clamp01((q - 1f) / 0.8f) * (1f - _endFade));
            if (_endFade > 0f)
            {
                GUI.depth = -20;
                GUI.color = new Color(1f, 1f, 1f, _endFade);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _black);
                float h = Screen.height;
                int total = Mathf.RoundToInt(ElapsedTime);
                Shadowed(new Rect(0f, h * 0.32f, Screen.width, 60f), endTitle, _big, _endFade);
                Shadowed(new Rect(0f, h * 0.42f, Screen.width, 30f), endSubtitle, _mid, _endFade);
                Shadowed(new Rect(0f, h * 0.52f, Screen.width, 30f),
                         $"Time {total / 60}:{total % 60:00}    Survivors rescued {CountRescued()}    Deaths {Deaths}", _mid, _endFade * 0.85f);
                Shadowed(new Rect(0f, h * 0.66f, Screen.width, 30f), $"Press {restartKey} to play again", _small, _endFade * 0.7f);
                GUI.color = Color.white;
            }
            return;
        }

        if (!showObjective || CurrentStep < 0 || CurrentStep >= steps.Length)
            return;

        Step s = steps[CurrentStep];
        string text = s.objective;
        if (s.goal == Goal.Extract && s.body != null && s.body.IsDragged && s.extraction != null)
        {
            Vector3 offset = s.body.GripPosition - s.extraction.transform.position;
            offset.y = 0f;
            text += $"  ({Mathf.Max(0f, offset.magnitude - s.extraction.radius):0} m)";
        }
        Shadowed(new Rect(0f, 18f, Screen.width, 30f), text, _line, 1f);

        float since = Time.time - _stepDoneAt;
        if (showStepComplete && since < 2.2f)
            Shadowed(new Rect(0f, 44f, Screen.width, 24f), "Objective complete", _small, Mathf.Clamp01((2.2f - since) / 0.6f) * 0.85f);
    }

    private string CountRescued()
    {
        int rescued = 0, total = 0;
        foreach (Step s in steps)
            if (s.goal == Goal.Extract && s.extraction != null)
            {
                total++;
                if (s.extraction.IsComplete) rescued++;
            }
        return $"{rescued} / {total}";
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
}
