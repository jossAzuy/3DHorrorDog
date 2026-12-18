using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Full-screen "charcoal drawing" look (Assets/Shaders/CharcoalDrawing.shader) for the camera it sits on.
/// Adds its own render pass every frame (after post-processing), so no renderer asset needs editing.
/// </summary>
[RequireComponent(typeof(Camera))]
public class CharcoalDrawing : MonoBehaviour
{
    [Tooltip("Hidden/DogHorror/CharcoalDrawing. Assign it so builds include the shader.")]
    public Shader shader;

    [Tooltip("Draw the game as charcoal on paper.")]
    public bool effectEnabled = true;

    [Tooltip("Key that switches the effect on/off in Play mode (to compare). None = no key.")]
    public KeyCode toggleKey = KeyCode.F6;

    [Tooltip("0 = the normal image, 1 = full charcoal drawing.")]
    [Range(0f, 1f)] public float strength = 1f;

    [Header("PAPER AND CHARCOAL")]
    [Tooltip("Color of the paper (the brightest parts of the image).")]
    public Color paperColor = new Color(0.86f, 0.83f, 0.76f);

    [Tooltip("Color of the charcoal (the darkest parts).")]
    public Color charcoalColor = new Color(0.07f, 0.065f, 0.06f);

    [Tooltip("Paper texture: fibers and stains in the paper (0 = clean paper).")]
    [Range(0f, 1f)] public float paperTexture = 0.4f;

    [Header("TONE")]
    [Tooltip("Brightens the scene before it is turned into charcoal (the level is dark: higher = more paper shows).")]
    [Range(0.5f, 4f)] public float exposure = 1.1f;

    [Tooltip("Contrast of the tones (higher = harder blacks and whites).")]
    [Range(0.5f, 3f)] public float contrast = 1.7f;

    [Tooltip("Exaggerates the difference between a surface and its surroundings, so similar surfaces separate " +
             "into light and dark masses (0 = off).")]
    [Range(0f, 3f)] public float localContrast = 1.2f;

    [Tooltip("How far around each pixel local contrast looks (pixels at 1080p).")]
    [Range(5f, 120f)] public float localContrastRadius = 45f;

    [Tooltip("Soft rubbed charcoal under the strokes in dark areas (0 = strokes only).")]
    [Range(0f, 1f)] public float rubbedTone = 0.8f;

    [Tooltip("Blurs the tones a little, like charcoal smudged with a finger (pixels at 1080p).")]
    [Range(0f, 6f)] public float smudge = 2.5f;

    [Header("STROKES")]
    [Tooltip("Distance between hatching strokes (pixels at 1080p).")]
    [Range(2f, 30f)] public float strokeSpacing = 12f;

    [Tooltip("How thick strokes get in the darkest areas (0..1 of the spacing).")]
    [Range(0.1f, 1f)] public float strokeWidth = 0.5f;

    [Tooltip("How broken the strokes are (0 = long unbroken lines, 1 = mostly gaps).")]
    [Range(0f, 1f)] public float strokeBreakup = 0.5f;

    [Tooltip("How much the paper's tooth breaks up the charcoal (0 = solid).")]
    [Range(0f, 1f)] public float grainStrength = 0.4f;

    [Tooltip("Size of the paper's tooth (pixels at 1080p).")]
    [Range(0.5f, 6f)] public float grainScale = 2f;

    [Header("OUTLINES")]
    [Tooltip("Darkness of the outlines drawn around shapes.")]
    [Range(0f, 1f)] public float edgeStrength = 0.9f;

    [Tooltip("Outline thickness (pixels at 1080p).")]
    [Range(0.5f, 5f)] public float edgeThickness = 2f;

    [Tooltip("How big a jump in depth (relative) makes an outline. Lower = more outlines.")]
    [Range(0.01f, 1f)] public float depthEdgeSensitivity = 0.08f;

    [Tooltip("How sharp a corner (normal change) makes an outline. Lower = more outlines.")]
    [Range(0.05f, 2f)] public float normalEdgeSensitivity = 0.35f;

    [Header("HAND-DRAWN")]
    [Tooltip("How far lines wander off the real shapes (pixels at 1080p).")]
    [Range(0f, 8f)] public float wobble = 2f;

