// 2026-12-23 (Claude, owner: "宠物进化动画……质量差了点"): what the evolution show is made of (World/EvolutionStage). One shader, three jobs:
// _Job 0  a body turned into light: it climbs from the feet, and leaves again upwards when the grown form stands there
// _Job 2  the sky behind: dusk with a few stars, then full day; sun rays
// _Job 3  cards: halo and motes, ribbons of wind, and small drawn things (leaf, drop, flame, flake, star, sun rays, hoop)
// _Job 4  petals of light, the bud in which the shape changes (12-24)
// Everything is computed, so there is no picture that could be grainy. The clouds are Resources/Shaders/SoftCloudCard.
Shader "Lingmu/EvolveShow"
{
    Properties
    {
        _Job ("Job", Float) = 0
        _Tint ("Element", Color) = (1, .72, .38, 1)
        _Pale ("Light", Color) = (1, .97, .86, 1)
        _Rise ("Light has climbed to (0 feet, 1 crown)", Float) = 0
        _Way ("1 climbs, -1 leaves", Float) = 1
        _Floor ("Feet (world y)", Float) = 0
        _Tall ("Height of the body (m)", Float) = 1
        _Inflate ("Over the fur by (m)", Float) = .01
        _Pulse ("Beat", Range(0, 1)) = 0
        _Glow ("Light inside the bud", Range(0, 1)) = 0
        _Candle ("Seen against that light", Range(0, 1)) = 0
        _Dawn ("Day breaks", Range(0, 1)) = 0
        _Halo ("Halo", Range(0, 2)) = .5
        _Rays ("Rays", Range(0, 1)) = 0
        _Heart ("Pet on the sky (x, y), aspect", Vector) = (0, 0, 1.78, 0)
        _Core ("Middle of the body (world)", Vector) = (0, 0, 0, 0)
        _Pull ("Towards the lens by (m), in depth only", Float) = 0
        _Clock ("Clock of the show", Float) = 0
        [HideInInspector] _Src ("", Float) = 1
        [HideInInspector] _Dst ("", Float) = 0
        [HideInInspector] _Z ("", Float) = 1
        [HideInInspector] _Cull ("", Float) = 2
        [HideInInspector] _Test ("", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst], One OneMinusSrcAlpha      // the picture of the show stays opaque
            ZWrite [_Z]
            ZTest [_Test]
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint, _Pale;
                float4 _Heart, _Core;
                float _Job, _Rise, _Way, _Floor, _Tall, _Inflate, _Pulse, _Glow, _Candle, _Dawn, _Halo, _Rays, _Clock, _Pull, _Src, _Dst, _Z, _Cull, _Test;
            CBUFFER_END
            struct Attributes { float4 pos : POSITION; float3 normal : NORMAL; half4 ink : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 normal : TEXCOORD1; half4 ink : TEXCOORD2; float2 uv : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(v.pos.xyz);
                o.normal = TransformObjectToWorldNormal(v.normal);
                if (_Job < .5) o.ws += o.normal * _Inflate;
                o.cs = TransformWorldToHClip(o.ws);
                if (_Job < .5) { float4 q = TransformWorldToHClip(o.ws + normalize(_WorldSpaceCameraPos - o.ws) * _Pull); o.cs.z = q.z / q.w * o.cs.w; }
                o.ink = v.ink; o.uv = v.uv;
                return o;
            }

            // Light that soaks through the coat: the fur still shows where it has just come, no hard line, and no carved form inside it.
            // 12-24 (Claude): shaded as ONE soft egg round the middle of the body, never lock by lock. With the normals of the model it was a heap of
            // plaster lumps, and its shadow in the bud was full of cracks.
            half4 Body(Varyings i)
            {
                float h = (i.ws.y - _Floor) / max(_Tall, .01);
                float wave = .055 * sin(i.ws.x * 8 / _Tall + _Clock * 3.1) + .040 * sin(i.ws.z * 11 / _Tall - _Clock * 3.9);
                float over = (_Rise - h - wave) * _Way;
                clip(over);
                half3 e = normalize((i.ws - _Core.xyz) * float3(1, .80, 1)), v = normalize(GetWorldSpaceViewDir(i.ws));
                half up = e.y * .5 + .5, edge = smoothstep(.20, 1, 1 - saturate(dot(e, v))), front = smoothstep(0, .30, over);
                half3 warm = lerp(_Tint.rgb, _Pale.rgb, .34);
                half3 c = lerp(warm, _Pale.rgb, smoothstep(.02, .78, up));                       // warmer towards the paws: still a body, not a hole in the picture
                c = lerp(c, half3(1, 1, .975), (.42 * front + .40 * _Pulse) * (1 - .60 * edge));
                // In the bud the lamp stands behind it: one calm dark shape, a little clearer at its ends, like an egg held against a candle.
                half3 shape = _Tint.rgb * lerp(half3(.52, .36, .42), half3(.72, .56, .58), smoothstep(.05, .95, up));
                shape = lerp(shape, lerp(_Tint.rgb, _Pale.rgb, .45), saturate(.40 * edge * edge + .22 * _Pulse));
                c = lerp(c, shape, _Candle);
                return half4(c, max(front * front * (3 - 2 * front), .50 * front + .20 * smoothstep(.10, .0, over)));
            }

            // One petal: thin and clear where it faces us, denser towards its edges and its tip, with a rib and fine veins.
            half4 Petal(Varyings i)
            {
                half3 n = normalize(i.normal), v = normalize(GetWorldSpaceViewDir(i.ws));
                float side = abs(i.uv.x * 2 - 1), up = i.uv.y, w = fwidth(i.uv.x) * 2 + .010;
                half rim = pow(1 - abs(dot(n, v)), 2), lip = smoothstep(.20, 0, 1 - side), line_ = smoothstep(.05 + w, .02, 1 - side) * smoothstep(.02, .16, up);
                half rib = smoothstep(.022 + w, 0, side) * smoothstep(.0, .12, up) * (1 - up * up);
                float f = abs(frac(up * 5 - side * 1.5) - .5); half vein = smoothstep(.09 + 2 * fwidth(up) * 5, 0, f) * (1 - side) * smoothstep(.05, .3, up) * smoothstep(1, .7, up);
                half3 c = lerp(lerp(_Tint.rgb, _Pale.rgb, .26), _Pale.rgb, saturate(.04 + .42 * up + .40 * lip + .30 * line_ + .22 * _Glow + .25 * _Pulse));
                half a = .15 + .24 * rim + .20 * lip + .30 * line_ + .14 * rib + .07 * vein + .16 * up * up + .06 * _Pulse + .03 * i.ink.r;
                return half4(c, saturate(a * smoothstep(-.01, .10, up)) * i.ink.a);
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            half3 Sky(float2 uv)
            {
                float2 q = (uv - .5) * float2(_Heart.z, 1);
                half3 night = lerp(lerp(half3(.88, .50, .47), half3(.45, .33, .60), smoothstep(.16, .50, uv.y)), half3(.12, .16, .40), smoothstep(.42, 1, uv.y));
                half3 day = lerp(lerp(half3(.99, .93, .83), half3(.45, .77, .95), smoothstep(.16, .56, uv.y)), half3(.15, .50, .88), smoothstep(.46, 1.05, uv.y));
                half3 c = lerp(night, day, _Dawn);
                float2 g = q * 11, id = floor(g), f = frac(g) - .5;
                float h = Hash(id), s = Hash(id + 7.3);
                float star = smoothstep(.055 + .05 * s, 0, length(f - (float2(s, Hash(id + 3.1)) - .5) * .6)) * step(.70, h);
                c += star * (.55 + .45 * sin(_Clock * (2 + 3 * s) + h * 40)) * (1 - _Dawn) * smoothstep(.32, .66, uv.y) * half3(.85, .88, 1);
                float2 d = q - _Heart.xy; float r = length(d);
                half3 warm = lerp(_Tint.rgb, _Pale.rgb, .45);
                c = lerp(c, warm, saturate(_Halo * exp(-r * r * 7.5)));
                float a = atan2(d.y, d.x);
                float ray = smoothstep(.02, 1, .5 + .28 * sin(a * 11 + _Clock * .42) + .22 * sin(a * 7 - _Clock * .30)) * smoothstep(.03, .26, r);      // soft blades, and no point where they meet
                c = lerp(c, lerp(warm, half3(1, 1, .96), .6), _Rays * ray * smoothstep(1.05, .12, r) * .72);
                return c;
            }

            // Signed cover of the small things, p from -1 to 1, y up; `w` = one pixel. x: cover, y: 0 dark .. 1 light inside the shape.
            half2 Thing(int shape, float2 p, float w)
            {
                if (shape == 1)                                                 // a leaf, folded along its rib
                {
                    float d = max(length(p - float2(.62, 0)), length(p + float2(.62, 0))) - 1.06, rib = abs(p.x - .05 * sin(p.y * 2.4));
                    return half2(smoothstep(w, -w, d), (p.x > .05 * sin(p.y * 2.4) ? .78 : .34) + .5 * smoothstep(.05 + w, .02, rib));
                }
                if (shape == 2)                                                 // a drop
                {
                    float t = (p.y + .88) / 1.80, d = abs(p.x) - (t <= 0 || t >= 1 ? 0 : 1.42 * sqrt(t) * (1 - t));
                    return half2(smoothstep(w, -w, d), .22 * saturate(.55 - p.y) + .95 * smoothstep(.17, .11, length((p - float2(-.20, -.42)) * float2(1.25, .8))));
                }
                if (shape == 3)                                                 // a flame: a tall tongue that leans, a small one at each side, a yellow heart
                {
                    float t = (p.y + .90) / 1.86, sway = .30 * sin(p.y * 2.2 + .5) * saturate(t + .05);
                    float d = abs(p.x + sway - .05) - (t <= 0 || t >= 1 ? 0 : 1.30 * pow(t, .44) * (1 - t));
                    float2 q = p - float2(.40, -.30); float a = (q.y + .50) / 1.06; q.x -= .20 * a * a; d = min(d, abs(q.x) - (a <= 0 || a >= 1 ? 0 : .66 * sqrt(a) * (1 - a)));
                    q = p + float2(.42, .42); a = (q.y + .40) / .80; q.x += .14 * a * a; d = min(d, abs(q.x) - (a <= 0 || a >= 1 ? 0 : .56 * sqrt(a) * (1 - a)));
                    a = (p.y + .84) / 1.12; return half2(smoothstep(w, -w, d), smoothstep(.09, -.11, abs(p.x + .6 * sway) - (a <= 0 || a >= 1 ? 0 : .92 * sqrt(a) * (1 - a))));
                }
                if (shape == 4)                                                 // a flake with six arms
                {
                    float r = length(p), a = atan2(p.y, p.x) / 1.0471976; a = abs(frac(a + .5) - .5) * 1.0471976;
                    float2 q = r * float2(cos(a), sin(a)); float2 e = float2(.24, .24), g = q - float2(.44, 0);
                    float arm = max(q.y - .058, q.x - .92), twig = length(g - e * saturate(dot(g, e) / dot(e, e))) - .050;
                    return half2(smoothstep(w, -w, min(arm, twig)), .85);
                }
                float2 s = sqrt(abs(p) + 1e-4);                                  // a star of four points
                return half2(max(smoothstep(.96 + w * 2, .96 - w * 2, s.x + s.y), .45 * pow(saturate(1 - length(p)), 2.4)), .9);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_BRANCH if (_Job < .5) return Body(i);
                UNITY_BRANCH if (_Job < 2.5) return half4(Sky(i.uv), 1);
                UNITY_BRANCH if (_Job > 3.5) return Petal(i);
                // cards: uv.x = 4 * shape + 0..1. Ink alpha: strength; light adds up, things cover.
                int shape = (int)floor(i.uv.x * .25 + .001); float2 p = float2(i.uv.x - shape * 4, i.uv.y) * 2 - 1; float w = max(fwidth(i.uv.y) * 2, .002), r = length(p);
                if (shape == 0)
                {
                    half a = i.uv.x < 1.5 ? pow(saturate(1 - r), 1.6) : smoothstep(0, .34, i.uv.y) * smoothstep(1, .66, i.uv.y);
                    a *= i.ink.a; return half4(i.ink.rgb * a, a * .55);
                }
                if (shape == 6)
                {
                    float a = atan2(p.y, p.x), ray = .5 + .30 * sin(a * 9 + .6) + .24 * sin(a * 14 - 1.1);
                    half k = smoothstep(.24, .98, ray + .35 * (1 - r)) * pow(saturate(1 - r), 1.25) * smoothstep(-.36, .04, p.y) * i.ink.a; return half4(i.ink.rgb * k, k * .30);      // gone before the grass could cut them off
                }
                if (shape == 7)
                {
                    half k = (smoothstep(.060, .012, abs(r - .90)) + .34 * smoothstep(.45, .88, r) * step(r, .90)) * i.ink.a; return half4(i.ink.rgb * k, k * .45);
                }
                half2 t = Thing(shape, p, w); half cover = t.x * i.ink.a;
                half3 heart = shape == 3 ? half3(1, .90, .44) : lerp(i.ink.rgb, half3(1, 1, .97), .78);
                return half4(lerp(i.ink.rgb, heart, saturate(t.y)) * cover, cover);
            }
            ENDHLSL
        }
    }
}
