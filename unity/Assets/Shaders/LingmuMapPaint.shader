// The map panel's island photo turned into a painted map (owner 11-23: "the map could be finer"; refs: the hand-painted
// world map): a Kuwahara filter flattens the photo into soft colour patches while keeping edges, edges get a light ink
// line, colours are gently stepped and warmed toward paper, a fine paper grain, and the borders fade into parchment.
// Used once per map opening (Graphics.Blit in GameUI.Map), so the 64 samples cost nothing.
Shader "Hidden/Lingmu/MapPaint"
{
    Properties
    {
        _MainTex ("Map photo", 2D) = "white" {}
        _Paper ("Paper colour", Color) = (0.96, 0.91, 0.80, 1)
        _Radius ("Brush size (texels)", Float) = 1.7
    }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize; fixed4 _Paper; float _Radius;

            float hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            float lum(float3 c) { return dot(c, float3(0.3, 0.59, 0.11)); }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy * _Radius;
                float3 m0 = 0, m1 = 0, m2 = 0, m3 = 0, s0 = 0, s1 = 0, s2 = 0, s3 = 0;
                [unroll] for (int x = 0; x <= 3; x++)
                [unroll] for (int y = 0; y <= 3; y++)
                {
                    float3 c0 = tex2D(_MainTex, i.uv + float2(-x, -y) * t).rgb; m0 += c0; s0 += c0 * c0;
                    float3 c1 = tex2D(_MainTex, i.uv + float2(x, -y) * t).rgb; m1 += c1; s1 += c1 * c1;
                    float3 c2 = tex2D(_MainTex, i.uv + float2(-x, y) * t).rgb; m2 += c2; s2 += c2 * c2;
                    float3 c3 = tex2D(_MainTex, i.uv + float2(x, y) * t).rgb; m3 += c3; s3 += c3 * c3;
                }
                const float n = 16;
                m0 /= n; m1 /= n; m2 /= n; m3 /= n;
                float3 v0 = abs(s0 / n - m0 * m0), v1 = abs(s1 / n - m1 * m1), v2 = abs(s2 / n - m2 * m2), v3 = abs(s3 / n - m3 * m3);
                float a0 = v0.r + v0.g + v0.b, a1 = v1.r + v1.g + v1.b, a2 = v2.r + v2.g + v2.b, a3 = v3.r + v3.g + v3.b;
                float3 col = m0; float best = a0;
                if (a1 < best) { best = a1; col = m1; }
                if (a2 < best) { best = a2; col = m2; }
                if (a3 < best) { best = a3; col = m3; }
                // ink where the brightness changes
                float2 e = _MainTex_TexelSize.xy * 2;
                float gx = lum(tex2D(_MainTex, i.uv + float2(e.x, 0)).rgb) - lum(tex2D(_MainTex, i.uv - float2(e.x, 0)).rgb);
                float gy = lum(tex2D(_MainTex, i.uv + float2(0, e.y)).rgb) - lum(tex2D(_MainTex, i.uv - float2(0, e.y)).rgb);
                float edge = saturate(length(float2(gx, gy)) * 2.6 - 0.12);
                col *= 1 - edge * 0.32;
                // gently stepped colour, warmed toward the paper
                col = lerp(col, floor(col * 9 + 0.5) / 9, 0.3);
                col = lerp(col, col * _Paper.rgb * 1.1, 0.28);
                // paper grain and parchment edges
                col *= 0.965 + 0.055 * hash(floor(i.uv / _MainTex_TexelSize.xy / 2));
                float2 d = abs(i.uv - 0.5) * 2;
                float vig = saturate((max(d.x, d.y) - 0.8) / 0.2);
                col = lerp(col, _Paper.rgb * 0.93, vig * 0.65);
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
