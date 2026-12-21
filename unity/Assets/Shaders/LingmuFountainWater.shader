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
            TEXTURE2D(_LingmuCaustics); SAMPLER(sampler_LingmuCaustics);
            float _LingmuBedReady;
            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _HighlightColor;
                float _ScrollSpeed, _Wobble, _EndFade, _Strokes;
            CBUFFER_END

            // 12-13 (QV, review round 11): Only GaleArena supplies an occlusion coordinate. Never trust UV2 on a jet.
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float3 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; };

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
                o.uv = float4(v.uv.xy, saturate(v.uv1.x), 0);
                if (_Strokes < .5)
                {
                    // Travel time advances slowly near the crest, then speeds up in projection on the way down.
                    float id = max(0, -v.uv.x);
                    float arc = saturate(id);
                    float progress = v.uv.y;
                    float age = v.uv.z > 0 || id > 0 ? v.uv.z : progress * .27;
                    float flow = _Time.y * (_ScrollSpeed / 1.65) - age;
                    float phase = id * 2.39996;
                    float pulse = .62 * sin(19.0 * flow + phase) + .38 * sin(33.1 * flow - phase * .73);
                    float span = 4 * progress * (1 - progress) * _Wobble;
                    // Width and lift travel down each strand. Keep the nozzle and landing points fixed.
                    float roll = 8.0 * flow + phase;
                    positionOS.xz += sway * saturate((y - .11) * 4) * 2.4;
                    positionOS.xz += span * float2(sin(roll), cos(roll * .83)) * lerp(.011, .024, arc);
                    positionOS.y += span * .028 * sin(roll * 1.17) * arc;
                    float thickness = lerp(.009, lerp(.003, .005, progress), arc);
                    positionOS += v.normalOS * (thickness * pulse * _Wobble);
                    o.uv = float4(id, progress, flow, pulse);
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
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _ScrollSpeed;
                float u = i.uv.x, v = i.uv.y;
                if (_Strokes < .5)
                {
                    half3 normal = SafeNormalize(i.normalWS);
                    half3 view = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                    half facing = saturate(abs(dot(normal, view)));
                    half core = smoothstep(.18h, .93h, facing);
                    half arc = saturate(u);
                    half pulse = i.uv.w;
                    // Reuse the basin's painted web as narrow sliding highlights, not a constant white wire.
                    float2 flowUV = float2(i.uv.z * .49 + u * .27, u * .381 + .14 * v + .06 * normal.x);
                    // Recover the fine painted filaments from the sRGB swatch at small screen sizes.
                    half glint = sqrt(SAMPLE_TEXTURE2D(_LingmuCaustics, sampler_LingmuCaustics, flowUV).r) * _LingmuBedReady;
                    half swell = smoothstep(-.55h, .82h, pulse);
                    // Tint the clear centre with the basin colour. Keep white only on a moving refractive edge.
                    half edge = smoothstep(.18h, .55h, facing) * (1 - smoothstep(.55h, .95h, facing));
                    half pearl = saturate(.035h + .43h * edge * swell + .96h * glint);
                    half3 tint = lerp(_ShallowColor.rgb * half3(.19h, .54h, .91h), _HighlightColor.rgb, pearl);
                    // 12-13 (QV, review round 11): Moonlight carries the column between highlights. Rain alone must not trigger the night lift. 建议
                    half rain = .34h * saturate(_LingmuWetness);
                    half night = saturate((_LingmuLamplight - rain) / (1.0h - rain));
                    Light key = GetMainLight();
                    half3 light = saturate(key.color * .50h + SampleSH(half3(0, 1, 0)) * .62h);
                    // Under the midday key, let the underside of each moving bead carry the pool's blue.
                    // Keep the clear gaps between beads and the moonlit profile.
                    half sunlit = arc * (1.0h - night) * smoothstep(.48h, .90h, light.g);
                    half underside = sunlit * (1 - smoothstep(-.55h, .45h, normal.y)) * (1 - glint);
                    tint *= 1 - half3(.74h, .36h, .12h) * underside;
                    tint *= max(light, half3(.39h, .55h, .73h) * night);
                    // Air gaps open as water accelerates. Leave a connected root above the spout.
                    // One arriving crest per WaterDisc splash. Keep a thin tail between travelling highlights.
                    half breakup = arc * smoothstep(.18h, .68h, v);
                    half beads = smoothstep(-.55h, .91h, cos(6.2831853 * (i.uv.z * 6.0 + u * .381966)));
                    half coverage = lerp(.86h, .07h + .89h * beads + .10h * glint, breakup);
                    half alpha = lerp(_ShallowColor.a, _HighlightColor.a, pearl) *
                        (.03h + core * (.14h + .25h * swell) + .28h * edge + .43h * glint + .22h * breakup * beads);
                    return half4(MixFog(tint, i.fog), saturate((alpha + .16h * underside + .12h * sunlit * glint) * coverage));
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
