// A second pass over a sculpted prop that makes its "solid" water or fire move (owner 11-28: "喷泉和火焰现在看起来都是不动的").
// The Tripo fountain and campfire carry their water jet and flames as painted, static geometry. World/FxEmitter adds this as
// an extra material on the prop's renderers: it reads the prop's own texture, finds the water texels (blue / cyan) or the
// flame texels (saturated orange / yellow) by colour, and adds light on top of only those - streaks that run down the jets
// with a slow shimmer on the water, licking bands that climb the flames with a flicker. Stone, wood and logs get nothing.
Shader "Lingmu/FlowOverlay"
{
    Properties
    {
        _BaseMap ("The prop's texture", 2D) = "white" {}
        _Mode ("0 = water, 1 = fire", Float) = 0
        _Strength ("Strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Flow"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _Mode, _Strength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half hi = max(c.r, max(c.g, c.b)), lo = min(c.r, min(c.g, c.b));
                half sat = (hi - lo) / max(hi, 1e-3);
                float t = _Time.y; float3 p = i.positionWS;
                if (_Mode < 0.5)
                {
                    // water: clearly blue or cyan and not dark
                    half mask = saturate((c.b - c.r - 0.08) * 6) * saturate((c.g - c.r) * 4 + 0.3) * saturate((hi - 0.35) * 4);
                    float a = Noise(float2(p.x * 9 + p.z * 7, p.y * 5 + t * 3.2));
                    float b = Noise(float2(p.x * 23 - p.z * 17, p.y * 11 + t * 5.5));
                    float streak = pow(saturate(a * 0.65 + b * 0.5 - 0.42), 2) * 3.2;
                    float shimmer = Noise(p.xz * 6 + t * 0.7) * 0.22;
                    return half4((streak + shimmer) * mask * _Strength * half3(0.9, 0.97, 1), 1);
                }
                // fire: saturated warm colours that are bright (logs and stones are darker and greyer)
                half fire = saturate((c.r - c.b - 0.3) * 4) * saturate((sat - 0.45) * 4) * saturate((hi - 0.5) * 4);
                float f1 = Noise(float2(p.x * 6 + p.z * 5, p.y * 4 - t * 4.5));
                float f2 = Noise(float2(p.x * 13, p.y * 9 - t * 7.3));
                float flick = 0.6 + 0.4 * sin(t * 9.1 + p.y * 7) * Noise(float2(t * 3, p.y));
                float glow = saturate(f1 * 0.7 + f2 * 0.5 - 0.25) * flick;
                return half4(glow * fire * _Strength * c * 1.4, 1);
            }
            ENDHLSL
        }
    }
}
