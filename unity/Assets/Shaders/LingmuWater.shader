// Shallow pond water (IslandTerrain builds the surface from the pond tiles; vertex colour red = depth, 0 at the shore
// … 1 in the middle). Bright stylised look like the reference worlds:
//  - clear turquoise at the edge, deeper blue in the middle; see-through near the shore so the painted sand shows
//  - two ripple normal maps drifting in different directions, plus little rings that appear here and there and spread
//    out (like a fish or a falling leaf), so the surface is never still
//  - the sky reflected at a glancing angle (fresnel), a sharp sun glint and sparkles on the ripples
//  - a soft foam line that laps at the shore
// Receives the sun's shadows (trees), fog. One pass, cheap enough for phones.
// 12-06 (质感大修 2, owner: "水的特效依旧还是可以真实一点，现在的感觉就是一滩"): the ponds now sit in a hollow
// (IslandTerrain.PondBank) and meet the bank along a real shoreline at depth ~.28. The water is clearer and greener in
// the shallows (the bed shows through), deep blue-green in the middle, mirrors the sky in the reflected direction
// (Schlick fresnel, ambient probe), mirrors the grassy rim in a band along the shore, and laps a foam line at the shore.
Shader "Lingmu/Water"
{
    Properties
    {
        _NormalMap ("Ripple normal map", 2D) = "bump" {}
        _Shallow ("Shallow colour", Color) = (0.3, 0.78, 0.8, 1)
        _Deep ("Deep colour", Color) = (0.07, 0.38, 0.64, 1)
        _Sky ("Reflected sky", Color) = (0.62, 0.8, 0.96, 1)
        _Foam ("Foam colour", Color) = (1, 1, 1, 1)
        _Bank ("Mirrored bank", Color) = (0.22, 0.34, 0.22, 1)
        // 12-07 建议 (GPT review "tight silver ripples: the water reads like a shiny insert"): broader, weaker ripples
        _RippleScale ("Ripple size (tiles per metre)", Float) = 0.3
        _RippleSpeed ("Ripple drift", Float) = 0.05
        _RippleStrength ("Ripple strength", Range(0, 1.5)) = 0.5
        _Rings ("Ring ripples", Range(0, 1)) = 1
        _Gloss ("Sun glint sharpness", Float) = 220
        _Glint ("Sun glint strength", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _LIGHT_COOKIES   // drifting cloud shadows (World/CloudShadows.cs)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST;
                half4 _Shallow, _Deep, _Sky, _Foam, _Bank;
                float _RippleScale, _RippleSpeed;
                half _RippleStrength, _Rings, _Gloss, _Glint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half depth : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                // a slow swell, none at the shore so the shoreline stays put
                float t = _Time.y;
                o.positionWS.y += (sin(o.positionWS.x * 1.7 + t * 1.3) + sin(o.positionWS.z * 2.3 - t * 1.1)) * 0.004 * saturate(v.color.r * 2 - 0.6);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.depth = v.color.r;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            // spreading rings: one per 2 m cell, each at its own spot and time; returns the slope (xz) they add
            float2 rings(float2 p, float t)
            {
                float2 slope = 0;
                float2 cell = floor(p / 2);
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float2 c = cell + float2(i, j);
                    float r1 = hash21(c), r2 = hash21(c + 17.3), r3 = hash21(c + 41.7);
                    float period = 3.5 + r3 * 3;
                    float age = frac(t / period + r1) * period;      // seconds since this cell's ring started
                    float2 centre = (c + 0.2 + 0.6 * float2(r1, r2)) * 2;
                    float2 d = p - centre; float dist = length(d);
                    float radius = age * 0.55;
                    float x = dist - radius;
                    float wave = sin(x * 26) * exp(-x * x * 90) * saturate(1 - age / 2.6) * saturate(age * 4);
                    slope += d / max(dist, 1e-3) * wave;
                }
                return slope;
            }

            // dancing sunlit waterbed caustics: two counter-drifting Voronoi-like wave lattices
            half caustics(float2 p, float t)
            {
                float2 a = p * 2.1 + float2(t * 0.18, -t * 0.14);
                float2 b = p * 2.5 + float2(-t * 0.15, t * 0.21);
                float w1 = abs(sin(a.x + sin(a.y * 1.4)) + cos(a.y + cos(a.x * 1.3)));
                float w2 = abs(sin(b.x * 1.1 - cos(b.y * 1.3)) + cos(b.y * 1.2 + sin(b.x * 1.2)));
                float net = saturate(1.0 - min(w1, w2) * 1.45);
                return pow(net, 2.4);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.positionWS.xz;
                half d = saturate(i.depth);
                // ripples: two drifting normal maps (whiteout blend) and the rings
                float2 uv1 = p * _RippleScale + float2(t * _RippleSpeed, t * _RippleSpeed * 0.6);
                float2 uv2 = p * _RippleScale * 1.9 + float2(-t * _RippleSpeed * 0.8, t * _RippleSpeed * 1.1);
                half3 n1 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv1));
                half3 n2 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv2));
                // 12-06 (GPT review "dense silver ripples make the surface look foil-lined"): calmer toward the shallows
                half calm = lerp(0.4h, 1.0h, smoothstep(0.28, 0.62, d));
                half2 slope = ((n1.xy + n2.xy) * _RippleStrength * 0.5 + rings(p, t) * 0.35 * _Rings) * calm;
                half3 n = normalize(half3(slope.x, 1, slope.y));         // tangent space → world (the pond is flat, facing up)

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1, 1, 1, 1));
                half shadow = lerp(0.55, 1, sun.shadowAttenuation);
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 H = normalize(sun.direction + V);

                // body colour: clear green-teal in the shallows, deep blue-green in the middle; the sunlit caustics dance on the
                // shallow bed only
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(0.34, 0.9, d));
                half3 ambient = SampleSH(half3(0, 1, 0));
                body *= (saturate(dot(n, sun.direction)) * 0.35 + 0.65) * sun.color * shadow + ambient * 0.35;
                half caus = caustics(p + slope * 0.28, t) * smoothstep(0.27, 0.33, d) * (1 - smoothstep(0.5, 0.75, d));
                body += sun.color * caus * 0.30 * sun.shadowAttenuation;
                // the sky, as the ambient probe holds it, in the reflected direction; Schlick fresnel
                half3 R = reflect(-V, n);
                half3 skyRefl = lerp(_Sky.rgb, SampleSH(R) * 1.15, 0.55) * (sun.color * 0.35 + 0.75);
                half fres = 0.04 + 0.96 * pow(1 - saturate(dot(n, V)), 5);
                half3 col = lerp(body, skyRefl, saturate(fres * 1.25 + 0.06));
                // the grassy rim mirrored in a band along the shore: frames the pond the way a painter would
                half bank = (1 - smoothstep(0.30, 0.50, d + (n1.x - n2.y) * 0.03)) * (0.55 + 0.45 * fres);
                col = lerp(col, _Bank.rgb * (sun.color * 0.45 * shadow + ambient * 0.55), bank * 0.42);
                // sun glint and sparkles where the ripples catch the sun
                half spec = pow(saturate(dot(n, H)), _Gloss) * _Glint;
                half sparkle = step(0.985, saturate(dot(n, H))) * step(0.74, hash21(floor(p * 40) + floor(t * 6))) * smoothstep(0.32, 0.6, d);
                col += sun.color * (spec + sparkle * 0.8) * sun.shadowAttenuation;
                // foam at the shoreline (where the bank meets the water, ~.28) and a second, fainter line that laps in and out
                half lap = sin(t * 1.3 + p.x * 0.9 + p.y * 0.7) * 0.025;
                half broken = saturate(0.55 + (n1.y - n2.x) * 2.5);
                // 12-07 night (GPT review 7: "a thin white line ... the pond looks like a lined basin"): the shore line comes and
                // goes along the bank in stretches of a few metres (fixed in the world, so it does not crawl), and is fainter 建议
                half gaps = smoothstep(-0.15, 0.45, sin(p.x * 0.83 + 1.3 * sin(p.y * 0.61)) * cos(p.y * 0.57 - 0.8));
                half shore = smoothstep(0.035, 0.0, abs(d - 0.285 + (n1.x + n2.y) * 0.02)) * lerp(0.12, 0.62, gaps);
                half wave = smoothstep(0.022, 0.0, abs(d - 0.34 - lap + (n1.x + n2.y) * 0.04)) * broken * 0.38;
                half foam = saturate(shore + wave);
                col = lerp(col, _Foam.rgb * (sun.color * shadow * 0.8 + ambient * 0.4), foam);
                // see-through in the shallows (the bed shows), nearly solid in the middle
                half alpha = lerp(0.42, 0.93, smoothstep(0.27, 0.72, d)) + foam * 0.5 + spec * 0.2 + fres * 0.2;
                col = MixFog(col, i.fog);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
