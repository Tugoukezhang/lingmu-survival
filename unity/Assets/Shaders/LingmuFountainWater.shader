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

            // 12-13 (QV, review round 11): Use the same dusk clock as the pool without adding a light or another pass.
            half _LingmuLamplight, _LingmuWetness;
            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _HighlightColor;
                float _ScrollSpeed, _Wobble, _EndFade, _Strokes;
            CBUFFER_END

            // 12-13 (QV, review round 11): Only GaleArena supplies an occlusion coordinate. Never trust UV2 on a jet.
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
                // 12-13 (QV, review round 11): Small coherent swells keep the nozzle and arc feet planted. Preserve the wind ribbon motion. 建议
                float3 positionOS = v.positionOS.xyz;
                float y = positionOS.y;
                float2 sway = float2(sin(_Time.y * 3.1), cos(_Time.y * 2.7)) * (.006 * y * _Wobble);
                if (_Strokes < .5)
                {
                    float motion = saturate(y * 5.0);
                    positionOS.xz += sway * motion;
                    positionOS += v.normalOS * (.0025 * sin(y * 14.0 - _Time.y * 5.0) * _Wobble * motion);
                }
                else
                {
                    float wave = sin(y * 26.0 - _Time.y * 11.0);
                    float bulge = pow(saturate(sin(y * 7.0 - _Time.y * 6.5)), 6.0);
                    positionOS.xz += sway;
                    positionOS += v.normalOS * ((.006 * wave + .010 * bulge) * _Wobble);
                }
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // 12-13 (QV, review round 11): A missing channel can alias the primary UV and cut holes in the column. 建议
                o.uv = float3(v.uv, _Strokes >= .5 ? saturate(v.uv1.x) : 0.0);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _ScrollSpeed;
                float u = i.uv.x, v = i.uv.y;
                // 12-13 (QV, review round 11): Both tube faces blend. Give the centre a continuous luminous thread and feather the silhouette. 建议
                if (_Strokes < .5)
                {
                    half3 normal = SafeNormalize(i.normalWS);
                    half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                    half through = saturate(abs(dot(normal, view)));
                    half core = smoothstep(.16h, .96h, through);
                    float phase = v * 2.1 - t * .68 + dot(i.positionWS.xz, float2(.61, .38));
                    half glint = smoothstep(.35h, .49h, abs(frac(phase) - .5)) * core;
                    half pearl = .09h + .45h * core + .34h * glint;
                    half3 tint = lerp(_ShallowColor.rgb, _HighlightColor.rgb, pearl);
                    // 12-13 (QV, review round 11): Moonlight carries the column between highlights. Rain alone must not trigger the night lift. 建议
                    half rain = .34h * saturate(_LingmuWetness);
                    half night = saturate((_LingmuLamplight - rain) / (1.0h - rain));
                    Light key = GetMainLight();
                    half3 light = saturate(key.color * .50h + SampleSH(half3(0, 1, 0)) * .62h);
                    tint *= max(light, half3(.39h, .55h, .73h) * night);
                    half coverage = lerp(1.0h, .78h + .22h * smoothstep(0.0, .08, v), _EndFade);
                    half alpha = lerp(_ShallowColor.a, _HighlightColor.a, pearl) * (.105h + .22h * core + .11h * glint);
                    return half4(MixFog(tint, i.fog), saturate(alpha * coverage));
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
