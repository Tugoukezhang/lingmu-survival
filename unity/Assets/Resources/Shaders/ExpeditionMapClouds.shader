Shader "Lingmu/ExpeditionMapClouds"
{
    Properties
    {
        [PerRendererData] _MainTex ("Coverage", 2D) = "white" {}
        _Puff ("Cloud silhouette", 2D) = "white" {}
        // 12-12 (QT, precision round): Paint chart fog with the approved opaque cloud sea.
        _Sea ("Cloud sea", 2D) = "white" {}
        _Grid ("Island cells", Vector) = (1,1,0,0)
        // 12-13 (QW, owner feedback): Accept the existing UGUI circle mask on the HUD while the full-screen layer stays unmasked. 建议
        _StencilComp ("Stencil comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil operation", Float) = 0
        _StencilWriteMask ("Stencil write mask", Float) = 255
        _StencilReadMask ("Stencil read mask", Float) = 255
        _ColorMask ("Color mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        // 12-13 (QW, owner feedback): Honour the round HUD stencil so no cloud corners spill onto the clock.
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        ColorMask [_ColorMask]
        Blend SrcAlpha OneMinusSrcAlpha
        ZTest [unity_GUIZTestMode]
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_Puff); SAMPLER(sampler_Puff);
            float4 _Grid;
            // 12-12 (QT, precision round): Keep artwork and chart sampling independent.
            TEXTURE2D(_Sea); SAMPLER(sampler_Sea);
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 page : TEXCOORD1; half4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 page : TEXCOORD2; half opacity : TEXCOORD1; };
            Varyings vert(Input v)
            {
                Varyings o; o.pos = TransformObjectToHClip(v.vertex.xyz); o.uv = v.uv; o.page = v.page; o.opacity = v.color.a; return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 cell = i.uv * _Grid.xy;
                // 建议：每朵云 6 格宽、4 格高，隔行错半朵。只取现有标题云的轮廓。
                float2 puffUv = cell / float2(6,4);
                puffUv.x += .5 * floor(puffUv.y);
                half puff = SAMPLE_TEXTURE2D(_Puff, sampler_Puff, frac(puffUv)).a;
                // 12-05 review: one bilinear tap per cell read as stair steps on the map. Blur five taps, then let the cloud
                // silhouette nudge the threshold so the edge of explored ground looks like puffs. Fully covered or fully
                // cleared cells stay exactly 1 / 0 (the nudge is at most ±.175 inside a .2–.8 ramp).
                // 12-24 (Claude): thirteen taps on two rings and a stronger nudge. With five the edge of the explored ground was a polygon with steps. 建议
                float2 uv = saturate(i.uv); half m = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a * .16h;
                for (int k = 0; k < 12; k++)
                {
                    float turn = k * 2.0944 + (k / 3) * .5236, wide = k < 6 ? .95 : 1.85;
                    m += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(cos(turn), sin(turn)) * wide / _Grid.xy).a * (k < 6 ? .088h : .052h);
                }
                half mask = smoothstep(.34, .70, m + (puff - .5) * .46 * (1 - abs(2 * m - 1)));
                float2 outside = max(-cell, cell - _Grid.xy);
                // 建议：图幅外 2–4 格收软边，内部未探索处始终遮实。
                half edge = 1 - smoothstep(0, 2 + 2 * puff, max(outside.x, outside.y));
                // 12-12 (QT, precision round): Screen UV avoids repeating the compass at cell boundaries. Coverage alpha stays untouched. 建议
                // 12-24 (Claude): measured on the page itself (SheetUv), like the same painting under the paper. By pixel it lay there upside down. 建议
                half3 sea = SAMPLE_TEXTURE2D(_Sea, sampler_Sea, i.page).rgb;
                // 12-12 (QT, precision round): Feather only pigment along the cloud bank over about 24 reference pixels. Reuse the five existing reads and leave coverage intact. 建议
                float slope = max(length(float2(ddx(m), ddy(m))), 0.0001);
                float width = 24.0 * _ScaledScreenParams.y / 900.0;
                float shore = max(0.0, m - 0.5 + (puff - 0.5) * 0.35);
                half foam = (1.0h - smoothstep(0.0, max(0.001, slope * width), shore)) * (1.0h - smoothstep(0.86h, 1.0h, m));
                return half4(lerp(sea, half3(0.96h, 0.98h, 1.0h), foam * 0.72h), mask * edge * i.opacity);
            }
            ENDHLSL
        }
    }
}
