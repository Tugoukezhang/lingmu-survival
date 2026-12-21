// 12-12 (QS, review round 10): Fade battle ink against the level island without a camera depth copy. 建议
Shader "Lingmu/GaleInk"
{
    Properties
    {
        _BaseMap ("Brushes", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _GroundY ("Turf height", Float) = 0
        // 12-13 (QV, review round 11): The two-frame white mix shares the opaque coat's depth without adding light. 建议
        [HideInInspector] _HitFlash ("Contact white", Range(0,.35)) = 0
        [HideInInspector] _DstBlend ("Ink destination", Float) = 10
        [HideInInspector] _DepthTest ("Ink depth", Float) = 4
        _Lamp ("Lantern", Vector) = (0,0,0,0)
        _Beam ("Direction, reach, slope", Vector) = (0,0,1,0)
        _Gold ("Lantern gold", Color) = (1,.82,.51,1)
        _Rose ("Heart", Color) = (1,.65,.69,1)
        _Cream ("Dust", Color) = (1,.945,.81,1)
    }
    SubShader
    {
        // 12-12 (QS, review round 10): Keep ordinary occlusion and a single transparent pass for each existing batch. 建议
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // 12-13 (QV, review round 11): Only the lighthouse fan uses additive blending.
            Blend SrcAlpha [_DstBlend], One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest [_DepthTest]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            // 12-12 (QT, precision round): Keep the lamp texture-free and independent of the ink sheet.
            // 12-13 (QW, owner feedback): Reuse this single ink pass for the mixed-size skill atlas.
            #pragma multi_compile_local _ GALE_STROKE GALE_FLASH GALE_VEIL GALE_LAMP GALE_SKILL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 12-12 (QS, review round 10): Preserve the existing property blocks for pulses, contact and wreath breakup. 建议
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                // 12-12 (QT, precision round): Retire the brown seed outline, retaining the cream and pink corrections.
                half4 _BaseColor, _Gold, _Rose, _Cream;
                float4 _Lamp, _Beam;
                // 12-12 (QT, precision round): One per-renderer pulse, independent of replay time. 建议
                float _GroundY, _HitFlash;
            CBUFFER_END

            // 12-12 (QT, precision round): Use the already skinned surface, without expanding or sampling the coat. 建议
            #if defined(GALE_FLASH)
            float4 vert(float3 pos : POSITION) : SV_POSITION
            {
                // 12-12 (QT, precision round): Match the coat vertex transform order for the equal-depth test.
                return TransformWorldToHClip(TransformObjectToWorld(pos));
            }
            half4 frag() : SV_Target
            {
                return half4(1, 1, 1, clamp(_HitFlash, 0.0, .35));
            }
            // 12-13 (QV, review round 11): Reuse the sector's apex and signed rails as one soft cone. The ground guide no longer draws.
            #elif defined(GALE_LAMP)
            struct LampVaryings
            {
                float4 pos : SV_POSITION;
                // 12-13 (QV, review round 11): Interpolate the remaining distance to the coat in world metres.
                float3 beam : TEXCOORD0;
            };
            // 12-13 (QV, review round 11): The arena supplies the lens, width and endpoint. Keep this pass independent of vertex colour and UV2. 建议
            LampVaryings vert(float3 pos : POSITION, float2 uv : TEXCOORD0)
            {
                LampVaryings o;
                float d = saturate(uv.y);
                float rail = clamp(uv.x, -d, d);
                float3 side = SafeNormalize(cross(_WorldSpaceCameraPos.xyz - _Lamp.xyz, _Beam.xyz));
                float3 world = _Lamp.xyz + d * _Beam.xyz + side * (_Lamp.w * rail);
                o.pos = TransformWorldToHClip(world);
                o.beam = float3(rail, d, _Beam.w - d * length(_Beam.xyz));
                return o;
            }
            // 12-13 (QV, review round 11): Cap added light, taper to one fifth over the last 1.5 m and dissolve the tip inside the silhouette. 建议
            half4 frag(LampVaryings i) : SV_Target
            {
                float d = i.beam.y;
                float side = abs(i.beam.x) / max(d, .0001);
                float feather = (1 - smoothstep(.10, 1.0, side)) * (1 - smoothstep(.90, 1.0, d));
                float coat = lerp(.20, 1.0, smoothstep(0.0, 1.5, i.beam.z));
                return half4(saturate(_Gold.rgb), .16 * saturate(_BaseColor.a) * feather * coat);
            }
            #else
            struct Input
            {
                float3 pos : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                #if !defined(GALE_VEIL)
                    half4 masks : TEXCOORD1;
                #endif
            };

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
                half3 card : TEXCOORD1;
                #if defined(GALE_VEIL)
                    float2 fromLamp : TEXCOORD2;
                // 12-12 (QT, precision round): Both paint batches supply the same packed mask channels.
                #else
                    half3 masks : TEXCOORD2;
                #endif
            };

            // 12-12 (QS, review round 10): Reuse the atlas haze and mist cells on the existing arena meshes. Only flying ink fades near the ground. 建议
            Varyings vert(Input v)
            {
                Varyings o;
                float3 p = v.pos;
                o.tint = _BaseColor;
                half air = 1;
                half guard = 1;
                #if defined(GALE_VEIL)
                    // 12-13 (QU, review round 10): Keep distinct breakable clouds at their real centres, with painted fog in place of stamped spirals. 建议
                    half core = v.color.r;
                    p.xy *= lerp(float2(.76,.67), float2(1.04,1.23), core);
                    p.xy += float2(0,.12) + v.color.g * float2(.63,-.34);
                    // Left half is a thin wisp, right half is the breakable core.
                    o.uv = float2((core + .012 + .976 * v.uv.x) * .5, .012 + .976 * v.uv.y);
                    o.tint.a *= lerp(.53, 1.42, core);
                // 12-12 (QT, precision round): The pooled flash now uses the same UV and tint stream as other marks.
                #else
                    o.uv = v.uv;
                    o.tint *= v.color;
                    air = v.masks.r;
                    guard = max(air, v.masks.a);
                    o.masks = v.masks.gba;
                #endif
                float3 world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(world);
                // 12-12 (QT, precision round): Mask mip bleed at the new cell boundary without trimming the brush hairs. 建议
                // 12-13 (QW, owner feedback): Feather only the clear gutter of each packed region at coarse mips. Keep the stroke continuous across joins. 建议
                #if defined(GALE_SKILL)
                    float2 px = saturate(float2(o.uv.x, 1.0 - o.uv.y)) * float2(1024, 512);
                    float2 cell = px.x < 768 ? px / 96.0 :
                        (px.y < 256 ? (px - float2(768, 0)) / float2(256, 42) : (px - float2(768, 256)) / 84.0);
                    o.card.xy = (frac(cell) - .5) * (px.x >= 768 && px.y < 256 ? float2(.81, 1.04) : float2(.90, .90));
                #elif defined(GALE_STROKE)
                    o.card.xy = (frac(o.uv * 3) - .5) * .84;
                    // 12-13 (QU, review round 10): Keep the unscrolled edge mask and move only the dash grain along its length. 建议
                    if (v.masks.b > .5h)
                        o.uv.x = (v.uv.x * 3 - 2) * 1.6 - frac(_Time.y * 2.4);
                #elif defined(GALE_VEIL)
                    o.card.xy = (v.uv - .5) * .81;
                #else
                    o.card.xy = (frac(o.uv * float2(8,4)) - .5) * guard;
                #endif
                o.card.z = lerp(1.0, world.y - _GroundY, air);
                #if defined(GALE_VEIL)
                    o.fromLamp = world.xz - _Lamp.xz;
                #endif
                return o;
            }

            // 12-12 (QS, review round 10): Feather the bottom 22 cm per pixel and suppress neighbouring cells in coarse mips. 建议
            half4 frag(Varyings i) : SV_Target
            {
                // 12-13 (QU, review round 10): Mirror within the painted centre of the gust tile so scrolling never samples a neighbour. 建议
                float2 uv = i.uv;
                #if defined(GALE_STROKE)
                    if (i.masks.y > .5h)
                        uv.x = (2.42 + .64 * abs(frac(uv.x) - .5)) / 3;
                #endif
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half edge = max(abs(i.card.x), abs(i.card.y));
                half fade = smoothstep(0, .22, i.card.z) * (1 - smoothstep(.365, .392, edge));
                half3 rgb = tex.rgb * i.tint.rgb;
                #if defined(GALE_VEIL)
                    // 12-13 (QU, review round 10): Lose the bottom of the wreaths in the same soft wash as the body fog. 建议
                    fade *= smoothstep(-.37h, -.13h, i.card.y);
                    float d = length(i.fromLamp);
                    float along = dot(i.fromLamp, _Beam.xy);
                    float side = abs(dot(i.fromLamp, float2(-_Beam.y, _Beam.x)));
                    float beamY = lerp(_Lamp.y - _GroundY, .055, saturate(d / _Beam.z));
                    half rim = 1 - smoothstep(-.12, .54, max(d - _Beam.z, side - along * _Beam.w));
                    rim *= 1 - smoothstep(.26, 1.46, abs(i.card.z - beamY));
                    rgb = lerp(rgb * half3(.86,.79,1), _Gold.rgb, rim);
                    tex.a *= 1 + rim * .72;
                // 12-12 (QT, precision round): Thin the broken ring along its painted grain as its vertex opacity falls. 建议
                #elif defined(GALE_STROKE)
                    half threshold = (1 - i.tint.a) * 1.20h;
                    half grain = tex.a * .36h + tex.b * .64h;
                    tex.a *= lerp(1.0h, smoothstep(threshold, threshold + .14h, grain), i.masks.x);
                    // 12-13 (QU, review round 10): A narrow ivory thread softens through warm pigment to clear at both rails. 建议
                    if (i.masks.y > .5h)
                    {
                        half across = abs(i.card.y);
                        half bright = 1 - smoothstep(.012h, .104h, across);
                        rgb = lerp(i.tint.rgb, _Cream.rgb, bright);
                        tex.a = (.45h + .35h * tex.a + .20h * bright) * (1 - smoothstep(.03h, .35h, across));
                    }
                #else
                    // 12-12 (QT, precision round): Leave the borderless heart and wind feather at their painted colour.
                    if (i.masks.x > .5)
                    {
                        rgb = max(rgb, _Rose.rgb);
                        tex.a = smoothstep(0, .86, tex.a);
                    }
                    if (i.masks.y > .5)
                        rgb = lerp(_Cream.rgb, half3(1,1,1), saturate((tex.b - .8) * 5));
                    // 12-13 (QU, review round 10): Feather the chest ellipse separately from the dissolving bottom of each shield bank. 建议
                    if (i.masks.z > .75h)
                        fade *= 1 - smoothstep(.014, .124, dot(i.card.xy, i.card.xy));
                    else if (i.masks.z > .25h)
                        fade *= smoothstep(-.30h, -.02h, i.card.y);
                #endif
                return half4(rgb, saturate(tex.a * i.tint.a) * fade);
            }
            // 12-12 (QT, precision round): End the textured variants.
            #endif
            ENDHLSL
        }
    }
}
