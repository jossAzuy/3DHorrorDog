// URP port of the "Stylized World War 1 - Western front" pack's Dirt shader (Amplify, Built-in pipeline only):
// albedo = color atlas (_Texture) x a world-space triplanar dirt texture (_Overlay) clamped to [_DirtAmount, 1],
// so big walls get dirt variation across pieces. Same property names, so the pack's materials only switch shader
// (Tools > Ruins > Convert Pack Materials To URP). Has the depth + normals passes the CharcoalDrawing effect needs.
Shader "DogHorror/RuinsDirt"
{
    Properties
    {
        _Texture ("Texture", 2D) = "white" {}
        _Overlay ("Overlay", 2D) = "white" {}
        _DirtAmount ("DirtAmount", Range(0.5, 1.2)) = 0.7
        _Emission ("Emission", 2D) = "white" {}
        _EmissionColor ("EmissionColor", Color) = (0, 0, 0, 0)
        _FallOff ("FallOff", Float) = 3
        _Tiling ("Tiling", Float) = -0.24
        _Normal ("Normal", 2D) = "bump" {}
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_Texture); SAMPLER(sampler_Texture);
        TEXTURE2D(_Overlay); SAMPLER(sampler_Overlay);
        TEXTURE2D(_Emission); SAMPLER(sampler_Emission);
        TEXTURE2D(_Normal); SAMPLER(sampler_Normal);

        CBUFFER_START(UnityPerMaterial)
            float4 _Texture_ST;
            float4 _Emission_ST;
            float4 _Normal_ST;
            half _DirtAmount;
            half4 _EmissionColor;
            float _FallOff;
            float _Tiling;
            half _Smoothness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 tangentWS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = nrm.normalWS;
                o.tangentWS = float4(nrm.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            // Same projection as the original (Amplify's triplanar node, one texture on every axis).
            half4 Triplanar(float3 p, float3 n)
            {
                float3 w = pow(abs(n), _FallOff);
                w /= (w.x + w.y + w.z) + 0.00001;
                float3 s = sign(n);
                half4 x = SAMPLE_TEXTURE2D(_Overlay, sampler_Overlay, _Tiling * p.zy * float2(s.x, 1.0));
                half4 y = SAMPLE_TEXTURE2D(_Overlay, sampler_Overlay, _Tiling * p.xz * float2(s.y, 1.0));
                half4 z = SAMPLE_TEXTURE2D(_Overlay, sampler_Overlay, _Tiling * p.xy * float2(-s.z, 1.0));
                return x * w.x + y * w.y + z * w.z;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 normalWS = normalize(i.normalWS);
                half4 dirt = clamp(Triplanar(i.positionWS, normalWS), _DirtAmount, 1.0);
                half3 albedo = SAMPLE_TEXTURE2D(_Texture, sampler_Texture, i.uv * _Texture_ST.xy + _Texture_ST.zw).rgb * dirt.rgb;

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_Normal, sampler_Normal, i.uv * _Normal_ST.xy + _Normal_ST.zw));
                float3 bitangent = i.tangentWS.w * cross(normalWS, i.tangentWS.xyz);
                float3 bumped = normalize(TransformTangentToWorld(normalTS, half3x3(i.tangentWS.xyz, bitangent, normalWS)));

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = bumped;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fogFactor;
                input.bakedGI = SampleSH(bumped);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.alpha = 1;
                surface.metallic = 0;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.emission = SAMPLE_TEXTURE2D(_Emission, sampler_Emission, i.uv * _Emission_ST.xy + _Emission_ST.zw).rgb * _EmissionColor.rgb;
                surface.normalTS = normalTS;

                half4 color = UniversalFragmentPBR(input, surface);
                color.rgb = MixFog(color.rgb, input.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
