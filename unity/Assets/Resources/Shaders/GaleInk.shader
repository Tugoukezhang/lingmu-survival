// 12-12 (QS, review round 10): Fade battle ink against the level island without a camera depth copy. 建议
Shader "Lingmu/GaleInk"
{
    Properties
    {
        _BaseMap ("Brushes", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _GroundY ("Turf height", Float) = 0
        _FlashEnd ("Contact end", Float) = 0
        _Lamp ("Lantern", Vector) = (0,0,0,0)
        _Beam ("Direction, reach, slope", Vector) = (0,0,1,0)
        _Gold ("Lantern gold", Color) = (1,.82,.51,1)
        _Rose ("Heart", Color) = (1,.65,.69,1)
        _Cream ("Dust", Color) = (1,.945,.81,1)
        _Umber ("Guide edge", Color) = (.49,.30,.18,1)
    }
    SubShader
    {
        // 12-12 (QS, review round 10): Keep ordinary occlusion and a single transparent pass for each existing batch. 建议
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ GALE_GLOW GALE_VEIL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 12-12 (QS, review round 10): Preserve the existing property blocks for pulses, contact and wreath breakup. 建议
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Gold, _Rose, _Cream, _Umber;
                float4 _Lamp, _Beam;
                float _GroundY, _FlashEnd;
            CBUFFER_END

            struct Input
            {
                float3 pos : POSITION;
                float2 uv : TEXCOORD0;
                #if !defined(GALE_GLOW)
                    half4 color : COLOR;
                    #if !defined(GALE_VEIL)
                        half4 masks : TEXCOORD1;
                    #endif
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
                #elif !defined(GALE_GLOW)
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
                #elif defined(GALE_GLOW)
                    o.uv = (float2(1,3) + .032 + .936 * v.uv) / float2(8,4);
                    o.tint.a *= smoothstep(0, .10, _FlashEnd - _Time.y);
                #else
                    o.uv = v.uv;
                    o.tint *= v.color;
                    air = v.masks.r;
                    guard = max(air, v.masks.a);
                    o.masks = v.masks.gba;
                #endif
                float3 world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(world);
                o.card.xy = (frac(o.uv * float2(8,4)) - .5) * guard;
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
                #elif !defined(GALE_GLOW)
                    // 12-12 (QS, review round 10): Retain the painted highlights but lift muddy edges and give the cream seed a warm outline. 建议
                    if (i.masks.x > .5)
                    {
                        rgb = max(rgb, _Rose.rgb);
                        tex.a = smoothstep(0, .86, tex.a);
                    }
                    if (i.masks.y > .5)
                        rgb = lerp(_Cream.rgb, half3(1,1,1), saturate((tex.b - .8) * 5));
                    if (i.masks.z > .5)
                        rgb = lerp(_Umber.rgb, rgb, smoothstep(.15, .69, tex.r));
                #endif
                return half4(rgb, saturate(tex.a * i.tint.a) * fade);
            }
            ENDHLSL
        }
    }
}
