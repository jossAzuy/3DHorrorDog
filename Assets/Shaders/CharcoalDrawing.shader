// Full-screen "charcoal drawing" look for URP (applied by CharcoalDrawing.cs on the camera).
// Tone from the scene's brightness: rubbed charcoal + three layers of hatching strokes that appear as it gets darker,
// grain from the paper's tooth, wobbly outlines from depth/normal edges, far things fade into the paper, a smudged
// border. Strongly saturated colors (gameplay cues: lasers, scent, instinct marker) can keep their color.
Shader "Hidden/DogHorror/CharcoalDrawing"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "Charcoal"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float  _Strength;
            float4 _PaperColor;
            float4 _CharcoalColor;
            float  _Exposure;
            float  _Contrast;
            float  _RubbedTone;
            float  _StrokeSpacing;
            float  _StrokeWidth;
            float  _StrokeBreakup;
            float  _GrainStrength;
            float  _GrainScale;
            float  _PaperTexture;
            float  _EdgeStrength;
            float  _EdgeThickness;
            float  _DepthEdgeSensitivity;
            float  _NormalEdgeSensitivity;
            float  _Wobble;
            float  _BoilFps;
            float  _Smudge;
            float  _AccentAmount;
            float  _AccentThreshold;
            float  _DistanceFade;
            float  _FadeStart;
            float  _FadeEnd;
            float  _Vignette;
            float  _DebugView;
            float  _LocalContrast;
            float  _AccentBrightness;
            float  _LocalRadius;
            float4 _CharcoalSize;   // target width, height, 1/width, 1/height (set by the pass)

            // ---------------- noise ----------------
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    v += a * ValueNoise(p);
                    p = p * 2.03 + 17.1;
                    a *= 0.5;
                }
                return v;
            }

            // ---------------- strokes ----------------
            // One layer of parallel charcoal strokes. 'pix' in reference pixels (1080p), 'dark' 0..1.
            // A stroke shows where the darkness passes 'threshold', and gets wider the darker it is.
            float Hatch(float2 pix, float angle, float spacing, float threshold, float dark, float seed)
            {
                float s, c;
                sincos(angle, s, c);
                float along = dot(pix, float2(c, s));
                float across = dot(pix, float2(-s, c)) / spacing;

                float row = floor(across);
                // Hand-drawn: each stroke wanders a little and breaks into pieces of random length.
                across += (ValueNoise(float2(along / (spacing * 6.0), row * 3.7 + seed)) - 0.5) * 0.5;
                row = floor(across);
                float distToCenter = abs(frac(across) - 0.5) * 2.0;                 // 0 on the stroke's center line

                float amount = saturate((dark - threshold) / max(0.001, 1.0 - threshold));
                float width = amount * _StrokeWidth;
                float stroke = 1.0 - smoothstep(width * 0.7, width * 0.7 + 0.18, distToCenter);

                float pieces = ValueNoise(float2(along / (spacing * 9.0) + row * 13.1, row * 1.7 + seed));
                stroke *= smoothstep(_StrokeBreakup - 0.08, _StrokeBreakup + 0.08, pieces + amount * 0.35);

                // Pressure varies along the stroke.
                stroke *= lerp(0.65, 1.0, ValueNoise(float2(along / (spacing * 3.0), row + seed * 2.0)));
                return stroke;
            }

            float EyeDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 screen = _CharcoalSize.xy;
                float k = screen.y / 1080.0;                     // sizes are given for a 1080p screen
                float2 pix = uv * screen / k;                    // reference pixels
                float2 texel = _CharcoalSize.zw;

                // Line boil: the drawing is "redrawn" a few times per second (0 = still).
                float seed = _BoilFps > 0.0 ? floor(_Time.y * _BoilFps) * 7.31 : 0.0;
                float2 boil = float2(Hash21(float2(seed, 1.3)), Hash21(float2(seed, 7.9))) * 50.0;

                // Wobble: everything is drawn slightly off, like a hand following the shapes.
                float2 wob = float2(Fbm(pix / 90.0 + boil), Fbm(pix / 90.0 + boil + 31.7)) - 0.5;
                float2 uvW = uv + wob * 2.0 * _Wobble * k * texel;

                // Scene color, sharp (for accents) and smudged (for the tone).
                half3 sharp = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float2 r = _Smudge * k * texel;
                half3 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvW).rgb * 0.4;
                col += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvW + float2( r.x,  r.y * 0.5)).rgb * 0.15;
                col += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvW + float2(-r.x, -r.y * 0.5)).rgb * 0.15;
                col += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvW + float2( r.x * 0.5, -r.y)).rgb * 0.15;
                col += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uvW + float2(-r.x * 0.5,  r.y)).rgb * 0.15;

                // Brightness as the eye sees it (the image is linear: a mid grey is ~0.2 here).
                float lum = pow(saturate(dot(col, half3(0.2126, 0.7152, 0.0722))), 1.0 / 2.2);

                // Local contrast: compare with the surroundings, so surfaces of similar brightness separate into
                // light and dark masses (an artist exaggerates the differences).
                float2 lr = _LocalRadius * k * texel;
                float around = 0.0;
                [unroll] for (int t = 0; t < 8; t++)
                {
                    float ang = t * 0.785398 + 0.39;
                    half3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(cos(ang), sin(ang)) * lr).rgb;
                    around += pow(saturate(dot(c, half3(0.2126, 0.7152, 0.0722))), 1.0 / 2.2);
                }
                around /= 8.0;
                lum += (lum - around) * _LocalContrast;
                lum = saturate((lum * _Exposure - 0.5) * _Contrast + 0.5);
                float dark = 1.0 - lum;

                // Paper tooth, stretched along the main stroke direction (the charcoal drags over it).
                float2 gp = pix / max(0.1, _GrainScale);
                float2 gr = float2(dot(gp, float2(0.7, 0.71)) * 0.35, dot(gp, float2(-0.71, 0.7)));
                float tooth = ValueNoise(gr) * 0.65 + ValueNoise(gp * 0.5 + 11.0) * 0.35;

                // ---- tone: rubbed charcoal + hatching layers ----
                float spacing = max(1.0, _StrokeSpacing);
                float rubbed = smoothstep(0.15, 1.0, dark) * _RubbedTone * lerp(0.85, 1.15, Fbm(pix / 220.0 + boil * 0.02));
                float h1 = Hatch(pix + boil, 0.8, spacing, 0.4, dark, 1.0);
                float h2 = Hatch(pix + boil, -0.6, spacing * 0.9, 0.6, dark, 5.0);
                float h3 = Hatch(pix + boil, 0.12, spacing * 0.8, 0.78, dark, 9.0);
                float ink = 1.0 - (1.0 - rubbed) * (1.0 - h1 * 0.5) * (1.0 - h2 * 0.55) * (1.0 - h3 * 0.65);
                ink = max(ink, smoothstep(0.88, 1.0, dark) * 0.95);          // the darkest areas are filled in

                // Grain shows most in the mid tones (none on clean paper, little in solid black).
                ink = saturate(ink + (tooth - 0.5) * _GrainStrength * (0.2 + 3.2 * ink * (1.0 - ink)));

                // ---- outlines from depth and normal edges (wobbly, broken) ----
                float2 e = _EdgeThickness * k * texel;
                float2 uvE = uvW + (float2(ValueNoise(pix / 7.0 + boil), ValueNoise(pix / 7.0 + boil + 5.0)) - 0.5) * e;
                float dC = EyeDepth(uvE);
                float dL = EyeDepth(uvE - float2(e.x, 0));
                float dR = EyeDepth(uvE + float2(e.x, 0));
                float dD = EyeDepth(uvE - float2(0, e.y));
                float dU = EyeDepth(uvE + float2(0, e.y));
                float depthDiff = (abs(dL - dR) + abs(dD - dU)) / max(dC, 0.01);
                float depthEdge = smoothstep(_DepthEdgeSensitivity * 0.5, _DepthEdgeSensitivity, depthDiff);

                float3 nL = SampleSceneNormals(uvE - float2(e.x, 0));
                float3 nR = SampleSceneNormals(uvE + float2(e.x, 0));
                float3 nD = SampleSceneNormals(uvE - float2(0, e.y));
                float3 nU = SampleSceneNormals(uvE + float2(0, e.y));
                float normalDiff = (1.0 - dot(nL, nR)) + (1.0 - dot(nD, nU));
                float normalEdge = smoothstep(_NormalEdgeSensitivity * 0.5, _NormalEdgeSensitivity, normalDiff);

                float edge = max(depthEdge, normalEdge * 0.8);
                edge *= step(dC, _ProjectionParams.z * 0.9);                   // no outlines in the sky
                edge *= smoothstep(0.2, 0.55, ValueNoise(pix / 25.0 + boil));   // breaks in the line
                edge *= lerp(0.7, 1.0, tooth);

                // ---- far things fade into the paper ----
                float fade = smoothstep(_FadeStart, _FadeEnd, dC) * _DistanceFade;
                ink = 1.0 - (1.0 - ink) * (1.0 - edge * _EdgeStrength);       // lines go over the tone
                ink *= 1.0 - fade;

                // ---- paper ----
                half3 paper = _PaperColor.rgb;
                paper *= 1.0 - _PaperTexture * (1.0 - tooth) * 0.25;                       // fibers
                paper *= 1.0 - _PaperTexture * smoothstep(0.5, 0.85, Fbm(pix / 500.0)) * 0.3; // faint stains

                if (_DebugView > 0.5 && _DebugView < 1.5) return half4(frac(dC / 10.0).xxx, 1);   // eye depth, bands every 10 m
                if (_DebugView > 1.5 && _DebugView < 2.5) return half4(edge.xxx, 1);
                if (_DebugView > 2.5 && _DebugView < 3.5) return half4(lum.xxx, 1);
                if (_DebugView > 3.5 && _DebugView < 4.5) return half4(SampleSceneNormals(uv) * 0.5 + 0.5, 1);
                if (_DebugView > 4.5 && _DebugView < 5.5) return half4(sharp, 1);

                half3 result = lerp(paper, _CharcoalColor.rgb, saturate(ink));

                // ---- smudged border ----
                float2 v = uv * 2.0 - 1.0;
                v.x *= screen.x / screen.y * 0.75;
                float vig = smoothstep(0.55, 1.35, length(v) + (Fbm(pix / 60.0 + boil * 0.05) - 0.5) * 0.35);
                result = lerp(result, _CharcoalColor.rgb, vig * _Vignette);

                // ---- strong colors keep their color (gameplay cues) ----
                half3 seen = pow(saturate(sharp), 1.0 / 2.2);                  // display values (the image is linear)
                float maxC = max(seen.r, max(seen.g, seen.b));
                float minC = min(seen.r, min(seen.g, seen.b));
                float sat = (maxC - minC) / max(maxC, 0.0001);
                float accent = smoothstep(_AccentThreshold, _AccentThreshold + 0.15, sat) * smoothstep(0.03, 0.09, maxC) * _AccentAmount;
                // Dark colored things (the red soldier at dusk is ~0.2 on screen) are lifted so the color reads.
                half3 accentColor = pow(max(0.0, seen / max(maxC, 0.0001) * lerp(_AccentBrightness, 1.0, maxC)), 2.2);
                if (_DebugView > 5.5) return half4(accent.xxx, 1);
                result = lerp(result, accentColor, accent);

                return half4(lerp(sharp, result, _Strength), 1.0);
            }
            ENDHLSL
        }
    }
}
