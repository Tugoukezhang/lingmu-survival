// Studio Ghibli 3/4 bird's-eye illustrated island map shader (matching 07_世界地图.jpg):
// - Background clear alpha = 0 vs opaque island/cliff alpha = 1 gives a crisp, exact island silhouette.
// - Sea pixels (< 0.5 alpha): multi-ring turquoise coral-reef halo, hand-painted cream coastal surf foam & secondary ripple,
//   and luminous Ghibli cerulean watercolor ocean washes with subtle brush strokes.
// - Land pixels (>= 0.5 alpha): edge-preserving eight-sector Kuwahara gouache brushwork (clamped to land texels so sea never bleeds in),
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
                    float coastVar = 0.85 + 0.30 * vnoise(i.uv * float2(9.0, 12.0) + 3.7);
                    float nearFoam = 0, midRipple = 0, shallowAccum = 0, shelfAccum = 0;
                    static const float2 dirs[12] = {
                        float2(1, 0), float2(0.866, 0.5), float2(0.5, 0.866), float2(0, 1),
                        float2(-0.5, 0.866), float2(-0.866, 0.5), float2(-1, 0), float2(-0.866, -0.5),
                        float2(-0.5, -0.866), float2(0, -1), float2(0.5, -0.866), float2(0.866, -0.5)
                    };
                    [unroll] for (int k = 0; k < 12; k++)
                    {
                        float2 d = dirs[k] * px;
                        nearFoam  = max(nearFoam,  tex2D(_MainTex, i.uv + d * max(1.0, 2.6 + wobble * 0.85)).a);
                        midRipple = max(midRipple, tex2D(_MainTex, i.uv + d * (8.5 + wobble * 1.3)).a);
                        // Multi-ring weighted average produces a soft feathered turquoise glow instead of a hard constant-width stripe.
                        shallowAccum += tex2D(_MainTex, i.uv + d * (6.0  * coastVar)).a * 0.42;
                        shallowAccum += tex2D(_MainTex, i.uv + d * (13.0 * coastVar)).a * 0.34;
                        shallowAccum += tex2D(_MainTex, i.uv + d * (22.0 * coastVar)).a * 0.24;

                        shelfAccum += tex2D(_MainTex, i.uv + d * (18.0 * coastVar)).a * 0.36;
                        shelfAccum += tex2D(_MainTex, i.uv + d * (30.0 * coastVar)).a * 0.30;
                        shelfAccum += tex2D(_MainTex, i.uv + d * (44.0 * coastVar)).a * 0.22;
                        shelfAccum += tex2D(_MainTex, i.uv + d * (62.0 * coastVar)).a * 0.12;
                    }
                    float shallowMask = smoothstep(0.02, 0.88, shallowAccum / 12.0);
                    float shelfMask   = smoothstep(0.01, 0.92, shelfAccum / 12.0);
                    // Ghibli watercolor sea palette (07_世界地图.jpg)
                    float wave = vnoise(i.uv * float2(18.0, 42.0)) * 0.6 + vnoise(i.uv * float2(7.0, 15.0) + 5.3) * 0.4;
                    float3 deepSea    = lerp(float3(0.24, 0.58, 0.76), float3(0.31, 0.67, 0.82), wave);
                    float3 midSea     = lerp(float3(0.32, 0.70, 0.82), float3(0.41, 0.77, 0.85), wave);
                    float3 shallowSea = float3(0.48, 0.83, 0.85);
                    float3 surfCream  = float3(0.99, 0.98, 0.92);

                    float3 sea = lerp(deepSea, midSea, pow(shelfMask, 0.85));
                    sea = lerp(sea, shallowSea, pow(shallowMask, 0.82) * 0.72);
                    // Delicate outer surf ripple ring
                    float outerRing = saturate(midRipple - nearFoam) * smoothstep(0.42, 0.72, vnoise(i.uv * float2(34.0, 28.0) + 2.1));
                    sea = lerp(sea, surfCream, outerRing * 0.36);
                    // Soft hand-painted shoreline foam hugging the island base
                    sea = lerp(sea, surfCream, smoothstep(0.18, 0.82, nearFoam) * 0.78);
                    // Subtle horizontal gouache wave brush lines in open water
                    float stroke = smoothstep(0.76, 0.93, vnoise(i.uv * float2(14.0, 88.0))) * (1.0 - shallowMask * 0.6);
                    sea = lerp(sea, float3(0.84, 0.95, 0.97), stroke * 0.18);
                    return fixed4(sea * grain, 1);
                }

                // 2. STUDIO GHIBLI GOUACHE ISLAND DIORAMA (alpha >= 0.5)
                // Brush pass: eight pie-slice sectors round the pixel (two rays x three radii each); every sector's mean colour
                // counts by how flat that sector is, so strokes follow edges without the square blocks of a four-quadrant
                // Kuwahara (11-28: trees and cliffs read as mosaic squares on the map).
                float2 t = px * _Radius;
                float3 sum = 0; float wsum = 0;
                [unroll] for (int k = 0; k < 8; k++)
                {
                    float3 m = 0, s2 = 0;
                    [unroll] for (int j = 0; j < 2; j++)
                    {
                        float ang = (k + 0.25 + 0.5 * j) * 0.785398;
                        float2 dir = float2(cos(ang), sin(ang));
                        [unroll] for (int r = 1; r <= 3; r++)
                        {
                            float4 p = tex2D(_MainTex, i.uv + dir * t * r);
                            float3 c = p.a > 0.5 ? p.rgb : center.rgb;
                            m += c; s2 += c * c;
                        }
                    }
                    m = (m + center.rgb) / 7.0; s2 = (s2 + center.rgb * center.rgb) / 7.0;
                    float3 v = abs(s2 - m * m);
                    float sd = sqrt(v.r + v.g + v.b) * 12.0;
                    float w = 1.0 / (1.0 + sd * sd * sd * sd);
                    sum += m * w; wsum += w;
                }
                float3 col = sum / wsum;

                // Brighten & enrich Ghibli gouache saturation (lush sunlit greens, golden roofs, warm cliffs)
                float l = lum(col);
                col = lerp(float3(l, l, l), col, 1.22);
                col = pow(max(col, 0.0001), 0.93) * float3(1.03, 1.04, 0.98);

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
