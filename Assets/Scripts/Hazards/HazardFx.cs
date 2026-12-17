using UnityEngine;

/// <summary>
/// Shared pieces for the hazards: generated sounds (shell whistle, explosion, rifle-calibre shot, distant boom) used
/// when no clip is assigned, a fading transparent material, and a one-shot 3D sound routed through GameAudio.
/// </summary>
public static class HazardFx
{
    private const int Rate = 44100;
    private static AudioClip _whistle, _explosion, _shot, _distant;

    /// <summary>Falling whistle of an incoming shell, ~2.2 s.</summary>
    public static AudioClip Whistle => _whistle ??= Make("shell_whistle", 2.2f, (t, n) =>
    {
        float f = Mathf.Lerp(1500f, 520f, Mathf.Pow(t / 2.2f, 1.4f)) * (1f + 0.012f * Mathf.Sin(t * 38f));
        float env = Mathf.Clamp01(t / 0.6f) * (0.25f + 0.75f * t / 2.2f);
        return (Mathf.Sin(Phase(ref _wPhase, f)) * 0.8f + n * 0.12f) * env * 0.5f;
    });

    /// <summary>Close explosion: low thump plus a noisy roar that decays.</summary>
    public static AudioClip Explosion => _explosion ??= Make("shell_explosion", 2.4f, (t, n) =>
    {
        _lp += (n - _lp) * Mathf.Lerp(0.35f, 0.04f, Mathf.Clamp01(t / 1.2f));
        float roar = _lp * 2.6f * Mathf.Exp(-t * 2.2f);
        float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 32f, Mathf.Clamp01(t / 0.5f)) * t) * Mathf.Exp(-t * 6f);
        float crack = t < 0.03f ? n * (1f - t / 0.03f) : 0f;
        return Mathf.Clamp(roar + thump * 0.9f + crack, -1f, 1f) * 0.95f;
    });

    /// <summary>One machine-gun round: sharp crack with a short tail.</summary>
    public static AudioClip Shot => _shot ??= Make("mg_shot", 0.22f, (t, n) =>
    {
        _lp += (n - _lp) * 0.25f;
        return Mathf.Clamp((t < 0.006f ? n : 0f) + _lp * 2.2f * Mathf.Exp(-t * 28f) + Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 40f) * 0.5f, -1f, 1f) * 0.8f;
    });

    /// <summary>Far-away artillery: dull low rumble.</summary>
    public static AudioClip DistantBoom => _distant ??= Make("distant_boom", 3f, (t, n) =>
    {
        _lp += (n - _lp) * 0.02f;
        return Mathf.Clamp(_lp * 6f * Mathf.Exp(-t * 1.4f) * Mathf.Clamp01(t / 0.08f), -1f, 1f) * 0.8f;
    });

    private static float _wPhase, _lp;
    private static float Phase(ref float phase, float freq)
    {
        phase += 2f * Mathf.PI * freq / Rate;
        if (phase > Mathf.PI * 2f) phase -= Mathf.PI * 2f;
        return phase;
    }

    private static AudioClip Make(string name, float seconds, System.Func<float, float, float> sample)
    {
        var rng = new System.Random(name.GetHashCode());
        int count = Mathf.CeilToInt(seconds * Rate);
        var data = new float[count];
        _wPhase = 0f; _lp = 0f;
        for (int i = 0; i < count; i++)
            data[i] = sample(i / (float)Rate, (float)(rng.NextDouble() * 2.0 - 1.0));
        AudioClip clip = AudioClip.Create(name, count, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Plays a clip once at a point (its own temporary AudioSource, routed to the category).</summary>
    public static AudioSource PlayAt(AudioClip clip, Vector3 position, float volume, AudioCategory category,
                                     float spatialBlend = 0.85f, float minDistance = 4f, float maxDistance = 120f, float pitch = 1f)
    {
        if (clip == null)
            return null;
        var go = new GameObject("OneShot_" + clip.name);
        go.transform.position = position;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.spatialBlend = spatialBlend;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
        GameAudio.Route(source, category);
        source.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
        return source;
    }

    /// <summary>Transparent unlit material for markers, dust and tracers (if none is assigned).</summary>
    public static Material MakeTransparent(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var m = new Material(shader) { name = "HazardFx_Runtime" };
        SetupTransparent(m, color);
        return m;
    }

    public static void SetupTransparent(Material m, Color color)
    {
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = 3000;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
    }

    private static MaterialPropertyBlock _block;

    /// <summary>Sets a renderer's color (incl. alpha) without creating a material per object.</summary>
    public static void SetColor(Renderer renderer, Color color)
    {
        _block ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(_block);
        _block.SetColor("_BaseColor", color);
        _block.SetColor("_Color", color);
        renderer.SetPropertyBlock(_block);
    }

    /// <summary>A primitive with no collider, for effects.</summary>
    public static GameObject EffectPrimitive(PrimitiveType type, string name, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }
}
