Shader "Lingmu/ExpeditionRing"
{
    Properties { _RingStyle ("Opacity, progress, mist", Vector) = (1,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            UNITY_INSTANCING_BUFFER_START(Ring)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RingStyle)
            UNITY_INSTANCING_BUFFER_END(Ring)
            struct Input { float3 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 style : TEXCOORD1; };
            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o; o.style = UNITY_ACCESS_INSTANCED_PROP(Ring, _RingStyle).xyz;
                // The mist's inner row reaches the centre. The outer row stays at the rule radius.
                if (o.style.z > 0) v.pos *= v.uv.x;
                // 12-13 (QW, owner feedback): Fade stray dashes with their offscreen owner. Keep the mist warning and notice radius intact. 建议
                else
                {
                    float4 centre = TransformObjectToHClip(float3(0, 0, 0));
                    float edge = max(abs(centre.x), abs(centre.y)) / max(centre.w, .001);
                    o.style.x *= 1.0h - smoothstep(.92, 1.28, edge);
                }
                o.pos = TransformObjectToHClip(v.pos); o.uv = v.uv; return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // 建议：16 道虚线，端部在 25%–75% 间渐变；丁香色 RGB(.78,.71,.94)。
                float r = i.uv.x;
                float band = 1 - abs(2 * r - 1);
                float dash = abs(frac(i.uv.y * 16) * 2 - 1);
                half alpha = smoothstep(0, 1, band) * smoothstep(.25, .75, dash);
                half3 lilac = half3(.78, .71, .94);
                if (i.style.z > 0)
                {
                    // 建议：雾带同宽 8%，外缘保留半透明；内层由雾蓝 RGB(.56,.75,.94) 渐入丁香色。
                    const float width = .08;
                    float p = smoothstep(0, 1, i.style.y);
                    float rim = 1 - smoothstep(0, width * .5, abs(r - (1 - width * .5)));
                    float wave = 1 - smoothstep(0, width * 2, abs(r - lerp(1 - width, width, p)));
                    alpha = max(.5 * rim, wave * (1 - .5 * p));
                    lilac = lerp(half3(.56, .75, .94), lilac, r);
                }
                return half4(lilac, i.style.x * alpha);
            }
            ENDHLSL
        }
    }
}
