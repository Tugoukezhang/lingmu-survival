// 12-13 (QX, battle 2.0): Paint across the width of a real strip. Its hollow centre never touches fill rate.
Shader "Lingmu/Vfx/GaleFlow"
{
    Properties
    {
        _Grain ("Dry gouache", 2D) = "gray" {}
        _Clock ("Replay", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Grain);
            SAMPLER(sampler_Grain);
            CBUFFER_START(UnityPerMaterial)
                float _Clock;
            CBUFFER_END
            struct Vertex
            {
                float4 p : POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
                half4 mask : TEXCOORD1;
            };
            struct Varyings
            {
                float4 p : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
                half3 mode : TEXCOORD1;
            };

            // 12-13 (QX, battle 2.0): A zero or missing mask gives a plain annulus.
            Varyings Vert(Vertex v)
            {
                Varyings o;
                o.p = TransformObjectToHClip(v.p.xyz);
                o.uv = v.uv;
                o.tint = v.tint;
                o.mode = saturate(v.mask.xyz);
                return o;
            }

            // 12-13 (QX, battle 2.0): Scroll against travel. Dry gaps eat the edges first, leaving a fine creamy filament. 建议
            half4 Frag(Varyings i) : SV_Target
            {
                half trail = i.mode.x;
                float2 grainUV = float2(i.uv.x * (2.0 - trail) + _Clock * lerp(.24, .96, trail),
                                       i.uv.y * .19 + i.mode.z);
                half grain = saturate(SAMPLE_TEXTURE2D(_Grain, sampler_Grain, grainUV).r * 1.85h);
                half across = i.uv.y * 2.0h - 1.0h + .25h * (grain - .5h);
                half distanceToLine = abs(across);
                half aa = clamp(fwidth(across), .04h, .36h);
                half fine = 1.0h - smoothstep(.08h, .19h + aa, distanceToLine);
                half wing = 1.0h - smoothstep(.02h, .11h + aa, abs(distanceToLine - .66h));
                half skirt = 1.0h - smoothstep(.04h, .97h, distanceToLine);
                half density = grain + .54h * skirt - i.mode.y * .89h;
                half alpha = saturate(.76h * fine + .36h * skirt + trail * wing * grain * .82h);
                alpha *= smoothstep(.08h, .46h, density) * i.tint.a;
                half3 rgb = lerp(i.tint.rgb, half3(1.0h, .94h, .80h), fine * .58h);
                return half4(rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
