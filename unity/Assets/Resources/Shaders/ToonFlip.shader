// 2026-12-23 (Claude, owner: "特别敷衍的场景特效和战斗特效", earlier "现在就像一张图晃了晃，应该是画出来的"): drawn effects, frame by frame.
// The sheets (Resources/Flip, made by tools/vfx/bursts.py) hold no colours: R = tone (outline, dark, middle, light), G = what glows,
// A = cover. Every value is snapped to its level right here with an edge one pixel wide, so a frame of 254 pixels stays as crisp as ink
// at three times its size. The colours are rows of a small table, so one sheet serves smoke, soil and snow.
Shader "Lingmu/Toon Flip"
{
    Properties
    {
        _BaseMap ("Frames (R tone, G glow, A cover)", 2D) = "black" {}
        _Inks ("Inks, one row each", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off Cull Off ZTest [_ZTest] Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Inks);                                                // sampler_PointClamp comes with URP's Core.hlsl
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END
            half4 _LingmuNightTone;
            struct A { float3 pos : POSITION; half4 tint : COLOR; float3 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; half4 tint : COLOR; float3 uv : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformWorldToHClip(i.pos); o.tint = i.tint; o.uv = i.uv; return o; }
            half Snap(half v, half at) { return saturate((v - at) / max(fwidth(v) * .8h, .03h) + .5h); }
            half3 Ink(half column, float row) { return SAMPLE_TEXTURE2D_LOD(_Inks, sampler_PointClamp, float2((column + .5h) * .125h, row), 0).rgb; }
            half4 frag(V i) : SV_Target
            {
                half4 s = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy);
                half cover = Snap(s.a, .5h);
                clip(cover - .004h);
                half t = s.r * 3;
                half3 c = lerp(Ink(0, i.uv.z), Ink(1, i.uv.z), Snap(t, .5h));
                c = lerp(c, Ink(2, i.uv.z), Snap(t, 1.5h));
                c = lerp(c, Ink(3, i.uv.z), Snap(t, 2.5h));
                c = lerp(c, Ink(4, i.uv.z), Snap(s.g, .5h));
                // smoke belongs to the evening, light does not: the fifth ink stays bright at night
                c *= lerp(1.0h, lerp(half3(.17h, .21h, .37h), half3(1, 1, 1), Snap(s.g, .5h)), saturate(_LingmuNightTone.w) * i.tint.b);
                return half4(c * i.tint.r, cover * i.tint.a);
            }
            ENDHLSL
        }
    }
}
