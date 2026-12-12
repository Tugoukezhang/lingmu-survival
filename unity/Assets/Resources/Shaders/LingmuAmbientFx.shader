// 12-12 (QS, review round 10): One unlit pass for painted ambient cards. Only the first cell adds light, without a scene-colour read.
Shader "Lingmu/AmbientFx"
{
    Properties { [MainTexture] _BaseMap ("Ambient atlas", 2D) = "white" {} }
    SubShader
    {
        // 12-12 (QS, review round 10): Draw over the transparent pond, with props and characters still occluding the particles. 建议
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+1" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                half4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : TEXCOORD1;
            };

            // 12-12 (QS, review round 10): TownPhoto changes the camera just before rendering. Face that view, and fade close clouds before they fill the frame. 建议
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                float3 eye = TransformWorldToView(TransformObjectToWorld(v.positionOS));
                o.uv = v.uv.xy;
                bool cloud = v.uv.x > .75 && v.uv.y < .5;
                float nearFade = cloud ? smoothstep(3.5, 7.0, -eye.z) : smoothstep(.4, 1.1, -eye.z);
                // 12-12 (QS, review round 10): Soften petals near the lens or the central face. Collapse fully faded cards before rasterization. 建议
                if (v.uv.y < .5 && v.uv.x < .5)
                    nearFade *= smoothstep(2.1, 4.8, -eye.z) * smoothstep(.07, .17, length(eye.xy) / max(.01, -eye.z));
                half a = v.tint.a * nearFade * (1.0 - smoothstep(24.0, 35.0, -eye.z));
                eye.xy += v.uv.zw * saturate(a * 255.0);
                o.positionCS = mul(UNITY_MATRIX_P, float4(eye, 1));
                bool glow = v.uv.x < .25 && v.uv.y > .5;
                o.tint = half4(v.tint.rgb * a, glow ? 0.0h : a);
                return o;
            }

            // 12-12 (QS, review round 10): Premultiply the original straight-alpha brush once, preserving its feathered edges.
            half4 frag(Varyings i) : SV_Target
            {
                half4 brush = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                return half4(brush.rgb * brush.a, brush.a) * i.tint;
            }
            ENDHLSL
        }
    }
}
