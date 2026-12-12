// 12-12 (QS, review round 10): One unlit pass for painted ambient cards. Only the first cell adds light, without a scene-colour read.
Shader "Lingmu/AmbientFx"
{
    // 12-12 (QT, precision round): Original cards remain two-sided. Only the ordered ribbon strip culls its back. 建议
    Properties
    {
        [MainTexture] _BaseMap ("Ambient atlas", 2D) = "white" {}
        [HideInInspector] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        // 12-12 (QS, review round 10): Draw over the transparent pond, with props and characters still occluding the particles. 建议
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+1" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            // 12-12 (QT, precision round): Share the premultiplied pass and keep the painted strip single-sided.
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            // 12-12 (QT, precision round): Runtime materials select exactly one variant. Ordinary ambient cards pay no extra pixel cost.
            // 12-12 (QT, precision round): Gameplay stamps use ordinary premultiplied paint, independent of the ambient atlas layout.
            #pragma multi_compile_local _ LINGMU_RAIN LINGMU_RIBBON LINGMU_POOL LINGMU_GAMEPLAY
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 12-12 (QT, precision round): Read the camera's actor planes and the same breeze and dusk clock as the scenery.
            float4 _LingmuHeroView, _LingmuPetView, _LingmuWind;
            half _LingmuWetness, _LingmuLamplight;
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                half4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : TEXCOORD1;
            };

            // 12-12 (QT, precision round): Feather only drops in front of the subject. The close lens cutoff works even with the orbit disabled. 建议
            float ClearFace(float3 eye, float4 actor, float halfLength)
            {
                float2 d = eye.xy * (actor.z / max(.01, -eye.z)) - actor.xy;
                d.y = max(abs(d.y) - halfLength, 0.0);
                d *= actor.w;
                return 1.0 - (1.0 - smoothstep(1.0, 3.0, dot(d, d))) * smoothstep(0.0, .24, actor.z + eye.z);
            }

            // 12-12 (QT, precision round): Rise from a fixed opening, bend with the breeze and widen towards the dissolving top. Still air indoors. 建议
            #if defined(LINGMU_RIBBON)
            Varyings Vapour(float3 world, float4 uv)
            {
                Varyings o;
                float h = uv.y, height = uv.z;
                float phase = dot(world.xz, float2(1.71, 2.53)) - _Time.y * 1.75;
                float wave = sin(h * 7.5 + phase);
                float2 wind = dot(_LingmuWind.xy, _LingmuWind.xy) > .01 ? normalize(_LingmuWind.xy) : float2(.912, .41);
                world.xz += wind * (h * h * height * uv.w * (.29 + .16 * _LingmuWetness));
                float width = (.115 + .37 * h) * (1.0 + .12 * wave);
                world += UNITY_MATRIX_V[0].xyz * (height * ((uv.x - .5) * width + h * wave * .085));
                float3 eye = TransformWorldToView(world);
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                o.uv = float2(uv.x, h * 1.18 + phase * .13);
                float fade = smoothstep(0.0, .12, h) * (1.0 - smoothstep(.17, 1.0, h));
                fade *= smoothstep(.4, 1.1, -eye.z) * (1.0 - smoothstep(18., 26., -eye.z));
                half a = fade * lerp(.40h, .30h, _LingmuLamplight) * (1.0h - .28h * _LingmuWetness);
                half3 grey = lerp(half3(.89,.83,.75), half3(.68,.65,.61), h);
                o.tint = half4(grey * a, a);
                return o;
            }
            #endif

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                // 12-12 (QT, precision round): Use the actual render camera, including manual camera.Render captures. 建议
                #if defined(LINGMU_RIBBON)
                return Vapour(TransformObjectToWorld(v.positionOS), v.uv);
                #elif defined(LINGMU_POOL)
                // 12-12 (QT, precision round): Reuse the padded glow cell and remove the wet daylight offset before lifting dark boards. 建议
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = float2(.125, .75) + (v.uv.xy - .5) * float2(112.0 / 512.0, 112.0 / 256.0);
                half wetFloor = .34h * _LingmuWetness;
                half dusk = saturate((_LingmuLamplight - wetFloor) / (1.0h - wetFloor));
                o.tint = half4(.20h, .13h, .062h, .08h) * dusk;
                return o;
                #elif defined(LINGMU_RAIN)
                // 12-12 (QT, precision round): Fade between the lens exclusion zone and distant drops, leaving the minimap dry. 建议
                Varyings o;
                float3 eye = TransformWorldToView(TransformObjectToWorld(v.positionOS));
                float fade = smoothstep(2.5, 3.8, -eye.z) * (1.0 - unity_OrthoParams.w);
                fade *= ClearFace(eye, _LingmuHeroView, .40) * ClearFace(eye, _LingmuPetView, 0.0);
                half a = v.tint.a * fade;
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                o.uv = v.uv.xy;
                o.tint = half4(v.tint.rgb * a, a);
                return o;
                // 12-12 (QT, precision round): Preserve ground planes and expand painted chips in view space without additive whites. 建议
                #elif defined(LINGMU_GAMEPLAY)
                Varyings o;
                float3 eye = TransformWorldToView(TransformObjectToWorld(v.positionOS));
                eye.xy += v.uv.zw;
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                o.uv = v.uv.xy;
                half a = v.tint.a * (1.0h - unity_OrthoParams.w);
                o.tint = half4(v.tint.rgb * a, a);
                return o;
                #else
                Varyings o;
                float3 eye = TransformWorldToView(TransformObjectToWorld(v.positionOS));
                // 12-12 (QT, precision round): Firefly cores and halos use the glow brush with matte alpha. Stacked bugs cannot add up to white. 建议
                o.uv = float2(v.uv.x > 1.0 ? v.uv.x - 1.0 : v.uv.x, v.uv.y);
                bool cloud = v.uv.x > .75 && v.uv.y < .5;
                float nearFade = cloud ? smoothstep(3.5, 7.0, -eye.z) : smoothstep(.4, 1.1, -eye.z);
                // 12-12 (QS, review round 10): Soften petals near the lens or the central face. Collapse fully faded cards before rasterization. 建议
                if (v.uv.y < .5 && v.uv.x < .5)
                    nearFade *= smoothstep(2.1, 4.8, -eye.z) * smoothstep(.07, .17, length(eye.xy) / max(.01, -eye.z));
                half a = v.tint.a * nearFade * (1.0 - smoothstep(24.0, 35.0, -eye.z));
                eye.xy += v.uv.zw * saturate(a * 255.0);
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                bool glow = v.uv.x < .25 && v.uv.y > .5;
                o.tint = half4(v.tint.rgb * a, glow ? 0.0h : a);
                return o;
                // 12-12 (QT, precision round): End the original card path.
                #endif
            }

            // 12-12 (QS, review round 10): Premultiply the original straight-alpha brush once, preserving its feathered edges.
            half4 frag(Varyings i) : SV_Target
            {
                // 12-12 (QT, precision round): Mirror the flowing UV inside the painted puff, avoiding atlas seams or a row of separate discs. 建议
                #if defined(LINGMU_RIBBON)
                float2 flow = float2(i.uv.x - .5, abs(frac(i.uv.y) * 2.0 - 1.0) - .5);
                float2 uv = float2(.875, .75) + flow * float2(.176, .26);
                half4 pigment = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half veil = (1.0h - smoothstep(.04h, .5h, abs(flow.x))) * pigment.a;
                return i.tint * (veil * lerp(.58h, 1.0h, pigment.r));
                #else
                half4 brush = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                return half4(brush.rgb * brush.a, brush.a) * i.tint;
                // 12-12 (QT, precision round): Keep all remaining effects on the original one-sample path.
                #endif
            }
            ENDHLSL
        }
    }
}
