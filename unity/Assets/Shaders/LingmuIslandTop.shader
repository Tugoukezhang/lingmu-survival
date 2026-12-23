// Hand-painted gouache terrain shader for island tops (Home, Expedition, Town, Gale):
// - Samples _BaseMap (IslandGround: island contour alpha clip, pond water floor & foam lace, also read by LingmuGrass)
//   and _SplatMap (R=wear, G=soil/stone, B=sand+water, A=tall grass or the inlaid fountain course).
// - Dual-frequency world-space macro variation breaks tile repetition; height-based border blending carves crisp edges.
// - Gouache Half-Lambert lighting with cool sky shadow tint aligned to Lingmu/Toon, plus cloud-shadow cookies & fog.
// 12-13 (QX-G, ground/stone): Eleven forward material reads including the packed near-field tile. No extra depth or shadow fetch. 建议
Shader "Lingmu/IslandTop"
{
    Properties
    {
        _BaseMap ("Ground Base (Alpha=Island, Water)", 2D) = "white" {}
        _SplatMap ("Splat Mask (R=Path G=Soil/Stone B=Sand/Water A=Meadow)", 2D) = "black" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _GroundZones ("Chapter Ground Zones", Float) = 0

        [HideInInspector] _Orchard ("Painted meadow and trail", Float) = 0
        _GrassMap ("Grass Base (RGB=Albedo, A=Height)", 2D) = "white" {}
        _GrassNormal ("Grass Normal", 2D) = "bump" {}
        _MeadowMap ("Grass Meadow (RGB=Albedo, A=Height)", 2D) = "white" {}
        _PathMap ("Dirt Path (RGB=Albedo, A=Height)", 2D) = "white" {}
        _SlotGMap ("Soil or Stone (RGB=Albedo, A=Height)", 2D) = "white" {}
        _SlotGNormal ("Soil or Stone Normal", 2D) = "bump" {}
        _SandMap ("Sand Shore (RGB=Albedo, A=Height)", 2D) = "white" {}
        // 12-06 (质感大修, owner: "地面的纹理也没了"): small leafy brush strokes over the lawn near the camera
        _DetailMap ("Near Grass Strokes (R, painted value 0.5 = none)", 2D) = "gray" {}
        _DetailTile ("Inv Tile Metres (Strokes)", Float) = 0.8
        _DetailStrength ("Stroke Strength", Range(0, 4)) = 0
        // 12-13 (QX-G, ground/stone): Strength, field flag and the town centre in tile metres. Other consumers default to the old surface. 建议
        [HideInInspector] _SurfaceDetail ("Ground detail", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ReliefMap ("Tufts, grit, slope XZ", 2D) = "gray" {}
        // 12-12 (QR, review round 9): Match the local GrassField without touching the other terrain layers. 建议
        _TickContrast ("Grass stroke contrast", Range(0, 1)) = 1

        // Town plaza textures serialized here so IslandTerrain can swap _SlotGMap/_SlotGNormal at runtime (never sampled directly).
        _PlazaTex ("Town Plaza (Ref)", 2D) = "white" {}
        _PlazaNormal ("Town Plaza Normal (Ref)", 2D) = "bump" {}

        _TileScales ("Inv Tile Metres (Grass, Meadow, Path, SlotG)", Vector) = (0.25, 0.222, 0.4, 1.0)
        _SandTile ("Inv Tile Metres (Sand)", Float) = 0.4
        _GrassBump ("Grass Normal Scale", Range(0, 2)) = 0.35
        _SlotGBump ("Soil/Stone Normal Scale", Range(0, 2)) = 0.75
        // 12-13 (QW, owner feedback): Only the private till meshes opt in. Other island surfaces retain their original UVs. 建议
        _FieldFurrows ("Raised farm plot", Range(0, 1)) = 0
        _Smoothness ("Damp soil sheen", Range(0, 1)) = 0
        _MacroMix ("Macro Meadow Variation", Range(0, 1)) = 0.42
        _MacroTint ("Macro Warm/Cool Tint Strength", Range(0, 0.3)) = 0.09
        _BlendDepth ("Height Blend Depth", Range(0.05, 0.6)) = 0.24

        _ShadowTint ("Shadow Tone (Cool Sky)", Color) = (0.78, 0.82, 0.94, 1)
        _DeepTint ("Fold Tone", Color) = (0.68, 0.72, 0.86, 1)
        _Ambient ("Sky Ambient Fill", Range(0, 1)) = 0.36
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SplatMap);    SAMPLER(sampler_SplatMap);
            TEXTURE2D(_GrassMap);    SAMPLER(sampler_GrassMap);
            // 12-13 (QX-G, ground/stone): Keep the paint bias off normal/tick data. The field uses its own imported sampler.
            TEXTURE2D(_GrassNormal); SAMPLER(sampler_GrassNormal);
            TEXTURE2D(_ReliefMap); SAMPLER(sampler_ReliefMap);
            TEXTURE2D(_MeadowMap);
            TEXTURE2D(_PathMap);
            // 12-13 (QX-G, ground/stone): Switching the slot to soil must also switch its filtering.
            TEXTURE2D(_SlotGMap); SAMPLER(sampler_SlotGMap);
            TEXTURE2D(_SlotGNormal);
            TEXTURE2D(_SandMap);
            TEXTURE2D(_DetailMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _TileScales;
                // 12-13 (QX-G, ground/stone): Keep radial distances in float precision on mobile.
                float4 _SurfaceDetail;
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _DeepTint;
                half _Cutoff;
                half _GroundZones, _Orchard;
                float _SandTile;
                float _DetailTile;
                half _DetailStrength;
                // 12-12 (QR, review round 9): Keep the stroke multiplier local to this island's material.
                half _TickContrast;
                half _GrassBump;
                half _SlotGBump;
                // 12-13 (QW, owner feedback): Use the same gloss value as the watered rim material.
                half _FieldFurrows, _Smoothness;
                half _MacroMix;
                half _MacroTint;
                half _BlendDepth;
                half _Ambient;
            CBUFFER_END
            // 12-13 (QW, owner feedback): Project the same island UV in every pass, regardless of plot rotation or wet submesh.
            float2 GroundUV(float2 uv, float3 localPos)
            {
                if (_FieldFurrows > 0) uv = TransformObjectToWorld(localPos).xz;
                return TRANSFORM_TEX(uv, _BaseMap);
            }
            // 12-13 (QU, review round 10): Match the stone receivers and the selected pool without material instances.
            // 12-13 (QV, review round 11): Read the same outdoor shadow colour as the other ground receivers.
            half4 _LingmuLightShape, _LingmuCastTone, _LingmuPoolTint, _LingmuNightTone;
            float4 _LingmuFireLight;
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                // 12-13 (QU, review round 10): Only the runtime island mesh has a baked contact channel.
                float2 contact : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 tangentWS : TEXCOORD3;
                half3 bitangentWS : TEXCOORD4;
                // 12-13 (QU, review round 10): Pack the contact fade with fog to reuse the same interpolator.
                half2 fogContact : TEXCOORD5;
            };

            // 12-12 (QT, precision round): As on the cliff, keep the fractional hash bits that half loses on phones.
            half Hash21(float2 p)
            {
                p = frac(p * float2(123.34f, 456.21f));
                p += dot(p, p + 45.32f);
                return half(frac(p.x * p.y));
            }

            half VNoise(half2 p)
            {
                half2 i = floor(p);
                half2 f = frac(p);
                f = f * f * (3.0h - 2.0h * f);
                half a = Hash21(i);
                half b = Hash21(i + half2(1.0h, 0.0h));
                half c = Hash21(i + half2(0.0h, 1.0h));
                half d = Hash21(i + half2(1.0h, 1.0h));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Branchless height-biased blend: strictly 0 when weight==0, strictly 1 when weight==1.
            half HeightMask(half weight, half hBase, half hOverlay, half depth)
            {
                half ma = (1.0h - weight) * 1.5h + hBase;
                half mb = weight * 1.5h + hOverlay;
                half hi = max(ma, mb) - depth;
                half wa = max(ma - hi, 0.0h);
                half wb = max(mb - hi, 0.0h);
                return wb / max(wa + wb, 1e-4h);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                VertexNormalInputs nrm = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.normalWS = half3(nrm.normalWS);
                o.tangentWS = half3(nrm.tangentWS);
                o.bitangentWS = half3(nrm.bitangentWS);
                // 12-13 (QW, owner feedback): Mounds have no contact UV. Use their rolled height to blend back to level ground. 建议
                o.uv = GroundUV(v.uv, v.positionOS.xyz);
                half weight;
                if (_FieldFurrows > 0)
                {
                    weight = smoothstep(.002, .044, v.positionOS.y);
                    o.normalWS = lerp(half3(0, 1, 0), o.normalWS, weight);
                }
                else weight = saturate(v.contact.x);
                o.fogContact = half2(ComputeFogFactor(o.positionCS.z), weight);
                return o;
            }

            // 12-13 (QX-G, ground/stone): Match Plaza's twenty wedges in metre space. The low-resolution base holds their washes, not their bevel normals. 建议
            half2 CourseBevel(float2 p, float pixel, half speck, inout half3 paint)
            {
                float radius = length(p);
                float2 radial = float2(p.x, -p.y) / radius;
                float wedge = (atan2(p.y, p.x) * .159154943f + .013f) * 20.0f;
                float side = (frac(wedge + .5f) - .5f) * (.314159265f * radius);
                float end = min(radius - 1.09f, 1.72f - radius);
                float cut = min(abs(side), end);
                float corner = max(0.0f, .043f - abs(side) - abs(end));
                cut -= corner * .44f + float(speck) * .011f;
                float feather = clamp(pixel * .45f, .003f, .026f);
                half seam = 1.0h - smoothstep(.010f - feather, .010f + feather, abs(cut));
                half shoulder = smoothstep(.003f, .019f, cut) * (1.0h - smoothstep(.019f, .049f, cut));
                // 12-13 (QX-G, ground/stone): At grazing angles the two-centimetre grout line falls below one pixel. Fade its slope with the ink. 建议
                half clarity = 1.0h - smoothstep(.026f, .079f, pixel);
                seam *= clarity; shoulder *= clarity;
                half damp = 1.0h - smoothstep(1.12f, 1.37f, radius + .07f * speck);
                half lichen = seam * smoothstep(-.14h, .30h, speck);
                paint *= 1.0h - .37h * seam + .115h * shoulder - .09h * damp + .074h * speck;
                paint = lerp(paint, paint.ggg * half3(.88h, .97h, .81h), lichen * .40h);
                float2 lip = abs(side) < end ? float2(-radial.y, radial.x) * sign(side)
                    : radial * (radius < 1.405f ? -1.0f : 1.0f);
                return half2(lip) * (shoulder * .37h);
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1-2: island silhouette clip + splat weights
                half4 baseMap = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(baseMap.a - _Cutoff);
                half4 splat = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, i.uv);

                float2 wxz = i.positionWS.xz;
                half m1 = VNoise(half2(wxz * 0.095f));
                half m2 = VNoise(half2(wxz * 0.041f + 7.3f));
                half macro = m1 * 0.62h + m2 * 0.38h;
                float2 lawnUV = wxz + (float2(m2, m1) - 0.5f) * (2.8f * _GroundZones);
                float2 meadowUV = lerp(wxz, float2(lawnUV.x * 0.83f - lawnUV.y * 0.55f,
                    lawnUV.x * 0.55f + lawnUV.y * 0.83f), _GroundZones);
                // 12-13 (QX-G, ground/stone): Slide the rotated meadow across the short grass with the existing 10.5 m wash. Leave path and gravel UVs fixed. 建议
                meadowUV += float2(m1 - m2, m1 + m2 - 1.0h) * (1.65f * _SurfaceDetail.x);
                // 3-7: world-space tiled gouache layers (RGB=albedo, A=height)
                half4 grassTex  = SAMPLE_TEXTURE2D(_GrassMap,  sampler_GrassMap, lawnUV * _TileScales.x);
                float2 tile = meadowUV * _TileScales.y;
                half4 meadowTex = SAMPLE_TEXTURE2D(_MeadowMap, sampler_GrassMap, tile);
                half4 pathTex   = SAMPLE_TEXTURE2D(_PathMap,   sampler_GrassMap, wxz * _TileScales.z);
                // 12-13 (QX-G, ground/stone): Sample each data type with its own bias.
                half4 slotGTex  = SAMPLE_TEXTURE2D(_SlotGMap,  sampler_SlotGMap, wxz * _TileScales.w);
                // Opaque gouache tiles carry no height. Keep relief at the grass/dirt boundary.
                meadowTex.a = lerp(meadowTex.a, .50h + meadowTex.g * .34h, _Orchard);
                pathTex.a = lerp(pathTex.a, .475h + pathTex.g * .26h, _Orchard);
                half4 sandTex   = SAMPLE_TEXTURE2D(_SandMap,   sampler_GrassMap, wxz * _SandTile);
                // 8-9: grass & soil/stone tangent-space normals
                // 12-13 (QX-G, ground/stone): Match the unbiased tiled normal sampler across both layers.
                half3 grassN = UnpackNormalScale(SAMPLE_TEXTURE2D(_GrassNormal, sampler_GrassNormal, lawnUV * _TileScales.x), _GrassBump);
                half3 slotGN = UnpackNormalScale(SAMPLE_TEXTURE2D(_SlotGNormal, sampler_GrassNormal, wxz * _TileScales.w), _SlotGBump);

                half variation = (macro - 0.5h) * _MacroMix;
                half meadowW = saturate(lerp(splat.a + variation, splat.a * (1.0h + variation), _GroundZones))
                    * (1.0h - splat.g * _GroundZones);
                half3 meadowTint = lerp(half3(1, 1, 1), half3(0.76h, 0.88h, 0.78h), _GroundZones);
                half3 grassCol = lerp(grassTex.rgb, meadowTex.rgb * meadowTint, meadowW);
                // 12-13 (QX-G, ground/stone): Both tiles repeat dark strokes every half tile. Share their centred value signals across the two orientations, keeping the zone palette. 建议
                #ifdef UNITY_COLORSPACE_GAMMA
                    half3 lawnMean = half3(.489h, .633h, .349h), meadowMean = half3(.649h, .707h, .361h);
                #else
                    half3 lawnMean = half3(.205h, .359h, .101h), meadowMean = half3(.380h, .458h, .109h);
                #endif
                half dab = lerp(grassTex.a - .563h, .74h * (meadowTex.a - .677h), .23h + .54h * m1);
                half3 undercoat = lerp(lawnMean, meadowMean * meadowTint, meadowW);
                grassCol = lerp(grassCol, undercoat * (1.0h + .78h * dab), .84h * half(_SurfaceDetail.x));
                grassCol = lerp(grassCol, baseMap.rgb, (0.12h + 0.08h * meadowW) * _GroundZones);
                // The shadow side of a verge shares the tree belt's turquoise. Keep the centre open.
                half fringe = smoothstep(.08h, .82h, meadowW);
                // Keep the warm tips of the sprigs even in cool tree shade. Fade the sheet edges into the underpainting.
                half2 margin = .5h - abs(frac(tile) - .5h);
                half border = smoothstep(.0h, .036h, min(margin.x, margin.y));
                // 12-23 (Claude): its strokes show in loose patches; between them lies the same colour, smoothed (a small mip of the tile).
                half3 smoothed = SAMPLE_TEXTURE2D_LOD(_MeadowMap, sampler_GrassMap, tile, 5.5).rgb;
                half3 paint = lerp(smoothed, meadowTex.rgb, lerp(.26h, .72h, smoothstep(.48h, .72h, m1))) * lerp(half3(.94h, .99h, .96h), half3(.50h, .76h, 1.05h), fringe);
                grassCol = lerp(grassCol, paint, _Orchard * border * (.75h + .17h * fringe));
                half grassH = lerp(grassTex.a, meadowTex.a, meadowW);
                half3 macroShift = lerp(half3(0.94h, 0.97h, 1.00h), half3(1.06h, 1.04h, 0.94h), macro);
                grassCol *= lerp(half3(1.0h, 1.0h, 1.0h), macroShift, _MacroTint * 5.0h);
                // 12-12 (QT, precision round): Reuse the stroke noise on a rotated 5.2 x 3.9 m grid. Fray the wash with painted height. 建议
                float2 washUV = float2(wxz.x * .16f + wxz.y * .105f, wxz.y * .215f - wxz.x * .14f);
                half wash = VNoise(half2(washUV + float2(8.1f, -1.9f)));
                // 12-13 (QX-G, ground/stone): Keep straw from redrawing the same dark ovals. Keep original heights for boundary erosion. 建议
                half pigment = .88h * wash + .12h * macro + .45h * lerp(grassTex.a - .56h, dab, half(_SurfaceDetail.x));
                // 12-12 (QT, precision round): Bring red toward green for straw, lifting blue too. The canopy/rim growth mask keeps cool pockets local. 建议
                half cool = meadowW * _GroundZones * (1.0h - smoothstep(.34h, .65h, pigment));
                half warm = smoothstep(.58h, .76h, pigment) * (1.0h - meadowW * .53h);
                // 12-12 (QT, precision round): Offset the amber sun's extra saturation only in straw. The unshadowed light colour is uniform. 建议
                half3 daylight = GetMainLight().color;
                half amber = saturate(daylight.r - daylight.g);
                half3 straw = lerp(grassCol, grassCol.ggg, half3(.80h, 0, .085h + .36h * amber)) * 1.15h;
                grassCol = lerp(grassCol, straw, warm * (1.0h - .68h * _Orchard)) * lerp(half3(1, 1, 1), half3(.69h, .82h, .98h), cool);
                // 12-12 (QT, precision round): Stretch the existing fans along the warped mowing direction, still one detail fetch. 建议
                float2 brushUV = float2(.84f * lawnUV.x + .54f * lawnUV.y, .55f * lawnUV.y - .35f * lawnUV.x) * _DetailTile;
                // 12-13 (QX-G, ground/stone): The fine ticks have their own derivative fade already.
                half stroke = SAMPLE_TEXTURE2D(_DetailMap, sampler_GrassNormal, brushUV).r;
                // Art/Ground imports as sRGB (Editor/LingmuModelImport), so a painted 0.5 samples as ~0.21: back to the painted value
                #ifndef UNITY_COLORSPACE_GAMMA
                    stroke = FastLinearToSRGB(stroke);
                #endif
                // 12-08 (QN, GPT round 7 #3: "fine lime ticks cover the turf almost uniformly and compete with the wind streak and
                // small animals; fade them before they fall below a pixel"): 70% strength, gone between 8 and 24 m 建议
                half nearW = 1.0h - smoothstep(8.0h, 24.0h, half(distance(GetCameraPositionWS(), i.positionWS)));
                // 12-12 (QT, precision round): Follow the warm patches with the same noise and measure the rotated strokes across U.
                half strokePatch = smoothstep(0.42h, 0.62h, wash);
                float strokeU = brushUV.x;
                float du = length(float2(ddx(strokeU), ddy(strokeU)));
                float strokePx = (3.3 / 512.0) / max(du, 1e-5);
                half resolved = smoothstep(0.5, 1.5, strokePx);
                grassCol *= 1.0h + (stroke - 0.5h) * _DetailStrength * 0.42h * nearW * strokePatch * resolved * _TickContrast;

                // 12-13 (QX-G, ground/stone): A four-metre signed brush tile. Break phase with the existing wash, keeping the strokes still as the lens moves. 建议
                float2 reliefUV = wxz * .25f + float2(m1, wash) * .13f;
                half4 relief = (SAMPLE_TEXTURE2D(_ReliefMap, sampler_ReliefMap, reliefUV) * 2.0h - 1.0h)
                    * (half(_SurfaceDetail.x) * nearW);
                half grassStroke = relief.r * (.64h + .36h * meadowW + .28h * strokePatch);
                // Broad washes carry the lawn at play distance. Keep the fine brushwork in small groups.
                // Follow BreezyMeadow's actual brush tips through the sun patches and the dirt shoulder.
                half dryPaint = _Orchard * (1.0h - _LingmuNightTone.w);
                half tuft = clamp(meadowTex.g - .49h, -.18h, .18h) * dryPaint;
                half patchLight = smoothstep(.35h + .055h * dryPaint, .67h - .055h * dryPaint,
                    wash * .69h + macro * .31h + dab * .24h + tuft * .91h);
                // 12-23 (Claude): a calm lawn. The washes stay wide but closer in value, and strokes gather in the patches instead of covering everything.
                half3 glaze = lerp(half3(.70h, .84h, .88h), half3(.96h, 1.06h, .95h), patchLight);
                glaze *= 1.0h + tuft * half3(.45h, .24h, -.12h);
                half daylightWeight = half(_SurfaceDetail.x) * (1.0h - .75h * _LingmuNightTone.w);
                grassCol *= lerp(half3(1, 1, 1), glaze, daylightWeight);
                grassCol *= 1.0h + grassStroke * lerp(.05h, .22h, strokePatch);

                // Height-eroded transitions: path -> grass, slotG (farm soil / town plaza) -> grass+path, sand -> shoreline
                // 12-13 (QX-G, ground/stone): Part the verge along tuft tips, leave path centres packed and both solid endpoints untouched. 建议
                half shoulder = splat.r * (1.0h - splat.r) * 4.0h;
                half wear = saturate(splat.r + shoulder * (.13h * relief.g - .31h * grassStroke));
                half pathW = lerp(HeightMask(wear, grassH, pathTex.a, _BlendDepth), wear, 0.54h * _GroundZones);
                pathW = lerp(pathW, smoothstep(.15h, .85h, pathW - shoulder * tuft * .68h), dryPaint * .74h);
                half3 packedDirt = lerp(pathTex.rgb * (0.96h - 0.05h * _GroundZones + 0.08h * m1),
                    baseMap.rgb, 0.48h * _GroundZones - 0.24h * dryPaint);
                // Keep the trail's original pebble marks instead of a continuous airbrushed shoulder.
                packedDirt *= 1.0h + dryPaint * clamp(pathTex.g - .34h, -.15h, .11h);
                // 12-13 (QX-G, ground/stone): Short flecks accumulate in the shoulder and spare the trampled centre. 建议
                packedDirt *= 1.0h + relief.g * (.10h + .22h * shoulder);
                packedDirt *= lerp(half3(1,1,1), half3(1.04h,1.11h,1.36h) * (1.0h - .17h * shoulder), _Orchard);
                half3 albedo = lerp(grassCol, packedDirt, pathW);
                half curH = lerp(grassH, pathTex.a, pathW);

                // 12-13 (QX-G, ground/stone): The planted edge can break into lawn without touching footsteps or the dry expansion plot. 建议
                half field = half(_SurfaceDetail.y);
                half slotMask = saturate(splat.g - field * grassStroke * splat.g * (1.0h - splat.g) * .86h);
                half slotGW = HeightMask(slotMask, curH, slotGTex.a, _BlendDepth * 0.85h);
                half fountainCourse = _GroundZones * smoothstep(0.50h, 0.90h, min(splat.g, splat.a));
                half3 paving = lerp(slotGTex.rgb, baseMap.rgb, fountainCourse);
                // 12-13 (QX-G, ground/stone): Share the same clods on flat soil and on both plot submeshes. 建议
                paving *= 1.0h + .22h * field * relief.g;
                // 12-13 (QX-G, ground/stone): Evaluate polar cuts only in the annulus. Keep plaza joint detail separate from farmhouse furrows using the same splat channels. 建议
                half2 masonry = half2(0, 0);
                half town = step(.5f, _SurfaceDetail.z);
                float2 q = float2(wxz.x, -wxz.y) - _SurfaceDetail.zw;
                float radius2 = dot(q, q);
                float2 footprint = fwidth(wxz);
                half ring = town * smoothstep(.70h, .94h, fountainCourse);
                UNITY_BRANCH if (town > 0 && radius2 > 1.06f && radius2 < 3.18f)
                {
                    half3 inset = paving;
                    masonry = CourseBevel(q, max(footprint.x, footprint.y), relief.g, inset) * ring;
                    paving = lerp(paving, inset, ring);
                }
                paving *= 1.0h + town * (1.0h - ring) * (.086h * relief.g - .095h * (1.0h - slotGTex.a));
                // 12-13 (QW, owner feedback): Use the local row wash and the mound normals instead of a second, blurred rake.
                albedo = lerp(albedo, paving, slotGW);
                curH = lerp(curH, slotGTex.a, slotGW);

                half sandRaw = saturate(splat.b * 2.0h);
                // 12-13 (QX-G, ground/stone): Let a few clumps reach the dry bank. Keep the shoreline and underwater blend driven by the original blue mask. 建议
                half bank = saturate(sandRaw - .76h * grassStroke * sandRaw * (1.0h - sandRaw));
                half sandW = HeightMask(bank, curH, sandTex.a, _BlendDepth);
                albedo = lerp(albedo, sandTex.rgb * (1.0h + relief.g * .14h), sandW);

                // Pond water floor & shoreline foam lace encoded in B > 0.5
                half waterW = saturate((splat.b - 0.5h) * 3.125h);
                // 12-13 (QW, owner feedback): Keep pebble strokes visible under water instead of replacing the entire sand layer with silt. 建议
                half3 bed = lerp(baseMap.rgb, sandTex.rgb * half3(.65h, .80h, .92h), .52h);
                albedo = lerp(albedo, bed, waterW);
                // 12-13 (QW, owner feedback): Turn the same clods into damp soil only inside the roll. The edge reveals the real field or expansion grass. 建议
                half turned = 0.0h;
                if (_FieldFurrows > 0)
                {
                    // 12-13 (QW, owner feedback): Break up the transition without allowing even the lightest clods to tint the outside edge. 建议
                    half roll = i.fogContact.y;
                    turned = smoothstep(.04h, .94h, roll + (slotGTex.g - .16h) * 3.4h * roll * (1.0h - roll));
                    // 12-13 (QX-G, ground/stone): Only the watered material has a nonwhite tint. Pool pigment in the lows and roll it off at a broken lip. 建议
                    half damp = saturate((1.0h - _BaseColor.r) * 6.0h) * field;
                    half rim = 4.0h * roll * (1.0h - roll);
                    half clay = 1.0h + .22h * field * relief.g - damp * rim * (.17h - .13h * relief.g);
                    clay += damp * .09h * smoothstep(.38h, .85h, relief.g);
                    albedo = lerp(albedo, slotGTex.rgb * _BaseColor.rgb * (.88h * clay), turned);
                    slotGW = lerp(slotGW, 1.0h, turned);
                }
                else albedo *= _BaseColor.rgb;

                // Blend normals and transform to world space
                // 12-13 (QX-G, ground/stone): The inherited farm normal does not describe this colour map. Add the packed slopes in world XZ below. 建议
                slotGN.xy *= lerp(1.0h - 0.78h * fountainCourse * (1.0h - field), 1.0h - ring, town);
                // 12-13 (QW, owner feedback): Blend only the measured bump as the actual mesh already slopes across each ridge.
                half3 nTS = normalize(lerp(grassN * (1.0h - pathW * 0.5h), slotGN, slotGW));
                nTS = lerp(nTS, half3(0.0h, 0.0h, 1.0h), saturate(sandW + waterW));
                // 12-13 (QX-G, ground/stone): World-aligned soil slopes survive plot yaw. Keep them off paving and below the waterline. 建议
                half2 grit = relief.ba * lerp(pathW * (.06h + .095h * shoulder), .17h * field, slotGW) * (1.0h - sandW);
                // 12-13 (QX-G, ground/stone): Let the rolled edge face its own joint. Suppress dry aggregate below the water plane. 建议
                grit += masonry * slotGW + relief.ba * (.095h * sandW * (1.0h - waterW));
                half3 nWS = normalize(i.normalWS + i.tangentWS * nTS.x + i.bitangentWS * nTS.y + half3(grit.x, 0, grit.y));

                // Gouache Half-Lambert lighting aligned with Lingmu/Toon
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(nWS, half3(sun.direction)) * 0.5h + 0.5h;
                half shade = smoothstep(0.24h, 0.68h, ndl);
                half shadow = smoothstep(0.22h, 0.76h, half(sun.shadowAttenuation));
                // 12-13 (QU, review round 10): Form shade and the separate cast tone use the same sun.
                half lit = shade;
                half deep = smoothstep(0.42h, 0.08h, ndl);
                half3 tone = lerp(lerp(_ShadowTint.rgb, _DeepTint.rgb, deep * 0.55h), half3(1.03h, 1.00h, 0.96h), lit);
                // 12-13 (QU, review round 10): Bring back the lost key after sun normalisation. Preserve the evening cast. 建议
                half3 castTone = lerp(half3(.58h, .63h, .88h), _LingmuCastTone.rgb, _LingmuLightShape.x);
                tone *= lerp(castTone, half3(1, 1, 1), max(shadow, _LingmuCastTone.w));
                half3 sunCol = half3(sun.color) / max(1.0h, max(half(sun.color.r), max(half(sun.color.g), half(sun.color.b))) * 0.90h);
                half3 col = albedo * tone * sunCol * (1.0h + _LingmuLightShape.w);

                half3 sh = half3(SampleSH(nWS));
                col += albedo * (sh * _Ambient);

                // 12-13 (QV, review round 11): Apply contact before the night floor to retain texture in overlapping shadows.
                // 12-13 (QW, owner feedback): Keep contact on terrain only. The daytime wet lip catches a restrained wash of sunlight. 建议
                if (_FieldFurrows > 0)
                    col += turned * saturate(_Smoothness - .1h) * .06h * lit * shadow * sunCol;
                else col *= 1.0h - i.fogContact.y;
                half value = dot(col, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * value);
                // 12-13 (QV, review round 11): Shift dry ground towards indigo at constant luminance. Leave the painted pond bed alone. 建议
                half groundNight = _LingmuNightTone.w * (1.0h - waterW);
                col = lerp(col, value * _LingmuNightTone.rgb, .12h * groundNight);   // 12-13 (QV merge review): .25 greyed the night grass; half the cool swap keeps the green. 建议
                col += lift * lerp(1.0h, _LingmuNightTone.rgb, .50h * (1.0h - waterW));
                // 12-13 (QU, review round 10): One bounded +0.7 EV source replaces inverse-square light on the lawn, including Low. 建议
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.positionWS;
                    half falloff = 1.0h - smoothstep(.12, 1.0, dot(d, d) * _LingmuFireLight.w);
                    // 12-13 (QV, review round 11): Trade cool pigment for warm light at fixed net gain, including the signed Low fallback. 建议
                    half replace = .52h * groundNight;
                    half weight = abs(_LingmuPoolTint.w);
                    half3 warmTint = lerp(_LingmuPoolTint.rgb, weight.xxx, .19h * groundNight);
                    col += (warmTint * ((value + lift) * (.625h + replace + .31h * groundNight)) - col * (weight * replace)) * falloff;
                }
                #if defined(_ADDITIONAL_LIGHTS)
                else
                {
                    uint count = GetAdditionalLightsCount();
                    for (uint li = 0; li < count; li++)
                    {
                        Light l = GetAdditionalLight(li, i.positionWS);
                        col += albedo * half3(l.color) * half(l.distanceAttenuation) * smoothstep(0.25h, 0.75h, half(dot(nWS, l.direction) * 0.5h + 0.5h)) * 0.55h;
                    }
                }
                #endif
                return half4(MixFog(col, i.fogContact.x), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(ws, n, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                // 12-13 (QW, owner feedback): Match the colour pass in the caster.
                o.uv = GroundUV(v.uv, v.positionOS.xyz);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // 12-13 (QW, owner feedback): Match the colour pass in the depth prepass.
                o.uv = GroundUV(v.uv, v.positionOS.xyz);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // 12-13 (QW, owner feedback): Match the colour pass in the normal prepass.
                o.uv = GroundUV(v.uv, v.positionOS.xyz);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return half4(normalize(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
