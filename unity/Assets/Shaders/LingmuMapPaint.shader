// Studio Ghibli 3/4 bird's-eye illustrated island map shader (matching 07_世界地图.jpg):
// - Background clear alpha = 0 vs opaque island/cliff alpha = 1 gives a crisp, exact island silhouette.
// - Sea pixels (< 0.5 alpha): multi-ring turquoise coral-reef halo, hand-painted cream coastal surf foam & secondary ripple,
//   and luminous Ghibli cerulean watercolor ocean washes with subtle brush strokes.
// - Land pixels (>= 0.5 alpha): edge-preserving Kuwahara gouache brushwork (clamped to land texels so sea never bleeds in),
//   vibrant sunlit meadow/roof gouache pigments, warm sepia-umber watercolor contours, and cold-pressed paper grain.
Shader "Hidden/Lingmu/MapPaint"
{
    Properties
    {
        _MainTex ("Map photo", 2D) = "white" {}
        _Paper ("Paper colour", Color) = (0.98, 0.95, 0.88, 1)
        _Radius ("Brush size (texels)", Float) = 1.55
        _Indoor ("Indoor mode", Float) = 0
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
            sampler2D _MainTex; float4 _MainTex_TexelSize; fixed4 _Paper; float _Radius; float _Indoor;

            float hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash(i), b = hash(i + float2(1, 0)), c = hash(i + float2(0, 1)), d = hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            float lum(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 px = _MainTex_TexelSize.xy;
                float4 center = tex2D(_MainTex, i.uv);
                float grain = 0.978 + 0.044 * hash(floor(i.uv / px * 0.5));

                // 1. WATERCOLOR SEA & COASTAL SURF FOAM (where camera cleared alpha = 0)
                if (center.a < 0.5)
                {
                    if (_Indoor > 0.5)
                    {
                        float3 roomBg = float3(0.93, 0.88, 0.79) * grain;
                        return fixed4(roomBg, 1);
                    }
                    float wobble = (vnoise(i.uv * float2(46.0, 34.0)) - 0.5) * 2.2 + (vnoise(i.uv * 115.0) - 0.5) * 0.9;
                    float nearFoam = 0, midRipple = 0, reef = 0, shelf = 0;
                    static const float2 dirs[12] = {
                        float2(1, 0), float2(0.866, 0.5), float2(0.5, 0.866), float2(0, 1),
                        float2(-0.5, 0.866), float2(-0.866, 0.5), float2(-1, 0), float2(-0.866, -0.5),
                        float2(-0.5, -0.866), float2(0, -1), float2(0.5, -0.866), float2(0.866, -0.5)
                    };
                    [unroll] for (int k = 0; k < 12; k++)
                    {
                        float2 d = dirs[k] * px;
                        nearFoam  = max(nearFoam,  tex2D(_MainTex, i.uv + d * max(1.2, 3.2 + wobble)).a);
                        midRipple = max(midRipple, tex2D(_MainTex, i.uv + d * (9.5 + wobble * 1.4)).a);
                        reef      = max(reef,      tex2D(_MainTex, i.uv + d * 20.0).a);
                        shelf     = max(shelf,     tex2D(_MainTex, i.uv + d * 40.0).a);
                    }
                    // Ghibli watercolor sea palette (07_世界地图.jpg)
                    float wave = vnoise(i.uv * float2(18.0, 42.0)) * 0.6 + vnoise(i.uv * float2(7.0, 15.0) + 5.3) * 0.4;
                    float3 deepSea    = lerp(float3(0.24, 0.58, 0.76), float3(0.31, 0.67, 0.82), wave);
                    float3 midSea     = lerp(float3(0.32, 0.71, 0.82), float3(0.41, 0.78, 0.85), wave);
                    float3 shallowSea = float3(0.48, 0.84, 0.85);
                    float3 surfCream  = float3(0.99, 0.98, 0.92);

                    float3 sea = lerp(deepSea, midSea, smoothstep(0.0, 0.8, shelf));
                    sea = lerp(sea, shallowSea, smoothstep(0.0, 0.85, reef) * 0.78);
                    // Delicate outer surf ripple ring
                    float outerRing = saturate(midRipple - nearFoam) * smoothstep(0.38, 0.68, vnoise(i.uv * float2(34.0, 28.0) + 2.1));
                    sea = lerp(sea, surfCream, outerRing * 0.42);
                    // Crisp hand-painted white shoreline foam hugging the island base
                    sea = lerp(sea, surfCream, smoothstep(0.15, 0.75, nearFoam) * 0.90);
                    // Subtle horizontal gouache wave brush lines in open water
                    float stroke = smoothstep(0.76, 0.93, vnoise(i.uv * float2(14.0, 88.0))) * (1.0 - reef * 0.6);
                    sea = lerp(sea, float3(0.84, 0.95, 0.97), stroke * 0.18);
                    return fixed4(sea * grain, 1);
                }

                // 2. STUDIO GHIBLI GOUACHE ISLAND DIORAMA (alpha >= 0.5)
                float2 t = px * _Radius;
                float3 m0 = 0, m1 = 0, m2 = 0, m3 = 0, s0 = 0, s1 = 0, s2 = 0, s3 = 0;
                [unroll] for (int x = 0; x <= 3; x++)
                [unroll] for (int y = 0; y <= 3; y++)
                {
                    float4 p0 = tex2D(_MainTex, i.uv + float2(-x, -y) * t); float3 c0 = p0.a > 0.5 ? p0.rgb : center.rgb; m0 += c0; s0 += c0 * c0;
                    float4 p1 = tex2D(_MainTex, i.uv + float2( x, -y) * t); float3 c1 = p1.a > 0.5 ? p1.rgb : center.rgb; m1 += c1; s1 += c1 * c1;
                    float4 p2 = tex2D(_MainTex, i.uv + float2(-x,  y) * t); float3 c2 = p2.a > 0.5 ? p2.rgb : center.rgb; m2 += c2; s2 += c2 * c2;
                    float4 p3 = tex2D(_MainTex, i.uv + float2( x,  y) * t); float3 c3 = p3.a > 0.5 ? p3.rgb : center.rgb; m3 += c3; s3 += c3 * c3;
                }
                const float n = 16.0;
                m0 /= n; m1 /= n; m2 /= n; m3 /= n;
                float3 v0 = abs(s0 / n - m0 * m0), v1 = abs(s1 / n - m1 * m1), v2 = abs(s2 / n - m2 * m2), v3 = abs(s3 / n - m3 * m3);
                float a0 = v0.r + v0.g + v0.b, a1 = v1.r + v1.g + v1.b, a2 = v2.r + v2.g + v2.b, a3 = v3.r + v3.g + v3.b;
                float3 col = m0; float best = a0;
                if (a1 < best) { best = a1; col = m1; }
                if (a2 < best) { best = a2; col = m2; }
                if (a3 < best) { best = a3; col = m3; }

                // Brighten & enrich Ghibli gouache saturation (lush sunlit greens, golden roofs, warm cliffs)
                float l = lum(col);
                col = lerp(float3(l, l, l), col, 1.22);
                col = pow(max(col, 0.0001), 0.93) * float3(1.03, 1.04, 0.98);
                col = lerp(col, floor(col * 11.0 + 0.5) / 11.0, 0.22);

                // Warm sepia watercolor contour ink (including crisp island coast outline)
                float2 e = px * 1.8;
                float4 sx1 = tex2D(_MainTex, i.uv + float2(e.x, 0)), sx0 = tex2D(_MainTex, i.uv - float2(e.x, 0));
                float4 sy1 = tex2D(_MainTex, i.uv + float2(0, e.y)), sy0 = tex2D(_MainTex, i.uv - float2(0, e.y));
                float gx = lum(sx1.a > 0.5 ? sx1.rgb : center.rgb) - lum(sx0.a > 0.5 ? sx0.rgb : center.rgb);
                float gy = lum(sy1.a > 0.5 ? sy1.rgb : center.rgb) - lum(sy0.a > 0.5 ? sy0.rgb : center.rgb);
                float coastEdge = saturate(1.0 - min(min(sx1.a, sx0.a), min(sy1.a, sy0.a)));
                float edge = max(saturate(length(float2(gx, gy)) * 2.4 - 0.11) * 0.55, coastEdge * 0.72);
                float3 sepiaInk = float3(0.33, 0.25, 0.19);
                col = lerp(col, sepiaInk, edge * 0.48);

                return fixed4(saturate(col * grain), 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
