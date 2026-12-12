// High thin cloud streaks drifting round the sky behind the painted cumulus (World/Backdrop builds the band: an open
// cylinder far outside every cloud card). 11-28 owner: the sky looked "一块一块的，没有那种自然风吹感" — separate cut-out clouds
// with nothing tying them together and no sense of wind. These streaks are stretched along the drift, come in loose groups
// with clear sky between, and drift faster than the cumulus, so the whole sky reads as moving air.
// Painted, not airbrushed: the density is cut into two soft-edged value steps (a thin veil and a brighter core) with a cooler
// underside, like the high wisps in a hand-painted background. Value noise is periodic round the band, so there is no seam.
// 12-12 (QT, precision round): Backdrop.Update supplies the tint before the camera capture.
Shader "Lingmu/SkyWisps"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ShadeColor ("Underside", Color) = (0.80, 0.86, 0.95, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.45
        _Drift ("Drift (noise units / s)", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _ShadeColor;
                half _Opacity;
                float _Drift;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o;
            }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            // value noise whose lattice repeats every `period` cells along x
            float vnoise(float2 p, float period)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float x0 = i.x - period * floor(i.x / period), x1 = x0 + 1 - period * floor((x0 + 1) / period);
                float a = hash(float2(x0, i.y)), b = hash(float2(x1, i.y));
                float c = hash(float2(x0, i.y + 1)), d = hash(float2(x1, i.y + 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            half4 frag(Varyings i) : SV_Target
            {
                const float P = 20;                       // noise cells round the band (octaves double it): ~100 m long x ~18 m tall,
                                                          // so the streaks stretch along the drift
                float t = _Time.y * _Drift;
                float2 q = float2(i.uv.x * P - t, i.uv.y * 8.0);
                float n = vnoise(q, P) * 0.55 + vnoise(q * float2(2, 2.6) + float2(0, 3.7), P * 2) * 0.3
                        + vnoise(q * float2(4, 6.0) + float2(0, 9.1), P * 4) * 0.15;
                float groups = smoothstep(0.38, 0.72, vnoise(float2(i.uv.x * 8 - t * 0.0625, 1.7), 8));
                float band = smoothstep(0.0, 0.3, i.uv.y) * smoothstep(1.0, 0.6, i.uv.y);
                float d = n * (0.55 + 0.45 * groups) * band + 0.12 * groups * band;
                half veil = smoothstep(0.44, 0.49, d), core = smoothstep(0.56, 0.61, d);
                half a = (veil * 0.5 + core * 0.5) * _Opacity;
                half3 col = lerp(_ShadeColor.rgb, half3(1, 1, 1), 0.6 + 0.4 * core) * _BaseColor.rgb;   // thin veil only faintly cool
                // 12-12 (QT, precision round): Pick up the same horizon as the cumulus in the thin veil. Keep painted cores intact. 建议
                col = lerp(col, unity_FogColor.rgb, 0.15h * (1.0h - core));
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
