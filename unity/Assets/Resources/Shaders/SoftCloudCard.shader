// 2026-12-23 (Claude, owner: "主界面……噪点实在太多了"): a cloud on a card that always faces the lens. The sheet (tools/art/cloud_art.py) holds light, not
// colour: r sun, g open sky, b how thin the cloud is, a cover. So one sheet is a white morning cloud, the grey violet mist and the cocoon of the
// evolution, whose light shines out where the cloud is thin.
// The card reads its object: position, scale x and y = its size, scale z = how much of it is there (0..1). World/SoftCloud builds them.
Shader "Lingmu/SoftCloudCard"
{
    Properties
    {
        [NoScaleOffset] _Sheet ("Clouds", 2D) = "black" {}
        _White ("Lit side", Color) = (1, 1, 1, 1)
        _Shade ("Shaded side", Color) = (.7, .8, .95, 1)
        _Tint ("Element", Color) = (1, .72, .38, 1)
        _Pale ("Light", Color) = (1, .97, .86, 1)
        _Glow ("Light inside", Range(0, 1)) = 0
        _Pulse ("Beat", Range(0, 1)) = 0
        _Centre ("Middle of a heap of cards (world), w: its radius, 0 none", Vector) = (0, 0, 0, 0)
        _Haze ("Share of the scene's fog", Range(0, 1)) = .5
        _Near ("Lies before what stands in it by (sizes)", Range(0, 1)) = .30
        _Foot ("Dissolves at the bottom (share of a heap)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Sheet); SAMPLER(sampler_Sheet);
            CBUFFER_START(UnityPerMaterial)
                half4 _White, _Shade, _Tint, _Pale;
                float4 _Centre;
                half _Glow, _Pulse, _Haze, _Near, _Foot;
            CBUFFER_END
            struct Attributes { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; half4 extra : TEXCOORD1; };      // extra: there, height in the heap, fog, height on the card

            Varyings vert(Attributes v)
            {
                Varyings o;
                float4x4 m = GetObjectToWorldMatrix();
                float3 at = float3(m._m03, m._m13, m._m23);
                float w = length(float3(m._m00, m._m10, m._m20)), h = length(float3(m._m01, m._m11, m._m21));
                float3 ws = at + UNITY_MATRIX_V[0].xyz * (v.pos.x * w) + UNITY_MATRIX_V[1].xyz * (v.pos.y * h);
                o.cs = TransformWorldToHClip(ws);
                // Drawn where it is, but as deep as if it stood a little nearer: no hard cut along the ground or through a paw.
                float3 to = _WorldSpaceCameraPos - ws; float far = length(to);
                float4 n = TransformWorldToHClip(ws + to / far * min(_Near * w, far * .5));
                o.cs.z = n.z / n.w * o.cs.w;
                o.uv = v.uv;
                o.extra = half4(saturate(length(float3(m._m02, m._m12, m._m22))), _Centre.w > 0 ? saturate((ws.y - _Centre.y) / _Centre.w * .5 + .5) : 1, ComputeFogFactor(o.cs.z), v.pos.y);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 s = SAMPLE_TEXTURE2D(_Sheet, sampler_Sheet, i.uv);
                half lit = saturate(.74h * s.r + .26h * s.g) * lerp(.42h, 1, smoothstep(.04h, .72h, i.extra.y));
                half3 c = lerp(_Shade.rgb, _White.rgb, lit);
                c += (_White.rgb - c) * (.45h * s.b);                                                    // the rim lets the sky through
                half3 fire = lerp(_Tint.rgb, _Pale.rgb, .42h + .46h * _Pulse);
                c = lerp(c, fire, saturate(_Glow * (.22h + .85h * s.b + .48h * (1 - lit))));            // light inside comes out where it is thin, and between the heads
                c = lerp(c, MixFog(c, i.extra.z), _Haze);
                half going = 1 - i.extra.x, thick = (1 - s.b) * (1 - s.b);
                half a = s.a * smoothstep(going * 1.24h - .24h, going * 1.24h, thick) * smoothstep(0, .30h, i.extra.x) * lerp(1, smoothstep(-.03h, .60h * _Foot, i.extra.w), step(.001h, _Foot));
                return half4(c * a, a);
            }
            ENDHLSL
        }
    }
}
