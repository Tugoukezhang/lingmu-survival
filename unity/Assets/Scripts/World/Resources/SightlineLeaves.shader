Shader "Lingmu/SightlineLeaves"
{
    Properties
    {
        _BaseMap ("Leaf clumps (2x2 atlas, alpha)", 2D) = "white" {}
        _Cutoff ("Alpha cut", Range(0, 1)) = 0.45
        _LitColor ("Sunlit", Color) = (0.88, 0.91, 0.45, 1)   // 11-29 review M-10: warmer tops, cooler deeper shade, so a crown has volume and stands off the grass
        _MidColor ("Middle", Color) = (0.50, 0.72, 0.30, 1)
        _ShadeColor ("Shade", Color) = (0.21, 0.41, 0.34, 1)
        _DeepColor ("Deep inside", Color) = (0.12, 0.26, 0.23, 1)
        _TexMix ("How much the painted clump shows through", Range(0, 1)) = 0.72
        // 12-07: kept in step with Shaders/LingmuLeaves (the orbit camera swaps every crown to this copy, see
        // World/ExplorationOcclusion): cool underside, wider sun/shade band, per-tree tint, solid lobes
        _Underside ("Underside shade", Range(0, 1)) = 0.32
        _Band ("Sun/shade band width", Range(0.1, 0.5)) = 0.20
        _TreeVary ("Per-tree tint", Range(0, 1)) = 0.5
        // 12-12 (QR, review round 9): TreeCanopy marks only planted bushes for the low mound and foot shading. 建议
        [HideInInspector] _Bush ("Bush", Float) = 0
        _Wind ("Wind sway (m)", Float) = 0.06
        _WindSpeed ("Wind speed", Float) = 1.3
    }
    SubShader
    {
        // 12-12 (QQ, GPT round 8 #2): Prevent batching from baking vertex positions while the crown centre stored in UVs remains in object space.
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "DisableBatching" = "True" }

        HLSLINCLUDE
        // 12-12 (QS, review round 10): Use URP's coverage-aware cutoff in both colour and camera depth. 建议
        #define _ALPHATEST_ON 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half _Cutoff, _TexMix, _Underside, _Band, _TreeVary;   // the same layout as Lingmu/Leaves (its ShadowCaster is used here)
            half4 _LitColor, _MidColor, _ShadeColor, _DeepColor;
            float _Wind, _WindSpeed;
            // 12-12 (QR, review round 9): Match both leaf passes, including the shared shadow caster.
            half _Bush;
        CBUFFER_END
        float4 _LingmuWind;
        // 12-12 (QT, precision round): Use the orbit eye to isolate the gameplay mask from other cameras.
        float4 _LingmuOrbitEye;

        struct Attributes
        {
            float4 positionOS : POSITION;   // the card's centre
            // 12-12 (QS, review round 10): Broadleaf local offset or the tier and bush normal.
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;          // atlas uv
            float2 corner : TEXCOORD1;      // the corner's offset from the centre, in metres (x right, y up)
            // 12-12 (QS, review round 10): All passes need the same signed crown radius for the card scale and wind.
            float4 crownOS : TEXCOORD2;
            half4 color : COLOR;            // r: cap offset or bush openness, g: value jitter
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            half4 color : COLOR;
            // 12-12 (QS, review round 10): Pack instance tint with fog to avoid an extra interpolator. 建议
            float3 fogTint : TEXCOORD3;
            float4 crownWS : TEXCOORD6;
            // 12-12 (QT, precision round): Separate foreground depth weights for hero and companion.
            float2 coverage : TEXCOORD4;
            float3 shadowAt : TEXCOORD5;   // where the card asks the shadow map (its centre, nudged towards the sun)
        };

        // 12-12 (QT, precision round): Shift each three-pixel neighbourhood independently to break long IGN diagonals. Same native pixel and fixed phase in every pass. 建议
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
        float SightNoise(float2 pixel)
        {
            float2 p = floor(pixel);
            float3 h = frac(floor(p.xyx / 3.0) * .1031);
            h += dot(h, h.yzx + 33.33);
            return frac(InterleavedGradientNoise(p, 0) + frac((h.x + h.y) * h.z));
        }

        // 12-12 (QT, precision round): Project native sample centres back onto the actor planes. The projection already includes the render-target flip. 建议
        float4 _LingmuHeroView, _LingmuPetView;
        float SightMask(float2 pixel, float2 depthFade)
        {
            float2 ndc = (floor(pixel) + .5) * (2.0 / GetScaledScreenParams().xy) - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                ndc.y = -ndc.y;
            #endif
            float2 ray = ndc / float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);
            float2 body = ray * _LingmuHeroView.z - _LingmuHeroView.xy;
            body.y = max(abs(body.y) - .40, 0.0);
            body *= _LingmuHeroView.w;
            float2 coat = (ray * _LingmuPetView.z - _LingmuPetView.xy) * _LingmuPetView.w;
            float2 strength = 1.0 - smoothstep(1.0, 4.0, float2(dot(body, body), dot(coat, coat)));
            strength *= depthFade;
            return max(strength.x, strength.y);
        }

        // 12-12 (QT, precision round): Reject rear cards in the vertex stage, leaving the feather to individual visible pixels. 建议
        float2 SightCoverage(float3 centre)
        {
            float3 otherView = _WorldSpaceCameraPos - _LingmuOrbitEye.xyz;
            if (_LingmuOrbitEye.w < 0.5 || unity_OrthoParams.w > 0.5 || dot(otherView, otherView) > 0.0025) return 0;
            float z = -TransformWorldToView(centre).z;
            return smoothstep(0.0, .24, float2(_LingmuHeroView.z, _LingmuPetView.z) - z);
        }

        // 12-12 (QT, precision round): Match the prop threshold through overlapping leaves and retain the original 35% core. 建议
        void ClipSight(float2 pixel, float2 depthFade)
        {
            if (max(depthFade.x, depthFade.y) <= 0.0) return;
            float mask = SightMask(pixel, depthFade);
            if (mask > 0) clip(1.0 - .65 * mask - SightNoise(pixel));
        }

        // 12-12 (QS, review round 10): Match the trunk's height-weighted gust. Only the painted tips flutter, never the cores. 建议
        float3 CardWorld(Attributes v, out float3 centreWS)
        {
            centreWS = TransformObjectToWorld(v.positionOS.xyz);
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float2 dir = float2(0.912, 0.41);
            if (dot(_LingmuWind.xy, _LingmuWind.xy) > 0.01) dir = normalize(_LingmuWind.xy);
            float t = _Time.y * _WindSpeed;
            float2 corner = v.corner;
            if (_Bush < 0.5h)
            {
                float wave = sin(dot(origin.xz, dir) * 0.42 - t);
                centreWS.xz += dir * (_Wind * wave * smoothstep(0.10, 0.95, v.positionOS.y));
                float tip = saturate(0.5 + v.corner.y * 3.0) * (1 - v.color.b);
                float flutter = sin(t * 4.1 + dot(v.positionOS.xyz, float3(7, 13, 9)));
                float3 eye = _WorldSpaceCameraPos - origin;
                tip *= 1 - smoothstep(100.0, 400.0, dot(eye, eye));
                centreWS.xz += dir * (0.01 * flutter * tip);
                // 12-12 (QS, review round 10): Scale with the fitted model, capped to bound pixel cost on tall trees. 建议
                if (v.crownOS.w > 0)
                {
                    float fit = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                    corner *= clamp(fit * 0.38, 1.0, 1.14);
                    // 12-12 (QS, review round 10): Draw the anchored painted spray in front of its small seal in each view. 建议
                    centreWS += UNITY_MATRIX_V[2].xyz * (v.color.r * (1 - v.color.b) * fit);
                }
            }
            else
            {
                // 12-12 (QS, review round 10): Keep the existing low bush motion and world-sized cards.
                float h = saturate((centreWS.y - origin.y) / 4);
                float phase = centreWS.x * 0.61 + centreWS.z * 0.47;
                float gust = pow(sin(dot(centreWS.xz, dir) * 0.42 - _Time.y * 1.25) * 0.5 + 0.5, 3);
                centreWS.xz += (dir * (0.6 + 1.6 * gust) + float2(sin(t + phase), cos(t * 1.3 + phase)) * 0.5) * _Wind * h;
                corner.x *= 1 + sin(t * 4.1 + phase * 3) * 0.05;
            }
            return centreWS + UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            AlphaToMask On   // with MSAA the leaf edges are smoothed instead of stair-stepped
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            // 12-12 (QT, precision round): Use the current outdoor keys even before LateUpdate reapplies the old dark palette. 建议
            float _LingmuLamplight, _LingmuWetness;
            float2 CrownTime()
            {
                float rain = 0.34 * _LingmuWetness;
                float lamps = saturate((_LingmuLamplight - rain) / (1.0 - rain));
                // 12-12 (QT, precision round): The low evening sun separates dusk from dawn at equal lamp levels. 建议
                float lowSun = (0.755 - 0.153 * lamps - _MainLightPosition.y) / 0.342;
                float dusk = clamp(lowSun, 0.0, min(lamps / 0.36, (1.0 - lamps) / 0.64));
                return float2(dusk, saturate(lamps - 0.36 * dusk));
            }

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                float3 rest = TransformObjectToWorld(v.positionOS.xyz);
                float3 centre; float3 ws = CardWorld(v, centre);
                float3 upRadius = TransformObjectToWorldDir(float3(0, v.crownOS.w, 0), false);
                o.crownWS.xyz = TransformObjectToWorld(v.crownOS.xyz) + (centre - rest);
                o.crownWS.w = sign(v.crownOS.w) * rsqrt(max(dot(upRadius, upRadius), FLT_EPS));
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws);
                // 12-12 (QS, review round 10): Broadleaf NORMAL stores the lobe offset, so the whole card curves with its neighbours.
                if (_Bush < 0.5h && v.crownOS.w > 0)
                    o.normalWS = (TransformObjectToWorldDir(v.normalOS, false) + (ws - centre)) * o.crownWS.w;
                else
                    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color;
                o.fogTint.x = ComputeFogFactor(o.positionCS.z);
                // 12-12 (QT, precision round): Reuse the two tint lanes for tree lighting. Bushes keep their instance hash. 建议
                if (_Bush < 0.5h) o.fogTint.yz = CrownTime();
                else
                {
                    float2 root = TransformObjectToWorld(float3(0, 0, 0)).xz;
                    o.fogTint.yz = frac(sin(float2(dot(root, float2(12.9898, 78.233)), dot(root, float2(39.346, 11.135)))) *
                                   float2(43758.5453, 24634.6345)) - 0.5;
                }
                o.shadowAt = centre + _MainLightPosition.xyz * 0.35;
                o.coverage = SightCoverage(rest);
                return o;
            }

            // 12-12 (QS, review round 10): Ease card depths toward a convex envelope. Preserve real parallax at the shoulders. 建议
            float3 RoundedVolume(float3 offset, float3 view)
            {
                float depth = dot(offset, view);
                float3 plane = offset - view * depth;
                float front = saturate(0.84 - 0.72 * dot(plane, plane));
                return offset + view * ((front - depth) * 0.72);
            }

            // 12-12 (QT, precision round): Let the light move the bands instead of adding sun and sky on top of painted light. 建议
            half3 TreeLight(Varyings i, Light sun, float3 radial, half3 paint)
            {
                bool pine = i.crownWS.w < 0;
                float3 view = UNITY_MATRIX_V[2].xyz;
                float3 body = RoundedVolume(radial, view);
                body.y *= 1.25;
                float3 lobe = pine ? i.normalWS : RoundedVolume(i.normalWS * 3.35, view);
                half3 n = SafeNormalize(body + lobe * (pine ? 0.32 : 0.56));
                half facing = dot(n, sun.direction);
                half ao = smoothstep(0.15h, 0.88h, half(length(radial)));
                // 12-12 (QT, precision round): Remove the facing bias of the opened cards so the midtone survives a camera orbit. 建议
                half key = 0.25h * (facing - 0.60h * dot(view, sun.direction)) + 0.60h * half(radial.y);
                key += 0.21h * clamp(half(lobe.y), -1.0h, 1.0h) - 0.14h * half(view.y);
                key -= 0.10h * (1.0h - ao) + 0.06h * (1.0h - sun.shadowAttenuation);
                // 12-12 (QT, precision round): Centre the two soft transitions on the projected shade and cap percentiles. 建议
                half bodyBand = smoothstep(-0.40h, -0.06h, key);
                half capBand = smoothstep(0.055h, 0.395h, key);

                // 12-12 (QT, precision round): Linear pigments compensate the island's Neutral, split tone and yellow-green curve. 建议
                half dusk = i.fogTint.y, night = i.fogTint.z;
                half day = 1.0h - dusk - night;
                half3 shade = day * half3(0.064h, 0.163h, 0.119h) + dusk * half3(0.060h, 0.121h, 0.116h) + night * half3(0.041h, 0.084h, 0.128h);
                half3 mid = day * half3(0.134h, 0.381h, 0.096h) + dusk * half3(0.141h, 0.224h, 0.103h) + night * half3(0.069h, 0.145h, 0.178h);
                half3 top = day * half3(0.378h, 0.660h, 0.104h) + dusk * half3(0.324h, 0.346h, 0.073h) + night * half3(0.115h, 0.237h, 0.359h);
                half3 col = lerp(lerp(shade, mid, bodyBand), top, capBand);
                if (pine) col *= lerp(half3(0.76h, 0.85h, 0.92h), half3(1, 1, 1), night);

                // 12-12 (QT, precision round): Honey on the sunward silhouette, silver on upper tips. Keep the ink in the shade. 建议
                half edge = smoothstep(0.42h, 0.94h, 1.0h - abs(dot(n, view)));
                half side = edge * smoothstep(0.0h, 0.62h, facing) * sun.shadowAttenuation;
                col = lerp(col, half3(0.888h, 0.491h, 0.178h), 0.22h * dusk * side);
                col = lerp(col, half3(0.170h, 0.324h, 0.657h), 0.15h * night * edge * capBand);
                half ink = dot(paint, half3(0.30h, 0.59h, 0.11h)) - (pine ? 0.25h : 0.36h);
                half stroke = ink * _TexMix * (1.0h - i.color.b) + (i.color.g - 0.5h) * 0.035h;
                // 12-12 (QT, precision round): Reserve headroom for the daylight grade and a night floor through the corner vignette. 建议
                col *= (1.0h + clamp(stroke, -0.16h + 0.06h * night, 0.11h)) * (1.0h - 0.14h * _LingmuWetness * (1.0h - night));
                return MixFog(col, i.fogTint.x);
            }

            // 12-12 (QS, review round 10): Read derivatives before the sightline clip. Solid cores stay opaque at every mip. 建议
            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                tex = i.color.b > 0.5h ? half4(0.5h, 0.5h, 0.5h, 1) : tex;
                half coverage = AlphaClip(tex.a, _Cutoff);
                ClipSight(i.positionCS.xy, i.coverage);
                // 12-12 (QT, precision round): Keep the weather material's old lighting only on planted bushes. 建议
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.shadowAt));
                float3 radial = (i.positionWS - i.crownWS.xyz) * abs(i.crownWS.w);
                if (_Bush < 0.5h) return half4(TreeLight(i, sun, radial, tex.rgb), coverage);

                half2 cell = frac(i.uv * 2.0) - 0.5h;
                half rim = max(1.0h - tex.a, smoothstep(0.035h, 0.125h, dot(cell, cell))) * (1.0h - i.color.a);
                float3 sphereN = SafeNormalize(float3(radial.x, radial.y * 1.3, radial.z));
                float3 n = SafeNormalize(lerp(normalize(i.normalWS), sphereN, lerp(0.75h, 0.95h, rim)));
                half ndl = dot(n, sun.direction) * 0.5h + 0.5h;
                half lit = smoothstep(0.5h - _Band, 0.5h + _Band, ndl * lerp(0.45h, 1.0h, sun.shadowAttenuation));
                half openness = lerp(i.color.r, saturate(length(radial)), lerp(0.5h, 1.0h, rim)) * 1.2h;
                half3 crown = lerp(_ShadeColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.5, lit));
                crown = lerp(crown, _LitColor.rgb, smoothstep(0.5, 1.0, lit));
                crown = lerp(_DeepColor.rgb, crown, saturate(openness));
                // 12-12 (QT, precision round): Preserve the bush paint variation after separating the tree ramp. 建议
                crown *= 1.0h + (i.color.g - 0.5h) * 0.05h;
                half under = smoothstep(0.05, 0.75, -n.y);
                crown = lerp(crown, crown * half3(0.70, 0.80, 0.88), under * _Underside * 1.4);
                crown *= 1 + _TreeVary * (half3(0.10, 0.04, -0.10) * i.fogTint.y + 0.10 * i.fogTint.z);
                // the painted clump's own strokes show through, keeping the crown's light and shade
                half lum = dot(tex.rgb, half3(0.3, 0.59, 0.11));
                // 12-08 (QK, GPT round 6 #3: "each clump has its own emphatic mint patch, little shared light across a tree"): the
                // strokes keep the same mean but about 60% of the old value swing, so the crown-wide light leads 建议
                // 12-08 (QM, GPT round 7 #2: "pale centres still repeat on individual clumps well into the shaded side"): on the
                // shaded side the strokes keep 40% of their swing, so the shaded lobes share one connected midtone 建议
                half swing = lerp(0.40h, 1.0h, smoothstep(0.30h, 0.80h, lit));
                // 12-12 (QR, review round 9): Keep the centre brushwork, lose the printed seam at overlaps. 建议
                half3 col = lerp(crown, crown * (1.0h + (lum * 0.42h - 0.20h) * swing), _TexMix * (1.0h - rim));
                col *= lerp(half3(1, 1, 1), sun.color, 0.25);
                // 12-12 (QT, precision round): The bush still receives its original ambient fill and foot shade. 建议
                col += SampleSH(n) * 0.07;
                half top = smoothstep(-0.65h, 0.75h, half(radial.y));
                col *= lerp(half3(0.78h, 0.82h, 0.87h), half3(1.07h, 1.04h, 1.04h), top);
                float height = (radial.y + 1.0) / max(i.crownWS.w, FLT_EPS);
                half contact = 1 - smoothstep(0.0h, 0.25h, half(height));
                col *= lerp(half3(1, 1, 1), half3(.70h, .73h, .86h), contact * contact * .55h);
                col = MixFog(col, i.fogTint.x);
                return half4(col, coverage);
            }
            ENDHLSL
        }

        UsePass "Lingmu/Leaves/ShadowCaster"

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R
            // 12-12 (QS, review round 10): Camera depth and colour cover the same MSAA samples.
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v);
                float3 centre; float3 ws = CardWorld(v, centre);
                o.positionCS = TransformWorldToHClip(ws); o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                // 12-12 (QS, review round 10): Cut against the rest position exactly as in the forward pass.
                o.color = v.color;
                float3 rest = TransformObjectToWorld(v.positionOS.xyz);
                o.coverage = SightCoverage(rest);
                return o;
            }
            // 12-12 (QS, review round 10): Match the visible edge and sightline in camera depth to avoid invisible occluders.
            half4 frag(Varyings i) : SV_Target
            {
                half alpha = max(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.color.b);
                half coverage = AlphaClip(alpha, _Cutoff);
                ClipSight(i.positionCS.xy, i.coverage);
                return half4(0, 0, 0, coverage);
            }
            ENDHLSL
        }
    }
}
