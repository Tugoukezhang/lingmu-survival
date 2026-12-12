// 12-12 (QQ, Antigravity round 8 #6): Keep the faceted silhouette but suggest translucent gouache with soft body light rather than a glossy shell or another render pass.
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

            // 12-12 (QQ, Antigravity round 8 #6): StoneKit supplies a normalized axial coordinate for each differently sized and tilted prism in the cluster.
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half2 shardUV : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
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
                // 12-12 (QQ, Antigravity round 8 #6): Reuse the existing interpolator so even the short leaning shards receive the full foot-to-tip wash.
                o.info = half2(ComputeFogFactor(o.positionCS.z), v.shardUV.y);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));

                half rawNdl = dot(n, sun.direction);
                // 12-12 (QQ, Antigravity round 8 #6): Wrap sunlight farther onto the shaded side to soften the abrupt facet contrast without changing either pigment.
                half sunFill = lerp(0.45h, 1.0h, sun.shadowAttenuation);
                half lit = smoothstep(-0.55h, 0.55h, rawNdl) * sunFill; // 建议
                half3 facetCol = lerp(_ShadowColor.rgb, _BaseColor.rgb, lit);

                // 12-12 (QQ, Antigravity round 8 #6): Replace the hard white flash with a broad, faint painted catchlight: exponent 8 建议, peak 0.17 建议
                half3 halfVec = SafeNormalize(sun.direction + viewDir);
                half spec = pow(saturate(dot(n, halfVec)), 8.0h) * 0.17h * sun.shadowAttenuation; // 建议

                // 12-12 (QQ, Antigravity round 8 #6): Keep the diffuse night glow but remove the shiny Fresnel outline and the base boost that would counteract the height wash.
                half core = (0.28h + 0.52h * _NightGlow) * lerp(0.58h, 1.0h, saturate(rawNdl * 0.5h + 0.5h));

                // 12-12 (QQ, Antigravity round 8 #6): Hashing rounded normals would introduce hard colour bands across the softened faces. Ease the axial coordinate instead.
                half along = smoothstep(0.0h, 1.0h, i.info.y);
                // 12-12 (QQ, Antigravity round 8 #6): Deepen the foot and lighten the point with a scalar value wash, preserving the palette rather than whitening or saturating the tip.
                half wash = lerp(0.88h, 1.10h, along); // 建议
                // 12-12 (QQ review): the owner's 12-06 note ("crystals read as flat purple prisms") still holds — keep a per-facet tone,
                // but narrower, and keyed to the flat face normal (screen derivatives) so it stays crisp per face while the
                // softened normals light the shard smoothly; and a gentle milky tip for the pastel, translucent read 建议
                float3 faceN = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));
                half facetTone = frac(sin(dot(round(faceN * 8.0), float3(12.9898, 78.233, 37.719))) * 43758.5453);
                wash *= lerp(0.93h, 1.07h, facetTone);
                facetCol = lerp(facetCol, facetCol * 0.45h + 0.55h, smoothstep(0.35h, 1.0h, i.info.y) * 0.25h);

                // 12-12 (QQ, Antigravity round 8 #6): Suggest light passing through the backlit body instead of a moving streak and flashing plastic glints.
                half transmitted = saturate(-rawNdl) * sunFill * 0.12h; // 建议

                // 12-12 (QQ, Antigravity round 8 #6): Tint the transmitted light with the existing body pigment, retaining opaque depth and the original night controls.
                half3 light = sun.color * (0.55h + 0.55h * lit) + SampleSH(n) * 0.65h;
                half3 col = facetCol * light + _EmissionColor.rgb * core
                          + _BaseColor.rgb * sun.color * transmitted;

                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++)
                {
                    Light l = GetAdditionalLight(li, i.positionWS);
                    col += _BaseColor.rgb * l.color * l.distanceAttenuation * saturate(dot(n, l.direction) * 0.5 + 0.5) * 0.65;
                }
                #endif

                // 12-12 (QQ, Antigravity round 8 #6): Apply the wash to all body lighting, including local lights, without amplifying the catchlight or tinting the fog.
                return half4(MixFog(col * wash + sun.color * spec, i.info.x), 1);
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
