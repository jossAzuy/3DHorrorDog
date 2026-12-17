using System.Collections;
using UnityEngine;

/// <summary>
/// Shared death for hazards (shells, the MG nest): the dog drops, the screen fades to black, the dog respawns at its
/// spawn point (the last <see cref="Checkpoint"/>) and the screen fades back. Call <see cref="Kill"/>. The Stalker
/// has its own catch/shot routine; both raise <see cref="OnDogKilled"/> (the Stalker through DogController.IsDead).
/// </summary>
public class DogDeath : MonoBehaviour
{
    [Tooltip("Seconds the dog lies dead before the fade.")]
    public float holdTime = 1.2f;

    [Tooltip("Fade to / from black (seconds).")]
    public float fadeTime = 0.6f;

    /// <summary>Raised when a hazard kills the dog, with the cause ("shell", "machine gun").</summary>
    public static event System.Action<string> OnDogKilled;

    public static bool IsRunning => _instance != null && _instance._running;

    private static DogDeath _instance;
    private bool _running;
    private float _fade;
    private Texture2D _black;

    /// <summary>Kills the dog and respawns it at its last checkpoint. Ignored if it is already dead or dying.</summary>
    public static void Kill(DogController dog, string cause)
    {
        if (dog == null || dog.IsDead)
            return;
        if (_instance == null)
            _instance = new GameObject("DogDeath").AddComponent<DogDeath>();
        if (_instance._running)
            return;
        _instance.StartCoroutine(_instance.Routine(dog, cause));
    }

    private IEnumerator Routine(DogController dog, string cause)
    {
        _running = true;
        if (dog.TryGetComponent(out DogHiding hiding) && hiding.IsHidden)
            hiding.ForceExit();
        dog.Die();
        OnDogKilled?.Invoke(cause);

        yield return new WaitForSeconds(holdTime);
        for (float t = 0f; t < fadeTime; t += Time.deltaTime) { _fade = t / fadeTime; yield return null; }
        _fade = 1f;
        dog.Respawn();
        yield return new WaitForSeconds(0.3f);
        for (float t = 0f; t < fadeTime; t += Time.deltaTime) { _fade = 1f - t / fadeTime; yield return null; }
        _fade = 0f;
        _running = false;
    }

    private void OnGUI()
    {
        if (_fade <= 0f)
            return;
        if (_black == null)
        {
            _black = new Texture2D(1, 1);
            _black.SetPixel(0, 0, Color.black);
            _black.Apply();
        }
        GUI.depth = -10;
        GUI.color = new Color(1f, 1f, 1f, _fade);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _black);
        GUI.color = Color.white;
    }
}
