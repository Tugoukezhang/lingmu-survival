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
            float _Wind, _WindSpeed;
            // 12-12 (QR, review round 9): Match both leaf passes, including the shared shadow caster.
            half _Bush;
        CBUFFER_END
        float4 _LingmuWind;
        float _LingmuFocusDist;   // camera → hero distance (Player/OrbitCamera), 0 when unknown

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

            // 12-12 (QS, review round 10): Keep the light volume in the rest pose as the tree sways, including instanced trees. 建议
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
                // 12-12 (QS, review round 10): Compute the per-tree variation where the instance ID is available. 建议
                float2 root = TransformObjectToWorld(float3(0, 0, 0)).xz;
                o.fogTint.yz = frac(sin(float2(dot(root, float2(12.9898, 78.233)), dot(root, float2(39.346, 11.135)))) *
                              float2(43758.5453, 24634.6345)) - 0.5;
                o.shadowAt = centre + _MainLightPosition.xyz * 0.35;
                o.cut = CardCut(rest, v.color.b);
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

            // 12-12 (QS, review round 10): Read derivatives before the sightline clip. Solid cores stay opaque at every mip. 建议
            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                tex = i.color.b > 0.5h ? half4(0.5h, 0.5h, 0.5h, 1) : tex;
                half coverage = AlphaClip(tex.a, _Cutoff);
                clip(i.cut);
                // 12-12 (QS, review round 10): Fade the painted seam on every card while keeping the brushwork near its centre. 建议
                half innerCard = 1.0h - i.color.a;
                half2 cell = frac(i.uv * 2.0) - 0.5h;
                half rim = max(1.0h - tex.a, smoothstep(0.035h, 0.125h, dot(cell, cell)));
                rim *= _Bush > 0.5h ? innerCard : lerp(0.65h, 1.0h, innerCard);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.shadowAt));
                float3 radial = (i.positionWS - i.crownWS.xyz) * abs(i.crownWS.w);
                float3 view = UNITY_MATRIX_V[2].xyz;
                float3 n;
                half lit, openness;
                half through = 0;
                if (_Bush > 0.5h)
                {
                    // 12-12 (QS, review round 10): Preserve the mound lighting and contact calibration of the beds.
                    float3 sphereN = SafeNormalize(float3(radial.x, radial.y * 1.3, radial.z));
                    n = SafeNormalize(lerp(normalize(i.normalWS), sphereN, lerp(0.75h, 0.95h, rim)));
                    half ndl = dot(n, sun.direction) * 0.5h + 0.5h;
                    lit = smoothstep(0.5h - _Band, 0.5h + _Band, ndl * lerp(0.45h, 1.0h, sun.shadowAttenuation));
                    openness = lerp(i.color.r, saturate(length(radial)), lerp(0.5h, 1.0h, rim)) * 1.2h;
                }
                else
                {
                    // 12-12 (QS, review round 10): Transfer the whole ellipsoid plus a softer local turn. Pines keep their tiers. 建议
                    float3 body = RoundedVolume(radial, view);
                    body.y = body.y * 1.35 + 0.055;
                    float3 lobe = i.crownWS.w < 0 ? i.normalWS : RoundedVolume(i.normalWS * 3.35, view);
                    n = SafeNormalize(body + lobe * (i.crownWS.w < 0 ? 0.32 : 0.60));
                    // 12-12 (QS, review round 10): A continuous side band separates sun and shade. Limit the shadow step between cards. 建议
                    half value = 0.415h + 0.235h * (dot(n, sun.direction) + clamp(body.y, -1.0, 1.0));
                    value += (i.crownWS.w < 0 ? 0.065h : 0.145h) * clamp(lobe.y, -1.0, 1.0);
                    value -= 0.07h * (1.0h - sun.shadowAttenuation);
                    lit = 0.5h * (saturate((value - 0.14h) / 0.32h) + saturate((value - 0.46h) / 0.43h));
                    openness = 0.73h + 0.27h * saturate(length(body));
                    // 12-12 (QS, review round 10): Backlight only the thin, sun-facing perimeter, never every alpha edge. 建议
                    half edge = saturate(1.0h - abs(dot(n, view)));
                    half back = saturate(-dot(view, sun.direction));
                    through = 0.045h * back * edge * edge * saturate(0.5h + dot(n, sun.direction)) * sun.shadowAttenuation;
                }
                half3 crown = lerp(_ShadeColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.5, lit));
                crown = lerp(crown, _LitColor.rgb, smoothstep(0.5, 1.0, lit));
                crown = lerp(_DeepColor.rgb, crown, saturate(openness));
                // 12-12 (QS, review round 10): Restrain the independent flecks and keep the cool underside and per-tree tint. 建议
                crown *= 1.0h + (i.color.g - 0.5h) * (_Bush > 0.5h ? 0.05h : 0.025h);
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
                // 12-12 (QS, review round 10): Let the sun tint the transmitted light, including at dusk. 建议
                col += SampleSH(n) * 0.07 + sun.color * half3(1.0h, 0.90h, 0.66h) * through;
                // 12-12 (QR, review round 9): Warm the mound top and shade its underside. The fitted sphere bottom is the planted pivot, even on raised islands. 建议
                if (_Bush > 0.5h)
                {
                    half top = smoothstep(-0.65h, 0.75h, half(radial.y));
                    col *= lerp(half3(0.78h, 0.82h, 0.87h), half3(1.07h, 1.04h, 1.04h), top);
                    // 12-12 (QR, review round 9): Match OutdoorSurface's cool contact tint and squared falloff over the shorter bush foot. 建议
                    // 12-12 (QS, review round 10): Use the packed reciprocal radius for foot height.
                    float height = (radial.y + 1.0) / max(i.crownWS.w, FLT_EPS);
                    half contact = 1 - smoothstep(0.0h, 0.25h, half(height));
                    col *= lerp(half3(1, 1, 1), half3(.70h, .73h, .86h), contact * contact * .55h);
                }
                // 12-12 (QS, review round 10): Read the fog component of the packed varying.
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
                // 12-12 (QS, review round 10): Broadleaf NORMAL is a displacement. Bias casters with the whole crown normal instead.
                float3 n = _Bush < 0.5h && v.crownOS.w > 0
                    ? SafeNormalize(TransformObjectToWorldDir(v.positionOS.xyz - v.crownOS.xyz, false))
                    : TransformObjectToWorldNormal(v.normalOS);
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
