// 12-12 (QS, review round 10): One unlit pass for painted ambient cards. Only the first cell adds light, without a scene-colour read.
Shader "Lingmu/AmbientFx"
{
    // 12-12 (QT, precision round): Original cards remain two-sided. Only the ordered ribbon strip culls its back. 建议
    Properties
    {
        [MainTexture] _BaseMap ("Ambient atlas", 2D) = "white" {}
        _Powder ("Trail dust", 2D) = "white" {}
        _Canopy ("Sun shafts", 2D) = "black" {}
        _Flecks ("Dappled light", 2D) = "black" {}
        _NightDrift ("Night mist", 2D) = "black" {}
        _Seed ("Firefly", 2D) = "black" {}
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
            TEXTURE2D(_Powder);
            SAMPLER(sampler_Powder);
            TEXTURE2D(_Canopy);
            TEXTURE2D(_Flecks);
            TEXTURE2D(_Seed);
            TEXTURE2D(_NightDrift);
            SAMPLER(sampler_Canopy);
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
                // Outdoor plumes shear with the breeze. The crest opens before the next wisp rises.
                float curl = uv.w * sin(h * 13.0 + phase * 1.62 + .58 * wave);
                world.xz += wind * (h * h * height * uv.w * (.47 + .16 * _LingmuWetness + .09 * wave));
                float width = (.115 + .37 * h) * (1.0 + .12 * wave);
                width += uv.w * h * (.17 + .16 * curl);
                float bend = uv.w * smoothstep(.0,.56,h) * (.061 * wave + .037 * curl);
                world += UNITY_MATRIX_V[0].xyz * (height * ((uv.x - .5) * width + h * wave * .085 + bend));
                float3 eye = TransformWorldToView(world);
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                o.uv = float2(uv.x, h * 1.18 + phase * .13 + curl * .053);
                float fade = smoothstep(0.0, .12, h) * (1.0 - smoothstep(.17, 1.0, h));
                fade *= smoothstep(.4, 1.1, -eye.z) * (1.0 - smoothstep(18., 26., -eye.z));
                half a = fade * lerp(.40h, .30h, _LingmuLamplight) * (1.0h - .28h * _LingmuWetness);
                half3 grey = lerp(half3(.89,.83,.75), half3(.68,.65,.61), h);
                // Preserve tea steam indoors. Thin out the outdoor veil and let it cool away from the coals.
                float density = (.45 + .14 * wave + .13 * curl) * (1 - smoothstep(.47,.91,h));
                a *= lerp(1.0, density, uv.w);
                grey = lerp(grey, lerp(half3(.74,.60,.48), half3(.46,.48,.51), smoothstep(.08,.58,h)), uv.w);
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
                bool sun = v.uv.x > 3.5;
                o.uv = v.uv.xy;
                if (o.uv.x > 1 && o.uv.x < 1.5) o.uv.x -= 1;
                bool cloud = v.uv.x > .75 && v.uv.x < 1 && v.uv.y < .5;
                float nearFade = cloud ? smoothstep(3.5, 7.0, -eye.z) : smoothstep(.4, 1.1, -eye.z);
                if (sun) nearFade *= smoothstep(1.45, 3.8, -eye.z);
                // Firefly cores, halos and sun motes share one centre. Fade the whole mark
                // before expanding it so neither half can pass over a nearby face.
                if (v.uv.x > 1 && v.uv.x < 3.5)
                    nearFade *= smoothstep(1.5, 3.4, -eye.z) * ClearFace(eye, _LingmuHeroView, .40)
                        * ClearFace(eye, _LingmuPetView, 0.0);
                // 12-12 (QS, review round 10): Soften petals near the lens or the central face. Collapse fully faded cards before rasterization. 建议
                // 12-23 (Claude): they shrink instead of fading, a big transparent petal on the lens looked like a fault of the picture.
                float grown = 1;
                if (v.uv.y < .5 && v.uv.x < .5)
                    grown = smoothstep(2.6, 5.2, -eye.z) * smoothstep(.05, .15, length(eye.xy) / max(.01, -eye.z));
                half a = v.tint.a * nearFade * (1.0 - smoothstep(24.0, 35.0, -eye.z));
                eye.xy += v.uv.zw * (saturate(a * 255.0) * grown);
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                bool glow = v.uv.x < .25 && v.uv.y > .5;
                o.tint = half4(v.tint.rgb * a, glow ? 0.0h : sun ? a * .24h : a);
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
                #if defined(LINGMU_GAMEPLAY)
                float2 dx = ddx(i.uv), dy = ddy(i.uv);
                half4 brush;
                UNITY_BRANCH if (i.uv.x >= 1)
                    brush = SAMPLE_TEXTURE2D_GRAD(_Powder, sampler_Powder, i.uv - float2(1, 0), dx, dy);
                else
                    brush = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv, dx, dy);
                #elif !defined(LINGMU_RAIN) && !defined(LINGMU_POOL)
                float2 dx = ddx(i.uv), dy = ddy(i.uv);
                half4 brush;
                UNITY_BRANCH if (i.uv.x > 7.5)
                    brush = SAMPLE_TEXTURE2D_GRAD(_NightDrift, sampler_Canopy, i.uv - float2(8, 0), dx, dy);
                else if (i.uv.x > 5.5)
                    brush = SAMPLE_TEXTURE2D_GRAD(_Flecks, sampler_Canopy, i.uv - float2(6, 0), dx, dy);
                else if (i.uv.x > 3.5)
                    brush = SAMPLE_TEXTURE2D_GRAD(_Canopy, sampler_Canopy, i.uv - float2(4, 0), dx, dy);
                else if (i.uv.x > 1.5)
                    brush = SAMPLE_TEXTURE2D_GRAD(_Seed, sampler_Canopy, i.uv - float2(2, 0), dx, dy);
                else
                    brush = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv, dx, dy);
                #else
                half4 brush = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                #endif
                return half4(brush.rgb * brush.a, brush.a) * i.tint;
                #endif
            }
            ENDHLSL
        }
    }
}
