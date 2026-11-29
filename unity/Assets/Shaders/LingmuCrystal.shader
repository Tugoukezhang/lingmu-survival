// Faceted crystal shader for expedition shards: keeps each hexagonal face crisp with directional sun
// contrast, sharp specular gleams, Fresnel edge iridescence, and a gentle internal glow that warms up at night
// without washing the crystal out into a flat unshaded sticker.
Shader "Lingmu/Crystal"
{
    Properties
    {
        _BaseColor ("Lit facet colour", Color) = (0.48, 0.82, 0.94, 1)
        _ShadowColor ("Shaded facet colour", Color) = (0.16, 0.42, 0.62, 1)
        _EmissionColor ("Core glow", Color) = (0.20, 0.62, 0.78, 1)
        _NightGlow ("Night glow boost (0..1)", Range(0, 1.5)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _ShadowColor, _EmissionColor;
            half _NightGlow;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half2 info : TEXCOORD2; // x: fog, y: height along shard (0 base .. 1 tip)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.info = half2(ComputeFogFactor(o.positionCS.z), saturate(v.positionOS.y));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));

                half rawNdl = dot(n, sun.direction);
                half lit = smoothstep(-0.15, 0.55, rawNdl) * lerp(0.45, 1.0, sun.shadowAttenuation);
                half3 facetCol = lerp(_ShadowColor.rgb, _BaseColor.rgb, lit);

                // Crisp specular highlight on angled sun-catching facets
                half3 halfVec = normalize(sun.direction + viewDir);
                half spec = pow(saturate(dot(n, halfVec)), 42.0) * 0.85 * sun.shadowAttenuation;

                // Fresnel edge shimmer + gentle internal core luminescence (stronger near base & at night)
                half fres = pow(1.0 - saturate(dot(n, viewDir)), 2.4);
                half core = (1.0 - i.info.y * 0.55) * (0.28 + 0.52 * _NightGlow);
                // Keep shaded facets slightly deeper even at night so prism edges always read crisply
                half facetKeep = lerp(0.58, 1.0, saturate(rawNdl * 0.5 + 0.5));

                half3 light = sun.color * (0.55 + 0.55 * lit) + SampleSH(n) * 0.65;
                half3 col = facetCol * light
                          + _EmissionColor.rgb * (core * facetKeep + fres * (0.42 + 0.45 * _NightGlow))
                          + sun.color * spec;

                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++)
                {
                    Light l = GetAdditionalLight(li, i.positionWS);
                    col += _BaseColor.rgb * l.color * l.distanceAttenuation * saturate(dot(n, l.direction) * 0.5 + 0.5) * 0.65;
                }
                #endif

                return half4(MixFog(col, i.info.x), 1);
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
