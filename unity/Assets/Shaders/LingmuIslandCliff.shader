// Hand-painted gouache floating-island cliff shader:
// 12-12 (QT, precision round): A rolled turf verge above sand, rock and slate. Keep the existing six forward texture reads. 建议
// - Uses arc-length U & slope-distance V from IslandTerrain.CliffMesh to eliminate polar-angle stretching.
Shader "Lingmu/IslandCliff"
{
    Properties
    {
        _CliffRockMap ("Cliff Rock (RGB=Albedo, A=Height)", 2D) = "white" {}
        _CliffRockNormal ("Cliff Rock Normal", 2D) = "bump" {}
        _CliffVergeMap ("Top Grass Verge (RGBA)", 2D) = "white" {}
        _CliffBaseMap ("Island Base Stone (RGB=Albedo, A=Height)", 2D) = "white" {}
        _CliffBaseNormal ("Island Base Stone Normal", 2D) = "bump" {}

        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _RockTile ("Rock Tile Metres", Float) = 4.5
        _BaseScale ("Base Stone UV Mult", Float) = 0.9
        _VergeHeight ("Top Verge Drop (m)", Float) = 0.52
        _VergeBump ("Verge Normal Blend", Range(0, 1)) = 0.25
        _RockBump ("Rock Normal Scale", Range(0, 2)) = 0.85
        _BaseBump ("Base Stone Normal Scale", Range(0, 2)) = 0.75

        _BaseStartDepth ("Base Bedrock Start Depth (m)", Float) = 3.8
        _BaseEndDepth ("Base Bedrock Full Depth (m)", Float) = 5.6
        _HazeStartDepth ("Cloud Sea Haze Start (m)", Float) = 5.6
        _HazeEndDepth ("Cloud Sea Haze End (m)", Float) = 7.5
        _HazeColor ("Cloud Sea Haze Color", Color) = (0.72, 0.80, 0.89, 1)
        _CoastalCooling ("Dock bedrock cooling", Range(0, 1)) = 0
        // 12-13 (QX-G, ground/stone): Opt in only on the inhabited islands, leaving the arena backdrop soft. 建议
        [HideInInspector] _Bedding ("Bedding contrast", Float) = 0
        _MacroTint ("Macro Rock Color Drift", Range(0, 0.3)) = 0.11

        _ShadowTint ("Shadow Tone (Cool Sky)", Color) = (0.70, 0.72, 0.85, 1)
        _DeepTint ("Fold Tone", Color) = (0.56, 0.58, 0.74, 1)
        _Ambient ("Sky Ambient Fill", Range(0, 1)) = 0.22
        // 12-06 (GPT review "cut-foam island edges: a thin green lid stops against bare tan facets"): under the turf a strip
        // of dark earth, and the shade the overhanging sod throws on the wall below it
        _LipSoil ("Earth strip under the turf (m)", Float) = 0.16
        _LipShade ("Shade under the turf", Range(0, 1)) = 0.28
        _LipShadeDrop ("Shade reaches down (m)", Float) = 0.9
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_CliffRockMap);    SAMPLER(sampler_CliffRockMap);
            TEXTURE2D(_CliffRockNormal);
            TEXTURE2D(_CliffVergeMap);   SAMPLER(sampler_CliffVergeMap);
            TEXTURE2D(_CliffBaseMap);
            TEXTURE2D(_CliffBaseNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _CliffRockMap_ST;
                half4 _BaseColor;
                half4 _HazeColor;
                half4 _ShadowTint;
                half4 _DeepTint;
                float _RockTile;
                float _BaseScale;
                float _VergeHeight;
                half _VergeBump;
                half _RockBump;
                half _BaseBump;
                float _BaseStartDepth;
                float _BaseEndDepth;
                float _HazeStartDepth;
                float _HazeEndDepth;
                half _MacroTint;
                half _CoastalCooling;
                // 12-13 (QX-G, ground/stone): Share the material layout across all passes.
                half _Bedding;
                half _Ambient;
                float _LipSoil;
                half _LipShade;
                float _LipShadeDrop;
            CBUFFER_END
            // 12-13 (QU, review round 10): Bind the outdoor compensation and the Low fallback outside the material buffer.
            // 12-13 (QV, review round 11): Read the same outdoor shadow colour as the other ground receivers.
            half4 _LingmuLightShape, _LingmuPoolTint, _LingmuNightTone;
            float4 _LingmuFireLight;
            // 12-23 (Claude): what the cloud sea below shows right now (World/Backdrop), linear; w = 1 while there is one
            half4 _LingmuSeaTone;
            // 12-25 (Claude): the last two metres of the wall dissolve dot by dot into whatever lies behind them. As a flat sheet in the sea's colour they hid the
            // real cloud sea and ended in long straight edges when the camera looks down from the pier. 建议
            float Bayer2(float2 a) { a = floor(a); return frac(a.x * .5 + a.y * a.y * .75); }
            void Dissolve(float depth, float2 pixel)
            {
                float there = lerp(1, 1 - smoothstep(4.4, 6.3, depth), _LingmuSeaTone.w * _Bedding);
                clip(there - Bayer2(pixel) - Bayer2(pixel * .5) * .25 - Bayer2(pixel * .25) * .0625 - .008);
            }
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // 12-12 (QT, precision round): Separate distance down the mesh from vertical depth below this island's own lawn.
                float3 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 tangentWS : TEXCOORD3;
                half3 bitangentWS : TEXCOORD4;
                half fog : TEXCOORD5;
            };

            // 12-12 (QR, review round 9): Keep the hash products in float; mobile half can round away the fractions that select bare lobes.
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

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                VertexNormalInputs nrm = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.normalWS = half3(nrm.normalWS);
                o.tangentWS = half3(nrm.tangentWS);
                o.bitangentWS = half3(nrm.bitangentWS);
                // 12-12 (QT, precision round): Raised islands share the geology. Only the cloud fade uses world altitude.
                o.uv = float3(v.uv, -v.positionOS.y);
                o.fog = half(ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                Dissolve(i.uv.z, i.positionCS.xy);
                // 12-07 (GPT review "parallel ochre bands trace the entire rim; the island reads as stacked sheets"): the strata
                // dip and wander with a slow world-space wave, and over broad stretches fade into the sandstone's plain wash
                // (the texture's own high mip), so a band crosses some faces instead of tracing every metre of the rim. 建议
                half drift = VNoise(half2(i.positionWS.xz * 0.06h + 11.0h));
                half drift2 = VNoise(half2(i.positionWS.xz * 0.15h - 5.3h));
                float dip = (drift - 0.5h) * 0.9h + (drift2 - 0.5h) * 0.35h;
                half wash = smoothstep(0.40h, 0.70h, drift2 * 0.6h + drift * 0.4h) * 0.7h;
                // 12-12 (QT, precision round): Shorten the painted grain vertically, break up vertical columns and keep integer U repeats at both seams. 建议
                float2 rockUV = float2(i.uv.x + .045f * i.uv.z + .12f * drift2, -(i.uv.y + dip) * 1.38f / max(_RockTile, .1f));
                float2 baseUV = float2(rockUV.x, rockUV.y * _BaseScale);

                // Macro noise in world space to break horizontal rock repetition & wave the strata boundary
                half macro = VNoise(half2(i.positionWS.xz * 0.09h + i.positionWS.y * 0.07h));
                // 12-12 (QT, precision round): The painted verge turns transparent about 65% down the sheet. Place that edge on the undercut. 建议
                half shadeNoise = VNoise(half2(i.positionWS.xz / 6.0h - 3.7h));
                float roll = max(.1f, _VergeHeight * 1.16f + (shadeNoise - .5h) * .17h);
                half below = half(i.uv.y - roll);
                half skirtFade = smoothstep(-.14h, .12h, below);
                float vergeV = saturate(1.0f - .65f * i.uv.y / roll);
                float2 vergeUV = float2(i.uv.x, vergeV);

                // 6 texture samples total
                half4 rockCol  = SAMPLE_TEXTURE2D(_CliffRockMap,  sampler_CliffRockMap, rockUV);
                half3 rockN    = UnpackNormalScale(SAMPLE_TEXTURE2D(_CliffRockNormal, sampler_CliffRockMap, rockUV), _RockBump);
                // 12-13 (QX-G, ground/stone): Keep the existing coarse wash in the distance. Expose more painted planes near the landing. 建议
                half localBed = _Bedding * (1.0h - smoothstep(9.0h, 22.0h, half(distance(GetCameraPositionWS(), i.positionWS))));
                wash *= 1.0h - .44h * localBed;
                rockCol.rgb = lerp(rockCol.rgb, SAMPLE_TEXTURE2D_LOD(_CliffRockMap, sampler_CliffRockMap, rockUV, 6).rgb, wash);
                rockN = normalize(lerp(rockN, half3(0.0h, 0.0h, 1.0h), wash * 0.6h));
                // 12-12 (QT, precision round): Catch a soft light across the crown and cool the underside. Keep the mip bias on the ragged hem. 建议
                half4 vergeCol = SAMPLE_TEXTURE2D_BIAS(_CliffVergeMap, sampler_CliffVergeMap, vergeUV, skirtFade * 1.5h);
                half crown = 1.0h - smoothstep(.03h, .29h, half(i.uv.y));
                vergeCol.rgb = lerp(vergeCol.rgb, half3(.85h, .90h, .57h), .115h * crown);
                vergeCol.rgb *= lerp(half3(1, 1, 1), half3(.70h, .74h, .86h), smoothstep(-.30h, -.04h, below));
                half4 baseCol  = SAMPLE_TEXTURE2D(_CliffBaseMap,  sampler_CliffRockMap, baseUV);
                half3 baseN    = UnpackNormalScale(SAMPLE_TEXTURE2D(_CliffBaseNormal, sampler_CliffRockMap, baseUV), _BaseBump);

                // 12-12 (QT, precision round): Separate a pale sand cap and muted middle course. Bring cool slate above the haze, wandering with the painted grain. 建议
                float depth = -i.positionWS.y;
                half bed = half(i.uv.z) + (rockCol.a - .68h) * .22h;
                half sandToRock = smoothstep(1.24h, 1.68h, bed + half(dip) * .72h);
                half rockToBase = smoothstep(half(_BaseStartDepth) * .78h, half(_BaseEndDepth) * .78h, bed + (macro - .5h) * .85h);
                half3 courses = rockCol.rgb * lerp(half3(1.04h, 1.15h, 1.30h), half3(.78h, .84h, .98h), sandToRock);
                half3 stoneRGB = lerp(courses, baseCol.rgb * half3(.83h, .88h, .96h), rockToBase);
                half3 stoneDrift = lerp(half3(0.93h, 0.91h, 0.96h), half3(1.07h, 1.03h, 0.94h), macro);
                stoneRGB *= lerp(half3(1.0h, 1.0h, 1.0h), stoneDrift, _MacroTint * 5.0h);

                // 12-12 (QT, precision round): Keep the dock's cool wash relative to the rock.
                half cool = smoothstep(0.38h, half(_BaseEndDepth), half(i.uv.z)) * _CoastalCooling;
                half grey = dot(stoneRGB, half3(0.30h, 0.59h, 0.11h));
                stoneRGB = lerp(stoneRGB, grey * half3(0.78h, 0.91h, 1.06h), cool * 0.83h);

                // Roots share the wall mesh. Negative V marks bark; U varies across its lit ridges.
                half root = step(half(i.uv.y), -0.1h);
                // 12-12 (QR, review round 9): Share the smooth skirt edge with the earth and ease the undercut in over 8 cm instead of stamping a dark line. 建议
                half vergeMask = vergeCol.a * (1.0h - skirtFade);
                half3 bark = lerp(half3(.115h,.064h,.038h), half3(.31h,.185h,.09h), saturate(half(i.uv.x)));
                // 12-12 (QT, precision round): Let the soft shadow begin behind the painted hem, closing the bright gap. 建议
                half underLip = smoothstep(-.12h, .06h, below);
                // 12-12 (QQ, GPT round 8 #4): Fade the paired cliff strokes across whole bays using a world-space noise cell of 9 m 建议
                half rimNoise = VNoise(half2(i.positionWS.xz / 9.0h));
                // 12-12 (QR, review round 9): Let both contrast and physical reach disappear in the same bays, with no minimum stripe.
                half presence = smoothstep(0.30h, 0.70h, rimNoise);
                half stripeGate = underLip * presence;
                // 12-12 (QQ, GPT round 8 #4): Reuse the slower XZ drift to move the ochre falloff without moving the sod edge. Shift ±12% 建议
                half shiftFraction = (drift * 2.0h - 1.0h) * 0.12h;
                // 12-12 (QR, review round 9): Taper the shelf and its 45% feather together, with ±15% macro variation. The 1 mm guard protects only the smoothstep interval. 建议
                half soilDrop = half(_LipSoil) * presence * (0.85h + 0.30h * macro);
                half soil = stripeGate * smoothstep(0.0h, max(soilDrop * 0.45h, 0.001h), soilDrop * (1.0h + shiftFraction) - below);
                // 12-12 (QT, precision round): Even where the earth breaks up, a short reflected shadow remains under the overhang. 建议
                half shadeDrop = half(_LipShadeDrop) * (.48h + .44h * presence + .18h * drift2);
                half lipAO = underLip * (.61h + .32h * presence) * (1.0h - smoothstep(0.0h, max(shadeDrop, .001h), below));
                // 12-12 (QR, review round 9): Leave at most an 8% diffuse earth wash across bare sandstone, not a residual band of fixed width. 建议
                half earthHint = (1.0h - presence) * (1.0h - rockToBase) * 0.08h;
                stoneRGB = lerp(stoneRGB, half3(0.40h, 0.29h, 0.20h) * (0.9h + 0.2h * macro), soil * 0.85h + earthHint);
                stoneRGB *= lerp(half3(1, 1, 1), half3(0.80h, 0.82h, 0.92h), lipAO * _LipShade * 1.6h) * (1.0h - lipAO * _LipShade * 0.45h);
                // 12-13 (QX-G, ground/stone): Reuse the sampled height and slope for interrupted sediment and chipped shoulders below the green lip. 建议
                half groove = 1.0h - smoothstep(.49h, .64h, rockCol.a + .06h * drift2);
                half edge = smoothstep(.06h, .18h, rockN.y);
                stoneRGB *= 1.0h + localBed * underLip * (1.0h - rockToBase) * (.12h * edge - .15h * groove);
                // Group painted rock planes into honey faces and cool cuts. The same chipped seam
                // follows the whole island at a distance, without a second relief texture.
                half daylight = _Bedding * (1.0h - _LingmuNightTone.w);
                half sunFace = smoothstep(.54h, .76h, rockCol.a + .23h * (drift2 - .5h));
                half3 layerTint = lerp(half3(.70h, .76h, .98h), half3(1.09h, 1.10h, 1.04h), sunFace);
                stoneRGB *= lerp(half3(1, 1, 1), layerTint, daylight * (1.0h - rockToBase));
                vergeCol.rgb *= lerp(half3(1, 1, 1), half3(.60h, .75h, .89h), daylight * (1.0h - crown));
                half3 albedo = lerp(lerp(stoneRGB, vergeCol.rgb, vergeMask), bark, root) * _BaseColor.rgb;

                half3 nTS = normalize(lerp(lerp(rockN, baseN, rockToBase), half3(0.0h, 0.0h, 1.0h), vergeMask * (1.0h - _VergeBump)));
                nTS = lerp(nTS, half3(0, 0, 1), root);
                nTS.xy *= 1.0h - daylight * .46h;
                half3 nWS = normalize(i.normalWS + i.tangentWS * nTS.x + i.bitangentWS * nTS.y);

                // Gouache Half-Lambert lighting aligned with Lingmu/Toon
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(nWS, half3(sun.direction)) * 0.5h + 0.5h;
                half shade = smoothstep(0.24h, 0.68h, ndl);
                half shadow = smoothstep(0.22h, 0.76h, half(sun.shadowAttenuation));
                half lit = shade * lerp(0.48h, 1.0h, shadow);   // 12-06 (质感大修 2, 星布谷地: shadows never go dark) cast shadows keep about half the light, 建议
                half deep = smoothstep(0.42h, 0.08h, ndl);
                half3 tone = lerp(lerp(_ShadowTint.rgb, _DeepTint.rgb, deep * 0.6h), half3(1.03h, 1.00h, 0.96h), lit);
                half3 sunCol = half3(sun.color) / max(1.0h, max(half(sun.color.r), max(half(sun.color.g), half(sun.color.b))) * 0.90h);
                // 12-13 (QU, review round 10): Recover key light on sunward rock above the old sun cap. 建议
                half3 col = albedo * tone * sunCol * (1.0h + _LingmuLightShape.w * lit);

                half3 sh = half3(SampleSH(nWS));
                col += albedo * (sh * _Ambient);
                // 12-13 (QU, review round 10): Keep the cliff foot readable. Only Low needs the analytic dock falloff here. 建议
                half value = dot(col, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * value);
                // 12-13 (QV, review round 11): Shift the shadow floor towards indigo at constant luminance. Keep the existing contact depth. 建议
                col = lerp(col, value * _LingmuNightTone.rgb, .12h * _LingmuNightTone.w);   // 12-13 (QV merge review): match the ground. 建议
                col += lift * lerp(1.0h, _LingmuNightTone.rgb, .50h);
                UNITY_BRANCH if (_LingmuPoolTint.w < 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.positionWS;
                    half falloff = 1.0h - smoothstep(.12, 1.0, dot(d, d) * _LingmuFireLight.w);
                    // 12-13 (QV, review round 11): Trade cool pigment for warm light at fixed net gain, including the signed Low fallback. 建议
                    half replace = .375h * _LingmuNightTone.w;
                    half weight = abs(_LingmuPoolTint.w);
                    half3 warmTint = lerp(_LingmuPoolTint.rgb, weight.xxx, .36h * _LingmuNightTone.w);
                    col += (warmTint * ((value + lift) * (.32h + replace)) - col * (weight * replace)) * falloff;
                }

                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++)
                {
                    Light l = GetAdditionalLight(li, i.positionWS);
                    col += albedo * half3(l.color) * half(l.distanceAttenuation) * smoothstep(0.25h, 0.75h, half(dot(nWS, l.direction) * 0.5h + 0.5h)) * 0.55h;
                }
                #endif

                // Gentle cloud-sea aerial fade near island keel
                half haze = smoothstep(_HazeStartDepth, _HazeEndDepth, half(depth));
                half seaMist = smoothstep(1.65h, half(_HazeEndDepth) - 0.8h, half(depth));
                // The existing outdoor fog changes with the hour. Let the lower cliff meet that same colour at dusk.
                half3 seaColor = lerp(_HazeColor.rgb, unity_FogColor.rgb, _CoastalCooling * 0.83h);
                // 12-23 (Claude): the wall used to stop half faded in the fog's colour, a pale blue belt with a hard edge by day and a white one at night.
                // It now goes all the way into the colour of the cloud sea before its last course ends (-6.9 m).
                half sink = smoothstep(2.0h, 6.5h, half(depth));
                col = lerp(lerp(col, seaColor, lerp(haze * 0.44h, seaMist * 0.57h, _CoastalCooling)), lerp(col, _LingmuSeaTone.rgb, sink), _LingmuSeaTone.w * _Bedding);
                return half4(MixFog(col, i.fog), 1.0h);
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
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
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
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
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float depth : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.depth = -v.positionOS.y; return o; }
            half4 frag(Varyings i) : SV_Target { Dissolve(i.depth, i.positionCS.xy); return 0; }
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float depth : TEXCOORD1; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.depth = -v.positionOS.y; return o; }
            half4 frag(Varyings i) : SV_Target { Dissolve(i.depth, i.positionCS.xy); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
