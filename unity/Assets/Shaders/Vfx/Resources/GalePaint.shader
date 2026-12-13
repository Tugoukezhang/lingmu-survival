// 12-13 (QX, battle 2.0): One premultiplied pass for painted fragments, Shuriken dust and velocity-aligned sparks.
Shader "Lingmu/Vfx/GalePaint"
{
    Properties
    {
        _MainTex ("Paint", 2D) = "white" {}
        _Mode ("Mesh / dust / streak", Float) = 0
        _GroundY ("Arena floor", Float) = 0
        _DepthFade ("Opaque depth available", Float) = 0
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _GroundY, _Mode, _DepthFade;
            CBUFFER_END
            struct Input
            {
                float4 pos : POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                float3 info : TEXCOORD1;
            };

            // 12-13 (QX, battle 2.0): Shuriken needs no second UV. Only our mesh writes a bounded core energy. 建议
            Varyings Vert(Input v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(world);
                o.info = float3(world.y - _GroundY, _Mode < .5 ? saturate(v.mask.x) : 0, -TransformWorldToView(world).z);
                o.uv = _Mode > 1.5 ? (float2(1,1) + saturate(v.uv)) * .25 : v.uv;
                o.tint = v.tint;
                return o;
            }

            // 12-13 (QX, battle 2.0): Feather feet even without a depth copy. Keep every non-core texel below bloom. 建议
            half4 Frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half alpha = saturate(tex.a * i.tint.a) * smoothstep(0, .16, i.info.x);
                UNITY_BRANCH if (_DepthFade > .5)
                {
                    float z = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos));
                    alpha *= saturate((LinearEyeDepth(z, _ZBufferParams) - i.info.z) * 7.0);
                }
                half3 color = saturate(tex.rgb * i.tint.rgb);
                half hot = saturate(i.info.y) * smoothstep(.56h, .94h, tex.a);
                color *= 1.0h + 23.0h * hot;
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