    [Tooltip("Line boil: times per second the drawing is redrawn slightly differently (0 = still).")]
    [Range(0f, 24f)] public float boilFps = 6f;

    [Tooltip("Smudged dark border around the picture.")]
    [Range(0f, 1f)] public float vignette = 0.55f;

    [Header("DISTANCE")]
    [Tooltip("Far things fade into the paper, like an unfinished background.")]
    [Range(0f, 1f)] public float distanceFade = 0.5f;

    [Tooltip("Distance (m) where the fade starts / is complete.")]
    public Vector2 fadeDistance = new Vector2(25f, 70f);

    [Header("COLOR ACCENTS")]
    [Tooltip("Strongly colored things (laser, scent, instinct marker, blood) keep their color in the drawing.")]
    [Range(0f, 1f)] public float accentAmount = 0.85f;

    [Tooltip("How saturated a color must be to stay colored (higher = only the most vivid).")]
    [Range(0f, 1f)] public float accentThreshold = 0.35f;

    [Tooltip("Minimum brightness of a kept color, so dark colored things (an enemy in the shade) still read as colored.")]
    [Range(0f, 1f)] public float accentBrightness = 0.6f;

    public enum DebugView { Off, Depth, Outlines, Tone, Normals, SceneColor, ColorAccents }

    [Header("DEBUG")]
    [Tooltip("Shows one ingredient of the effect instead of the drawing: Depth (bands every 10 m), Outlines, Tone " +
             "(brightness after exposure/contrast), Normals.")]
    public DebugView debugView = DebugView.Off;

    [Tooltip("When the drawing is applied in the frame.")]
    public RenderPassEvent passEvent = RenderPassEvent.AfterRenderingPostProcessing;

    private Camera _camera;
    private Material _material;
    private CharcoalPass _pass;

    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int PaperColorId = Shader.PropertyToID("_PaperColor");
    private static readonly int CharcoalColorId = Shader.PropertyToID("_CharcoalColor");
    private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
    private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
    private static readonly int RubbedToneId = Shader.PropertyToID("_RubbedTone");
    private static readonly int StrokeSpacingId = Shader.PropertyToID("_StrokeSpacing");
    private static readonly int StrokeWidthId = Shader.PropertyToID("_StrokeWidth");
    private static readonly int StrokeBreakupId = Shader.PropertyToID("_StrokeBreakup");
    private static readonly int GrainStrengthId = Shader.PropertyToID("_GrainStrength");
    private static readonly int GrainScaleId = Shader.PropertyToID("_GrainScale");
    private static readonly int PaperTextureId = Shader.PropertyToID("_PaperTexture");
    private static readonly int EdgeStrengthId = Shader.PropertyToID("_EdgeStrength");
    private static readonly int EdgeThicknessId = Shader.PropertyToID("_EdgeThickness");
    private static readonly int DepthEdgeId = Shader.PropertyToID("_DepthEdgeSensitivity");
    private static readonly int NormalEdgeId = Shader.PropertyToID("_NormalEdgeSensitivity");
    private static readonly int WobbleId = Shader.PropertyToID("_Wobble");
    private static readonly int BoilFpsId = Shader.PropertyToID("_BoilFps");
    private static readonly int SmudgeId = Shader.PropertyToID("_Smudge");
    private static readonly int AccentAmountId = Shader.PropertyToID("_AccentAmount");
    private static readonly int AccentThresholdId = Shader.PropertyToID("_AccentThreshold");
    private static readonly int DistanceFadeId = Shader.PropertyToID("_DistanceFade");
    private static readonly int FadeStartId = Shader.PropertyToID("_FadeStart");
    private static readonly int FadeEndId = Shader.PropertyToID("_FadeEnd");
    private static readonly int VignetteId = Shader.PropertyToID("_Vignette");
    private static readonly int AccentBrightnessId = Shader.PropertyToID("_AccentBrightness");
    private static readonly int LocalContrastId = Shader.PropertyToID("_LocalContrast");
    private static readonly int LocalRadiusId = Shader.PropertyToID("_LocalRadius");
    private static readonly int DebugViewId = Shader.PropertyToID("_DebugView");

    private void OnEnable()
    {
        _camera = GetComponent<Camera>();
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
    }

