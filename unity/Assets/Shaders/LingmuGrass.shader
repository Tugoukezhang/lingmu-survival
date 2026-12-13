// Grass tufts and little flowers scattered over the islands (drawn instanced by GrassField).
// Alpha-cut card, sways in the wind (more at the tip), lit like the ground under it (up-facing normal, so both sides
// look the same), darker at the root, receives the sun's shadows, fog. Cheap enough for phones.
// _Cells 2: the texture is a 2×2 sheet and every clump picks one picture from where it stands; _Vary: every clump and
// every patch of meadow gets a slightly different shade (bluer and darker or warmer and lighter), so it isn't a carpet.
// _GroundMap / _GroundST / _GroundMix (set per island by GrassField): each clump takes the colour of the painted ground
// under its root, strongly at the root and less toward the tip, so the grass grows out of the ground's brush strokes
// instead of sitting on it as a separate green (reference video 《绿野晚霞》: grass colour picked from the ground map).
// 11-28 (owner: "草是一簇一簇的，但是在原神、塞尔达里面草都是成片的……没有那种自然风吹感"): _Billboard turns a card to face the
// camera round its upright axis (the dense lawn layer: no card is ever seen edge-on as a thin green line); _Strip shows a
// random window of a wide painted strip of blades, fading out at the window's sides; _Gust sends broad waves of wind
// across the whole field along one direction, bending the grass together, and _GustSheen lightens the tips under a
// gust, the travelling light-and-dark bands of wind over a meadow.
Shader "Lingmu/Grass"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _Wind ("Wind strength (m)", Float) = 0.06
        _WindSpeed ("Wind speed", Float) = 1.6
        _RootShade ("Root shade", Range(0, 1)) = 0.55
        _Cells ("Sheet cells per side (1 or 2)", Float) = 1
        _Vary ("Shade variation", Range(0, 1)) = 0
        _GroundMap ("Ground (per island)", 2D) = "white" {}
        _GroundST ("Ground mapping: u = x*X + Z, v = z*Y + W", Vector) = (0, 0, 0, 0)
        _GroundMix ("Take the ground colour", Range(0, 1)) = 0
        _Billboard ("Face the camera (lawn cards)", Float) = 0
        _Strip ("Window of a wide strip (0 = whole picture)", Range(0, 1)) = 0
        _Gust ("Wind waves across the field (m)", Float) = 0
        _GustSheen ("Tips lighten under a gust", Range(0, 1)) = 0
        _Bury ("Lawn: share of the card below the ground", Range(0, 0.9)) = 0
        _SideShade ("Directional face shading (reeds)", Range(0, 1)) = 0
        // 12-06 (质感大修, 星布谷地 lesson "草地毛绒感"): sunlit blade tips glow a warm yellow-green over a deeper root
        _TipColor ("Tip glow colour", Color) = (1, 0.97, 0.72, 1)
        _TipMix ("Tip glow", Range(0, 1)) = 0
        // 12-06 (GPT review "tufts end in straight-edged strips"): the bottom of a tuft picture is a flat line; cut it at a
        // ragged height (value noise across the card) and let the last part take the ground colour, so tufts grow out of it
        _RootFray ("Ragged root (share of the picture)", Range(0, 0.4)) = 0
        // 12-07 (GPT review "tiny yellow blade marks cover the clearings as densely as the margins; at phone size flowers and
        // small creatures compete with lawn noise"): x..y metres from the camera the blades melt into the ground colour by z
        _DistCalm ("Far lawn melts into the ground (near, far, amount)", Vector) = (0, 0, 0, 0)
        // 12-12 (QR, review round 9): GrassField can quiet one island without changing the shared grass assets. 建议
        _TickContrast ("Grass stroke contrast", Range(0, 1)) = 1
        // 12-12 (QS, review round 10): Other islands, flowers, reeds and floating leaves keep the original light. 建议
        _TipLift ("Neutral tip lift", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // 12-12 (QR, review round 9): Let the actual turf show through fading blades on MSAA targets.
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _LIGHT_COOKIES   // drifting cloud shadows (World/CloudShadows.cs)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GroundMap); SAMPLER(sampler_GroundMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Color;
                half _Cutoff;
                float _Wind;
                float _WindSpeed;
                half _RootShade;
                float _Cells;
                half _Vary;
                float4 _GroundST;
                half _GroundMix;
                float _Billboard, _Strip, _Gust, _Bury;
                half _GustSheen, _SideShade;
                half4 _TipColor;
                half _TipMix;
                float4 _DistCalm;
                half _RootFray;
                // 12-12 (QR, review round 9): Only grounded grass draws override this multiplier.
                half _TickContrast;
                // 12-12 (QS, review round 10): Share the grass pass across islands without another variant.
                half _TipLift;
            CBUFFER_END
            // global wind (World/WindField.cs): xy = direction across the ground (world x, z), z = a steady lean along it (m),
            // w = gust strength multiplier. Unset (zero) = the island's usual wind.
            float4 _LingmuWind;
            // 11-29 (docs/28, Luma Island comparison): grass parts around the hero's feet. xyz = feet (Player/PlayerMover),
            // w = radius in metres; 0 = off. Whole clumps lean away from the feet by where they stand (no torn cards).
            float4 _LingmuPusher;
            // 12-13 (QU, review round 10): Share the terrain's shadow floor and single fire selection.
            // 12-13 (QV, review round 11): Read the same outdoor shadow colour as the other ground receivers.
            half4 _LingmuLightShape, _LingmuPoolTint, _LingmuNightTone;
            float4 _LingmuFireLight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // 12-12 (QT, precision round): Combined meadow cards carry their horizontal offset in metres in uv.z.
                float3 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2;
                half3 tint : TEXCOORD3;
                half3 ground : TEXCOORD4;
                float3 extra : TEXCOORD5;   // x: how far across the card (strip windows fade at the sides), y: gust strength, z: this clump's random seed
                half3 normalWS : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                // 12-12 (QT, precision round): Turn each little clump about its own planted foot, skipping wind and player push on stones and litter. 建议
                if (_Billboard > 1.5)
                {
                    ws += UNITY_MATRIX_V[0].xyz * v.uv.z;
                    o.positionWS = ws;
                    o.positionCS = TransformWorldToHClip(ws);
                    o.normalWS = half3(0, 1, 0);
                    o.uv = v.uv.xy;
                    o.tint = half3(.91h, .94h, .93h);
                    o.fog = ComputeFogFactor(o.positionCS.z);
                    return o;
                }
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));   // where this clump stands
                if (_Billboard > 0.5)
                {
                    // the card's own width and height from the instance matrix, laid across the view
                    float sx = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                    float sy = length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y));
                    float3 toCam = GetCameraPositionWS() - origin; toCam.y = 0;
                    float3 right = normalize(cross(float3(0, 1, 0), normalize(toCam + float3(1e-4, 0, 0))));
                    ws = origin + right * (v.positionOS.x * sx) + float3(0, v.positionOS.y * sy, 0);
                }
                float r1 = frac(sin(dot(origin.xz, float2(12.9898, 78.233))) * 43758.5453);
                float r2 = frac(sin(dot(origin.xz, float2(39.346, 11.135))) * 24634.6345);
                // 0 at the root (lawn cards: at the ground line, _Bury of the card is under the ground), 1 at the tip
                float h = saturate((v.uv.y - _Bury) / (1 - _Bury));
                float phase = ws.x * 0.73 + ws.z * 0.51;
                float t = _Time.y * _WindSpeed;
                float sway = sin(t + phase) * 0.7 + sin(t * 2.31 + phase * 1.7) * 0.3;
                ws.xz += float2(sway, sway * 0.45) * _Wind * h * h;
                // broad gusts rolling across the island along the wind
                float2 windDir = float2(0.912, 0.41); float lean = 0, boost = 1;
                if (dot(_LingmuWind.xy, _LingmuWind.xy) > 0.01) { windDir = normalize(_LingmuWind.xy); lean = _LingmuWind.z; boost = max(_LingmuWind.w, 0); }
                float wave = sin(dot(origin.xz, windDir) * 0.42 - _Time.y * 1.25) * 0.5 + 0.5;
                float wave2 = sin(dot(origin.xz, float2(-0.37, 0.93)) * 0.23 - _Time.y * 0.55) * 0.5 + 0.5;
                float gust = wave * wave * wave * (0.55 + 0.45 * wave2);
                float bendBy = _Gust * boost * gust + lean;
                ws.xz += windDir * (bendBy * h * h);
                ws.y -= bendBy * h * h * 0.3;
                if (_LingmuPusher.w > 0)
                {
                    float2 d = origin.xz - _LingmuPusher.xz;
                    float dist = length(d);
                    float k = saturate(1 - dist / _LingmuPusher.w);
                    k *= k * step(abs(origin.y - _LingmuPusher.y), 1.0);
                    float2 away = dist > 1e-3 ? d / dist : float2(1, 0);
                    ws.xz += away * (0.22 * k * h);
                    ws.y -= 0.18 * k * h * h;
                }
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                float2 uv = TRANSFORM_TEX(v.uv, _BaseMap);
                if (_Cells > 1.5) uv = (uv + float2(floor(r1 * 2), floor(r2 * 2))) * 0.5;
                if (_Strip > 0) uv.x = uv.x * _Strip + r1 * (1 - _Strip);
                o.uv = uv;
                o.extra = float3(v.uv.x, gust, r1 * 61.0);
                float patch = sin(origin.x * 0.21 + 1.3) * sin(origin.z * 0.17 + 0.4) * 0.5 + 0.5;   // big soft patches
                float k = saturate(lerp(r2, patch, 0.6));
                o.tint = lerp(half3(1, 1, 1), lerp(half3(0.72, 0.84, 0.8), half3(1.02, 1.0, 0.84), k), _Vary);
                o.ground = _GroundMix > 0 ? SAMPLE_TEXTURE2D_LOD(_GroundMap, sampler_GroundMap, origin.xz * _GroundST.xy + _GroundST.zw, 2).rgb : half3(1, 1, 1);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash11(float n) { return frac(sin(n) * 43758.5453); }
            float vnoise1(float x) { float i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(hash11(i), hash11(i + 1), f); }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                // 12-12 (QR, review round 9): Fine blades span ~8/266 of a strip window or ~15/512 of a tuft cell. Fade by projected width before clipping. 建议
                half bladeFade = 1.0h;
                if (_GroundMix > 0)
                {
                    float du = length(float2(ddx(i.extra.x), ddy(i.extra.x)));
                    bladeFade = smoothstep(0.5, 1.5, 0.03 / max(du, 1e-5)) * _TickContrast;
                }
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _Color;
                if (_Strip > 0) c.a *= smoothstep(0, 0.16, i.extra.x) * smoothstep(1, 0.84, i.extra.x);
                // height in the picture above the ground line (lawn cards: _Bury of the card is under the ground, and the
                // strip's solid lower part used to stand out of it as a dark band with a straight bottom)
                float rootT = saturate(((_Cells > 1.5 ? frac(i.uv.y * 2) : i.uv.y) - _Bury) / (1 - _Bury));
                if (_RootFray > 0)
                {
                    // a ragged cut line: two octaves across the card, seeded by where the clump stands
                    float seed = i.extra.z;
                    float edge = _RootFray * (0.25 + 0.75 * (vnoise1(i.extra.x * 9 + seed) * 0.65 + vnoise1(i.extra.x * 23 + seed * 1.7) * 0.35));
                    clip(rootT - edge);
                }
                // 12-12 (QR, review round 9): Drop unresolved strokes entirely so flat card pixels cannot mask the turf. 建议
                clip(min(c.a - _Cutoff, bladeFade - 1e-4h));
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1, 1, 1, 1));
                half3 up = half3(0, 1, 0);
                half ndlUp = saturate(dot(up, sun.direction)) * 0.75 + 0.25;
                half ndlSide = saturate(abs(dot(normalize(i.normalWS), sun.direction)) * 0.65 + 0.30);
                half ndl = lerp(ndlUp, ndlSide, _SideShade);
                half3 light = sun.color * ndl * sun.shadowAttenuation + SampleSH(up) * lerp(1.0, 0.78, _SideShade);
                // 12-07 (QI): cast shadows on the lawn were only a darker copy of the lit green (hue 84 vs 82); lean them a
                // little toward the sky's blue like the ground and cliff shadow tones 建议
                light *= lerp(half3(0.93h, 0.99h, 1.09h), half3(1, 1, 1), sun.shadowAttenuation);
                float tipT = _Cells > 1.5 ? frac(i.uv.y * 2) : i.uv.y;  // height inside its own picture
                // lawn cards (11-28, low camera): the lower half of the blade strip is solid green, and above the ground it read
                // as rows of flat-bottomed blocks. That half is buried (GrassField sinks each card by _Bury of its height), so
                // only separate blades stand out of the ground; heights here count from the ground line.
                tipT = saturate((tipT - _Bury) / (1 - _Bury));
                half mixG = _GroundMix * (1 - 0.55 * saturate(tipT));
                // the ragged root melts into the ground colour (where the cut leaves it)
                if (_RootFray > 0) mixG = max(mixG, saturate(1 - (rootT - _RootFray * 0.25) / (_RootFray * 1.6)) * 0.85);
                half3 albedo = lerp(c.rgb * i.tint, i.ground * 1.06, mixG);
                albedo = lerp(albedo, albedo * _TipColor.rgb * 1.3h, _TipMix * tipT * tipT);
                half shade = lerp(_RootShade, 1.05, saturate(tipT * 1.4));
                if (_RootFray > 0) shade = lerp(0.92h, shade, saturate(rootT / (_RootFray * 1.8)));   // the root no darker than the ground it melts into
                half calm = 0;
                if (_DistCalm.z > 0)
                {
                    calm = smoothstep(_DistCalm.x, _DistCalm.y, distance(i.positionWS, GetCameraPositionWS())) * _DistCalm.z;
                    albedo = lerp(albedo, i.ground * 1.03h, calm);
                    shade = lerp(shade, 0.97h, calm);
                }
                half3 col = albedo * light * shade;
                col *= 1 + _GustSheen * i.extra.y * saturate(tipT * 1.3) * (1 - calm);
                // 12-12 (QS, review round 10): Lift all channels equally above the blade midpoint, before subpixel fading and fog. 建议
                col *= 1.0h + _TipLift * smoothstep(0.50h, 0.85h, half(tipT));
                // 12-12 (QR, review round 9): On single-sample targets fade the full tip and gust contrast against the root colour with IslandTop's sun cap. 建议
                if (_AlphaToMaskAvailable == 0 && _GroundMix > 0)
                {
                    half peak = max(sun.color.r, max(sun.color.g, sun.color.b));
                    half3 turf = i.ground * light / max(1.0h, peak * 0.90h);
                    col = lerp(turf, col, bladeFade);
                    bladeFade = 1.0h;
                }
                // 12-13 (QU, review round 10): Keep blades inside the same bounded pool as their roots. No extra light loop on grass. 建议
                half value = dot(col, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * value);
                // 12-13 (QV, review round 11): Shift the shadow floor towards indigo at constant luminance. Keep the existing contact depth. 建议
                col = lerp(col, value * _LingmuNightTone.rgb, .12h * _LingmuNightTone.w);   // 12-13 (QV merge review): .25 greyed the night grass. 建议
                col += lift * lerp(1.0h, _LingmuNightTone.rgb, .50h);
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.positionWS;
                    half falloff = 1.0h - smoothstep(.12, 1.0, dot(d, d) * _LingmuFireLight.w);
                    // 12-13 (QV, review round 11): Trade cool pigment for warm light at fixed net gain, including the signed Low fallback. 建议
                    half replace = .375h * _LingmuNightTone.w;
                    half weight = abs(_LingmuPoolTint.w);
                    half3 warmTint = lerp(_LingmuPoolTint.rgb, weight.xxx, .36h * _LingmuNightTone.w);
                    col += (warmTint * ((value + lift) * (.625h + replace)) - col * (weight * replace)) * falloff;
                }
                col = MixFog(col, i.fog);
                return half4(col, bladeFade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
