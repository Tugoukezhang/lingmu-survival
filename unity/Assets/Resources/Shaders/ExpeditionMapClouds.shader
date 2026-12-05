Shader "Lingmu/ExpeditionMapClouds"
{
    Properties
    {
        [PerRendererData] _MainTex ("Coverage", 2D) = "white" {}
        _Puff ("Cloud silhouette", 2D) = "white" {}
        _Cream ("Paper", Color) = (1,1,1,1)
        _Grid ("Island cells", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            half4 _Cream;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half opacity : TEXCOORD1; };
            Varyings vert(Input v)
            {
                Varyings o; o.pos = TransformObjectToHClip(v.vertex.xyz); o.uv = v.uv; o.opacity = v.color.a; return o;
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
                float2 texel = .9 / _Grid.xy;
                float2 uv = saturate(i.uv);
                half m = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a * .4
                       + (SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(texel.x, 0)).a
                        + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - float2(texel.x, 0)).a
                        + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0, texel.y)).a
                        + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - float2(0, texel.y)).a) * .15;
                half mask = smoothstep(.2, .8, m + (puff - .5) * .35);
                float2 outside = max(-cell, cell - _Grid.xy);
                // 建议：图幅外 2–4 格收软边，内部未探索处始终遮实。
                half edge = 1 - smoothstep(0, 2 + 2 * puff, max(outside.x, outside.y));
                return half4(lerp(_Cream.rgb, half3(1,1,1), puff), mask * edge * i.opacity);
            }
            ENDHLSL
        }
    }
}