    private void OnDestroy()
    {
        if (_material != null)
            Destroy(_material);
    }

    private void Update()
    {
        if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
            effectEnabled = !effectEnabled;
    }

    private void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        if (cam != _camera || !effectEnabled || strength <= 0f)
            return;
        if (shader == null)
            shader = Shader.Find("Hidden/DogHorror/CharcoalDrawing");
        if (shader == null || !shader.isSupported)
            return;
        if (_material == null)
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

        UpdateMaterial();

        var cameraData = cam.GetUniversalAdditionalCameraData();
        if (cameraData == null || cameraData.scriptableRenderer == null)
            return;

        _pass ??= new CharcoalPass();
        _pass.Setup(_material);
        _pass.renderPassEvent = passEvent;
        cameraData.scriptableRenderer.EnqueuePass(_pass);
    }

    private void UpdateMaterial()
    {
        _material.SetFloat(StrengthId, strength);
        _material.SetColor(PaperColorId, paperColor);
        _material.SetColor(CharcoalColorId, charcoalColor);
        _material.SetFloat(ExposureId, exposure);
        _material.SetFloat(ContrastId, contrast);
        _material.SetFloat(RubbedToneId, rubbedTone);
        _material.SetFloat(StrokeSpacingId, strokeSpacing);
        _material.SetFloat(StrokeWidthId, strokeWidth);
        _material.SetFloat(StrokeBreakupId, strokeBreakup);
        _material.SetFloat(GrainStrengthId, grainStrength);
        _material.SetFloat(GrainScaleId, grainScale);
        _material.SetFloat(PaperTextureId, paperTexture);
        _material.SetFloat(EdgeStrengthId, edgeStrength);
        _material.SetFloat(EdgeThicknessId, edgeThickness);
        _material.SetFloat(DepthEdgeId, depthEdgeSensitivity);
        _material.SetFloat(NormalEdgeId, normalEdgeSensitivity);
        _material.SetFloat(WobbleId, wobble);
        _material.SetFloat(BoilFpsId, boilFps);
        _material.SetFloat(SmudgeId, smudge);
        _material.SetFloat(AccentAmountId, accentAmount);
        _material.SetFloat(AccentThresholdId, accentThreshold);
        _material.SetFloat(DistanceFadeId, distanceFade);
        _material.SetFloat(FadeStartId, fadeDistance.x);
        _material.SetFloat(FadeEndId, Mathf.Max(fadeDistance.x + 0.1f, fadeDistance.y));
        _material.SetFloat(VignetteId, vignette);
        _material.SetFloat(AccentBrightnessId, accentBrightness);
        _material.SetFloat(LocalContrastId, localContrast);
        _material.SetFloat(LocalRadiusId, localContrastRadius);
        _material.SetFloat(DebugViewId, (float)debugView);
    }

    /// <summary>Copies the camera image through the charcoal material into a new texture that becomes the camera color.</summary>
    private class CharcoalPass : ScriptableRenderPass
    {
        private Material _material;
        private static readonly int SizeId = Shader.PropertyToID("_CharcoalSize");

        private class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public CharcoalPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true; // we read the camera color, so it can't be the back buffer
        }

        public void Setup(Material material)
        {
            _material = material;
            // Outlines need the depth and normals textures.
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null)
                return;
            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
                return;

            TextureHandle source = resourceData.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            // Sizes in the shader are in screen pixels (_ScreenParams isn't reliable in this pass).
            _material.SetVector(SizeId, new Vector4(desc.width, desc.height, 1f / desc.width, 1f / desc.height));
            desc.name = "_CharcoalDrawing";
            desc.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Charcoal Drawing", out var passData))
            {
                passData.source = source;
                passData.material = _material;

                builder.UseTexture(source);
                if (resourceData.cameraDepthTexture.IsValid())
                    builder.UseTexture(resourceData.cameraDepthTexture);
                if (resourceData.cameraNormalsTexture.IsValid())
                    builder.UseTexture(resourceData.cameraNormalsTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(destination, 0);
                builder.SetRenderFunc((PassData data, RasterGraphContext context) => ExecutePass(data, context));
            }

            resourceData.cameraColor = destination;
        }

        private static void ExecutePass(PassData data, RasterGraphContext context)
        {
            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
        }
    }
}
