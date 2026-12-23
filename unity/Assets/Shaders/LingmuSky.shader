// Studio Ghibli (*Castle in the Sky* / *Kiki's Delivery Service*) luminous summer sky shader:
// Deep cobalt-cerulean overhead, vivid turquoise-azure mid-sky, warm creamy-apricot horizon glow, and soft cloud-sea melt below.
Shader "Lingmu/Sky"
{
    Properties
    {
        _Zenith ("Overhead", Color) = (0.12, 0.44, 0.86, 1)
        _MidSky ("Mid sky azure", Color) = (0.34, 0.70, 0.94, 1)
        _Horizon ("Horizon", Color) = (0.80, 0.92, 0.98, 1)
        _Below ("Below the horizon", Color) = (0.88, 0.93, 0.98, 1)
        _Warm ("Warm band at the horizon", Color) = (1.0, 0.94, 0.82, 1)
        _SunGlow ("Sun glow", Range(0, 2)) = 0.65
        _Tint ("Tint (0.5 = none)", Color) = (0.5, 0.5, 0.5, 0.5)
        _Exposure ("Exposure", Range(0, 8)) = 1
        // 12-13 (QW, owner feedback): Other scenes keep their authored lower sky. 建议
        [HideInInspector] _FogHorizon ("Match cloud sea", Float) = 0
        [HideInInspector] _Rotation ("Rotation", Float) = 0
        [HideInInspector] _MainTex ("unused", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _MidSky, _Horizon, _Below, _Warm, _Tint;
                // 12-13 (QW, owner feedback): Select the fog colour per sky material.
                half _SunGlow, _Exposure, _FogHorizon;
                float _Rotation;
            CBUFFER_END
            half4 _LingmuNightTone;   // w: how much of a night it is (GameSession.OutdoorLight)
            // 12-23 (Claude): the night was a flat navy. Small warm stars, a few of them with four points, all twinkling slowly. Cells on the
            // faces of a cube, so there is no pole; two layers.
            half3 Stars(float3 d)
            {
                float3 a = abs(d); float m = max(a.x, max(a.y, a.z));
                float2 f = m == a.x ? d.yz / d.x : m == a.y ? d.xz / d.y : d.xy / d.z;
                float face = m == a.x ? step(0, d.x) : m == a.y ? 2 + step(0, d.y) : 4 + step(0, d.z);
                half3 sum = 0;
                for (int k = 0; k < 2; k++)
                {
                    float2 p = f * (k ? 9.0 : 32.0), id = floor(p);
                    float3 h = frac(float3(id, face + 7 * k + 3) * float3(.1031, .1030, .0973)); h += dot(h, h.yxz + 33.33); h = frac((h.xxy + h.yxx) * h.zyx);
                    half here = step(k ? .66 : .70, h.z), big = frac(h.z * 57);
                    float2 q = p - id - .5 - (h.xy - .5) * .62; float r = length(q);
                    half spark = smoothstep(k ? .030 : .034 + .030 * big, k ? .010 : .012, r);
                    if (k) { half ray = saturate(1 - abs(q.x) * abs(q.y) * 5200) * saturate(1 - r / .105); spark = max(spark, ray * ray); }
                    half beat = .70h + .30h * sin(_Time.y * (.9 + 1.7 * h.x) + h.y * 40);
                    sum += here * spark * beat * lerp(half3(1, .78, .40), half3(.78, .88, 1), step(.74, frac(h.z * 91)));
                }
                return sum;
            }
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.dir = v.positionOS.xyz; return o; }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                float u = saturate(y);
                // 12-07 (QI, "the whole picture is grey", Antigravity two rounds): the play camera only sees the lowest ~8 degrees
                // of sky, where the old 0.26 ramp was still 80% pale horizon: (195,209,211), saturation .08 after the neutral
                // tonemap. Reach the azure sooner; the horizon line itself (the cloud-sea seam, the fog colour) is unchanged. 建议
                half3 sky = lerp(_Horizon.rgb, _MidSky.rgb, smoothstep(0.0, 0.15, u));
                sky = lerp(sky, _Zenith.rgb, pow(saturate((u - 0.14) / 0.86), 0.72));
                // 12-12 (QT, precision round): Keep the warm band and sun above the fog-coloured seam, including low dusk angles. 建议
                sky = lerp(sky, _Warm.rgb, exp(-u * 16.0) * 0.34);
                Light sun = GetMainLight();
                float s = saturate(dot(d, sun.direction));
                sky += sun.color * (pow(s, 520) * 2.2 + pow(s, 36) * 0.38 + pow(s, 5) * 0.14) * _SunGlow;
                // 12-05 (R4): a 0.5 grey colour property reaches the shader in linear space as 0.214, so the old "* 2"
                // drew the whole sky at 43%: grey instead of blue, and darker than the fogged cloud sea right under it
                // (the straight seam both reviews saw). Unity's own skyboxes double it with unity_ColorSpaceDouble.
                UNITY_BRANCH if (_LingmuNightTone.w > .02h) sky += Stars(d) * (_LingmuNightTone.w * smoothstep(.012, .09, u));
                #ifdef UNITY_COLORSPACE_GAMMA
                    half3 tint = _Tint.rgb * 2.0;
                #else
                    half3 tint = _Tint.rgb * 4.5947938;
                #endif
                // 12-13 (QW, owner feedback): Meet the fogged plane after exposure, using the same horizon ramp in every colour space. 建议
                tint *= _Exposure;
                half3 below = lerp(_Below.rgb * tint, unity_FogColor.rgb, _FogHorizon);
                sky = lerp(below, sky * tint, smoothstep(0.0, 0.035, u));
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
