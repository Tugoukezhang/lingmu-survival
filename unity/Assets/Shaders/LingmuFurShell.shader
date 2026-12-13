// 12-06 (质感大修 2, owner: "毛发顺滑……宠物毛发还有那个 boss 毛发一定要做好"): the fur was only painted into the texture,
// so every pet's outline was a smooth plastic shell. This is one fur SHELL: the body drawn again a little further out along
// its soft volume normal and combed downward, keeping fewer strands the further out it is (World/Fur.cs stacks several).
// - Locks come from a 3D noise on the BIND-POSE position (UV3, Editor/LingmuFurBake.cs): it never swims while
//   the rig moves and never breaks at the thousands of seams in a Tripo atlas.
// - Each strand takes the painted colour under it, darker at the root, lighter at the tip, lit like the toon body
//   (same half-Lambert, cool shadow tones, sky fill), so the fringe reads as the same plush, not a grey halo.
// - Shells show mostly at the silhouette (fresnel): faces stay clean and the outline turns soft and fluffy. A per-model
//   mask (tools/art/make_fur_masks.py) keeps fur off eyes, noses and metal.
// Transparent, no depth write, drawn after the sky (queue 2510 + shell) from the innermost shell out. No shadows.
Shader "Lingmu/FurShell"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        // 12-12 (QS, review round 10): Share the body's packed blue channel without a second lookup.
        _FurMask ("Pet mask (pile, iris, metal / ear or lid, value)", 2D) = "white" {}
        _Plush ("Pet paint", Range(0, 1)) = 0
        // 12-13 (QW, owner feedback): Keep the guardian and people on their original lighting even when they use masks. 建议
        [HideInInspector] _PetCoat ("Pet light", Float) = 0
        // 12-13 (QW, owner feedback): Only the struck renderer opts into this short warm pulse. 建议
        // 12-13 (QW, owner feedback): Default to the old apricot hue. Zero strength leaves non-arena pets untouched. 建议
        [HideInInspector] _GaleHit ("Gale contact light", Range(0, 1)) = 0
        [HideInInspector] _GaleHitTint ("Gale element light", Vector) = (1, 0.51, 0.18, 1)
        _Shell ("Shell (0 root .. 1 tip)", Range(0, 1)) = 0.5
        _FurLength ("Fur length (m, World/Fur.cs sets it from the model height)", Float) = 0.01
        _Density ("Locks per model height", Float) = 80
        _Comb ("Comb (tips droop)", Range(0, 1)) = 0.35
        _Inner ("Fur facing the camera", Range(0, 1)) = 0.1
        _ShadowTint ("Shadow tone (cool sky)", Color) = (0.76, 0.79, 0.96, 1)
        _DeepTint ("Fold tone", Color) = (0.62, 0.6, 0.8, 1)
        _Step ("Light / shadow edge", Range(0, 1)) = 0.44
        _Soft ("Edge softness", Range(0.02, 0.45)) = 0.12
        _Ambient ("Sky fill", Range(0, 1)) = 0.46
        // 12-12 (QT, precision round): Fur.Apply copies these body controls before any battle renderer overrides. 建议
        _TopLift ("Crown sky lift", Range(0, 0.5)) = 0
        _Rim ("Rim strength", Range(0, 1)) = 0
        _LitRim ("Key edge pale tint", Range(0, 1)) = 0
        _SkyRim ("Night shadow edge", Range(0, 1)) = 0
        _AlwaysRim ("Guardian tint weight", Range(0, 1)) = 0
        _RimColor ("Rim light", Color) = (1, 0.96, 0.86, 1)
        _EmissiveRim ("Emissive rim tint", Color) = (0, 0, 0, 1)
        _Subsurface ("Warm terminator scatter", Color) = (1, 0.72, 0.54, 1)
        // 12-12 (QT, precision round): Head centre and radius in UV3 units. Eye line stores half spacing, inverse iris size, forward sign and closed-atlas availability. 建议
        _HeadSphere ("Head sphere (bind space)", Vector) = (0, 0, 0, 0)
        _EyeLine ("Iris placement", Vector) = (0, 0, 0, 0)
        // 12-12 (QT, precision round): Atlas-specific finishes without another texture lookup. 建议
        _Finish ("Sailor, plum, cap, lenses", Vector) = (0, 0, 0, 0)
        // 12-12 (QQ, GPT round 8 #1): Keep cached shell materials unchanged unless a wild renderer opts in.
        _FogKeep ("Unfogged colour retained", Range(0, 1)) = 0
        _Dorsal ("Dorsal shade", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only WildPet supplies the facing plane and contour strength.
        _WildAxis ("Wild front to back (object space)", Vector) = (0, 0, 0, 0)
        _OutlineFogKeep ("Unfogged outline retained", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FurShell"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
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
            // 12-13 (QV, review round 11): Match the opaque body's single source and night clock on every shell.
            float4 _LingmuFireLight;
            half4 _LingmuPoolTint, _LingmuLightShape, _LingmuNightTone;

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FurMask); SAMPLER(sampler_FurMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _FurMask_ST;
                half4 _BaseColor, _ShadowTint, _DeepTint;
                float _Shell, _FurLength, _Density, _Comb;
                half _Inner, _Step, _Soft, _Ambient;
                // 12-12 (QQ, GPT round 8 #1): Append the wild controls without disturbing existing material offsets.
                half _FogKeep, _Dorsal;
                // 12-12 (QR, review round 9): Use float for the plane so imported mesh scales cancel accurately.
                float4 _WildAxis;
                half _OutlineFogKeep;
                // 12-12 (QR, review round 9): Only packed masks carry the local paint correction.
                half _Plush;
                // 12-13 (QW, owner feedback): Material switch shared by every pass.
                half _PetCoat;
                // 12-12 (QT, precision round): Match the body's edge and wrap settings without another texture.
                half _TopLift, _Rim, _LitRim, _SkyRim, _AlwaysRim;
                half4 _RimColor, _EmissiveRim, _Subsurface;
                // 12-12 (QT, precision round): Retain precision across differently scaled character meshes.
                float4 _HeadSphere, _EyeLine;
                // 12-12 (QT, precision round): Keep finish controls on the shared material.
                half4 _Finish;
                // 12-13 (QW, owner feedback): Keep the material layout consistent for every pass.
                // 12-13 (QW, owner feedback): Keep contact colour in the existing material buffer.
                half _GaleHit;
                half4 _GaleHitTint;
            CBUFFER_END

            // 12-12 (QT, precision round): UV3 holds bind-pose object coordinates. Limit the sphere to the muzzle and cheeks, fading out towards the fringe, ears and collar. 建议
            half FaceVolume(float3 bind, inout float3 volume, out float2 faceXY)
            {
                faceXY = 0;
                if (_HeadSphere.w <= 0.0) return 0.0h;
                float3 q = (bind - _HeadSphere.xyz) / _HeadSphere.w;
                // 12-13 (QW, owner feedback): At the sphere centre a radial direction is undefined. Keep the valid welded normal. 建议
                if (_PetCoat > 0.0h && dot(q, q) < 1e-6) return 0.0h;
                faceXY = float2(-q.x * _EyeLine.z, -q.z);
                half face = smoothstep(0.22, 0.54, q.y * _EyeLine.z) * (1.0 - smoothstep(1.0, 1.65, dot(q, q)));
                face *= smoothstep(-0.44, -0.10, q.z) * (1.0 - smoothstep(0.47, 0.83, q.z));
                // 12-13 (QW, owner feedback): Soften adjacent tufts over the cranium without turning recessed folds or distant tips outward. 建议
                float3 radial = TransformObjectToWorldNormal(q);
                half blend = face * 0.88h;
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half crown = 1.0h - smoothstep(1.0, 2.15, dot(q, q));
                    blend = max(blend, 0.32h * crown * smoothstep(-0.60h, 0.15h, dot(volume, radial)));
                }
                volume = lerp(volume, radial, blend);
                return face;
            }

            // 12-12 (QT, precision round): Slightly diffuse the dye in reflected sky light. Lift dark pigments at night only where the ambient probe reaches them. 建议
            half3 SkyPaint(half3 pigment, half night)
            {
                half3 bounce = lerp(pigment, dot(pigment, half3(0.30h, 0.59h, 0.11h)), 0.08h);
                return bounce + saturate(0.12h - bounce) * (0.20h * night);
            }

            // 12-12 (QT, precision round): Wrap only pile, soften self-shadow on the face, and keep a warm minimum reflectance under the brow. 建议
            half3 ToonTone(half ndl, half side, half shadow, half face, half pile)
            {
                half shade = smoothstep(_Step - _Soft, _Step + _Soft, ndl);
                // 12-13 (QW, owner feedback): A round wrap and a broad peach shoulder avoid a bright crease at the terminator. 建议
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half diffuse = lerp(shade, saturate((side + 0.58h) / 1.58h), 0.60h * pile);
                    half light = diffuse * lerp(0.60h, 1.0h, lerp(shadow, 1.0h, face * 0.90h));
                    half fold = saturate(-side) * (1.0h - face) * 0.55h;
                    half3 violet = lerp(_ShadowTint.rgb, _DeepTint.rgb, fold);
                    half warmth = shade * (1.0h - shade) * 0.26h * shadow * (1.0h - 0.60h * face);
                    return lerp(violet, half3(1.02h, 1.0h, 0.98h), light) + _Subsurface.rgb * warmth;
                }
                half wrap = saturate((side + 0.38h) / 1.38h);
                shade = lerp(shade, wrap, 0.52h * pile);
                half lit = shade * lerp(0.45h, 1.0h, lerp(shadow, 1.0h, face * 0.90h));
                half deep = 1.0h - smoothstep(_Step * 0.48h - _Soft, _Step * 0.48h + _Soft, ndl);
                half3 tone = lerp(lerp(_ShadowTint.rgb, _DeepTint.rgb, deep * 0.65h), half3(1.03h, 1.0h, 0.96h), lit);
                half band = saturate(1.0h - abs(ndl - _Step) / max(_Soft * 1.35h, 0.05h));
                tone += _Subsurface.rgb * (band * band * 0.13h * shadow * (1.0h - face));
                return lerp(tone, max(tone, half3(0.74h, 0.69h, 0.72h)), face);
            }

            // 12-12 (QT, precision round): Lift only dark dyed pile towards sRGB #623474 in linear space. Keep the same dye through the tips. 建议
            half3 PlumPile(half3 dye, half coat)
            {
                half dark = 1.0h - smoothstep(0.10h, 0.24h, max(dye.r, dye.b));
                return dye + max(0.0h, half3(0.122h, 0.034h, 0.175h) * _BaseColor.rgb - dye) * (0.72h * dark * coat);
            }

            // 12-12 (QT, precision round): A single matte edge. LitRim controls the pale tint. Legacy guardian accents stay inside the same light mask. 建议
            half3 CoatEdge(half3 pigment, half3 sunCol, half side, half grazing, half up, half shadow, half night, half pile)
            {
                // 12-13 (QW, owner feedback): A matte fibre lobe wraps into shadow. Its energy tracks the sun and actual night sky. 建议
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half band = smoothstep(0.34h, 0.98h, grazing);
                    half scatter = saturate(0.60h + 0.40h * side) * (0.48h + 0.52h * shadow);
                    half3 wool = lerp(pigment, 1.0h, _LitRim + 0.14h);
                    half3 fibre = sunCol * lerp(_RimColor.rgb, half3(0.86h, 0.93h, 1.0h), night);
                    half keyEdge = band * _Rim * saturate(side + 0.22h) * shadow;
                    half skyEdge = night * _SkyRim * band * saturate(up + 0.65h);
                    return wool * (fibre * (keyEdge + grazing * grazing * pile * scatter)
                        + half3(0.53h, 0.69h, 0.94h) * skyEdge);
                }
                half edge = smoothstep(0.46h, 0.90h, grazing);
                half key = smoothstep(0.0h, 0.52h, side) * shadow;
                // 12-12 (QT, precision round): Keep the moon's blue key and cap the arena's stronger override inside the same band. 建议
                half3 tint = lerp(_RimColor.rgb, half3(0.86h, 0.93h, 1.0h), night);
                half3 keyLight = lerp(pigment, 1.0h, _LitRim) * tint + _EmissiveRim.rgb * _AlwaysRim;
                half3 rim = keyLight * sunCol * (edge * key * min(_Rim, 0.42h));
                half sky = edge * night * _SkyRim * saturate(up + 0.65h) * smoothstep(0.0h, 0.45h, -side);
                rim += half3(0.53h, 0.69h, 0.94h) * lerp(pigment, 1.0h, 0.42h) * sky;
                // 12-12 (QT, precision round): Broad diffuse fibre scattering tracks the dyed pile and fades with the key. No specular lobe. 建议
                half fuzz = grazing * grazing * pile * saturate(0.56h + 0.44h * side) * shadow;
                return rim + lerp(pigment, 1.0h, 0.16h) * half3(1.0h, 0.91h, 0.83h) * sunCol * fuzz;
            }

            // 12-12 (QT, precision round): UV3 is in mesh Y units. Fur.Apply converts the density using the actual standing height. 建议
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float3 bind : TEXCOORD2; };
            struct Varyings
            {
                // 12-13 (QW, owner feedback): Carry the same bind height as the body in the spare UV lane.
                float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 positionWS : TEXCOORD1;
                // 12-12 (QQ, GPT round 8 #1): Share the fog interpolator with the dorsal mask to keep the mobile slot count unchanged.
                // 12-12 (QR, review round 9): Pack facing into the existing fog interpolator.
                // 12-12 (QT, precision round): Carry cheek weight with fog, leaving the strand coordinates intact. 建议
                half3 grow : TEXCOORD2; float3 bind : TEXCOORD3; half4 fogDorsal : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                half3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
                // 12-12 (QT, precision round): Degenerate volume tangents must not push all locks in a single direction. Grow along the surface before smoothing face light. 建议
                float3 t = v.tangentOS.xyz;
                float3 vol = dot(t, t) > 1e-6 ? TransformObjectToWorldNormal(t) : n;
                half3 grow = normalize(lerp(n, vol, 0.78h));
                float2 faceXY;
                o.fogDorsal.w = FaceVolume(v.bind, vol, faceXY);
                float k = _Shell;
                ws += grow * (_FurLength * k);
                ws.y -= _FurLength * _Comb * k * k;   // combed: the tips settle downward
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                // 12-12 (QT, precision round): Match the body's volume blend at the base of each lock. 建议
                o.grow = lerp(n, normalize(vol), lerp(0.90h, 1.0h, o.fogDorsal.w));
                // 12-13 (QW, owner feedback): Reuse the body's face height without adding mesh attributes.
                o.bind = v.bind * _Density;
                o.uv = float3(TRANSFORM_TEX(v.uv, _BaseMap), faceXY.y);
                // 12-12 (QQ, GPT round 8 #1): Match the body's soft shape using the base object normal, independent of shell growth and combing (0.30 建议 to 0.85 建议).
                o.fogDorsal.x = ComputeFogFactor(o.positionCS.z);
                // 12-13 (QW, owner feedback): Use the welded shape for sky and dorsal fill too, with the existing zero-tangent fallback. 建议
                o.fogDorsal.y = smoothstep(0.30h, 0.85h, lerp(n.y, vol.y, _PetCoat));
                // 12-12 (QR, review round 9): Sample the same unexpanded vertex for the body and every fur layer.
                o.fogDorsal.z = clamp(dot(float4(v.positionOS.xyz, 1.0), _WildAxis), -1.0, 1.0);
                return o;
            }

            float hash31(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            // 12-12 (QR, review round 9): One coherent bind-space octave keeps adjacent layers on the same clump at phone scale.
            float vnoise(float3 q)
            {
                float3 c = floor(q), f = frac(q);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(hash31(c), hash31(c + float3(1, 0, 0)), f.x);
                float b = lerp(hash31(c + float3(0, 1, 0)), hash31(c + float3(1, 1, 0)), f.x);
                float d = lerp(hash31(c + float3(0, 0, 1)), hash31(c + float3(1, 0, 1)), f.x);
                float e = lerp(hash31(c + float3(0, 1, 1)), hash31(c + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(d, e, f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half k = _Shell;
                // 12-12 (QT, precision round): The imported vertical axis is Z. Fade unresolved locks to stable coverage across all layers and keep hardware and eyelids bare. 建议
                float3 q = i.bind * float3(1.0, 1.0, 0.72);
                // 12-12 (QT, precision round): Skip the eight noise hashes when the projected lock has already faded to its mean. 建议
                half fade = smoothstep(0.30, 0.95, length(fwidth(q)));
                half s = 0.5h;
                UNITY_BRANCH if (fade < 1.0h) s = lerp(vnoise(q), 0.5h, fade);
                // 12-13 (QW, owner feedback): Spread coverage across more of the lock and ease the last layer into the background. 建议
                half4 mask = SAMPLE_TEXTURE2D_BIAS(_FurMask, sampler_FurMask, i.uv.xy, -0.45h);
                half pile = mask.r * lerp(1.0h, smoothstep(0.04h, 0.30h, mask.b) * (1.0h - smoothstep(0.04h, 0.19h, mask.g)), _Plush);
                half a = smoothstep(0.02h, 0.45h + 0.15h * _PetCoat, s + 0.20h - (0.55h - 0.08h * _PetCoat) * k);
                a *= pile * smoothstep(0.0h, 0.48h, pile - 0.44h * k);
                half3 n = normalize(i.grow);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                // 12-12 (QT, precision round): Let the outer mobile layer survive the taper, keeping the front of each face clear. 建议
                half fres = 1.0h - saturate(abs(dot(n, v)));
                // 12-13 (QW, owner feedback): A lighter shoulder keeps the individual phone shells from forming rings. 建议
                a *= lerp(_Inner, 0.94h - 0.06h * _PetCoat, fres * fres) * (1.0h - 0.68h * k * k);
                clip(a - 0.01h);

                // 12-12 (QR, review round 9): Use the same pigment and mip bias as the body so neighbouring tufts stay distinct. 建议
                // 12-13 (QW, owner feedback): Sample the same softer mip as the solid coat. 建议
                half bias = lerp(-0.35h, -0.10h, _PetCoat) * _Plush;
                half3 base = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv.xy, bias).rgb * _BaseColor.rgb;
                // 12-12 (QT, precision round): Correct the same dark pile as the body before the tips catch light. 建议
                base *= lerp(1.0h, 0.60h + 0.80h * mask.a, _Plush);
                half coat = smoothstep(0.05h, 0.55h, pile);
                // 12-12 (QT, precision round): Skip the cat-only colour correction on other shell stacks.
                UNITY_BRANCH if (_Finish.y > 0.0h) base = PlumPile(base, coat);
                base *= lerp(0.96h, 1.035h, k);
                // 12-13 (QW, owner feedback): Continue the belly gradient out to the tips. Missing face coordinates leave the dye untouched. 建议
                base *= 1.0h + 0.06h * _PetCoat * coat * saturate(-i.uv.z * 0.72h);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                // 12-12 (QT, precision round): Match the opaque coat's diffuse, warm rim and sky fill. Ease up the fibre term only towards the dyed tips. 建议
                half side = dot(n, sun.direction);
                // 12-13 (QW, owner feedback): Feather the sampled shadow and follow the real night clock even in daytime rain. 建议
                half shoulder = 0.22h + 0.16h * _PetCoat;
                half shadow = smoothstep(0.5h - shoulder, 0.5h + shoulder, sun.shadowAttenuation);
                half night = lerp(smoothstep(0.42h, 0.96h, _LingmuLamplight), _LingmuNightTone.w, _PetCoat);
                half3 tone = ToonTone(side * 0.5h + 0.5h, side, shadow, i.fogDorsal.w, coat);
                half3 sunCol = sun.color / max(1.0h, max(sun.color.r, max(sun.color.g, sun.color.b)) * 0.9h);
                half3 sh = SampleSH(n);
                half meadow = saturate(-n.y * 0.6h + 0.2h) * 0.07h;
                // 12-13 (QW, owner feedback): Restore the body's capped daylight compensation on every fibre. 建议
                half gain = 1.0h + _PetCoat * _LingmuLightShape.w * shadow * saturate(side * 0.5h + 0.5h);
                half3 col = base * (tone * sunCol * gain + half3(0.50h, 0.66h, 0.42h) * meadow);
                col += SkyPaint(base, night) * sh * (_Ambient + 0.16h * night);
                col += base * saturate(n.y * 0.6h + 0.4h) * _TopLift * max(sh, half3(0.26h, 0.30h, 0.44h));
                // 12-13 (QW, owner feedback): Continue the matte lobe from the roots to the brighter tips. 建议
                half3 edge = CoatEdge(base, sunCol, side, fres, n.y, shadow, night, coat * (0.32h + 0.14h * _PetCoat + 0.08h * k));
                col += saturate(1.0h - col) * edge;
                half ear = saturate(1.5h * mask.b - 0.5h) * _Plush;
                half through = ear * saturate(0.32h - side) * (0.38h + 0.62h * fres * fres);
                col += sunCol * shadow * half3(0.18h, 0.063h, 0.034h) * through;
                // 12-13 (QV, review round 11): Match the body's floor before local light so the shop cannot double-light the coat. 建议
                half value = dot(col, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * value);
                col += lift;
                // 12-13 (QV, review round 11): Broaden only the actor falloff. Fade the dusk wrap into a facing key without warming the back. 建议
                half skyFill = i.fogDorsal.y * _LingmuNightTone.w;
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.positionWS;
                    float2 span = lerp(float2(.12, 1.0), float2(.56, 1.69), _LingmuNightTone.w);
                    half falloff = 1.0h - smoothstep(span.x, span.y, dot(d, d) * _LingmuFireLight.w);
                    half facing = dot(n, half3(SafeNormalize(d)));
                    // 12-13 (QV, review round 11): Let grazing folds catch the key in rear views. Leave the broad back in cool skylight. 建议
                    half litSide = smoothstep(0.0h, .60h, facing + .48h * fres);
                    half key = lerp(.32h * saturate(.5h + .5h * facing), .90h * litSide, _LingmuNightTone.w);
                    half weight = abs(_LingmuPoolTint.w);
                    half3 warm = lerp(_LingmuPoolTint.rgb, weight.xxx, .25h * _LingmuNightTone.w);
                    col += warm * ((value + lift) * key * falloff);
                    skyFill *= 1.0h - weight * falloff * litSide;
                }
                else col += base.rgb * LingmuShopWash(i.positionWS);
                // 12-13 (QV, review round 11): Match the 0.3 EV lift on the opaque coat without altering coverage. 建议
                col += _LingmuNightTone.rgb * ((value + lift) * .14h * skyFill);   // 12-13 (QV merge review): .23 made cream fur glow pale away from lights. 建议
                col *= 1.0h - 0.14h * i.fogDorsal.y * _Dorsal;
                col = lerp(MixFog(col, i.fogDorsal.x), col, _FogKeep);
                // 12-12 (QR, review round 9): Keep the ±8% cue through fog, warming only the front by 1–2% 建议
                half front = i.fogDorsal.z;
                col *= 1.0h + 0.08h * front + half3(0.01h, 0.0h, -0.02h) * max(front, 0.0h);
                // 12-12 (QR, review round 9): Feather roughly one pixel inward on rounded edges, capped at 20% shade on wild coats 建议
                half grazing = abs(dot(n, v));
                half contour = 1.0h - smoothstep(0.0h, clamp(2.0h * fwidth(grazing), 0.08h, 0.45h), grazing);
                // 12-13 (QW, owner feedback): Fade the same inward contour as the body. 建议
                col *= 1.0h - (0.20h - 0.10h * _PetCoat) * contour * _OutlineFogKeep;
                // 12-13 (QW, owner feedback): Colour only the grazing rim. Keep face-on pigment and coverage intact. 建议
                UNITY_BRANCH if (_GaleHit > 0.0h)
                {
                    half hitEdge = (1.0h - smoothstep(0.06h, 0.32h, grazing)) * saturate(_GaleHit);
                    col = lerp(col, saturate(_GaleHitTint.rgb), 0.84h * hitEdge);
                }
                return half4(col, saturate(a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
