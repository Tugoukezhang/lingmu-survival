// 12-12 (QS, review round 10): Fade battle ink against the level island without a camera depth copy. 建议
Shader "Lingmu/GaleInk"
{
    Properties
    {
        _BaseMap ("Brushes", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _GroundY ("Turf height", Float) = 0
        // 12-12 (QT, precision round): The single-frame skin overlay uses additive blending at the original opaque depth. 建议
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
            // 12-12 (QT, precision round): Only the one-frame contact and the local lighthouse wash add light.
            Blend SrcAlpha [_DstBlend], One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest [_DepthTest]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            // 12-12 (QT, precision round): Keep the lamp texture-free and independent of the ink sheet.
            #pragma multi_compile_local _ GALE_STROKE GALE_FLASH GALE_VEIL GALE_LAMP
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
            // 12-12 (QT, precision round): Project each camera ray onto the beam axis for an analytic rounded cross-section. 建议
            #elif defined(GALE_LAMP)
            struct LampVaryings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half axial : TEXCOORD1;
            };
            LampVaryings vert(float3 pos : POSITION, float2 uv : TEXCOORD0)
            {
                LampVaryings o;
                float3 world = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(world);
                o.uv = uv;
                o.axial = dot(GetWorldSpaceNormalizeViewDir(world), _Beam.xyz);
                return o;
            }
            half4 frag(LampVaryings i) : SV_Target
            {
                // 12-12 (QT, precision round): pow(abs(N dot V), 1.8) squared form, zero at either rail and at the landing. 建议
                float d = saturate(i.uv.y);
                float side = saturate(abs(i.uv.x) / max(d, .0001));
                float facing2 = saturate((1 - i.axial * i.axial) * (1 - side * side));
                half feather = pow(facing2, .9) * (1 - smoothstep(.52, 1, side));
                half falloff = smoothstep(0, .06, d) * (1 - smoothstep(.22, 1, d));
                return half4(_Gold.rgb, .36h * _BaseColor.a * feather * falloff);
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
                    half core = v.color.r;
                    p.xy *= lerp(float2(.91,.89), float2(.93,1.38), core);
                    // 12-12 (QS, review round 10): Move just the rear centre outward by less than a fog radius to clear the wing. 建议
                    p.xy += float2(0,.12) + v.color.g * float2(.63,-.34);
                    o.uv = (lerp(float2(1,3), float2(4,0), core) + .032 + .936 * v.uv) / float2(8,4);
                    o.tint.a *= lerp(.37, 2.58, core);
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
                #if defined(GALE_STROKE)
                    o.card.xy = (frac(o.uv * 3) - .5) * .84;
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
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half edge = max(abs(i.card.x), abs(i.card.y));
                half fade = smoothstep(0, .22, i.card.z) * (1 - smoothstep(.365, .392, edge));
                half3 rgb = tex.rgb * i.tint.rgb;
                #if defined(GALE_VEIL)
                    // 12-12 (QS, review round 10): Only the finite, sloping light fan warms the near lip. Leave the remote spirals violet. 建议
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
                #else
                    // 12-12 (QT, precision round): Leave the borderless heart and wind feather at their painted colour.
                    if (i.masks.x > .5)
                    {
                        rgb = max(rgb, _Rose.rgb);
                        tex.a = smoothstep(0, .86, tex.a);
                    }
                    if (i.masks.y > .5)
                        rgb = lerp(_Cream.rgb, half3(1,1,1), saturate((tex.b - .8) * 5));
                    // 12-12 (QT, precision round): Fade the elliptical landing into the lawn before its atlas gutter. 建议
                    if (i.masks.z > .5)
                        fade *= 1 - smoothstep(.014, .124, dot(i.card.xy, i.card.xy));
                #endif
                return half4(rgb, saturate(tex.a * i.tint.a) * fade);
            }
            // 12-12 (QT, precision round): End the textured variants.
            #endif
            ENDHLSL
        }
    }
}
