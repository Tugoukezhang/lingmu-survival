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
        // 12-12 (QT, precision round): Keep property block names while folding all warm accents into a single key-facing band. 建议
        _SkyRim ("Night shadow edge", Range(0, 1)) = 0
        _TopLift ("Crown sky lift", Range(0, 0.5)) = 0
        _AlwaysRim ("Guardian tint weight", Range(0, 1)) = 0
        _LitRim ("Key edge pale tint", Range(0, 1)) = 0
        _EmissiveRim ("Emissive rim tint", Color) = (0, 0, 0, 1)
        // 12-12 (QQ, GPT round 8 #1): Default both effects off so shared materials keep their original look outside wild encounters.
        _FogKeep ("Unfogged colour retained", Range(0, 1)) = 0
        _Dorsal ("Dorsal shade", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only WildPet supplies the facing plane and contour strength.
        _WildAxis ("Wild front to back (object space)", Vector) = (0, 0, 0, 0)
        _OutlineFogKeep ("Unfogged outline retained", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only tagged pet atlases have pile, iris, ear thickness and a local value correction. 建议
        _Plush ("Pet paint", Range(0, 1)) = 0
        // 12-13 (QW, owner feedback): Keep the guardian and people on their original lighting even when they use masks. 建议
        [HideInInspector] _PetCoat ("Pet light", Float) = 0
        [HideInInspector] _FurPress ("Palm and pressure", Vector) = (0, 0, 0, 0)
        // 12-13 (QW, owner feedback): Only the struck renderer opts into this short warm pulse. 建议
        // 12-13 (QW, owner feedback): Default to the old apricot hue. Zero strength leaves non-arena pets untouched. 建议
        [HideInInspector] _GaleHit ("Gale contact light", Range(0, 1)) = 0
        [HideInInspector] _GaleHitTint ("Gale element light", Vector) = (1, 0.51, 0.18, 1)
        // 12-12 (QS, review round 10): Pack hardware opposite the ear and lid signal to keep the same texture budget.
        _FurMask ("Pet mask (pile, iris, metal / ear or lid, value)", 2D) = "black" {}
        _PetClosed ("Closed eye reference", 2D) = "black" {}
        _Weave ("Tailoring detail", 2D) = "gray" {}
        _Gouache ("Gouache strokes", 2D) = "gray" {}
        _Cloth ("Threads (linen, twill, wool)", 2D) = "gray" {}
        [HideInInspector] _Thread ("Cloth tiles across the atlas", Float) = 0
        [HideInInspector] _FaceBrush ("Brow, lids and cheek", 2D) = "black" {}
        [HideInInspector] _Curtain ("Blink progress", Float) = 0
        [HideInInspector] _HeroPose ("Traveller expression", Float) = 0
        [HideInInspector] _Iris ("Iris paint", 2D) = "black" {}
        [HideInInspector] _EyePaint ("Iris fit", Vector) = (0,0,0,0)
        [HideInInspector] _IrisAim ("Gaze", Vector) = (0,0,0,0)
        [HideInInspector] _LidOpening ("Painted lid opening", Float) = 0
        [HideInInspector] _Resident ("Resident mouth atlas", Float) = 0
        [HideInInspector] _Vowels ("Watercolour mouth cels", 2D) = "black" {}
        [HideInInspector] _Mouth ("Lower face placement", Vector) = (0,0,0,0)
        [HideInInspector] _Speech ("Mouth, opening, mix", Vector) = (0,0,0,0)
        [HideInInspector] _Cheek ("Cheek paint", Color) = (1,1,1,1)
        [HideInInspector] _Plume ("Tapered brush", 2D) = "gray" {}
        [HideInInspector] _PlumeScale ("Tuft scale", Float) = 0
        [HideInInspector] _PaintedFace ("Expression owns eye lighting", Float) = 0
        // 12-13 (QW, owner feedback): Opt-in self-lit paint for evolved pets' glow parts (lanterns, crowns, gems). Black/zero = off.
        _EvoMask ("Evolution glow mask", 2D) = "black" {}
        [HideInInspector] _EvoGain ("Evolution glow", Range(0, 1)) = 0
        // 12-12 (QT, precision round): Head centre and radius in UV3 units. Eye line stores half spacing, inverse iris size, forward sign and closed-atlas availability. 建议
        _HeadSphere ("Head sphere (bind space)", Vector) = (0, 0, 0, 0)
        _EyeLine ("Iris placement", Vector) = (0, 0, 0, 0)
        // 12-12 (QT, precision round): Atlas-specific finishes without another texture lookup. 建议
        _Finish ("Sailor, plum, cap, lenses", Vector) = (0, 0, 0, 0)
        _Fitting ("Dot spacing, height, offset, radius", Vector) = (0, 0, 0, 0)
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
            TEXTURE2D(_Weave); SAMPLER(sampler_Weave);
            TEXTURE2D(_Gouache); SAMPLER(sampler_Gouache);
            TEXTURE2D(_Cloth); SAMPLER(sampler_Cloth);
            TEXTURE2D(_Vowels);
            TEXTURE2D(_Iris);
            TEXTURE2D(_FaceBrush);
            TEXTURE2D(_Plume);
            TEXTURE2D(_EvoMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _ShadowTint, _DeepTint, _Subsurface, _RimColor, _OutlineColor, _EmissiveRim;
                half _Step, _Soft, _Ambient, _Rim, _OutlineWidth, _Blink, _PaintedFace, _Cavity, _Volume, _Brush, _SkyRim, _TopLift, _AlwaysRim, _LitRim;
                // 12-12 (QQ, GPT round 8 #1): Append to the shared layout so every Toon pass agrees without moving existing fields.
                half _FogKeep, _Dorsal;
                // 12-12 (QR, review round 9): Use float for the plane so imported mesh scales cancel accurately.
                float4 _WildAxis;
                half _OutlineFogKeep;
                // 12-12 (QR, review round 9): Keep a common material layout across all passes.
                half _Plush;
                // 12-13 (QW, owner feedback): Material switch shared by every pass.
                half _PetCoat, _PlumeScale;
                float4 _FurPress;
                // 12-12 (QT, precision round): Retain precision across differently scaled character meshes.
                float4 _HeadSphere, _EyeLine;
                half _Resident, _LidOpening, _Curtain, _HeroPose;
                half4 _Mouth, _Speech, _Cheek, _EyePaint, _IrisAim;
                // 12-12 (QT, precision round): Keep finish controls on the shared material.
                half4 _Finish, _Fitting;
                // 12-13 (QW, owner feedback): Keep the material layout consistent for every pass.
                // 12-13 (QW, owner feedback): Keep contact colour in the existing material buffer.
                half _GaleHit;
                half4 _GaleHitTint;
                // 12-13 (QW, owner feedback): Evolution glow strength; zero for every other material.
                half _EvoGain;
                float _Thread;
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
            // 12-13 (QU, review round 10): NightLightPools supplies one position and a unit-luminance tint for every tier.
            float4 _LingmuFireLight;
            // 12-13 (QV, review round 11): Use the outdoor night clock even when no local light is selected.
            half4 _LingmuPoolTint, _LingmuLightShape, _LingmuNightTone;
            float4 _LingmuBoard;        // 12-24 (Claude): World/FaceBoard.cs, xyz = where the white board is held, w = how much it gives back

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
                // The radial direction belongs to the resting head. Keep the skinned normal in charge
                // when a turn brings a cheek away from its original facing.
                half alignment = saturate(dot(volume, radial));
                half blend = face * (.24h + .56h * alignment * alignment);
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half crown = 1.0h - smoothstep(1.0, 2.15, dot(q, q));
                    blend = max(blend, 0.32h * crown * alignment);
                }
                // Smooth the traveller's baked lip crease while a sip replaces the smile.
                if (_Speech.z > 0 && _Resident == 0)
                {
                    float2 lip = (faceXY + float2(0, _Mouth.x)) / _Mouth.zw;
                    blend = lerp(blend, 1, face * (1 - smoothstep(.50, 1.46, dot(lip, lip))));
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

            // 12-24 (Claude, owner: "小狐狸周身灰扑扑的"): the violet shade and the blue of the sky took the colour out of cream and orange fur and left ashes. Light and
            // shade stay as they are, but most of their hue is the coat's own again; blue and dark coats keep more of the cool air. 建议
            half3 OwnColour(half3 col, half3 pigment, half lit, half night, half amount)
            {
                const half3 grey = half3(.30h, .59h, .11h);
                half3 own = pow(max(pigment, .001h) / max(.02h, dot(pigment, grey)), 1.18h);
                half warm = saturate((pigment.r - pigment.b) * 4 + .15h);
                half k = amount * lerp(.35h, .86h, warm) * (1 - .55h * night);
                return lerp(col, own * (dot(col, grey) * lerp(1.06h, 1, lit)), k * (1 - .4h * lit));
            }

            // 12-12 (QT, precision round): A single matte edge. LitRim controls the pale tint. Legacy guardian accents stay inside the same light mask. 建议
            half3 CoatEdge(half3 pigment, half3 sunCol, half side, half grazing, half up, half shadow, half night, half pile)
            {
                // 12-13 (QW, owner feedback): A matte fibre lobe wraps into shadow. Its energy tracks the sun and actual night sky. 建议
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half band = smoothstep(0.34h, 0.98h, grazing);
                    half scatter = saturate(0.60h + 0.40h * side) * (0.48h + 0.52h * shadow);
                    half3 wool = lerp(pigment, 1.0h, (_LitRim + .14h) * (1.0h - .75h * _Finish.y));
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

            // 12-12 (QT, precision round): Pack face coordinates with UV and weight with fog, keeping the interpolator count unchanged. 建议
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float4 uv : TEXCOORD0; float3 bind : TEXCOORD2; half4 relief : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half4 fogDorsal : TEXCOORD3; float4 volWS : TEXCOORD4; half4 tuft : TEXCOORD5; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // 12-12 (QT, precision round): Small imported rigs can contain zero welded tangents. Use the skinned normal there. 建议
                float3 t = v.tangentOS.xyz;
                o.volWS.w = v.relief.r - v.relief.g;
                o.volWS.xyz = dot(t, t) > 1e-6 ? TransformObjectToWorldNormal(t) : o.normalWS;
                o.uv.xy = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogDorsal.w = FaceVolume(v.bind, o.volWS.xyz, o.uv.zw);
                if (_EyePaint.x > 0 && dot(t,t) > 1e-6)
                    o.volWS.xyz = lerp(o.volWS.xyz, TransformObjectToWorldNormal(t), v.relief.b);
                // The painted root follows the same palm footprint as the outer coat.
                o.tuft.w = 0;
                UNITY_BRANCH if (_FurPress.w > 0)
                {
                    float3 d = o.positionWS - _FurPress.xyz;
                    o.tuft.w = (1 - smoothstep(.0004, .005625, dot(d, d) + 2 * d.y * d.y))
                        * smoothstep(.04, .50, o.volWS.y) * (1 - o.fogDorsal.w) * _FurPress.w;
                    o.positionWS.y -= .004 * o.tuft.w;
                }
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // Project in rest space, so the brush flows across UV cuts and bends with the tail.
                o.tuft.xy = float2(v.bind.x + .78 * v.bind.y, .17 * v.bind.y - v.bind.z) * _PlumeScale;
                o.tuft.z = 1.0h - smoothstep(.16h, .44h, half(v.bind.y));
                // The dark cat carries brush coordinates on its curls. Elsewhere the
                // two-component UV has z = 0 and retains the usual body projection.
                if (_PetCoat > 0 && v.uv.z < 0)
                    o.tuft.xyz = half3(-v.uv.z, v.uv.w, 2.65h);
                if (_EyePaint.x > 0)
                {
                    o.tuft.w = v.relief.b;
                    o.tuft.z = (_HeadSphere.y - v.bind.y) / _HeadSphere.w;
                    o.fogDorsal.z = 1 - v.relief.a;     // 12-24 (Claude): LingmuHandBake marks bare arms and hands
                }
                // 12-12 (QQ, GPT round 8 #1): Follow the pet's own up so the painted back turns with it; feather from 0.30 建议 to 0.85 建议
                o.fogDorsal.x = ComputeFogFactor(o.positionCS.z);
                // 12-13 (QW, owner feedback): Use the welded shape for sky and dorsal fill too, with the existing zero-tangent fallback. 建议
                o.fogDorsal.y = smoothstep(0.30h, 0.85h, lerp(o.normalWS.y, o.volWS.y, _PetCoat));
                // 12-12 (QR, review round 9): Sample the same unexpanded vertex for the body and every fur layer.
                o.fogDorsal.z = clamp(dot(float4(v.positionOS.xyz, 1.0), _WildAxis), -1.0, 1.0);
                return o;
            }

            // Local head coordinates stay fixed to the skinned surface when a cheek or lid moves.
            // The four transparent brush cells are open lash, closed lash, brow and cheek.
            half4 FaceDab(float2 center, float2 delta, float2 bound)
            {
                float2 uv = center + clamp(delta, -bound, bound);
                half4 stroke = SAMPLE_TEXTURE2D(_FaceBrush, sampler_BaseMap, uv);
                float2 edge = bound - abs(delta);
                stroke.a *= smoothstep(0, .012, min(edge.x,edge.y));
                return stroke;
            }

            half3 Portrait(float2 p, half grain, out half iris, out half glint)
            {
                bool elder = _EyePaint.w < 0;
                half joy = saturate(_IrisAim.w * 1.2h);
                half worry = saturate(-_Speech.w - max(0, -_IrisAim.z) * .4h);
                half surprise = saturate(-_IrisAim.z);
                float2 at = float2(abs(p.x), p.y);
                float2 offset = at - float2(elder ? .350 : _EyeLine.x, elder ? -.041 : -.012);
                float2 e = offset / _EyePaint.xy;
                float shut = elder ? 1 - _LidOpening : _Curtain;
                float squeeze = saturate(_IrisAim.z);
                float arch = elder ? 1 : smoothstep(.18, .59, joy);
                float width = 1 + .045 * joy - .09 * shut;
                float open = (1 - shut) * (1 + .16 * surprise - .27 * squeeze);

                half3 skin = _Cheek.rgb * (1 + .050h * grain) * lerp(half3(1,.992h,.986h), half3(1.012h,.968h,.962h), _EyePaint.z);
                half temple = smoothstep(.32, .82, at.x) + 1.55h * smoothstep(.12, .45, at.y) + .75h * smoothstep(.40, .72, -at.y);
                skin *= 1 - half3(.072h, .164h, .176h) * temple;
                // A gentle warm turn under the fringe and the chin, away from the eye ink.
                half shade = smoothstep(.08, .43, at.y + .107 - .21 * saturate(3 * at.x)) * (elder ? .21h : 1);
                shade += .76h * smoothstep(.34, .76, -at.y + .30 * at.x * at.x);
                skin *= 1 - half3(.064h,.135h,.126h) * shade;
                half4 cheek = FaceDab(float2(.743,.250), (at - float2(.481, -.258 + .019 * joy))
                    * float2(.99, 1.33), float2(.239,.205));
                half pigment = saturate((cheek.r - cheek.g) * 1.64h) * cheek.a;
                skin *= 1 - half3(.011h, .34h, .273h) * pigment * (.90h + .44h * joy + .55h * _EyePaint.z);
                float2 nose = (at - float2(0, -_Mouth.x * .510)) * float2(19, 38);
                skin *= 1 - half3(.11h,.37h,.35h) * saturate(1 - dot(nose,nose));

                // The brow's inner end lifts on a question and pinches on a warning.
                float height = (elder ? .298 : .315 + .065 * _EyePaint.z) + .048 * surprise - .027 * joy;
                float slope = (.31 * worry + .093 * joy) * offset.x;
                half4 brow = FaceDab(float2(.251,.265),
                    float2((offset.x + .028 + .028 * worry) * 1.32, (at.y - height + slope) * (1.68 - .27 * max(0, _EyePaint.w))),
                    float2(.239,.123));
                half3 tint = lerp(half3(.87h,.83h,.76h), half3(.76h,1.12h,2.33h), _EyePaint.z);
                skin = lerp(skin, elder ? half3(.262h,.190h,.160h) : brow.rgb * tint, brow.a * (elder ? .90h : .94h));

                // The sclera contracts with the lid, while the iris keeps its full radius.
                // Let the lashes clip over it, even if the gaze turns to the corner.
                float y = e.y + .12 * worry * e.x;
                float seam = lerp(-.27, .035, arch);
                float2 lid = float2(e.x / width, (y - seam * shut) / max(.13, open));
                half4 rim = FaceDab(float2(.229,.728), lid * float2(.149,.176), float2(.203,.214));
                half white = smoothstep(.10h, .44h, rim.g);
                rim.a *= 1 - smoothstep(.95,1.12,-lid.y) * (1 - white);
                float2 pupil = float2(e.x * sign(p.x), y - .075) - _IrisAim.xy;
                pupil *= float2(1.255 + .08 * surprise, 1.082 + .075 * surprise);
                float2 dye = float2(abs(pupil.x), pupil.y);
                half4 dotPaint = SAMPLE_TEXTURE2D(_Iris, sampler_BaseMap, float2(.494,.496) + clamp(dye * .391, -.486, .486));
                half3 amber = dotPaint.rgb;
                half3 lilac = half3(.53h * amber.r, .19h * amber.r + .39h * amber.g, .79h * amber.r + .5h * amber.b);
                // 12-23 (Claude, owner: "人物面部表情、贴图很差劲"): two clean lights, the window and a small answer opposite, on the same side of
                // both eyes; they ride with the lid. The lid lays its shade over the upper iris. 建议
                float2 pin = (pupil - float2(-.315, .330 - .28 * squeeze - .164 * shut)) / float2(.245, .285);
                pin.x += .22 * pin.y;
                float blur = .10 + 1.5 * fwidth(pupil.y);
                half bright = 1 - smoothstep(1 - blur, 1 + blur, length(pin));
                bright = max(bright, .80h * (1 - smoothstep(.110 - .15 * blur, .110 + .15 * blur, length(pupil - float2(.36, -.36)))));
                half3 ink = lerp(amber * half3(.81h,.90h,1), lilac, _EyePaint.z);
                ink *= 1 - half3(.52h,.50h,.40h) * smoothstep(.22, .74, lid.y);
                ink = lerp(ink, half3(1,.986h,.95h), bright);
                half visible = smoothstep(.08, .32, open) * rim.a;
                half3 lash = lerp(rim.rgb * tint * .70h, rim.rgb, white);
                lash = lerp(lash, ink, dotPaint.a * white);
                skin = lerp(skin, lash, visible);
                iris = visible * white * dotPaint.a;
                glint = iris * bright;

                // An ordinary blink closes downward. A held smile closes upward.
                float arc = (y - seam) * (arch > .5 ? 1.13 : -1.51);
                half4 closed = FaceDab(float2(.750,.740), float2(e.x * .202, arc * .204), float2(.231,.143));
                return lerp(skin, closed.rgb * tint * .70h, closed.a * (1 - smoothstep(.10, .42, open)));
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 12-12 (QR, review round 9): Bias only pet paint slightly finer to limit bleed from neighbouring islands. 建议
                // 12-13 (QW, owner feedback): Retain the importer's sharpening but ease the second bias on noisy pigment. 建议
                half bias = lerp(-0.35h, -0.10h - .38h * i.fogDorsal.w, _PetCoat) * _Plush;
                // 12-12 (QT, precision round): Compare identical UVs and mip levels. Either a Blink atlas swap or a manual blink shuts the highlight. 建议
                half4 paint = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv.xy, bias);
                // Follow the model UVs through the pose. Mips filter the dry strokes as the actor recedes.
                half dab = SAMPLE_TEXTURE2D(_Gouache, sampler_Gouache, i.uv.xy * 1.65).r - .50h;
                half openEye = (1.0h - _Blink) * (1.0h - _PaintedFace);
                UNITY_BRANCH if (_EyePaint.x == 0 && _EyeLine.w > 0.0 && _PaintedFace < .5h)
                {
                    half3 shut = SAMPLE_TEXTURE2D_BIAS(_PetClosed, sampler_BaseMap, i.uv.xy, bias).rgb;
                    half3 change = abs(paint.rgb - shut);
                    openEye *= smoothstep(0.001h, 0.012h, max(change.r, max(change.g, change.b)));
                    // Preserve H01's surprised or smiling mouth when closing just the eyes.
                    half lids = _Mouth.z > 0 && _Resident == 0 ? smoothstep(-.225h, -.171h, i.uv.w) : 1;
                    paint.rgb = lerp(paint.rgb, shut, _Blink * lids);
                }
                half portrait = _EyePaint.x > 0 ? smoothstep(.026h,.62h,i.tuft.w) : 0;
                // The frames stand in front of the old painted glasses and outer lashes.
                if (_EyePaint.z > 0)
                {
                    float2 spot = float2(abs(i.uv.z), i.uv.w);
                    float depth = i.tuft.z;
                    float limit = .795;
                    half corner = smoothstep(.41, .50, spot.x) * (1 - smoothstep(.65, .755, spot.x))
                        * (1 - smoothstep(.119, .195, abs(spot.y - .039)));
                    portrait = max(portrait, corner * smoothstep(.36, .48, depth) * (1 - smoothstep(limit-.015, limit, depth)));
                }
                // 12-25 (Claude): Ali's forelock hangs on his brow. What stands off the forehead is hair, pixel by pixel; told by the vertices, the lids of his old
                // painted eyes came through beside it. The forehead is a fit to its bare part, in hundredths of the body (LingmuFurBake.Brow, the same numbers). 建议
                UNITY_BRANCH if (_EyePaint.w > 0 && portrait > 0)
                {
                    float2 q = float2(abs(i.uv.z), i.uv.w) * 1.48; float a = q.x * q.x, u = q.y;
                    float brow = 133.687 - 50.276 * a + 10.619 * u - 64.855 * u * u + 13.941 * a * u + 59.154 * a * a + 284.685 * u * u * u - 20.465 * a * u * u - 267.598 * u * u * u * u;
                    float above = i.tuft.z * 148 + 10 - brow, least = lerp(1.2, 4.6, smoothstep(.27, .33, q.x));
                    portrait *= 1 - smoothstep(least, least + 1.4, above) * smoothstep(.10, .14, u) * (1 - smoothstep(.42, .46, q.x));
                }
                half paintedIris = 0, paintedGlint = 0;
                UNITY_BRANCH if (portrait > 0)
                {
                    half3 skinPaint = Portrait(i.uv.zw, dab, paintedIris, paintedGlint);
                    paint.rgb = lerp(paint.rgb, skinPaint, portrait);
                }
                // Keep the painted syllable on the same skin even through a blink.
                half erased = portrait;
                UNITY_BRANCH if (_Mouth.z > 0 && (portrait > 0 || (_EyePaint.x == 0 && _Speech.x > 0)))
                {
                    float2 p = i.uv.zw + float2(0, _Mouth.x);
                    half front = portrait;
                    half4 speech = _Speech;
                    if (_EyePaint.x == 0)
                    {
                        // Legacy innkeeper still has a baked smile.
                        float2 d = abs(p / _Mouth.zw);
                        front = smoothstep(.015h,.14h,i.fogDorsal.w) * speech.z;
                        erased = front * (1 - smoothstep(.78, 1.06, max(d.x, d.y)));
                        paint.rgb = lerp(paint.rgb, _Cheek.rgb, erased);
                    }
                    else if (speech.z <= 0)
                        speech = half4(max(1, _HeroPose), .9h, 1, 0);
                    float2 centre, uv;
                    if (_Resident > 0)
                    {
                        // Murmur rows: smile / speech / joy, concern / warning / rounded vowel.
                        bool resting = speech.x == 1 || speech.x == 5;
                        bool narrow = speech.x == 2 || speech.x == 6;
                        centre = float2(resting ? .166 : narrow ? .498 : .832,
                            speech.x < 4 ? (narrow ? .710 : .724) : .237);
                        float aperture = resting ? 1 : lerp(.32, 1.055, speech.y);
                        float width = 1 + .12 * speech.w;
                        // Let a raised cheek pull one corner, but flatten a questioning smile.
                        uv = p * float2(resting ? .132 : .118, .206) / (float)_Mouth.y;
                        uv /= float2(width, aperture);
                        float corner = clamp(uv.x / .116, -1, 1);
                        if (speech.x == 1 || speech.x == 3)
                        {
                            float smile = saturate(speech.w);
                            uv.y += corner * corner * (lerp(.026, -.002, smile) + .038 * saturate(-speech.w * 4))
                                - .009 * corner * smile * max(0, _EyePaint.w);
                        }
                        uv = clamp(uv, float2(-.149,-.18), float2(.149,.18));
                    }
                    else
                    {
                        // The traveller keeps the original bowl contact through the blink.
                        centre = float2((speech.x == 1 || speech.x == 3) ? .250 : .747, speech.x <= 2 ? .716 : .246);
                        uv = p * (.089 / _Mouth.y);
                        if (speech.x == 1)
                        {
                            uv.x *= 1 - .08 * speech.w - min(0, speech.y);
                            uv.y -= .021 * speech.w * smoothstep(.014, .091, abs(uv.x));
                        }
                        uv.y /= speech.x == 1 ? .72 : lerp(.48, .92, speech.y);
                        uv = clamp(uv, -.174, .174);
                    }
                    half4 cel = SAMPLE_TEXTURE2D(_Vowels, sampler_BaseMap, centre + uv);
                    cel.rgb += _Resident * half3(.022h,.008h,.006h);
                    paint.rgb = lerp(paint.rgb, cel.rgb, cel.a * front);
                }
                half4 base = paint * _BaseColor;
                // 12-12 (QT, precision round): Iris coordinates are fixed on the rest mesh. Preserve painted white dots and deepen only the upper iris. 建议
                half face = max(i.fogDorsal.w, portrait);
                half2 eye = half2(abs(i.uv.z) - _EyeLine.x, i.uv.w) * _EyeLine.y;
                eye -= half2(sign(i.uv.z) * _IrisAim.x, _IrisAim.y);
                half iris = 0.0h, glint = 0.0h, ear = 0.0h, coat = 1.0h, metalMask = 0.0h;
                UNITY_BRANCH if (_Plush > 0.0h)
                {
                    half4 mask = SAMPLE_TEXTURE2D_BIAS(_FurMask, sampler_FurMask, i.uv.xy, -0.45h);
                    iris = openEye * smoothstep(0.08h, 0.32h, mask.g);
                    // 12-13 (QW, owner feedback): Leave the iris plateau (97/255) dark while recovering downsampled pin lights. 建议
                    glint = openEye * smoothstep(0.37h + 0.03h * _PetCoat, 0.78h - 0.10h * _PetCoat, mask.g);
                    base.rgb *= 0.60h + 0.80h * mask.a;
                    // 12-12 (QS, review round 10): Blue is neutral at 85/255, lower for metal and higher for ear or lid. Leave room for ASTC error. 建议
                    coat = smoothstep(0.05h, 0.55h, mask.r);
                    metalMask = 1.0h - smoothstep(0.04h, 0.30h, mask.b);
                    half earOrLid = saturate(1.5h * mask.b - 0.5h);
                    half socket = smoothstep(0.04h, 0.19h, mask.g);
                    // 12-12 (QT, precision round): The acorn's cyan glass is neutral in B. P04 has an empty pile channel, so isolate blue fur below the hat and outside the scarf. 建议
                    half glass = _Finish.w * smoothstep(0.06h, 0.20h, min(paint.b, paint.g) - paint.r);
                    metalMask = max(metalMask, glass * (1.0h - socket));
                    // 12-12 (QT, precision round): Branch on the material so unrelated pets skip the sailor's colour and scarf calculations.
                    UNITY_BRANCH if (_Finish.x > 0.0h)
                    {
                        half scarf = (1.0h - smoothstep(0.42h, 0.62h, abs(i.uv.z))) * (1.0h - smoothstep(-0.88h, -0.65h, i.uv.w));
                        coat = smoothstep(0.025h, 0.13h, paint.b - paint.g) * (1.0h - scarf) * (1.0h - smoothstep(0.63h, 0.80h, i.uv.w));
                        // 12-12 (QT, precision round): Carry the #4E7EC2 dye across shut lids before applying the stitch, retaining folds and the pale scarf. 建议
                        coat *= 1.0h - smoothstep(0.21h, 0.38h, paint.g);
                        half3 blue = half3(0.076h, 0.209h, 0.539h) * (0.70h + 0.74h * paint.b);
                        base.rgb = lerp(base.rgb, blue * _BaseColor.rgb, 0.70h * coat * (1.0h - metalMask) * (1.0h - socket * openEye));
                    }
                    // 12-12 (QT, precision round): Reserve metal and the entire eye socket, including closed lids, for their own finishes. 建议
                    coat *= (1.0h - metalMask) * (1.0h - socket);
                    // 12-12 (QT, precision round): Only the cat needs the plum floor.
                    UNITY_BRANCH if (_Finish.y > 0.0h) base.rgb = PlumPile(base.rgb, coat);
                    ear = earOrLid * (1.0h - socket);
                    half stitch = smoothstep(0.04h, 0.74h, earOrLid) * socket * (1.0h - openEye) * (1.0h - _PaintedFace);
                    base.rgb = lerp(base.rgb, half3(0.042h, 0.012h, 0.007h) * _BaseColor.rgb, stitch);
                }
                // 12-12 (QT, precision round): On unmasked faces read the existing reflection inside the iris only. A zero iris radius leaves smiling lids alone. 建议
                else if (_EyePaint.x > 0)
                {
                    iris = paintedIris * portrait;
                    glint = paintedGlint * portrait;
                }
                else if (_EyeLine.y > 0.0)
                {
                    iris = openEye * face * (1.0h - smoothstep(0.65h, 1.30h, dot(eye, eye)));
                    // 12-12 (QT, precision round): Retain a small highlight at the painted upper-left dot when the human iris shrinks to a few pixels. 建议
                    half2 pin = eye + half2(0.24h * sign(i.uv.z), -0.50h);
                    half phone = saturate((fwidth(eye.y) - 0.12h) * 3.0h);
                    half dotLight = 0.78h * phone * saturate(1.0h - dot(pin, pin) * 3.0h);
                    glint = iris * max(dotLight, smoothstep(0.24h, 0.72h, min(paint.g, paint.b)));
                }
                half lid = smoothstep(-0.46h, 0.65h, eye.y);
                base.rgb *= 1.0h - saturate(iris - glint) * (0.035h + 0.16h * lid);
                half pile = _Plush * coat;
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                // 11-28 (owner: fur "很硬是一块", "油亮"): light the overall mass, as a painter would, not every fur clump on its
                // own; the clumps are already painted in the texture. The light edge is nudged by the painted strokes
                // (texture minus its blur), so the terminator breaks along the brushwork instead of a smooth CG gradient.
                // 12-12 (QT, precision round): Let the sphere suppress sharp nose normals, without smoothing clothes and accessories. 建议
                half3 near = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv.xy, 1.5).rgb * _BaseColor.rgb;
                // The detail pass must not sharpen the baked smile back into a closed lip.
                near = lerp(near, base.rgb, erased);
                // 12-13 (QW, owner feedback): Reuse the brush tap only for small colour differences within pile. Preserve seams, hardware, lids and ink. 建议
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    half3 delta = near - paint.rgb * _BaseColor.rgb;
                    half peak = max(abs(delta.r), max(abs(delta.g), abs(delta.b)));
                    half clean = 1.0h - smoothstep(0.025h, 0.11h, peak);
                    // Group tiny highlights into the painted locks. Leave hard eye, lid and accessory boundaries intact.
                    base.rgb = max(0.0h, base.rgb + delta * ((0.32h + 0.42h * face) * clean * pile));
                    base.rgb *= 1.0h - i.tuft.w * pile * half3(.20h, .24h, .26h);
                    // Bind-space chin shadow separates the face from the chest, even while the neck turns.
                    // Hold the dark paint along eyes, nose and mouth against the pale muzzle, even mid-blink.
                    half ink = face * (1.0h - smoothstep(.055h, .36h, dot(paint.rgb, half3(.30h, .59h, .11h))));
                    base.rgb *= 1.0h - .35h * ink * (1.0h - glint);
                    half bib = smoothstep(0.40h, 0.88h, -i.uv.w);
                    half chin = 1.0h - smoothstep(1.02h, 1.55h, -i.uv.w);
                    base.rgb *= 1.0h - bib * (1.0h - iris) * (half3(.13h,.15h,.16h) + chin * half3(.16h,.20h,.19h));
                    base.rgb *= 1.0h + 0.055h * pile * smoothstep(1.28h, 1.92h, -i.uv.w);
                }
                // 12-12 (QT, precision round): Soften only the blue cap's bright seams against the existing blurred tap. Warm peach skin, sparing brown hair and yellow cloth. 建议
                half cap = 0.0h, skin = 0.0h, curls = 0.0h;
                UNITY_BRANCH if (_Finish.z > 0.0h)
                {
                    cap = smoothstep(0.055h, 0.14h, paint.b - paint.r);
                    // H01 only. Separate the brown locks from peach skin and the closed eye atlas.
                    curls = smoothstep(-.48h, -.18h, i.uv.w) * smoothstep(.03h, .11h, paint.r - paint.b)
                        * (1.0h - smoothstep(.12h, .23h, paint.g)) * smoothstep(1.15h, 2.45h, dot(eye, eye));
                    // Keep the original marks on seams and buttons. Do not sharpen across atlas islands.
                    half mark = dot(paint.rgb * _BaseColor.rgb - near, half3(.30h, .59h, .11h));
                    half strokeMask = (1.0h - smoothstep(.065h, .14h, abs(mark))) * (1.0h - face);
                    base.rgb *= 1.0h + clamp(mark, -.053h, .041h) * strokeMask * (1.85h + 1.60h * curls);
                    base.rgb -= clamp(base.rgb - near, 0.0h, 0.055h) * (0.22h * cap);
                    // H01. Follow the blue brim's bind height and curved brow. Fade the piping
                    // below pixel size, keeping a darker woven band at gameplay distance.
                    half height = i.uv.w + .12h * saturate(i.uv.z * i.uv.z);
                    half band = cap * smoothstep(.88h, 1.02h, height) * (1.0h - smoothstep(1.15h, 1.25h, height));
                    half seam = 1.0h - smoothstep(.008h, .033h, abs(height - 1.115h));
                    half detail = 1.0h - smoothstep(.028h, .10h, fwidth(height));
                    base.rgb *= 1.0h - band * half3(.41h, .31h, .18h);
                    base.rgb += saturate(_BaseColor.rgb - base.rgb) * band * seam * detail * half3(.085h, .095h, .10h);
                    // Give the yellow neckerchief a warm folded edge using the existing curvature.
                    half cloth = smoothstep(.15h, .30h, paint.g - paint.b) * smoothstep(.05h, .20h, paint.r - paint.g)
                        * (1.0h - smoothstep(.09h, .19h, paint.b))
                        * (1.0h - smoothstep(-.62h, -.40h, i.uv.w));
                    base.rgb *= 1.0h - cloth * (.16h + .32h * saturate(-n.y)) * half3(.14h, .62h, .83h);
                    // Mips fade the twill at play distance. Pigment stays attached to the skinned UVs.
                    half twill = SAMPLE_TEXTURE2D(_Weave, sampler_Weave, i.uv.xy * 2.8).r - .5h;
                    base.rgb *= 1.0h + (cap + .62h * cloth) * twill * .80h;
                    base.rgb *= 1.0h - cap * half3(.22h, .14h, .04h);
                    // The cream shirt is also warm. Strong red-green separation distinguishes skin.
                    skin = smoothstep(.16h, .32h, paint.r - paint.g) * smoothstep(.10h, .20h, paint.b)
                        * smoothstep(.20h, .36h, paint.g) * (1.0h - iris) * (1 - portrait);
                }
                // 12-24 (Claude, owner: "所有人物…感觉得精修了"): the neighbours' hands were lit like their cuffs, gold in the sun and blue in the shade, beside faces of
                // warm skin. Arms and hands are marked on the mesh; ears and neck are told by the hue the face has. 建议
                UNITY_BRANCH if (_EyePaint.x > 0)
                {
                    half3 flesh = paint.rgb / max(.02h, dot(paint.rgb, half3(.30h, .59h, .11h))) - _Cheek.rgb / dot(_Cheek.rgb, half3(.30h, .59h, .11h));
                    // 12-25 (Claude): only on the neck, the ears, and Lumi's bare legs. The shade in a fold of Ali's cream shirt has that hue as well: it came out in brown blots.
                    half neck = smoothstep(-1.22h, -1.0h, i.uv.w) + _EyePaint.z * (1.0h - smoothstep(-3.55h, -3.35h, i.uv.w)) * smoothstep(.16h, .32h, paint.r - paint.g);
                    skin = max(max(skin, saturate(i.fogDorsal.z)), (1 - smoothstep(.06h, .13h, dot(abs(flesh), half3(.6h, 1, .5h)))) * saturate(neck)) * (1 - iris) * (1 - portrait);
                }
                // 12-24 (Claude, owner: "贴图很差劲"): close up a sleeve was a smooth yellow shell. Pale cloth is linen, dyed cloth is twill; from playing distance the mips
                // have averaged the threads away. Everything below the chin that is not skin or a buckle. 建议
                UNITY_BRANCH if (_Thread > 0)
                {
                    half2 threads = SAMPLE_TEXTURE2D(_Cloth, sampler_Cloth, i.uv.xy * _Thread).rg - .5h;
                    half high = max(paint.r, max(paint.g, paint.b)), low = min(paint.r, min(paint.g, paint.b));
                    half pale = smoothstep(.42h, .66h, low / max(high, .02h)) * smoothstep(.20h, .42h, high);
                    half woven = (1.0h - skin) * (1.0h - metalMask) * (1.0h - smoothstep(-1.12h, -.80h, i.uv.w));
                    base.rgb *= 1.0h + lerp(threads.y * .40h, threads.x * .27h, pale) * woven;
                }
                half3 nl = normalize(lerp(n, normalize(i.volWS.xyz + 1e-5), lerp(_Volume, 1.0h, max(face, max(.40h * cap, .45h * skin)))));
                // 12-05: clamped. The mip-biased tap reaches across UV seams into the next island of the atlas (Tripo packs
                // them edge to edge), and the jump there drew thin dark hairlines along seams, e.g. a ring round a closed
                // eye. Painted strokes stay inside the clamp (建议 0.08: about 90% of strokes measured on the pets).
                // 12-12 (QS, review round 10): Only pile breaks up the terminator. Keep seams and fittings matte. 建议
                // 12-12 (QT, precision round): Fade the brush modulation off faces. Rain and dusk also light lamps, so delay blue fill until night. 建议
                half stroke = clamp(dot(paint.rgb * _BaseColor.rgb - near, half3(0.3, 0.59, 0.11)), -0.08, 0.08) * coat * (1.0h - max(face, cap));
                // 12-23 (Claude): a fringe or a brim a hand's breadth away threw its shadow on the face in blocks of the shadow map. Faces are
                // asked a little nearer to the sun: a tree or a roof still shades them, their own hair does not. 建议
                float3 probe = i.positionWS + _MainLightPosition.xyz * (_EyePaint.x > 0 ? .22 * max(portrait, face) : 0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(probe), i.positionWS, half4(1, 1, 1, 1));
                half side = dot(nl, sun.direction);
                half fabric = (1.0h - face) * (1.0h - metalMask) * (1.0h - skin) * lerp(.78h, pile, _PetCoat);
                half grain = dab * fabric;
                half ndl = side * 0.5h + 0.5h + stroke * _Brush + .23h * grain;
                // 12-13 (QW, owner feedback): Feather the sampled shadow and follow the real night clock even in daytime rain. 建议
                half shoulder = 0.22h + 0.16h * _PetCoat;
                half shadow = smoothstep(0.5h - shoulder, 0.5h + shoulder, sun.shadowAttenuation);
                half night = lerp(smoothstep(0.42h, 0.96h, _LingmuLamplight), _LingmuNightTone.w, _PetCoat);
                half3 tone = ToonTone(ndl, side, shadow, face, pile);
                half3 sunCol = sun.color / max(1.0, max(sun.color.r, max(sun.color.g, sun.color.b)) * 0.90);
                // 12-24 (Claude): a morning sun as yellow as the lawn likes it makes skin sallow and a white shirt look unwashed. People take half of its colour and all of its light. 建议
                UNITY_BRANCH if (_EyePaint.x > 0)
                    sunCol = lerp(sunCol, dot(sunCol, half3(.2126h, .7152h, .0722h)) * half3(1.05h, 1.0h, .965h), .58h * (1.0h - .55h * night));
                // 12-12 (QT, precision round): Replace the narrow fabric terminator with a broad matte ramp. Tint skin shadows toward #D9A48E before scene lighting. 建议
                half3 col = base.rgb * tone;
                UNITY_BRANCH if (_Finish.z > 0.0h)
                {
                    half diffuse = smoothstep(0.17h, 0.82h, ndl) * lerp(0.45h, 1.0h, shadow);
                    col = lerp(col, base.rgb * lerp(_ShadowTint.rgb, 1.0h, diffuse), cap);
                    // Lift only the lit planes of the curls and deepen the overlaps in the original dye.
                    half lockLight = smoothstep(-.08h, .65h, dot(n, sun.direction)) * shadow;
                    col *= 1.0h + curls * lerp(half3(-.13h, -.18h, -.13h), half3(.32h, .16h, .05h), lockLight);
                }
                UNITY_BRANCH if (_EyePaint.x > 0)
                {
                    col = lerp(col, _Cheek.rgb * half3(.76h, .628h, .654h) * _BaseColor.rgb, skin * .42h * (1.0h - shadow * smoothstep(0.30h, 0.66h, ndl)));
                    half rosy = saturate(1.0h - abs(ndl - .50h) * 4.4h);
                    col += base.rgb * half3(.150h, .012h, -.020h) * (rosy * rosy * (.35h + .65h * shadow) * max(skin, .55h * portrait * (1.0h - iris)));
                }
                // 12-13 (QU, review round 10): Compensate the capped sun only on lit planes, preserving warm cheeks. 建议
                col *= sunCol * (1.0h + _LingmuLightShape.w * shadow * saturate(ndl));

                // Soft sky ambient + gentle sunlit meadow ground bounce from below
                // Golden lit folds against cooler, quieter shadow planes. Leave eyes, bells and painted skin clear.
                half daylight = 1.0h - night;
                half tuftShade = 0;
                UNITY_BRANCH if (_PlumeScale > 0.0h)
                {
                    half fibre = SAMPLE_TEXTURE2D(_Plume, sampler_Gouache, i.tuft.xy).r - .5h;
                    // Preserve a little root contrast in the sky fill on the dark cat's curls.
                    tuftShade = clamp((fibre - .048h) * 1.8h, -.21h, .16h) * saturate(i.tuft.z - 1) * _PetCoat;
                    half tip = lerp(curls, i.tuft.z * (1.0h - face) * (1.0h - metalMask), _PetCoat);
                    half strokeLight = saturate(dot(n, sun.direction) + .16h) * daylight * shadow;
                    col *= 1.0h + fibre * tip * (.70h + .66h * strokeLight);
                    col += half3(.082h,.044h,.014h) * (tip * strokeLight * smoothstep(.08h,.32h,fibre));
                }
                half keyWash = smoothstep(.35h, .78h, ndl) * shadow;
                // 12-24 (Claude): the gold wash is for fur. Cloth keeps its own colour in the light and turns a little cooler in the shade. 建议
                half3 dye = _EyePaint.x > 0 ? lerp(half3(.86h, .88h, 1.0h), half3(1.075h, 1.035h, .98h), keyWash) : lerp(half3(.82h, .86h, .99h), half3(1.18h, 1.05h, .88h), keyWash);
                col *= lerp(1.0h, dye, fabric * daylight);
                col *= 1.0h + grain * (.76h + .36h * daylight);
                half3 sh = SampleSH(nl);
                half meadow = saturate(-nl.y * 0.6 + 0.2) * 0.07;
                // 12-12 (QT, precision round): Lift dark fabrics with the night probe before adding local warm washes. 建议
                col += SkyPaint(base.rgb, night) * sh * (_Ambient + 0.16h * night);
                col += base.rgb * half3(0.50h, 0.66h, 0.42h) * meadow;
                col += base.rgb * saturate(nl.y * 0.6 + 0.4) * _TopLift * max(sh, half3(0.26, 0.30, 0.44));

                // Very gentle cavity accent so fur clumps read softly without darkening painted eyes or seams
                // Paired vertex channels give an exact zero on unpainted models and distant LODs.
                half relief = clamp(i.volWS.w, -0.44h, 0.10h) * (1.0h - iris) * (1.0h - erased);
                // Carved folds and hat overhangs carry more weight than relief on the soft face.
                half folded = 1.0h - face;
                col *= 1 + relief * (.67h + .84h * folded) * lerp(half3(.63h, .73h, .78h), half3(.40h, .84h, .96h), skin);     // between fingers it is red, not grey
                // Bring back the rounded underside of the cheek under a bright sky. Avoid tinting
                // the pupil or turning the moving silhouette into a fixed, screen-space outline.
                half turnAway = saturate(.46h - .49h * side - .28h * nl.y);
                half cheekShade = face * (1 - iris) * turnAway * (1 - .65h * night);
                col *= 1 - cheekShade * half3(.17h,.24h,.26h);
                half dip = max(0, -stroke);
                // 12-13 (QW, owner feedback): Only shaded pile gets a small ambient crease, bounded by the existing stroke clamp. 建议
                col *= 1 - saturate(dip * 1.6) * _Cavity * (0.25h + 1.5h * _PetCoat * pile);

                // 12-12 (QT, precision round): Keep the grazing band inside each colour's headroom. Cloth gets the key edge without velvet. 建议
                half fres = 1.0h - saturate(abs(dot(nl, v)));
                // 12-13 (QW, owner feedback): Let fibres catch more sky than fabric while leaving eye and lens reflections separate. 建议
                half3 edge = CoatEdge(base.rgb, sunCol, side, fres, nl.y, shadow, night, pile * (0.32h + 0.14h * _PetCoat));
                edge *= 1.0h - face * (0.80h * _PetCoat);
                half sunward = saturate(dot(n, sun.direction) + .18h) * shadow * daylight;
                edge += (_EyePaint.x > 0 ? half3(.27h, .20h, .13h) : half3(.32h, .18h, .065h)) * fabric * smoothstep(.30h, .84h, fres) * sunward * (1.0h - .60h * _Finish.y);
                col += saturate(1.0h - col) * edge * (1.0h - iris) * (1.0h - metalMask);
                col *= 1 + tuftShade;
                UNITY_BRANCH if (_Plush > 0.0h)
                {
                    // 12-12 (QT, precision round): Only thin ears transmit light and only fittings have a view-dependent highlight. 建议
                    half through = ear * saturate(0.32h - side) * (0.38h + 0.62h * fres * fres);
                    col += sunCol * shadow * half3(0.18h, 0.063h, 0.034h) * through;
                    // 12-12 (QT, precision round): Anchor round reflections on the painted bell and lenses even where the mesh is flat. Light affects intensity only. 建议
                    half spot;
                    UNITY_BRANCH if (_Fitting.w > 0.0h)
                    {
                        half2 pin = half2(abs(i.uv.z + _Fitting.z) - _Fitting.x, i.uv.w - _Fitting.y) / _Fitting.w;
                        spot = 0.65h * (1.0h - smoothstep(0.06h, 1.0h, dot(pin, pin)));
                    }
                    else
                    {
                        half bevel = saturate(dot(n, SafeNormalize(v + sun.direction)));
                        spot = smoothstep(0.97h, 0.997h, bevel) * 0.33h;
                    }
                    spot *= metalMask * shadow * saturate(sunCol.g);
                    col += saturate(half3(1.0h, 0.95h, 0.82h) - col) * spot;
                }
                // 12-12 (QT, precision round): The light sets brightness only. The painted reflection cannot slide when the camera moves. 建议
                col += saturate(half3(1.0h, 0.98h, 0.94h) - col) * glint * (0.50h + 0.25h * saturate(sunCol.g));

                // 12-13 (QU, review round 10): Keep iris ink dark. A neutral toe leaves fabric detail visible before local colour. 建议
                half value = dot(col, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * value) * (1.0h - iris);
                // A little reflected lamplight on faces. Keep pupils and mouth dark.
                half cheek = face * night * (1.0h - iris) * smoothstep(.06h, .43h, paint.g);
                col += lift + cheek * base.rgb * half3(.22h, .155h, .10h);
                half3 fillNormal = lerp(n, nl, max(max(face, cap), pile));
                // 12-13 (QV, review round 11): Broaden only the actor falloff. Fade the dusk wrap into a facing key without warming the back. 建议
                half skyFill = i.fogDorsal.y * _LingmuNightTone.w;
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.positionWS;
                    float2 span = lerp(float2(.12, 1.0), float2(.56, 1.69), _LingmuNightTone.w);
                    half falloff = 1.0h - smoothstep(span.x, span.y, dot(d, d) * _LingmuFireLight.w);
                    half facing = dot(fillNormal, half3(SafeNormalize(d)));
                    // 12-13 (QV, review round 11): Let grazing folds catch the key in rear views. Leave the broad back in cool skylight. 建议
                    half litSide = smoothstep(0.0h, .60h, facing + .48h * fres);
                    half key = lerp(.32h * saturate(.5h + .5h * facing), .90h * litSide, _LingmuNightTone.w);
                    half weight = abs(_LingmuPoolTint.w);
                    half3 warm = lerp(_LingmuPoolTint.rgb, weight.xxx, .25h * _LingmuNightTone.w);
                    col += warm * ((value + lift) * key * falloff);
                    skyFill *= 1.0h - weight * falloff * litSide;
                }
                else
                {
                    #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    for (uint li = 0; li < count; li++)
                    {
                        Light l = GetAdditionalLight(li, i.positionWS);
                        // 12-12 (QS, review round 10): Retain the original falloff and the surface normal outside the pile. 建议
                        col += base.rgb * l.color * l.distanceAttenuation * smoothstep(0.3, 0.75, dot(fillNormal, l.direction) * 0.5 + 0.5) * 0.55;
                    }
                    #endif
                    col += base.rgb * LingmuShopWash(i.positionWS);
                }
                // 12-13 (QV, review round 11): Reuse the vertex up mask for a 0.3 EV sky lift away from pools. Keep iris ink intact. 建议
                // 12-13 (QW, owner feedback): Respect the QV cream-fur cap at the roots too, preserving the actor key and the unmasked sky lift. 建议
                col += _LingmuNightTone.rgb * ((value + lift) * (.23h - .09h * _PetCoat * pile) * skyFill * (1.0h - iris));
                col *= 1.0h - 0.14h * i.fogDorsal.y * _Dorsal;
                // 12-13 (QW, owner feedback): Evolved glow parts climb back to their own unshaded paint (no bloom, never brighter than the paint). 建议
                UNITY_BRANCH if (_EvoGain > 0.0h)
                    col += saturate(base.rgb - col) * saturate(_EvoGain * SAMPLE_TEXTURE2D(_EvoMask, sampler_BaseMap, i.uv.xy).r);
                // Roll bright fur into the painted highlight instead of clipping the cheek and collar together.
                // Leave iris glints, metal fittings, and people untouched. Ease the correction on evolutions.
                UNITY_BRANCH if (_PetCoat > 0.0h)
                {
                    // Separate pale locks from cheeks and keep violet back fur behind the face.
                    col = OwnColour(col, base.rgb, keyWash, night, (1 - metalMask) * (1 - iris));
                    half outside = (1.0h - face) * (1.0h - metalMask) * pile;
                    col *= 1.0h - outside * (.075h + .16h * _Finish.y + .12h * (1.0h - shadow));
                    half coatPeak = max(col.r, max(col.g, col.b));
                    half roll = max(0.0h, coatPeak - .66h);
                    half wool = (1.0h - _EvoGain) * max(pile, face) * (1.0h - metalMask) * (1.0h - iris);
                    col *= 1.0h - wool * (.90h * roll * roll) / ((.40h + roll) * max(.72h, coatPeak));
                }
                // 12-24 (Claude): at dusk the people of a scene stood with brown-grey faces against a glowing sky.
                UNITY_BRANCH if (_LingmuBoard.w > 0 && _EyePaint.x > 0)
                {
                    half turned = dot(fillNormal, half3(SafeNormalize(_LingmuBoard.xyz - i.positionWS)));
                    half board = _LingmuBoard.w * smoothstep(-.45h, .85h, turned) * lerp(.62h, 1, max(portrait, face));
                    col += max(0, base.rgb * half3(1.02h, .96h, .88h) - col) * board;
                }
                col = lerp(MixFog(col, i.fogDorsal.x), col, _FogKeep);
                // 12-12 (QR, review round 9): Keep the ±8% cue through fog, warming only the front by 1–2% 建议
                half front = _EyePaint.x > 0 ? 0 : i.fogDorsal.z;
                col *= 1.0h + 0.08h * front + half3(0.01h, 0.0h, -0.02h) * max(front, 0.0h);
                // 12-12 (QR, review round 9): Feather roughly one pixel inward on rounded edges, capped at 20% shade on wild coats 建议
                half grazing = abs(dot(nl, v));
                half contour = 1.0h - smoothstep(0.0h, clamp(2.0h * fwidth(grazing), 0.08h, 0.45h), grazing);
                // 12-13 (QW, owner feedback): Retain the arena's inward separation without a dark stripe under the fluff. 建议
                col *= 1.0h - (0.20h + 0.035h * _PetCoat) * contour * _OutlineFogKeep;
                // 12-13 (QW, owner feedback): Colour only the grazing rim. Keep face-on pigment and coverage intact. 建议
                UNITY_BRANCH if (_GaleHit > 0.0h)
                {
                    half hitEdge = (1.0h - smoothstep(0.06h, 0.32h, grazing)) * saturate(_GaleHit) * (1.0h - iris);
                    col = lerp(col, saturate(_GaleHitTint.rgb), 0.84h * hitEdge);
                }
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
