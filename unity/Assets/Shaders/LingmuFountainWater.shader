// Translucent flowing water stream & fountain jet shader: scrolling foam streaks, Fresnel rim and sun specular
// highlights over soft semi-transparent aqua water so fountain jets read as moving water instead of solid wax.
Shader "Lingmu/FountainWater"
{
    Properties
    {
        _ShallowColor ("Water tint", Color) = (0.56, 0.88, 0.96, 0.56)
        _HighlightColor ("Foam / Specular", Color) = (0.96, 0.99, 1.0, 0.90)
        _ScrollSpeed ("Flow speed", Float) = 1.65
        _Wobble ("Wobble", Float) = 1
        // 12-06: 1 = fade in and out along v (jets, arcs); 0 = no end fade (GaleArena's wind ribbon tiles v round its ring,
        // and with the fade only the first quarter of the ring ever showed, a lone white sweep on one side)
        _EndFade ("Fade the ends along v", Float) = 1
        // 12-08 (QP): 1 = a few tapered brush strokes along v with one or two soft bands across (GaleArena's wind ribbon)
        _Strokes ("Brush strokes along v", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FountainWater"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _HighlightColor;
                float _ScrollSpeed, _Wobble, _EndFade, _Strokes;
            CBUFFER_END

            // 12-08 (QO): uv1.x hides the surface (the battle's wind ribbon behind edge stones); meshes without uv1 read 0, all shown
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                // 12-06 (质感大修 2, owner: 喷泉 固定的蓝色水柱一下就穿帮)
                float3 positionOS = v.positionOS.xyz;
                float wave = sin(positionOS.y * 26.0 - _Time.y * 11.0);
                float bulge = pow(saturate(sin(positionOS.y * 7.0 - _Time.y * 6.5)), 6.0);
                positionOS.xz += float2(sin(_Time.y * 3.1), cos(_Time.y * 2.7)) * (0.006 * positionOS.y * _Wobble);
                // 12-12 (QS, review round 10): Keep the jet foot on its emitter and the narrow tubes open. 建议
                float motion = lerp(0.55 * saturate(positionOS.y * 5.0), 1.0, saturate(_Strokes));
                positionOS += v.normalOS * ((0.006 * wave + 0.010 * bulge) * _Wobble * motion);
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = float3(v.uv, v.uv1.x);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _ScrollSpeed;
                float u = i.uv.x, v = i.uv.y;
                // 12-12 (QS, review round 10): Let soft bands travel down the tubes all the way to the pool.
                // Preserve the separate wind brush below, including its occlusion and taper. 建议
                if (_Strokes < 0.5)
                {
                    half3 normal = SafeNormalize(i.normalWS);
                    half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                    Light key = GetMainLight();
                    half rim = 1.0h - saturate(abs(dot(normal, view)));
                    half facing = saturate(dot(normal, key.direction) * 0.5h + 0.5h);
                    float phase = v * 3.2 - t * 0.84 + dot(i.positionWS.xz, float2(0.61, 0.38)) + sin(u * 6.283185) * 0.042;
                    half band = smoothstep(0.26, 0.44, abs(frac(phase) - 0.5));
                    half tip = smoothstep(0.84, 0.98, v);
                    half pearl = saturate(0.06h + rim * 0.18h + band * (0.50h + facing * 0.26h) + tip * 0.45h);
                    half3 tint = lerp(_ShallowColor.rgb, _HighlightColor.rgb, pearl);
                    tint *= saturate(key.color * 0.50h + SampleSH(half3(0, 1, 0)) * 0.62h);
                    half coverage = lerp(1.0h, 0.55h + 0.45h * smoothstep(0.0, 0.08, v), _EndFade);
                    half alpha = lerp(_ShallowColor.a, _HighlightColor.a, pearl) * (0.27h + 0.24h * rim + band * 0.26h + tip * 0.12h);
                    return half4(MixFog(tint, i.fog), alpha * coverage * (1.0h - saturate(i.uv.z)));
                }

                // 12-08 (QP, GPT round 8 #7: "the parallel white arcs read as track lanes rather than wind; one tapered
                // brushstroke per span"): with _Strokes the streaks run one or two bands across instead of ten 建议
                float lanes = lerp(1.0, 0.2, saturate(_Strokes));
                float s1 = Noise(float2(u * 10.0 * lanes, v * 5.0 - t * 1.4));
                float s2 = Noise(float2(u * 20.0 * lanes + 3.1, v * 9.0 - t * 2.2));
                float streak = smoothstep(0.35, 0.75, s1 * 0.65 + s2 * 0.45);
                half3 n = normalize(i.normalWS);
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                half3 halfVec = normalize(sun.direction + viewDir);
                half spec = pow(saturate(abs(dot(n, halfVec))), 28.0) * 0.75;
                half fres = pow(1.0 - saturate(abs(dot(n, viewDir))), 1.8);
                half3 col = lerp(_ShallowColor.rgb, _HighlightColor.rgb, saturate(streak * 0.8 + fres * 0.5 + spec));
                float endFade = lerp(1.0, smoothstep(0.0, 0.12, v) * smoothstep(1.0, 0.82, v), _EndFade);
                // QP: each stroke swells and tapers along the ring (a slow drift) and narrows across to a point at its ends
                float brush = lerp(1.0, smoothstep(0.25, 0.62, Noise(float2(7.3, v * 2.2 - t * 0.04))), saturate(_Strokes));
                float halfW = 0.5 * max(brush, 0.001);
                float sideFade = sin(saturate((u - 0.5) / (2.0 * halfW) + 0.5) * 3.14159265) * smoothstep(0.0, 0.3, brush);
                half a = saturate(_ShallowColor.a * 0.70 + streak * 0.25 + fres * 0.22 + spec * 0.25) * endFade * (0.45 + 0.55 * sideFade) * lerp(1.0, sideFade, saturate(_Strokes)) * (1.0 - saturate(i.uv.z));
                return half4(MixFog(col, i.fog), a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
