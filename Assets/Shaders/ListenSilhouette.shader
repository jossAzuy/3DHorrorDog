// Glow drawn over everything (ZTest Always), used by DogListen to show enemies the dog hears through walls.
// Additive: a soft fill plus a brighter rim. _Intensity is driven per enemy from script.
Shader "DogHorror/ListenSilhouette"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.92, 0.8, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0
        _Fill ("Fill", Range(0, 1)) = 0.25
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ListenSilhouette"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _Fill;
                half _RimPower;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewWS);
                half rim = pow(1.0h - saturate(abs(dot(n, v))), _RimPower);
                half3 col = _Color.rgb * (_Fill + rim) * _Intensity;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}