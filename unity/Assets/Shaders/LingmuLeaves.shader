// Ghibli-style tree crowns (owner 11-28: "树木叶子一看就穿帮… 要真的像吉卜力效果的那些树木"; World/TreeCanopy.cs).
// The crown is many painted leaf-clump cards (a 2×2 atlas, alpha cut). Each card is a billboard: the mesh stores the card's
// centre and the shader opens the corners towards the camera (towards the sun in the shadow pass), so a card is never seen edge-on.
// 12-12 (QS, review round 10): Open broadleaf lobes share a curved gradient across their cores and painted rims.
// The cards sway with the island's wind (the same broad gusts as the grass, World/WindField).
Shader "Lingmu/Leaves"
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
        // 12-07 (GPT review "cardboard tree crowns: the same two-tone scallops repeat across the orchard"): the underside
        // of the crown falls into a cool shade, the sun/shade band is wider, and every tree is a touch different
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
            half _Cutoff, _TexMix, _Underside, _Band, _TreeVary;
            half4 _LitColor, _MidColor, _ShadeColor, _DeepColor;
            float4 _LingmuBeacon;
            float _Wind, _WindSpeed;
            // 12-12 (QR, review round 9): Match both leaf passes, including the shared shadow caster.
            half _Bush;
        CBUFFER_END
        float4 _LingmuWind;
        float _LingmuFocusDist;   // camera → hero distance (Player/OrbitCamera), 0 when unknown

        struct Attributes
        {
            float4 positionOS : POSITION;   // the card's centre
            // 12-13 (QU, review round 10): Baked lobe normal, with the broadleaf offset length retained for the other camera material.
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;          // atlas uv
            float2 corner : TEXCOORD1;      // the corner's offset from the centre, in metres (x right, y up)
            // 12-12 (QS, review round 10): All passes need the same signed crown radius for the card scale and wind.
            float4 crownOS : TEXCOORD2;
            // 12-13 (QU, review round 10): Offset/openness, baked tree AO or bush pigment, solid core, wind.
            half4 color : COLOR;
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
            float cut : TEXCOORD4;   // < 0: this whole card is dissolved (see CardCut)
            float3 shadowAt : TEXCOORD5;   // where the card asks the shadow map (its centre, nudged towards the sun)
        };

        // 11-29 review (M-04): the per-pixel dither that kept the hero visible under a crown read as a coarse checkerboard,
        // and a crown right in front of the lens could cover the joystick. Now whole cards drop out instead: each card gets
        // a random number from its centre, and it is cut when that number falls under the fade there, so a crown thins
        // leaf by leaf (cleanly) where it would hide the hero, and leaves within a few metres of the lens go the same way.
        // Only while the gameplay camera says how far the hero is (_LingmuFocusDist > 0); other cameras see full crowns.
        // 12-07: a solid lobe inside a clump (colour b = 1, see TreeCanopy) has no single centre, so it takes one fixed draw
        // and goes before most cards: it never shows as a dark solid where the leaves around it are thinning out.
        float CardCut(float3 centreWS, half lobe)
        {
            if (_LingmuFocusDist <= 0.1) return 1;
            float dist = distance(centreWS, _WorldSpaceCameraPos);
            float4 ccs = TransformWorldToHClip(centreWS);
            float aim = 0;
            if (ccs.w > 0.01)
            {
                float2 suv = ccs.xy / ccs.w * 0.5;
                aim = 1 - smoothstep(0.12, 0.27, length(suv * float2(_ScreenParams.x / _ScreenParams.y, 1)));
            }
            float before = saturate((_LingmuFocusDist - 0.4 - dist) / 1.2);
            float nearLens = 1 - smoothstep(2.5, 5.5, dist);
            float fade = max(aim * before, nearLens);
            float h = lobe > 0.5 ? 0.3 : frac(sin(dot(centreWS, float3(12.9898, 78.233, 37.719))) * 43758.5453);
            return h - fade * 1.05;
        }

        // 12-12 (QT, precision round): Use the same deformed position for colour, depth and shadow.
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
                // 12-12 (QT, precision round): Only the outer sprays receive wind. Keep cores and tucked cards fixed in every pass. 建议
                float gale = saturate(_LingmuWind.w - 1.0);
                float wave = sin(dot(origin.xz, dir) * 0.42 - t * (1.0 + gale));
                centreWS.xz += dir * (v.color.a * lerp(_Wind, 0.09, gale) * wave);
                // 12-12 (QT, precision round): Keep the outer scallops in the same size range across fitted models. 建议
                if (v.crownOS.w > 0)
                {
                    float fit = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                    corner *= clamp(fit * 0.38, 1.0, 1.14);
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
            // 12-13 (QU, review round 10): QU-L publishes the night canopy reduction in Z, neutral when unset.
            half4 _LingmuLightShape;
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
                // 12-13 (QU, review round 10): The corners already have their own normals. Billboard rotation must not turn the lobe's light.
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color;
                o.fogTint.x = ComputeFogFactor(o.positionCS.z);
                // 12-12 (QT, precision round): Reuse the two tint lanes for tree lighting. Bushes keep their instance hash. 建议
                if (_Bush < 0.5h)
                {
                    o.fogTint.yz = CrownTime();
                    // CardWorld has consumed the tree offset. Reuse red for one wash per trunk.
                    float2 trunk = TransformObjectToWorld(float3(0, 0, 0)).xz;
                    o.color.r = 0.5h + 0.5h * sin(dot(trunk, float2(1.387, 2.027)));
                }
                else
                {
                    float2 root = TransformObjectToWorld(float3(0, 0, 0)).xz;
                    o.fogTint.yz = frac(sin(float2(dot(root, float2(12.9898, 78.233)), dot(root, float2(39.346, 11.135)))) *
                                   float2(43758.5453, 24634.6345)) - 0.5;
                }
                o.shadowAt = centre + _MainLightPosition.xyz * 0.35;
                o.cut = CardCut(rest, v.color.b);
                return o;
            }

            // 12-13 (QU, review round 10): Use the same three paint values at every distance. Local normals replace both camera-facing volume fits. 建议
            half3 TreeLight(Varyings i, Light sun, float3 radial, half3 paint)
            {
                bool pine = i.crownWS.w < 0;
                half3 view = UNITY_MATRIX_V[2].xyz;
                half3 n = SafeNormalize(i.normalWS);
                half facing = dot(n, sun.direction);
                half ao = i.color.g;
                // 12-13 (QU, review round 10): Keep the cool skirt under each dome. Let tier height separate distant pine skirts through the mips. 建议
                half key = (pine ? 0.62h : 0.36h) * half(radial.y) + 0.20h * n.y + 0.14h * facing;
                key -= 0.16h * (1.0h - ao) + 0.06h * (1.0h - sun.shadowAttenuation);
                // Bend the light boundary along painted leaf veins. Leave cores and moonlit crowns smooth.
                half dusk = i.fogTint.y, night = i.fogTint.z;
                half day = 1.0h - dusk - night;
                half dry = (day + 0.4h * dusk) * (1.0h - 0.5h * _LingmuWetness);
                half ink = dot(paint, half3(0.30h, 0.59h, 0.11h)) - (pine ? 0.25h : 0.36h);
                half stroke = ink * _TexMix * (1.0h - i.color.b);
                key += dry * clamp(0.68h * stroke, -0.095h, 0.085h);
                half bodyBand = smoothstep(-0.40h + 0.10h * dry, -0.035h - 0.06h * dry, key);
                half capBand = smoothstep(0.08h + 0.095h * dry, 0.46h - 0.10h * dry, key);

                // 12-13 (QV, review round 11): Cool grey-green under moonlight keeps the lowest leaf paint distinct from the sky. 建议
                half3 shade = day * half3(0.071h, 0.163h, 0.135h) + dusk * half3(0.060h, 0.121h, 0.116h) + night * half3(0.045h, 0.087h, 0.103h);
                half3 mid = day * half3(0.146h, 0.377h, 0.112h) + dusk * half3(0.141h, 0.224h, 0.103h) + night * half3(0.069h, 0.145h, 0.178h);
                half3 top = day * half3(0.378h, 0.660h, 0.117h) + dusk * half3(0.324h, 0.346h, 0.073h) + night * half3(0.115h, 0.237h, 0.359h);
                half3 col = lerp(lerp(shade, mid, bodyBand), top, capBand);
                // Dry yellow-green tips break up the sun-facing plane without tinting the moonlit side.
                if (!pine)
                {
                    half tipLight = smoothstep(.015h, .32h, ink) * dry * sun.shadowAttenuation;
                    col += half3(.28h, .13h, .026h) * tipLight * (.25h + .75h * capBand);
                }
                half warmth = (2.0h * i.color.r - 1.0h) * _TreeVary * dry;
                col *= 1.0h + half3(0.32h, 0.115h, -0.15h) * warmth;
                // Leave the reflected sky on the lower tier and separate it from the sunlit cap.
                col *= lerp(half3(.61h, .73h, .92h), half3(1.06h, 1.045h, .94h),
                    saturate(.62h * bodyBand + .38h * capBand));
                if (pine) col *= lerp(half3(0.76h, 0.85h, 0.92h), half3(1, 1, 1), night);

                // 12-12 (QT, precision round): Honey on the sunward silhouette, silver on upper tips. Keep the ink in the shade. 建议
                half edge = smoothstep(0.42h, 0.94h, 1.0h - abs(dot(n, view)));
                half side = edge * smoothstep(0.0h, 0.62h, facing) * sun.shadowAttenuation;
                col = lerp(col, half3(0.888h, 0.491h, 0.178h), 0.22h * dusk * side);
                col = lerp(col, half3(0.170h, 0.324h, 0.657h), 0.15h * night * edge * capBand);
                half tip = smoothstep(0.55h, 0.76h, 0.75h * n.y + 0.25h * facing);
                // 12-13 (QV, review round 11): Wrap moonlight across the shaded lobe before brushwork, including when AO bottoms out. 建议
                ao = lerp(ao, 1.0h, night * (1.0h - bodyBand) * (0.55h + 0.12h * n.y + 0.30h * facing));
                col *= ao * (1.0h + 0.21h * tip * sun.shadowAttenuation * ao);
                col *= (1.0h + clamp(stroke, -0.16h + 0.06h * night, 0.11h)) * (1.0h - 0.14h * _LingmuWetness * (1.0h - night));
                // 12-13 (QV, review round 11): Keep full night dimming at the cap and half at midtone. The old night clamp erased ink below 0.80. 建议
                col *= 1.0h - _LingmuLightShape.z * (0.5h * (bodyBand + capBand));
                col = max(col, shade * 0.54h);
                half sweep = saturate(1.0 - abs(dot(i.positionWS.xz, _LingmuBeacon.xy) + _LingmuBeacon.z) * .11);
                col += half3(.13h, .074h, .024h) * (sweep * sweep * _LingmuBeacon.w * capBand);
                return MixFog(col, i.fogTint.x);
            }

            // 12-12 (QS, review round 10): Read derivatives before the sightline clip. Solid cores stay opaque at every mip. 建议
            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                tex = i.color.b > 0.5h ? half4(0.5h, 0.5h, 0.5h, 1) : tex;
                half coverage = AlphaClip(tex.a, _Cutoff);
                clip(i.cut);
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
                col *= lerp(half3(0.62h, 0.72h, 0.84h), half3(1.07h, 1.06h, .99h), top);
                float height = (radial.y + 1.0) / max(i.crownWS.w, FLT_EPS);
                half contact = 1 - smoothstep(0.0h, 0.25h, half(height));
                col *= lerp(half3(1, 1, 1), half3(.70h, .73h, .86h), contact * contact * .55h);
                col = MixFog(col, i.fogTint.x);
                return half4(col, coverage);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float3 _LightDirection;

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v);
                float3 centre; float3 ws = CardWorld(v, centre);   // UNITY_MATRIX_V is the light's here: the card faces the sun
                // 12-13 (QU, review round 10): Use the same outward lobe directions for shadow bias, without another crown fit.
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                ws = ApplyShadowBias(ws, n, _LightDirection);
                o.positionCS = TransformWorldToHClip(ws);
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                // 12-12 (QS, review round 10): Only atlas coordinates and the solid-core flag reach the shadow clip.
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { clip(max(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.color.b) - _Cutoff); return 0; }
            ENDHLSL
        }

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
                o.cut = CardCut(rest, v.color.b);
                return o;
            }
            // 12-12 (QS, review round 10): Match the visible edge and sightline in camera depth to avoid invisible occluders.
            half4 frag(Varyings i) : SV_Target
            {
                half alpha = max(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.color.b);
                half coverage = AlphaClip(alpha, _Cutoff);
                clip(i.cut);
                return half4(0, 0, 0, coverage);
            }
            ENDHLSL
        }
    }
}
