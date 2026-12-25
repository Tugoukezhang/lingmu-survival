Shader "Lingmu/ExpeditionRing"
{
    Properties { _RingStyle ("Opacity, progress, mist", Vector) = (1,0,0,0) }
    SubShader
    {
        // 12-25 (Claude): dynamic batching bakes the matrix into the vertices; the ring then measured 1 m and its stitches came out five times too big.
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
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
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 style : TEXCOORD1; float radius : TEXCOORD2; };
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
                o.pos = TransformObjectToHClip(v.pos); o.uv = v.uv; o.radius = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20)); return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // 12-25 (Claude): sixteen wide airbrushed smears read as torn mist, not as a circle. Now it is sewn: round-ended stitches 5 cm wide
                // with a knot between them, in metres, whatever the radius; it creeps round slowly. 建议
                float r = i.uv.x, round = 6.2832 * i.radius, n = max(8, floor(round / .62)), pitch = round / n;
                float along = (frac(i.uv.y * n + _Time.y * .06) - .5) * pitch, off = (r - .5) * .08 * i.radius;
                float stitch = .026 - length(float2(max(0, abs(along) - .15), off)), knot = .024 - length(float2(pitch * .5 - abs(along), off));
                float d = max(stitch, knot), soft = max(fwidth(d), .004);
                half alpha = .86 * saturate(.5 + d / soft);
                half3 lilac = half3(.93, .88, 1.0);
                if (i.style.z > 0)
                {
                    // 建议：雾带同宽 8%，外缘保留半透明；内层由雾蓝 RGB(.56,.75,.94) 渐入丁香色。
                    const float width = .08;
                    float p = smoothstep(0, 1, i.style.y);
                    float rim = 1 - smoothstep(0, width * .5, abs(r - (1 - width * .5)));
                    float wave = 1 - smoothstep(0, width * 2, abs(r - lerp(1 - width, width, p)));
                    alpha = max(.5 * rim, wave * (1 - .5 * p));
                    lilac = lerp(half3(.56, .75, .94), half3(.78, .71, .94), r);
                }
                return half4(lilac, i.style.x * alpha);
            }
            ENDHLSL
        }
    }
}
