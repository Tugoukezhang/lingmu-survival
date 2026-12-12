// Studio Ghibli / Ni no Kuni gouache soft-cel character shader (calibrated to 05_游戏内HUD.jpg):
// - Smooth painterly half-Lambert light wrap with warm peach subsurface scatter along the terminator
// - Luminous periwinkle-sky cool shadows (never muddy grey) + subtle meadow ground bounce on lower surfaces
// - Zero black crevice crunch (preserves delicate painted eyes, lashes, fur strands and fabric stitching)
// - Whisper-thin depth-biased warm cocoa silhouette edge so internal face/finger folds never erupt into black lines
Shader "Lingmu/Toon"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow tone (cool sky)", Color) = (0.78, 0.82, 0.94, 1)
        _DeepTint ("Fold tone", Color) = (0.66, 0.68, 0.84, 1)
        _Subsurface ("Warm terminator scatter", Color) = (1.0, 0.72, 0.54, 1)
        _Step ("Light / shadow edge", Range(0, 1)) = 0.44
        _Soft ("Edge softness", Range(0.02, 0.45)) = 0.22
        _Ambient ("Sky fill", Range(0, 1)) = 0.38
        _RimColor ("Rim light", Color) = (1, 0.96, 0.86, 1)
        _Rim ("Rim strength", Range(0, 1)) = 0.26
        _OutlineColor ("Outline (x base colour)", Color) = (0.52, 0.38, 0.32, 1)
        _OutlineWidth ("Outline width", Range(0, 0.01)) = 0.00085
        _Blink ("Blink (0 open, 1 shut)", Range(0, 1)) = 0
        _Cavity ("Crevice darkening", Range(0, 1)) = 0.12
        _Volume ("Light the overall mass (volume normals in the tangents)", Range(0, 1)) = 0
        _Brush ("Painted light edge (follows the texture strokes)", Range(0, 1.5)) = 0
        _SkyRim ("Night sky rim on dark surfaces", Range(0, 1)) = 0
        _TopLift ("Crown sky lift", Range(0, 0.5)) = 0
        _AlwaysRim ("Always-on rim", Range(0, 1)) = 0
        // 12-06 (星布谷地 lesson 2: a soft edge of sunlight peels the figure off the ground): a narrow, matte edge in the
        // surface's own sunlit colour, only on edges that turn toward the sun. Not the white additive sheen the owner
        // called oily on 11-28.
        _LitRim ("Sunlit edge (matte)", Range(0, 1)) = 0
        _EmissiveRim ("Emissive rim tint", Color) = (0, 0, 0, 1)
        // 12-12 (QQ, GPT round 8 #1): Default both effects off so shared materials keep their original look outside wild encounters.
        _FogKeep ("Unfogged colour retained", Range(0, 1)) = 0
        _Dorsal ("Dorsal shade", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only WildPet supplies the facing plane and contour strength.
        _WildAxis ("Wild front to back (object space)", Vector) = (0, 0, 0, 0)
        _OutlineFogKeep ("Unfogged outline retained", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only tagged pet atlases have pile, iris, ear thickness and a local value correction. 建议
        _Plush ("Pet paint", Range(0, 1)) = 0
        // 12-12 (QS, review round 10): Pack hardware opposite the ear and lid signal to keep the same texture budget.
        _FurMask ("Pet mask (pile, iris, metal / ear or lid, value)", 2D) = "black" {}
        _PetClosed ("Closed eye reference", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            // 12-12 (QR, review round 9): Use the body's filtering for both versions of the same eye. 建议
            TEXTURE2D(_FurMask); SAMPLER(sampler_FurMask);
            TEXTURE2D(_PetClosed);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _ShadowTint, _DeepTint, _Subsurface, _RimColor, _OutlineColor, _EmissiveRim;
                half _Step, _Soft, _Ambient, _Rim, _OutlineWidth, _Blink, _Cavity, _Volume, _Brush, _SkyRim, _TopLift, _AlwaysRim, _LitRim;
                // 12-12 (QQ, GPT round 8 #1): Append to the shared layout so every Toon pass agrees without moving existing fields.
                half _FogKeep, _Dorsal;
                // 12-12 (QR, review round 9): Use float for the plane so imported mesh scales cancel accurately.
                float4 _WildAxis;
                half _OutlineFogKeep;
                // 12-12 (QR, review round 9): Keep a common material layout across all passes.
                half _Plush;
            CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            // 12-12 (QR, review round 9): One soft shop fill matching the ground wash, using squared distance and the existing lamp clock (.04–1 fade) 建议
            float4 _LingmuShopLight, _LingmuShopTint;
            half _LingmuLamplight;
            half3 LingmuShopWash(float3 ws)
            {
                if (_LingmuShopLight.w <= 0.0 || _LingmuLamplight <= 0.0h) return half3(0, 0, 0);
                float3 d = ws - _LingmuShopLight.xyz;
                float r2 = d.x * d.x * _LingmuShopLight.w + dot(d.yz, d.yz) * _LingmuShopTint.w;
                half k = 1.0h - smoothstep(0.04, 1.0, r2);
                return half3(_LingmuShopTint.rgb) * (k * k * _LingmuLamplight);
            }
            // 12-12 (QS, review round 10): Amber bounce fades to zero with zero slope at the hearth radius, on the same lamp clock. 建议
            float4 _LingmuFireLight;
            half3 LingmuFireWash(float3 ws)
            {
                if (_LingmuFireLight.w <= 0.0 || _LingmuLamplight <= 0.0h) return half3(0, 0, 0);
                float3 d = ws - _LingmuFireLight.xyz;
                half k = saturate(1.0 - dot(d, d) * _LingmuFireLight.w);
                return half3(0.50h, 0.235h, 0.085h) * (k * k * _LingmuLamplight);
            }

            // tangentOS: the "volume normal" of the soft overall shape (Editor/LingmuModelImport.VolumeNormals), skinned with the bones
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            // 12-12 (QQ, GPT round 8 #1): Pack the dorsal mask alongside fog to avoid another mobile interpolator slot.
            // 12-12 (QR, review round 9): Pack facing into the existing fog interpolator.
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half3 fogDorsal : TEXCOORD3; float3 volWS : TEXCOORD4; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.volWS = TransformObjectToWorldNormal(v.tangentOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                // 12-12 (QQ, GPT round 8 #1): Follow the pet's own up so the painted back turns with it; feather from 0.30 建议 to 0.85 建议
                o.fogDorsal.x = ComputeFogFactor(o.positionCS.z);
                o.fogDorsal.y = smoothstep(0.30h, 0.85h, TransformObjectToWorldNormal(v.normalOS).y);   // world up: pets stand upright, and their FBX meshes may keep Blender axes (12-12 review)
                // 12-12 (QR, review round 9): Sample the same unexpanded vertex for the body and every fur layer.
                o.fogDorsal.z = clamp(dot(float4(v.positionOS.xyz, 1.0), _WildAxis), -1.0, 1.0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 12-12 (QR, review round 9): Bias only pet paint slightly finer to limit bleed from neighbouring islands. 建议
                half bias = -0.35h * _Plush;
                half4 paint = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, bias);
                half4 base = paint * _BaseColor;
                // 12-12 (QS, review round 10): Keep the original brush and rim on materials without a pet atlas. 建议
                half ear = 0.0h, glint = 0.0h, coat = 1.0h, metalMask = 0.0h;
                UNITY_BRANCH if (_Plush > 0.0h)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_FurMask, sampler_FurMask, i.uv);
                    // 12-12 (QR, review round 9): Blink swaps the entire atlas, never _Blink. Identical samples give exactly zero even on dark lids. 建议
                    half3 shut = SAMPLE_TEXTURE2D_BIAS(_PetClosed, sampler_BaseMap, i.uv, bias).rgb;
                    half3 change = abs(paint.rgb - shut);
                    half openEye = smoothstep(0.001h, 0.012h, max(change.r, max(change.g, change.b)));
                    half iris = openEye * smoothstep(0.08h, 0.32h, mask.g);
                    glint = openEye * smoothstep(0.40h, 0.91h, mask.g);
                    // 12-12 (QR, review round 9): Flatten baked patch shadows, keeping a deeper iris around the existing painted reflection. 建议
                    base.rgb *= (0.60h + 0.80h * mask.a) * (1.0h - 0.11h * (iris - glint));
                    // 12-12 (QS, review round 10): Blue is neutral at 85/255, lower for metal and higher for ear or lid. Leave room for ASTC error. 建议
                    coat = smoothstep(0.05h, 0.55h, mask.r);
                    metalMask = 1.0h - smoothstep(0.04h, 0.30h, mask.b);
                    half earOrLid = saturate(1.5h * mask.b - 0.5h);
                    half socket = smoothstep(0.04h, 0.19h, mask.g);
                    ear = earOrLid * (1.0h - socket);
                    half stitch = smoothstep(0.04h, 0.74h, earOrLid) * socket * (1.0h - openEye);
                    base.rgb = lerp(base.rgb, half3(0.042h, 0.012h, 0.007h) * _BaseColor.rgb, stitch);
                }
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                // 11-28 (owner: fur "很硬是一块", "油亮"): light the overall mass, as a painter would, not every fur clump on its
                // own; the clumps are already painted in the texture. The light edge is nudged by the painted strokes
                // (texture minus its blur), so the terminator breaks along the brushwork instead of a smooth CG gradient.
                half3 nl = normalize(lerp(n, normalize(i.volWS + 1e-5), _Volume));
                half3 near = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, 1.5).rgb * _BaseColor.rgb;
                // 12-05: clamped. The mip-biased tap reaches across UV seams into the next island of the atlas (Tripo packs
                // them edge to edge), and the jump there drew thin dark hairlines along seams, e.g. a ring round a closed
                // eye. Painted strokes stay inside the clamp (建议 0.08: about 90% of strokes measured on the pets).
                // 12-12 (QS, review round 10): Only pile breaks up the terminator. Keep seams and fittings matte. 建议
                half stroke = clamp(dot(base.rgb - near, half3(0.3, 0.59, 0.11)), -0.08, 0.08) * coat;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(nl, sun.direction) * 0.5 + 0.5 + stroke * _Brush;
                half shade = smoothstep(_Step - _Soft, _Step + _Soft, ndl);
                half shadow = smoothstep(0.28, 0.72, sun.shadowAttenuation);
                half lit = shade * lerp(0.45, 1.0, shadow);   // 12-06 (质感大修 2, 星布谷地: shadows never go dark) cast shadows keep about half the light, 建议
                half deep = smoothstep(_Step * 0.48 + _Soft, _Step * 0.48 - _Soft, ndl);
                half3 tone = lerp(lerp(_ShadowTint.rgb, _DeepTint.rgb, deep * 0.65), half3(1.03, 1.00, 0.96), lit);

                // Ghibli warm subsurface glow right across the light-to-shadow terminator
                half band = saturate(1.0 - abs(ndl - _Step) / max(_Soft * 1.35, 0.05));
                tone += _Subsurface.rgb * (band * band * 0.13 * shadow);

                half3 sunCol = sun.color / max(1.0, max(sun.color.r, max(sun.color.g, sun.color.b)) * 0.90);
                half3 col = base.rgb * tone * sunCol;

                // Soft sky ambient + gentle sunlit meadow ground bounce from below
                half3 sh = SampleSH(nl);
                half meadow = saturate(-nl.y * 0.6 + 0.2) * 0.07;
                col += base.rgb * (sh * _Ambient + half3(0.50, 0.66, 0.42) * meadow);
                col += base.rgb * saturate(nl.y * 0.6 + 0.4) * _TopLift * max(sh, half3(0.26, 0.30, 0.44));

                // Very gentle cavity accent so fur clumps read softly without darkening painted eyes or seams
                half dip = max(0, -stroke);
                col *= 1 - saturate(dip * 1.6) * _Cavity * 0.25;

                // Sky bounce on the shadow side only, in the surface's own colour: a bright additive rim on every edge
                // read as a glossy, oily sheen (owner 11-28)
                half fres = pow(saturate(1 - dot(nl, v)), 2.2);
                half rimGate = lerp(1 - lit, 1.0, _AlwaysRim);
                // 12-12 (QS, review round 10): Reduce broad coat highlights by a fifth, including the guardian's per-renderer rim override. 建议
                half sheen = coat * (1.0h - 0.20h * _Plush);
                half rim = fres * _Rim * rimGate * saturate(nl.y * 0.5 + 0.7) * sheen;
                half3 rimBase = lerp(base.rgb, max(base.rgb, half3(0.55, 0.64, 0.85)), _SkyRim);
                // 12-12 (QS, review round 10): Gate the warm and sunlit edges together so hardware only has its small glint. 建议
                col += rimBase * _RimColor.rgb * rim + _EmissiveRim.rgb * (fres * _AlwaysRim * sheen);
                half sunEdge = pow(fres, 1.5) * saturate(dot(nl, sun.direction) * 1.4 - 0.1) * shadow * _LitRim * sheen;
                col += base.rgb * sunCol * half3(1.0, 0.97, 0.90) * sunEdge;
                // 12-12 (QR, review round 9): Warm only the sunward nap. Thin ears transmit light from behind, with a broader response at grazing angles. 建议
                UNITY_BRANCH if (_Plush > 0.0h)
                {
                    half side = dot(nl, sun.direction);
                    // 12-12 (QS, review round 10): Match the root of the translucent pile. 建议
                    half nap = fres * saturate(side * 1.45h) * 0.12h * sheen;
                    half through = ear * saturate(0.32h - side) * (0.38h + 0.62h * fres);
                    col += sunCol * shadow * (base.rgb * half3(1.0h, 0.80h, 0.63h) * nap
                                           + half3(0.18h, 0.063h, 0.034h) * through);
                    // 12-12 (QR, review round 9): Let the painted catch-light respond softly to the key without adding gloss to the rest of the face. 建议
                    half catchLight = saturate(dot(n, SafeNormalize(v + sun.direction)));
                    half gleam = glint * (0.22h + 0.55h * catchLight * catchLight * shadow);
                    col += saturate(half3(1.0h, 0.98h, 0.94h) - col) * gleam;
                    // 12-12 (QS, review round 10): Reuse the eye half-vector on the actual bevels. A tight, shadowed spot leaves the rest matte. 建议
                    half spot = metalMask * smoothstep(0.97h, 0.997h, catchLight) * shadow * saturate(sunCol.g) * 0.33h;
                    col += saturate(half3(1.0h, 0.95h, 0.82h) - col) * spot;
                }

                #if defined(_ADDITIONAL_LIGHTS)
                // 12-12 (QS, review round 10): Use the same soft coat normal for local lights to avoid relighting each tuft separately.
                half3 fillNormal = lerp(n, nl, _Plush * coat);
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++)
                {
                    Light l = GetAdditionalLight(li, i.positionWS);
                    // 12-12 (QS, review round 10): Retain the original falloff and the surface normal outside the pile. 建议
                    col += base.rgb * l.color * l.distanceAttenuation * smoothstep(0.3, 0.75, dot(fillNormal, l.direction) * 0.5 + 0.5) * 0.55;
                }
                #endif
                // 12-12 (QQ, GPT round 8 #1): Darken the finished lighting as matte paint (0.14 建议), then restore a share of that colour through fog.
                // 12-12 (QR, review round 9): Warm the painted body and fur together before dorsal shading and fog.
                col += base.rgb * LingmuShopWash(i.positionWS);
                // 12-12 (QS, review round 10): Warm the coat and its painted base before fog.
                col += base.rgb * LingmuFireWash(i.positionWS);
                col *= 1.0h - 0.14h * i.fogDorsal.y * _Dorsal;
                col = lerp(MixFog(col, i.fogDorsal.x), col, _FogKeep);
                // 12-12 (QR, review round 9): Keep the ±8% cue through fog, warming only the front by 1–2% 建议
                half front = i.fogDorsal.z;
                col *= 1.0h + 0.08h * front + half3(0.01h, 0.0h, -0.02h) * max(front, 0.0h);
                // 12-12 (QR, review round 9): Feather roughly one pixel inward on rounded edges, capped at 20% shade on wild coats 建议
                half grazing = abs(dot(nl, v));
                half contour = 1.0h - smoothstep(0.0h, clamp(2.0h * fwidth(grazing), 0.08h, 0.45h), grazing);
                col *= 1.0h - 0.20h * contour * _OutlineFogKeep;
                return half4(col, 1);
            }
            ENDHLSL
        }

        // Whisper-thin outer silhouette outline pushed back in clip depth so internal crevices (eyes, mouth, fingers) never poke through
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                // Smooth radial blend prevents split-normal gaps and spiky hair/ear artefacts
                float3 radial = normalize(v.positionOS.xyz - float3(0, 0.35, 0) + 1e-5);
                float3 nOS = normalize(lerp(v.normalOS, radial, 0.32));
                float4 cs = TransformObjectToHClip(v.positionOS.xyz);
                float3 nCS = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(nOS));
                float2 off = normalize(nCS.xy + 1e-5) * _OutlineWidth * min(cs.w, 6.5);
                off.x *= _ScreenParams.y / _ScreenParams.x;
                cs.xy += off * 2.0;
                // Bias away from camera so interior folds never bleed onto front faces!
                #if UNITY_REVERSED_Z
                cs.z = max(0, cs.z - 0.0018 * cs.w);
                #else
                cs.z = min(cs.w, cs.z + 0.0018 * cs.w);
                #endif
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(cs.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half3 warmInk = lerp(half3(0.36, 0.25, 0.20), base * _OutlineColor.rgb, 0.65);
                // 12-12 (QR, review round 9): Hold more ink through fog and deepen it by up to 12%, without widening the geometry 建议
                warmInk = lerp(MixFog(warmInk, i.fog), warmInk, max(_FogKeep, _OutlineFogKeep));
                warmInk *= 1.0h - 0.12h * _OutlineFogKeep;
                return half4(warmInk, 1);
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
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half4 frag(Varyings i) : SV_Target { return 0; }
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
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
