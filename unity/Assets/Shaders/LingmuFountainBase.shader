// Stone-only base shader for the Tripo fountain (C06_fountain): keeps the carved stone basin, moss and
// central dish intact while clipping away the sculpted solid-blue water column above _ClipY so FxEmitter
// can replace it with translucent flowing water ribbons and splash particles.
Shader "Lingmu/FountainBase"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ClipY ("Clip above world Y", Float) = 100
        _WaterY ("Basin water surface Y", Float) = -100
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _ClipY, _WaterY;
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(_ClipY - i.positionWS.y);
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                // Also discard any sculpted cyan water bumps protruding above the WaterDisc surface
                half blueWater = c.b - max(c.r, c.g * 0.90h);
                if (i.positionWS.y > _WaterY && blueWater > 0.04h) discard;
                // Subtle wet-stone sheen/darkening just below the water line
                float wet = smoothstep(_ClipY - 0.14, _ClipY - 0.02, i.positionWS.y);
                c.rgb *= lerp(1.0, 0.84, wet);
                half3 n = normalize(i.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = saturate(dot(n, sun.direction)) * 0.85 + 0.15;
                half3 light = sun.color * ndl * lerp(0.45, 1.0, sun.shadowAttenuation) + SampleSH(n) * 0.85;
                // 12-12 (QT, precision round): Recover the fitted foot from LingmuScenes' two height cuts. Match the 28 cm prop band. 建议
                float footY = _WaterY - (_ClipY - _WaterY) * (0.302 / (0.348 - 0.302));
                light *= lerp(half3(.63h,.65h,.72h), half3(1,1,1), smoothstep(0.0, 0.28, i.positionWS.y - footY));
                return half4(MixFog(c.rgb * light, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(_ClipY - i.positionWS.y);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
