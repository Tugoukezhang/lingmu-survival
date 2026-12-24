// 2026-12-24 (Claude): what a second camera has drawn, laid on a page exactly as it is. A render texture may hold any alpha; the standard
// interface shader would let the page behind shine through it. Used by the evolution (UI/EvolveCeremony) and the soft backdrop of the pages.
Shader "Lingmu/UiFilm"
{
    Properties
    {
        [PerRendererData] _MainTex ("Picture", 2D) = "black" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Color;
            struct Attributes { float4 pos : POSITION; fixed4 ink : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; fixed4 ink : COLOR; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.pos); o.ink = v.ink * _Color; o.uv = v.uv;
                return o;
            }
            // Only the tint of the page (its fade in and out) may make it clear, never the picture.
            fixed4 frag(Varyings i) : SV_Target { return fixed4(tex2D(_MainTex, i.uv).rgb * i.ink.rgb, i.ink.a); }
            ENDCG
        }
    }
}
