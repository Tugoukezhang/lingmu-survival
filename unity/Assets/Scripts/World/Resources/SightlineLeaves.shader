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
        float4 _LingmuOrbitEye;
        float4 _LingmuOrbitRay;  // unit direction and length, calculated once by the camera

        struct Attributes
        {
            float4 positionOS : POSITION;   // the card's centre
            float3 normalOS : NORMAL;       // the crown's normal at the card
            float2 uv : TEXCOORD0;          // atlas uv
            float2 corner : TEXCOORD1;      // the corner's offset from the centre, in metres (x right, y up)
            half4 color : COLOR;            // r: open (1, outside) .. deep (0, inside); g: per-card tint
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            half4 color : COLOR;
            float fog : TEXCOORD3;
            float coverage : TEXCOORD4;
            float3 shadowAt : TEXCOORD5;   // where the card asks the shadow map (its centre, nudged towards the sun)
        };

        // Thin only the leaf cards crossing the orbit camera's sightline. All overlapping cards share
        // the same screen-door pattern so several layers still leave the hero visible.
        float SightCoverage(float3 centre)
        {
            float3 otherView = _WorldSpaceCameraPos - _LingmuOrbitEye.xyz;
            if (_LingmuOrbitEye.w < 0.5 || unity_OrthoParams.w > 0.5 || dot(otherView, otherView) > 0.0025) return 1;
            float3 offset = centre - _LingmuOrbitEye.xyz;
            float along = dot(offset, _LingmuOrbitRay.xyz);
            float3 sideOffset = offset - _LingmuOrbitRay.xyz * along;
            float side = 1 - smoothstep(0.52 * 0.52, 1.12 * 1.12, dot(sideOffset, sideOffset));
            float depth = smoothstep(-0.45, 0.05, along) * (1 - smoothstep(_LingmuOrbitRay.w - 0.35, _LingmuOrbitRay.w + 0.18, along));
            return 1 - 0.65 * side * depth;
        }

        void ClipSight(float2 pixel, float coverage)
        {
            float threshold = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
            clip(coverage - threshold);
        }

        // the card centre swayed by the wind, then the corner opened in view space (camera or light)
        float3 CardWorld(Attributes v, out float3 centreWS)
        {
            centreWS = TransformObjectToWorld(v.positionOS.xyz);
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float h = saturate((centreWS.y - origin.y) / 4);
            float phase = centreWS.x * 0.61 + centreWS.z * 0.47;
            float t = _Time.y * _WindSpeed;
            float2 dir = float2(0.912, 0.41);
            if (dot(_LingmuWind.xy, _LingmuWind.xy) > 0.01) dir = normalize(_LingmuWind.xy);
            float gust = pow(sin(dot(centreWS.xz, dir) * 0.42 - _Time.y * 1.25) * 0.5 + 0.5, 3);
            centreWS.xz += (dir * (0.6 + 1.6 * gust) + float2(sin(t + phase), cos(t * 1.3 + phase)) * 0.5) * _Wind * h;
            float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
            float flutter = sin(t * 4.1 + phase * 3) * 0.05;
            return centreWS + right * (v.corner.x * (1 + flutter)) + up * v.corner.y;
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

            // 12-12 (QQ, GPT round 8 #2): Keep the sphere stream and its varying exclusive to lighting so depth and shadow interfaces stay unchanged.
            void vert(Attributes v, float4 crownOS : TEXCOORD2, out Varyings o, out float4 crownWS : TEXCOORD6)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                // 12-12 (QQ, GPT round 8 #2): Include the instance's fit scale in the up-radius. Carry its signed reciprocal to save a divide per pixel.
                float3 upRadiusWS = TransformObjectToWorldDir(float3(0, crownOS.w, 0), false);
                crownWS.xyz = TransformObjectToWorld(crownOS.xyz);
                crownWS.w = sign(crownOS.w) * rsqrt(max(dot(upRadiusWS, upRadiusWS), FLT_EPS));
                float3 centre; float3 ws = CardWorld(v, centre);
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);   // in the vertex stage: SV_POSITION.z in the fragment is depth, not clip z
                o.coverage = SightCoverage(TransformObjectToWorld(v.positionOS.xyz));
                // 11-29: a card faces the camera here but the sun in the shadow pass, so the two copies cross through its
                // middle and one half sat in its own shadow: a hard straight lit/shade split across many cards. The whole
                // card now takes one shadow value, read at its centre a little towards the sun (out of its own caster).
                o.shadowAt = centre + _MainLightPosition.xyz * 0.35;
            }

            // 12-12 (QQ, GPT round 8 #2): Keep the crown lighting centre separate from the swaying card's shadow lookup. Spare varying TEXCOORD6 建议
            half4 frag(Varyings i, float4 crownWS : TEXCOORD6) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                tex = i.color.b > 0.5 ? half4(0.5h, 0.5h, 0.5h, 1) : tex;   // a solid lobe (TreeCanopy) takes no picture
                // 12-12 (QR, review round 9): Widen coverage only on inner cards. Read derivatives before any sightline discard. 建议
                half innerCard = 1.0h - i.color.a;
                half edgeWidth = max(fwidth(tex.a) * (1.0h + innerCard), 1e-4h);
                half coverage = saturate((tex.a - _Cutoff) / edgeWidth + 0.5h);
                clip(tex.a - _Cutoff * 0.5);
                ClipSight(i.positionCS.xy, i.coverage);
                // 12-12 (QR, review round 9): Even without MSAA, let the shared crown light replace individual paint at the inner atlas rims. 建议
                half2 cell = frac(i.uv * 2.0) - 0.5h;
                half rim = innerCard * max(1.0h - tex.a, smoothstep(0.035h, 0.125h, dot(cell, cell)));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.shadowAt));
                // 12-12 (QQ, GPT round 8 #2): Evaluate the ramp at each opened billboard pixel so it spans cut edges. Keep more of the tier normal on pines.
                float3 cardN = normalize(i.normalWS);
                float3 radial = (i.positionWS - crownWS.xyz) * abs(crownWS.w);
                // 12-12 (QR, review round 9): The wider bush has a steeper top-to-base gradient. Trees keep their lift and pines their tier normals. 建议
                float up = _Bush > 0.5h ? radial.y * 1.3 : radial.y + 0.25;
                float3 sphereN = SafeNormalize(float3(radial.x, up, radial.z));
                half k = crownWS.w < 0 ? 0.35h : lerp(0.75h, 0.95h, rim);
                float3 n = normalize(lerp(cardN, sphereN, k));
                half ndl = dot(n, sun.direction) * 0.5 + 0.5;                 // wrapped: the shade side is not black
                half shadow = lerp(0.45, 1, sun.shadowAttenuation);
                half lit = smoothstep(0.5 - _Band, 0.5 + _Band, ndl * shadow);  // a soft band between sun and shade
                half3 crown = lerp(_ShadeColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.5, lit));
                crown = lerp(crown, _LitColor.rgb, smoothstep(0.5, 1.0, lit));
                // 12-12 (QQ, GPT round 8 #2): Soften card-to-card depth steps with the unbiased pixel radius while retaining the authored inner shade.
                half pixelOpen = saturate(length(radial));
                // 12-12 (QR, review round 9): Fade the card's own depth step toward the continuous pixel radius at its rim. 建议
                half openness = lerp(i.color.r, pixelOpen, lerp(0.5h, 1.0h, rim));
                crown = lerp(_DeepColor.rgb, crown, saturate(openness * 1.2));  // deep inside the crown is darker
                // 12-12 (QR, review round 9): Halve clump value jitter about unity, preserving the pine sprays and independent per-tree tint. 建议
                crown *= 1.0h + (i.color.g - 0.5h) * (crownWS.w < 0 ? 0.10h : 0.05h);
                half under = smoothstep(0.05, 0.75, -n.y);                       // the underside sinks into a cool shade
                crown = lerp(crown, crown * half3(0.70, 0.80, 0.88), under * _Underside * 1.4);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));         // every tree a touch different
                half t1 = frac(sin(dot(origin.xz, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
                half t2 = frac(sin(dot(origin.xz, float2(39.346, 11.135))) * 24634.6345) - 0.5;
                crown *= 1 + _TreeVary * (half3(0.10, 0.04, -0.10) * t1 + 0.10 * t2);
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
                col += SampleSH(n) * 0.07;   // 11-28 review: more sky light washed the crowns to a pale mint
                // 12-12 (QR, review round 9): Warm the mound top and shade its underside. The fitted sphere bottom is the planted pivot, even on raised islands. 建议
                if (_Bush > 0.5h)
                {
                    half top = smoothstep(-0.65h, 0.75h, half(radial.y));
                    col *= lerp(half3(0.78h, 0.82h, 0.87h), half3(1.07h, 1.04h, 1.04h), top);
                    // 12-12 (QR, review round 9): Match OutdoorSurface's cool contact tint and squared falloff over the shorter bush foot. 建议
                    float height = (radial.y + 1.0) / max(crownWS.w, FLT_EPS);
                    half contact = 1 - smoothstep(0.0h, 0.25h, half(height));
                    col *= lerp(half3(1, 1, 1), half3(.70h, .73h, .86h), contact * contact * .55h);
                }
                col = MixFog(col, i.fog);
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
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v);
                float3 centre; float3 ws = CardWorld(v, centre);
                o.positionCS = TransformWorldToHClip(ws); o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = 0; o.positionWS = ws; o.color = v.color; o.fog = 0;
                o.coverage = SightCoverage(TransformObjectToWorld(v.positionOS.xyz));
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(max(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a, i.color.b) - _Cutoff);
                ClipSight(i.positionCS.xy, i.coverage); return 0;
            }
            ENDHLSL
        }
    }
}
