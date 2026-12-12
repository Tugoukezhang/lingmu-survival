// Big painted clouds and far floating islands in the sky (World/Backdrop): a picture card with soft alpha, no fog (they
// are hundreds of metres away, the scene fog would wash them out), a little haze towards the horizon colour so the far
// ones sit back. _BaseColor is set per card (time-of-day tint and fade).
// _Billow (painted cumulus only, 11-28 owner: sky "一块一块的，没有那种自然风吹感"): the picture drifts inside itself with slow
// low waves and the soft fringe thins and fills, so the clouds slowly churn instead of hanging as fixed cut-outs. The
// waves fade out near the card's border, so a cell of the 2x2 sheet never pulls in its neighbour.
// _SeaY / _SeaFade (11-29 review M-04): the low cloud banks hang down into the opaque cloud-sea plane, and from a high
// camera the line where a card passes under the plane read as a long straight cut. With _SeaFade > 0 a card thins out
// over the last _SeaFade metres above the sea, so it melts into the sea instead. _UseFog = 1 applies the scene fog (the
// cards that used to be plain URP Unlit keep their look).
Shader "Lingmu/SkyCard"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _HazeColor ("Haze colour", Color) = (0.74, 0.86, 0.95, 1)
        _Haze ("Haze", Range(0, 1)) = 0
        _Billow ("Churn (clouds only)", Range(0, 1)) = 0
        _SeaY ("Cloud sea height", Float) = 0
        _SeaFade ("Melt into the sea over (m, 0 = off)", Float) = 0
        _UseFog ("Scene fog", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-50" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _HazeColor;
                half _Haze, _Billow;
                float _SeaY, _SeaFade, _UseFog;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 seed : TEXCOORD1; float3 positionWS : TEXCOORD2; float fog : TEXCOORD3; };
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.uv = v.uv;
                o.seed = TransformObjectToWorld(float3(0, 0, 0));      // each card churns out of step with the others
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 lv = i.uv;
                half wisp = 0;
                if (_Billow > 0)
                {
                    float t = _Time.y, ph = dot(i.seed.xz, float2(0.013, 0.017));
                    float2 d = float2(sin(lv.y * 9 + t * 0.33 + ph) + sin(lv.x * 13 - t * 0.26 + ph * 2),
                                      cos(lv.x * 8 - t * 0.29 + ph) + sin(lv.y * 11 + t * 0.21 - ph));
                    float edge = smoothstep(0, 0.07, lv.x) * smoothstep(1, 0.93, lv.x) * smoothstep(0, 0.07, lv.y) * smoothstep(1, 0.93, lv.y);
                    lv += d * (0.0045 * _Billow * edge);
                    wisp = (sin(lv.x * 21 + lv.y * 17 + t * 0.45 + ph * 3) * 0.5 + 0.5) * _Billow;
                }
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(lv, _BaseMap));
                c.a *= 1 - 0.3 * wisp * (1 - c.a);                     // only the soft fringe thins and fills
                // 12-12 (QT, precision round): Cloud haze follows the live horizon. Backdrop already compensates the island cards' tint.
                half3 air = _Billow > 0 ? unity_FogColor.rgb : _HazeColor.rgb * _BaseColor.rgb;
                if (_SeaFade > 0) c.a *= saturate((i.positionWS.y - _SeaY) / _SeaFade);
                half3 rgb = lerp(c.rgb * _BaseColor.rgb, air, _Haze);
                if (_UseFog > 0.5) rgb = MixFog(rgb, i.fog);
                return half4(rgb, c.a * _BaseColor.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
